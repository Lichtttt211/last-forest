using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Sistem audio karakter Aru berbasis permukaan di bawah kaki (Wood, Dirt, Grass, Stone, Water)
/// serta membedakan langkah WASD normal, lari Sprint (Shift), Crouch, Loncat, Mendarat, dan Gantung/Panjat Jembatan.
/// </summary>
[RequireComponent(typeof(PlayerMovement))]
public class PlayerAudioController : MonoBehaviour
{
    public enum SurfaceType
    {
        Dirt,
        Wood,
        Grass,
        Stone,
        Water,
        Mud,
        Metal
    }

    [Header("Audio Sources (Otomatis Dibuat Jika Kosong)")]
    public AudioSource footstepSource;
    public AudioSource foleySource;

    [Header("Klip Footstep Per Permukaan")]
    public AudioClip[] woodClips;
    public AudioClip[] dirtClips;
    public AudioClip[] grassClips;
    public AudioClip[] stoneClips;
    public AudioClip[] waterClips;
    public AudioClip[] mudClips;
    public AudioClip[] metalClips;

    [Header("Klip Aksi Karakter (Loncat, Mendarat, Kain/Jubah)")]
    public AudioClip[] jumpClips;
    public AudioClip landThudClip;
    public AudioClip metalCageLandClip;
    public AudioClip[] clothClips;

    [Header("Tempo & Volume Langkah")]
    public float walkStepInterval = 0.40f;
    public float sprintStepInterval = 0.26f;
    public float crouchStepInterval = 0.56f;
    public float pushStepInterval = 0.62f;
    [Range(0f, 1f)] public float walkVolume = 0.52f;
    [Range(0f, 1f)] public float sprintVolume = 0.80f;
    [Range(0f, 1f)] public float crouchVolume = 0.26f;
    [Range(0f, 1f)] public float pushVolume = 0.44f;
    [Range(0f, 1f)] public float jumpVolume = 0.58f;
    [Range(0f, 1f)] public float landVolume = 0.68f;
    [Range(0f, 1f)] public float clothSprintVolume = 0.24f;

    [Header("Balancing Volume Per Permukaan")]
    public float woodVolumeMultiplier = 8.0f;
    public float dirtVolumeMultiplier = 0.44f;
    public float grassVolumeMultiplier = 0.85f;
    public float stoneVolumeMultiplier = 0.90f;
    public float waterVolumeMultiplier = 0.85f;
    public float mudVolumeMultiplier = 1.05f;
    public float metalVolumeMultiplier = 0.85f;

    [Header("Deteksi Genangan Air (Still Puddles)")]
    public string puddlesContainerName = "Still Puddles";

    private PlayerMovement movement;
    private CharacterController controller;

    private float stepTimer;
    private bool wasGrounded = true;
    private float trackedAirTime;
    private bool wasPivoting;
    private bool climbPullSfxPlayed;
    private bool climbFootSfxPlayed;
    private bool stumbleStep1Played;
    private bool stumbleStep2Played;

    private readonly List<Bounds> puddleBounds = new List<Bounds>();
    private readonly Dictionary<SurfaceType, int> lastClipIndex = new Dictionary<SurfaceType, int>();
    private int lastJumpIndex = -1;
    private int lastClothIndex = -1;

    // Cache data vertex Terrain_Main Map 2 agar deteksi Batu (uv3.x), Lumpur (uv3.y), & Jalur (color.r) 0-GC tiap langkah!
    private Mesh cachedTerrainMesh;
    private int[] cachedTerrainTris;
    private Vector2[] cachedTerrainUv3;
    private Color[] cachedTerrainColors;

    private void Awake()
    {
        movement = GetComponent<PlayerMovement>();
        controller = GetComponent<CharacterController>();

        if (footstepSource == null)
        {
            footstepSource = gameObject.AddComponent<AudioSource>();
            footstepSource.playOnAwake = false;
            footstepSource.spatialBlend = 0f;
        }
        if (foleySource == null)
        {
            foleySource = gameObject.AddComponent<AudioSource>();
            foleySource.playOnAwake = false;
            foleySource.spatialBlend = 0f;
        }

        LoadMap2ResourceFallbackClips();
    }

    private void LoadMap2ResourceFallbackClips()
    {
        if (mudClips == null || mudClips.Length == 0)
            mudClips = Resources.LoadAll<AudioClip>("Audio/Map2/Footsteps/Mud");
        if (metalClips == null || metalClips.Length == 0)
            metalClips = Resources.LoadAll<AudioClip>("Audio/Map2/Footsteps/Metal");
        if (metalCageLandClip == null)
            metalCageLandClip = Resources.Load<AudioClip>("Audio/Map2/Cage/cage_stomp_clang");
    }

    private void Start()
    {
        CachePuddles();

        if (movement != null)
        {
            movement.OnJumpTriggered += HandleJumpTriggered;
            movement.OnClimbStarted += HandleClimbStarted;
            movement.OnStumbleStarted += HandleStumbleStarted;
        }
        stepTimer = 0.12f;
    }

    private void OnDestroy()
    {
        if (movement != null)
        {
            movement.OnJumpTriggered -= HandleJumpTriggered;
            movement.OnClimbStarted -= HandleClimbStarted;
            movement.OnStumbleStarted -= HandleStumbleStarted;
        }
    }

    private void CachePuddles()
    {
        puddleBounds.Clear();
        GameObject puddlesRoot = GameObject.Find(puddlesContainerName);
        if (puddlesRoot == null) return;

        Renderer[] rends = puddlesRoot.GetComponentsInChildren<Renderer>(false);
        for (int i = 0; i < rends.Length; i++)
        {
            if (rends[i] != null)
            {
                Bounds b = rends[i].bounds;
                b.Expand(new Vector3(0.15f, 1.2f, 0.15f));
                puddleBounds.Add(b);
            }
        }
    }

    private void Update()
    {
        if (movement == null || controller == null) return;

        // 1. Audio selama memanjat / bergelantungan di jembatan kayu
        if (movement.IsClimbing)
        {
            float p = movement.ClimbProgress;
            if (!climbPullSfxPlayed && p >= 0.44f)
            {
                climbPullSfxPlayed = true;
                PlaySurfaceClip(SurfaceType.Wood, 0.52f, 0.88f, 0.98f);
                PlayCloth(0.28f, 0.90f, 1.05f);
            }
            if (!climbFootSfxPlayed && p >= 0.76f)
            {
                climbFootSfxPlayed = true;
                PlaySurfaceClip(SurfaceType.Wood, 0.60f, 0.92f, 1.04f);
            }
            wasGrounded = true;
            trackedAirTime = 0f;
            return;
        }

        // 1B. Audio 2 langkah cepat menahan keseimbangan saat kesandung ke depan
        if (movement.IsStumbling)
        {
            if (!stumbleStep1Played && movement.StumbleProgress >= 0.30f)
            {
                stumbleStep1Played = true;
                SurfaceType surf = DetectSurfaceBelow();
                PlaySurfaceClip(surf, sprintVolume * 0.95f, 0.92f, 1.02f);
                PlayCloth(0.26f, 0.95f, 1.08f);
            }
            if (!stumbleStep2Played && movement.StumbleProgress >= 0.58f)
            {
                stumbleStep2Played = true;
                SurfaceType surf = DetectSurfaceBelow();
                PlaySurfaceClip(surf, sprintVolume * 0.88f, 0.84f, 0.94f);
            }
            return;
        }

        bool isGrounded = controller.enabled && controller.isGrounded;

        // 2. Deteksi Mendarat (Airborne -> Grounded)
        if (isGrounded && !wasGrounded)
        {
            if (trackedAirTime > 0.14f)
            {
                PlayLandingSound(trackedAirTime);
            }
            trackedAirTime = 0f;
            stepTimer = 0.22f;
        }
        else if (!isGrounded)
        {
            trackedAirTime += Time.deltaTime;
        }
        wasGrounded = isGrounded;

        // 3. Pivot 180 derajat saat lari (scuff ringan)
        if (movement.IsPivoting && !wasPivoting && movement.PivotFromRun && isGrounded)
        {
            SurfaceType surf = DetectSurfaceBelow();
            PlaySurfaceClip(surf, walkVolume * 0.85f, 0.86f, 0.96f);
            PlayCloth(0.20f, 0.95f, 1.08f);
        }
        wasPivoting = movement.IsPivoting;

        // 4. Langkah Kaki Saat Dorong/Tarik Benda (sinkron dengan animasi kaki pelan), Berjalan (WASD), Sprint (Shift), & Crouch
        if (isGrounded && movement.IsPushing)
        {
            float pushAbs = Mathf.Abs(movement.PushAnimSpeed);
            if (pushAbs > 0.05f)
            {
                stepTimer -= Time.deltaTime;
                if (stepTimer <= 0f)
                {
                    PlayPushFootstep();
                    stepTimer = pushStepInterval / Mathf.Clamp(pushAbs, 0.55f, 1.35f);
                }
            }
            else
            {
                stepTimer = Mathf.Min(stepTimer, 0.14f);
            }
        }
        else if (isGrounded && movement.IsMoving && !movement.IsPivoting && !movement.IsFalling)
        {
            stepTimer -= Time.deltaTime;
            if (stepTimer <= 0f)
            {
                PlayFootstep();

                float sprintT = Mathf.Clamp01(movement.SprintIntensity);
                if (movement.IsCrouching)
                {
                    stepTimer = crouchStepInterval;
                }
                else
                {
                    stepTimer = Mathf.Lerp(walkStepInterval, sprintStepInterval, sprintT);
                }
            }
        }
        else if (isGrounded)
        {
            // Reset singkat agar langkah pertama segera berbunyi alami saat mulai melangkah
            stepTimer = Mathf.Min(stepTimer, 0.09f);
        }
    }

    private void PlayPushFootstep()
    {
        SurfaceType surf = DetectSurfaceBelow();
        PlaySurfaceClip(surf, pushVolume, 0.82f, 0.92f);
        if (Random.value < 0.65f)
        {
            PlayCloth(0.14f, 0.85f, 0.96f);
        }
    }

    private void PlayFootstep()
    {
        SurfaceType surf = DetectSurfaceBelow();
        float sprintT = Mathf.Clamp01(movement.SprintIntensity);

        float vol;
        float pitchMin;
        float pitchMax;

        if (movement.IsCrouching)
        {
            vol = crouchVolume;
            pitchMin = 0.84f;
            pitchMax = 0.94f;
        }
        else if (sprintT > 0.20f)
        {
            vol = Mathf.Lerp(walkVolume, sprintVolume, sprintT);
            pitchMin = Mathf.Lerp(0.95f, 1.03f, sprintT);
            pitchMax = Mathf.Lerp(1.06f, 1.16f, sprintT);

            // Lapisan desiran jubah/kain saat lari cepat (Shift)
            PlayCloth(clothSprintVolume * sprintT, 0.96f, 1.12f);
        }
        else
        {
            vol = walkVolume;
            pitchMin = 0.93f;
            pitchMax = 1.06f;

            // Desiran kain sangat tipis saat jalan biasa
            if (Random.value < 0.45f)
            {
                PlayCloth(0.10f, 0.90f, 1.02f);
            }
        }

        // Di tanah jalur hutan, beri sedikit campuran suara rumput jika melangkah di pinggir jalur rumput
        if (surf == SurfaceType.Grass)
        {
            PlaySurfaceClip(SurfaceType.Grass, vol * 0.95f, pitchMin, pitchMax);
        }
        else
        {
            PlaySurfaceClip(surf, vol, pitchMin, pitchMax);
        }
    }

    private void HandleJumpTriggered()
    {
        SurfaceType surf = DetectSurfaceBelow();
        float sprintT = Mathf.Clamp01(movement.SprintIntensity);

        // Suara tolakan kaki sesuai permukaan di bawah (kayu/tanah/batu)
        PlaySurfaceClip(surf, Mathf.Lerp(0.55f, 0.82f, sprintT), 1.04f, 1.16f);

        // Suara loncat + desiran kain/udara
        if (jumpClips != null && jumpClips.Length > 0 && foleySource != null)
        {
            int idx = PickNonRepeating(jumpClips.Length, ref lastJumpIndex);
            foleySource.pitch = Random.Range(0.94f, 1.08f) + sprintT * 0.08f;
            foleySource.PlayOneShot(jumpClips[idx], jumpVolume * Mathf.Lerp(0.85f, 1.15f, sprintT));
        }
        PlayCloth(Mathf.Lerp(0.22f, 0.36f, sprintT), 1.0f, 1.15f);
    }

    private void HandleClimbStarted()
    {
        climbPullSfxPlayed = false;
        climbFootSfxPlayed = false;

        // Suara tangan mencengkeram kayu jembatan + gesekan kain
        PlaySurfaceClip(SurfaceType.Wood, 0.72f, 0.82f, 0.94f);
        PlayCloth(0.32f, 0.88f, 1.02f);
    }

    private void HandleStumbleStarted()
    {
        stumbleStep1Played = false;
        stumbleStep2Played = false;
        SurfaceType surf = DetectSurfaceBelow();
        PlaySurfaceClip(surf, sprintVolume * 0.85f, 1.05f, 1.18f);
        PlayCloth(0.36f, 0.96f, 1.12f);
    }

    private void PlayLandingSound(float airDuration)
    {
        SurfaceType surf = DetectSurfaceBelow();
        float intensity = Mathf.Clamp01(Mathf.InverseLerp(0.14f, 0.85f, airDuration));
        float vol = Mathf.Lerp(0.45f, landVolume, intensity);

        PlaySurfaceClip(surf, vol, 0.86f, 0.98f);

        if (surf == SurfaceType.Metal && metalCageLandClip != null && foleySource != null)
        {
            foleySource.pitch = Random.Range(0.92f, 1.06f);
            foleySource.PlayOneShot(metalCageLandClip, Mathf.Lerp(0.42f, 0.72f, intensity));
        }
        else if (landThudClip != null && foleySource != null)
        {
            foleySource.pitch = Random.Range(0.88f, 1.02f);
            foleySource.PlayOneShot(landThudClip, vol * 0.65f);
        }
        PlayCloth(0.22f + intensity * 0.14f, 0.88f, 1.0f);
    }

    public SurfaceType DetectSurfaceBelow()
    {
        Vector3 pos = transform.position;

        // 1. Cek apakah kaki berada di atas genangan air (Still Puddles)
        for (int i = 0; i < puddleBounds.Count; i++)
        {
            if (puddleBounds[i].Contains(pos))
                return SurfaceType.Water;
        }

        // 2. Raycast ke collider tepat di bawah kaki
        Vector3 origin = pos + Vector3.up * 0.30f;
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 1.05f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

        float closestDist = float.MaxValue;
        RaycastHit bestHit = default;
        Collider hitCol = null;
        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i].collider;
            if (c == null || c.isTrigger || c == controller || c.transform == transform || c.transform.IsChildOf(transform)) continue;
            if (hits[i].distance < closestDist)
            {
                closestDist = hits[i].distance;
                hitCol = c;
                bestHit = hits[i];
            }
        }

        if (hitCol != null)
        {
            // Cek kurungan besi / pintu besi lebih dulu agar melangkah/loncat di atas besi selalu berbunyi logam!
            if (hitCol.GetComponentInParent<CageDoorUnity>() != null ||
                hitCol.GetComponentInParent<HangingCageDropAndBreak>() != null)
            {
                return SurfaceType.Metal;
            }

            // Cek peti kayu / kotak dorong / batang kayu menggelinding
            if (hitCol.GetComponentInParent<WoodenCrateShatter>() != null ||
                hitCol.GetComponentInParent<PushableObject>() != null ||
                hitCol.GetComponentInParent<BatangGelindingController>() != null)
            {
                return SurfaceType.Wood;
            }

            string combined = hitCol.name.ToLowerInvariant();
            if (hitCol.transform.parent != null)
                combined += " " + hitCol.transform.parent.name.ToLowerInvariant();

            if (combined.Contains("kurungan") || combined.Contains("cage") || combined.Contains("iron") ||
                combined.Contains("metal") || combined.Contains("grate"))
            {
                return SurfaceType.Metal;
            }

            if (combined.Contains("house") || combined.Contains("rumah") || combined.Contains("floor") ||
                combined.Contains("porch") || combined.Contains("stairs") || combined.Contains("ramp") ||
                combined.Contains("jembatan") || combined.Contains("bridge_wood") || combined.Contains("wood") ||
                combined.Contains("plank") || combined.Contains("raft") || combined.Contains("debris") ||
                combined.Contains("crate") || combined.Contains("peti") || combined.Contains("batang") ||
                combined.Contains("trunk"))
            {
                return SurfaceType.Wood;
            }

            if (combined.Contains("puddle") || combined.Contains("water") || combined.Contains("river_surface"))
            {
                return SurfaceType.Water;
            }

            if (combined.Contains("mud") || combined.Contains("lumpur") || combined.Contains("shore"))
            {
                return SurfaceType.Mud;
            }

            if (combined.Contains("bedrock") || combined.Contains("shelves") || combined.Contains("batu") ||
                combined.Contains("rock") || combined.Contains("stone") || combined.Contains("cliff") ||
                combined.Contains("steppingpath"))
            {
                return SurfaceType.Stone;
            }

            if (combined.Contains("grass") || combined.Contains("rumput"))
            {
                return SurfaceType.Grass;
            }

            // Deteksi permukaan spesifik Map 2 (Terrain_Main): baca vertex mask shader (uv3.x = Batu, uv3.y = Lumpur basah, color.r = Jalur)
            if (combined.Contains("terrain_main") || combined.Contains("map2"))
            {
                // Tepian dangkal air sungai Map 2
                if (pos.x >= -15.5f && pos.x <= 50.5f && pos.y <= 0.12f)
                {
                    return SurfaceType.Water;
                }

                if (TrySampleMap2TerrainMasks(hitCol, bestHit, out float rockMask, out float wetMask, out float pathMask))
                {
                    if (wetMask >= 0.28f || (pos.x >= -26f && pos.x <= 56f && pos.y <= 0.72f))
                        return SurfaceType.Mud;
                    if (rockMask >= 0.34f || bestHit.normal.y < 0.84f)
                        return SurfaceType.Stone;
                    if (pathMask < 0.22f && grassClips != null && grassClips.Length > 0)
                        return SurfaceType.Grass;
                    return SurfaceType.Dirt;
                }

                // Fallback zona Map 2 bila mesh tidak terbaca
                if (pos.x >= -26f && pos.x <= 56f && pos.y <= 0.72f)
                    return SurfaceType.Mud;
                if (bestHit.normal.y < 0.84f)
                    return SurfaceType.Stone;
                return SurfaceType.Dirt;
            }
        }

        // Di jalur hutan utama Map 1 (Map_Terrain_COL): jalur tengah adalah tanah/kerikil, tepian luar berumput tebal
        if (Mathf.Abs(pos.z + 2.2f) > 3.2f && grassClips != null && grassClips.Length > 0)
        {
            return SurfaceType.Grass;
        }

        return SurfaceType.Dirt;
    }

    private bool TrySampleMap2TerrainMasks(Collider hitCol, RaycastHit hit, out float rockMask, out float wetMask, out float pathMask)
    {
        rockMask = 0f;
        wetMask = 0f;
        pathMask = 0.5f;

        if (hit.triangleIndex < 0) return false;
        MeshCollider mc = hitCol as MeshCollider;
        if (mc == null || mc.sharedMesh == null || !mc.sharedMesh.isReadable) return false;

        Mesh mesh = mc.sharedMesh;
        if (cachedTerrainMesh != mesh)
        {
            cachedTerrainMesh = mesh;
            cachedTerrainTris = mesh.triangles;
            var uv3List = new List<Vector2>();
            mesh.GetUVs(2, uv3List);
            cachedTerrainUv3 = uv3List.Count > 0 ? uv3List.ToArray() : null;
            cachedTerrainColors = mesh.colors;
        }

        int baseIdx = hit.triangleIndex * 3;
        if (cachedTerrainTris == null || baseIdx + 2 >= cachedTerrainTris.Length) return false;

        int i0 = cachedTerrainTris[baseIdx];
        int i1 = cachedTerrainTris[baseIdx + 1];
        int i2 = cachedTerrainTris[baseIdx + 2];
        Vector3 bary = hit.barycentricCoordinate;

        if (cachedTerrainUv3 != null && i0 < cachedTerrainUv3.Length && i1 < cachedTerrainUv3.Length && i2 < cachedTerrainUv3.Length)
        {
            Vector2 m = cachedTerrainUv3[i0] * bary.x + cachedTerrainUv3[i1] * bary.y + cachedTerrainUv3[i2] * bary.z;
            rockMask = Mathf.Clamp01(m.x);
            wetMask = Mathf.Clamp01(m.y);
        }

        if (cachedTerrainColors != null && i0 < cachedTerrainColors.Length && i1 < cachedTerrainColors.Length && i2 < cachedTerrainColors.Length)
        {
            Color col = cachedTerrainColors[i0] * bary.x + cachedTerrainColors[i1] * bary.y + cachedTerrainColors[i2] * bary.z;
            pathMask = Mathf.Clamp01(col.r);
        }

        return true;
    }

    private void PlaySurfaceClip(SurfaceType surface, float volume, float pitchMin, float pitchMax)
    {
        if (footstepSource == null) return;
        AudioClip[] clips = GetClipsForSurface(surface);
        if (clips == null || clips.Length == 0) return;

        int lastIdx = lastClipIndex.TryGetValue(surface, out int prev) ? prev : -1;
        int idx = PickNonRepeating(clips.Length, ref lastIdx);
        lastClipIndex[surface] = lastIdx;

        float mult = GetSurfaceMultiplier(surface);
        float pitchOffset = (surface == SurfaceType.Wood) ? 0.14f : 0f;
        footstepSource.pitch = Random.Range(pitchMin, pitchMax) + pitchOffset;
        footstepSource.PlayOneShot(clips[idx], Mathf.Clamp(volume * mult, 0f, 9.0f));
    }

    private float GetSurfaceMultiplier(SurfaceType surface)
    {
        switch (surface)
        {
            case SurfaceType.Wood:  return woodVolumeMultiplier;
            case SurfaceType.Grass: return grassVolumeMultiplier;
            case SurfaceType.Stone: return stoneVolumeMultiplier;
            case SurfaceType.Water: return waterVolumeMultiplier;
            case SurfaceType.Mud:   return mudVolumeMultiplier;
            case SurfaceType.Metal: return metalVolumeMultiplier;
            default:                return dirtVolumeMultiplier;
        }
    }

    private void PlayCloth(float volume, float pitchMin, float pitchMax)
    {
        if (foleySource == null || clothClips == null || clothClips.Length == 0) return;
        int idx = PickNonRepeating(clothClips.Length, ref lastClothIndex);
        foleySource.pitch = Random.Range(pitchMin, pitchMax);
        foleySource.PlayOneShot(clothClips[idx], Mathf.Clamp01(volume));
    }

    private AudioClip[] GetClipsForSurface(SurfaceType surface)
    {
        switch (surface)
        {
            case SurfaceType.Wood:  return (woodClips != null && woodClips.Length > 0) ? woodClips : dirtClips;
            case SurfaceType.Grass: return (grassClips != null && grassClips.Length > 0) ? grassClips : dirtClips;
            case SurfaceType.Stone: return (stoneClips != null && stoneClips.Length > 0) ? stoneClips : dirtClips;
            case SurfaceType.Water: return (waterClips != null && waterClips.Length > 0) ? waterClips : dirtClips;
            case SurfaceType.Mud:   return (mudClips != null && mudClips.Length > 0) ? mudClips : waterClips;
            case SurfaceType.Metal: return (metalClips != null && metalClips.Length > 0) ? metalClips : stoneClips;
            default:                return dirtClips;
        }
    }

    private static int PickNonRepeating(int length, ref int lastIndex)
    {
        if (length <= 1) { lastIndex = 0; return 0; }
        int idx = Random.Range(0, length);
        if (idx == lastIndex)
            idx = (idx + Random.Range(1, length)) % length;
        lastIndex = idx;
        return idx;
    }
}
