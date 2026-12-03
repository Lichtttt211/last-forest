using System.Collections;
using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class WoodenCrateShatter : MonoBehaviour
{
    private enum WoodPieceType
    {
        BrokenPlank,
        BrokenBeam,
        WoodSplinter
    }

    [Header("Komposisi Pecahan Kayu & Balok")]
    [Tooltip("Jumlah papan kayu lebar dari dinding & tutup peti")]
    public int brokenPlanks = 18;

    [Tooltip("Jumlah potongan papan ukuran sedang (terbelah dua)")]
    public int splitBoards = 14;

    [Tooltip("Jumlah balok rangka kayu (tiang sudut & palang patah)")]
    public int brokenBeams = 14;

    [Tooltip("Jumlah serpihan kayu runcing di sekitar pecahan")]
    public int woodSplinters = 18;

    [Tooltip("Pengali ketebalan semua potongan kayu (turunkan jika ingin lebih tipis lagi)")]
    [Range(0.35f, 1.5f)]
    public float woodThicknessScale = 1.0f;

    [Header("Animasi Ledakan Pecah (Menyebar & Smooth)")]
    [Tooltip("Kecepatan papan & balok menyebar keluar (m/s)")]
    public float burstSpreadSpeed = 2.6f;

    [Tooltip("Dorongan ke atas saat pecah agar kepingan sempat melayang & menyebar lebih jauh (m/s)")]
    public float burstUpwardLift = 1.15f;

    [Tooltip("Dorongan tambahan ke arah tembakan/benturan (m/s)")]
    public float shotPushSpeed = 1.65f;

    [Tooltip("Kecepatan putaran kepingan kayu saat terpental (rad/s)")]
    public float pieceSpinSpeed = 4.2f;

    [Tooltip("Hambatan udara saat melayang (kecil agar sebaran mulus & lebar)")]
    public float airResistance = 0.18f;

    [Header("Fade Out Sisa Kayu (Tanpa Menyusut)")]
    [Tooltip("Matikan jika ingin sisa balok & papan tetap di lantai selamanya")]
    public bool autoCleanupDebris = true;

    [Tooltip("Lama sisa kayu diam di lantai (detik) sebelum mulai fade out")]
    public float debrisHoldDuration = 6.0f;

    [Tooltip("Durasi fade out memudar sampai hilang total (detik)")]
    public float fadeOutDuration = 3.0f;

    [Header("Cara Memicu Pecah")]
    public KeyCode shatterKey = KeyCode.E;
    public bool shatterOnMouseClick = true;
    public bool shatterOnStrongImpact = true;
    public float minImpactSpeed = 5.0f;

    [Header("Audio Peti Hancur (Real CC0 Clips)")]
    public AudioClip[] shatterClips;
    public AudioClip debrisFallClip;
    [Range(0f, 1f)] public float shatterVolume = 0.94f;

    private bool isShattered = false;
    private Renderer crateRenderer;

    private void Awake()
    {
        crateRenderer = GetComponentInChildren<Renderer>();

        if (GetComponentInChildren<Collider>() == null)
        {
            gameObject.AddComponent<BoxCollider>();
        }

        LoadShatterAudioIfNeeded();
    }

    private void LoadShatterAudioIfNeeded()
    {
        if (shatterClips == null || shatterClips.Length == 0)
        {
            AudioClip[] all = Resources.LoadAll<AudioClip>("Audio/Map2/Crate");
            if (all != null && all.Length > 0)
            {
                var list = new List<AudioClip>();
                for (int i = 0; i < all.Length; i++)
                {
                    if (all[i] != null && all[i].name.StartsWith("crate_shatter"))
                        list.Add(all[i]);
                }
                shatterClips = list.ToArray();
            }
        }
        if (debrisFallClip == null)
        {
            debrisFallClip = Resources.Load<AudioClip>("Audio/Map2/Crate/crate_debris_fall");
        }
    }

    private void Update()
    {
        if (isShattered) return;

        if (IsKeyPressed())
        {
            Shatter();
        }
        else if (shatterOnMouseClick && TryGetMouseShotHit(out Vector3 hitPoint, out Vector3 hitDir))
        {
            Shatter(hitPoint, hitDir);
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (!isShattered && shatterOnStrongImpact && collision.relativeVelocity.magnitude >= minImpactSpeed)
        {
            Vector3 contactPoint = collision.contactCount > 0
                ? collision.GetContact(0).point
                : transform.position;
            Vector3 impactDir = collision.relativeVelocity.sqrMagnitude > 0.001f
                ? collision.relativeVelocity.normalized
                : Vector3.forward;

            Shatter(contactPoint, impactDir);
        }
    }

    [ContextMenu("Pecahkan Peti Sekarang")]
    public void Shatter()
    {
        Bounds bounds = GetCrateBounds();
        Shatter(bounds.center, Vector3.zero);
    }

    /// <summary>
    /// Panggil method ini dari skrip senjata/peluru saat peti ditembak.
    /// </summary>
    public void Shatter(Vector3 hitPoint, Vector3 hitDirection)
    {
        if (isShattered) return;
        isShattered = true;

        Bounds bounds = GetCrateBounds();
        Material woodMat = crateRenderer != null ? crateRenderer.sharedMaterial : null;

        SpawnDamagedWoodDebris(bounds, woodMat, hitPoint, hitDirection);
        gameObject.SetActive(false);
    }

    private Bounds GetCrateBounds()
    {
        return crateRenderer != null
            ? crateRenderer.bounds
            : new Bounds(transform.position + Vector3.up * 0.25f, Vector3.one * 0.5f);
    }

    private void SpawnDamagedWoodDebris(Bounds bounds, Material woodMat, Vector3 hitPoint, Vector3 hitDirection)
    {
        GameObject debrisParent = new GameObject(name + "_DamagedWood");
        debrisParent.transform.position = bounds.center;
        PlayShatterSoundOnDebris(debrisParent);

        int totalCount = brokenPlanks + splitBoards + brokenBeams + woodSplinters;
        List<Mesh> generatedMeshes = new List<Mesh>(totalCount);

#if UNITY_6000_0_OR_NEWER
        PhysicsMaterial woodPhysMat = new PhysicsMaterial("WoodDebrisPhysMat")
        {
            dynamicFriction = 0.58f,
            staticFriction = 0.65f,
            bounciness = 0.18f,
            frictionCombine = PhysicsMaterialCombine.Average,
            bounceCombine = PhysicsMaterialCombine.Average
        };
#else
        PhysicMaterial woodPhysMat = new PhysicMaterial("WoodDebrisPhysMat")
        {
            dynamicFriction = 0.58f,
            staticFriction = 0.65f,
            bounciness = 0.18f,
            frictionCombine = PhysicsMaterialCombine.Average,
            bounceCombine = PhysicsMaterialCombine.Average
        };
#endif

        Vector3 size = bounds.size;
        float avgHorizontal = (size.x + size.z) * 0.5f;

        // 1. Papan kayu lebar (lebih tipis seperti bilah papan peti asli)
        for (int i = 0; i < brokenPlanks; i++)
        {
            float length = avgHorizontal * Random.Range(0.42f, 0.84f);
            float width = size.y * Random.Range(0.12f, 0.21f);
            float thickness = avgHorizontal * Random.Range(0.013f, 0.025f) * woodThicknessScale;

            Mesh plankMesh = CreateDamagedWoodMesh(length, width, thickness, WoodPieceType.BrokenPlank);
            generatedMeshes.Add(plankMesh);

            Vector3 spawnPos = GetCrateFaceSpawnPos(bounds, out Quaternion initialRot, out Vector3 faceNormal);
            SpawnSingleDebrisPiece(
                $"Broken_Plank_{i:00}",
                plankMesh,
                new Vector3(length, width, thickness),
                spawnPos,
                initialRot,
                faceNormal,
                bounds,
                woodMat,
                woodPhysMat,
                debrisParent.transform,
                hitPoint,
                hitDirection,
                mass: Random.Range(0.55f, 0.95f),
                outwardMultiplier: Random.Range(0.8f, 1.35f),
                upwardMultiplier: Random.Range(0.6f, 1.25f),
                spinMultiplier: Random.Range(0.7f, 1.25f)
            );
        }

        // 2. Potongan papan ukuran sedang (tipis)
        for (int m = 0; m < splitBoards; m++)
        {
            float length = avgHorizontal * Random.Range(0.24f, 0.50f);
            float width = size.y * Random.Range(0.09f, 0.16f);
            float thickness = avgHorizontal * Random.Range(0.011f, 0.021f) * woodThicknessScale;

            Mesh mediumMesh = CreateDamagedWoodMesh(length, width, thickness, WoodPieceType.BrokenPlank);
            generatedMeshes.Add(mediumMesh);

            Vector3 spawnPos = GetInnerClusterSpawnPos(bounds);
            Quaternion initialRot = Quaternion.Euler(Random.Range(-25f, 25f), Random.Range(0f, 360f), Random.Range(-25f, 25f));
            Vector3 radialOut = GetHorizontalRadialDir(spawnPos, bounds.center);

            SpawnSingleDebrisPiece(
                $"Split_Board_{m:00}",
                mediumMesh,
                new Vector3(length, width, thickness),
                spawnPos,
                initialRot,
                radialOut,
                bounds,
                woodMat,
                woodPhysMat,
                debrisParent.transform,
                hitPoint,
                hitDirection,
                mass: Random.Range(0.4f, 0.7f),
                outwardMultiplier: Random.Range(0.55f, 1.15f),
                upwardMultiplier: Random.Range(0.5f, 1.1f),
                spinMultiplier: Random.Range(0.75f, 1.35f)
            );
        }

        // 3. Balok rangka kayu (ramping, tidak terlalu tebal seperti balok besar)
        for (int b = 0; b < brokenBeams; b++)
        {
            bool isVerticalPost = (b % 2 == 0);
            float length = isVerticalPost
                ? size.y * Random.Range(0.28f, 0.60f)
                : avgHorizontal * Random.Range(0.32f, 0.62f);
            float width = avgHorizontal * Random.Range(0.052f, 0.088f);
            float thickness = avgHorizontal * Random.Range(0.026f, 0.046f) * woodThicknessScale;

            Mesh beamMesh = CreateDamagedWoodMesh(length, width, thickness, WoodPieceType.BrokenBeam);
            generatedMeshes.Add(beamMesh);

            Vector3 spawnPos = GetBeamSpawnPos(bounds, isVerticalPost, out Quaternion initialRot, out Vector3 beamOutDir);
            SpawnSingleDebrisPiece(
                $"Broken_Beam_{b:00}",
                beamMesh,
                new Vector3(length, width, thickness),
                spawnPos,
                initialRot,
                beamOutDir,
                bounds,
                woodMat,
                woodPhysMat,
                debrisParent.transform,
                hitPoint,
                hitDirection,
                mass: Random.Range(0.75f, 1.2f),
                outwardMultiplier: Random.Range(0.65f, 1.15f),
                upwardMultiplier: Random.Range(0.45f, 0.95f),
                spinMultiplier: Random.Range(0.55f, 1.0f)
            );
        }

        // 4. Serpihan kayu kecil runcing & tipis
        for (int j = 0; j < woodSplinters; j++)
        {
            float length = avgHorizontal * Random.Range(0.16f, 0.38f);
            float width = size.y * Random.Range(0.032f, 0.062f);
            float thickness = avgHorizontal * Random.Range(0.008f, 0.015f) * woodThicknessScale;

            Mesh splinterMesh = CreateDamagedWoodMesh(length, width, thickness, WoodPieceType.WoodSplinter);
            generatedMeshes.Add(splinterMesh);

            Vector3 spawnPos = GetInnerClusterSpawnPos(bounds);
            Vector3 radialOut = GetHorizontalRadialDir(spawnPos, bounds.center);

            SpawnSingleDebrisPiece(
                $"Wood_Splinter_{j:00}",
                splinterMesh,
                new Vector3(length, width, thickness),
                spawnPos,
                Random.rotation,
                radialOut,
                bounds,
                woodMat,
                woodPhysMat,
                debrisParent.transform,
                hitPoint,
                hitDirection,
                mass: Random.Range(0.18f, 0.35f),
                outwardMultiplier: Random.Range(1.0f, 1.65f),
                upwardMultiplier: Random.Range(0.75f, 1.45f),
                spinMultiplier: Random.Range(1.0f, 1.75f)
            );
        }

        debrisParent.AddComponent<DebrisAutoCleanup>().Init(
            autoCleanupDebris,
            debrisHoldDuration,
            fadeOutDuration,
            generatedMeshes,
            woodPhysMat,
            woodMat
        );
    }

    private void PlayShatterSoundOnDebris(GameObject debrisParent)
    {
        LoadShatterAudioIfNeeded();
        if (debrisParent == null) return;

        AudioSource src = debrisParent.AddComponent<AudioSource>();
        src.spatialBlend = 0.55f;
        src.minDistance = 5f;
        src.maxDistance = 42f;
        src.playOnAwake = false;

        if (shatterClips != null && shatterClips.Length > 0)
        {
            AudioClip mainClip = shatterClips[Random.Range(0, shatterClips.Length)];
            if (mainClip != null)
            {
                src.pitch = Random.Range(0.90f, 1.06f);
                src.PlayOneShot(mainClip, shatterVolume);
            }
        }

        if (debrisFallClip != null)
        {
            src.clip = debrisFallClip;
            src.volume = shatterVolume * 0.65f;
            src.PlayDelayed(0.14f);
        }
    }

    private Vector3 GetCrateFaceSpawnPos(Bounds bounds, out Quaternion rotation, out Vector3 outwardDir)
    {
        int face = Random.Range(0, 6);
        Vector3 e = bounds.extents;
        Vector3 localOffset;

        switch (face)
        {
            case 0: // Depan (+Z)
                localOffset = new Vector3(Random.Range(-e.x * 0.72f, e.x * 0.72f), Random.Range(-e.y * 0.65f, e.y * 0.7f), e.z * Random.Range(0.75f, 0.94f));
                rotation = Quaternion.Euler(Random.Range(-10f, 10f), Random.Range(-10f, 10f), Random.Range(-12f, 12f));
                outwardDir = Vector3.forward;
                break;
            case 1: // Belakang (-Z)
                localOffset = new Vector3(Random.Range(-e.x * 0.72f, e.x * 0.72f), Random.Range(-e.y * 0.65f, e.y * 0.7f), -e.z * Random.Range(0.75f, 0.94f));
                rotation = Quaternion.Euler(Random.Range(-10f, 10f), 180f + Random.Range(-10f, 10f), Random.Range(-12f, 12f));
                outwardDir = Vector3.back;
                break;
            case 2: // Kanan (+X)
                localOffset = new Vector3(e.x * Random.Range(0.75f, 0.94f), Random.Range(-e.y * 0.65f, e.y * 0.7f), Random.Range(-e.z * 0.72f, e.z * 0.72f));
                rotation = Quaternion.Euler(Random.Range(-10f, 10f), 90f + Random.Range(-10f, 10f), Random.Range(-12f, 12f));
                outwardDir = Vector3.right;
                break;
            case 3: // Kiri (-X)
                localOffset = new Vector3(-e.x * Random.Range(0.75f, 0.94f), Random.Range(-e.y * 0.65f, e.y * 0.7f), Random.Range(-e.z * 0.72f, e.z * 0.72f));
                rotation = Quaternion.Euler(Random.Range(-10f, 10f), -90f + Random.Range(-10f, 10f), Random.Range(-12f, 12f));
                outwardDir = Vector3.left;
                break;
            case 4: // Atas (+Y)
                localOffset = new Vector3(Random.Range(-e.x * 0.68f, e.x * 0.68f), e.y * Random.Range(0.72f, 0.92f), Random.Range(-e.z * 0.68f, e.z * 0.68f));
                rotation = Quaternion.Euler(90f + Random.Range(-10f, 10f), Random.Range(0f, 360f), Random.Range(-10f, 10f));
                outwardDir = GetHorizontalRadialDir(bounds.center + localOffset, bounds.center);
                break;
            default: // Bagian bawah peti
                localOffset = new Vector3(Random.Range(-e.x * 0.58f, e.x * 0.58f), -e.y * Random.Range(0.35f, 0.78f), Random.Range(-e.z * 0.58f, e.z * 0.58f));
                rotation = Quaternion.Euler(90f + Random.Range(-12f, 12f), Random.Range(0f, 360f), Random.Range(-12f, 12f));
                outwardDir = GetHorizontalRadialDir(bounds.center + localOffset, bounds.center) * 0.7f;
                break;
        }

        return bounds.center + localOffset;
    }

    private Vector3 GetInnerClusterSpawnPos(Bounds bounds)
    {
        Vector3 e = bounds.extents;
        return bounds.center + new Vector3(
            Random.Range(-e.x * 0.62f, e.x * 0.62f),
            Random.Range(-e.y * 0.65f, e.y * 0.62f),
            Random.Range(-e.z * 0.62f, e.z * 0.62f)
        );
    }

    private Vector3 GetBeamSpawnPos(Bounds bounds, bool isVerticalPost, out Quaternion rotation, out Vector3 outwardDir)
    {
        Vector3 e = bounds.extents;
        float sx = Random.value < 0.5f ? -1f : 1f;
        float sz = Random.value < 0.5f ? -1f : 1f;

        if (isVerticalPost)
        {
            Vector3 localOffset = new Vector3(
                sx * e.x * Random.Range(0.65f, 0.88f),
                Random.Range(-e.y * 0.45f, e.y * 0.45f),
                sz * e.z * Random.Range(0.65f, 0.88f)
            );

            rotation = Quaternion.Euler(
                Random.Range(-14f, 14f),
                Random.Range(0f, 360f),
                90f + Random.Range(-14f, 14f)
            );
            outwardDir = new Vector3(sx, 0f, sz).normalized;
            return bounds.center + localOffset;
        }
        else
        {
            float yPos = Random.value < 0.5f ? -e.y * Random.Range(0.42f, 0.78f) : e.y * Random.Range(0.28f, 0.78f);
            Vector3 localOffset = new Vector3(
                Random.Range(-e.x * 0.55f, e.x * 0.55f),
                yPos,
                Random.Range(-e.z * 0.55f, e.z * 0.55f)
            );

            rotation = Quaternion.Euler(
                Random.Range(-22f, 22f),
                Random.Range(0f, 360f),
                Random.Range(-28f, 28f)
            );
            outwardDir = GetHorizontalRadialDir(bounds.center + localOffset, bounds.center);
            return bounds.center + localOffset;
        }
    }

    private static Vector3 GetHorizontalRadialDir(Vector3 pos, Vector3 center)
    {
        Vector3 d = new Vector3(pos.x - center.x, 0f, pos.z - center.z);
        if (d.sqrMagnitude < 0.0001f)
        {
            Vector2 rnd = Random.insideUnitCircle.normalized;
            return new Vector3(rnd.x, 0f, rnd.y);
        }
        return d.normalized;
    }

    private void SpawnSingleDebrisPiece(
        string pieceName,
        Mesh mesh,
        Vector3 colliderSize,
        Vector3 spawnPos,
        Quaternion spawnRot,
        Vector3 outwardDirection,
        Bounds bounds,
        Material woodMat,
#if UNITY_6000_0_OR_NEWER
        PhysicsMaterial physMat,
#else
        PhysicMaterial physMat,
#endif
        Transform parent,
        Vector3 hitPoint,
        Vector3 hitDirection,
        float mass,
        float outwardMultiplier,
        float upwardMultiplier,
        float spinMultiplier)
    {
        GameObject piece = new GameObject(pieceName);
        // Layer Ignore Raycast (2) agar pecahan kayu tidak menghalangi peluru shotgun / deteksi Hunter / panjat Aru
        piece.layer = 2;
        piece.transform.SetParent(parent, true);
        piece.transform.SetPositionAndRotation(spawnPos, spawnRot);

        MeshFilter mf = piece.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;

        MeshRenderer mr = piece.AddComponent<MeshRenderer>();
        if (woodMat != null)
        {
            mr.sharedMaterial = woodMat;
        }

        BoxCollider col = piece.AddComponent<BoxCollider>();
        col.size = new Vector3(
            Mathf.Max(colliderSize.x * 0.6f, 0.015f),
            Mathf.Max(colliderSize.y * 0.58f, 0.015f),
            Mathf.Max(colliderSize.z * 0.85f, 0.016f)
        );
        col.sharedMaterial = physMat;

        // Buat pecahan kayu TEMBUS terhadap karakter Aru & Hunter (hanya bertabrakan dengan lantai/dinding),
        // sehingga Aru tidak akan naik-naik/tersangkut di atas pecahan kayu!
        foreach (var pm in FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None))
        {
            foreach (var c in pm.GetComponentsInChildren<Collider>(true))
                if (c != null) Physics.IgnoreCollision(col, c, true);
        }
        foreach (var hc in FindObjectsByType<HunterController>(FindObjectsSortMode.None))
        {
            foreach (var c in hc.GetComponentsInChildren<Collider>(true))
                if (c != null) Physics.IgnoreCollision(col, c, true);
        }

        Rigidbody rb = piece.AddComponent<Rigidbody>();
        rb.mass = mass;
        rb.linearDamping = airResistance;
        rb.angularDamping = 0.6f;
        rb.maxDepenetrationVelocity = 2.0f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

        float heightNormalized = Mathf.InverseLerp(bounds.min.y, bounds.max.y, spawnPos.y);
        float heightScale = Mathf.Lerp(0.65f, 1.25f, heightNormalized);

        Vector3 breakDir = Quaternion.Euler(0f, Random.Range(-30f, 30f), 0f) * outwardDirection;
        Vector3 velocity = breakDir * (burstSpreadSpeed * outwardMultiplier * heightScale)
                         + Vector3.up * (burstUpwardLift * upwardMultiplier * heightScale);

        if (hitDirection.sqrMagnitude > 0.001f)
        {
            float distToHit = Vector3.Distance(spawnPos, hitPoint);
            float maxDist = Mathf.Max(bounds.size.magnitude, 0.25f);
            float proximity = Mathf.Lerp(1.25f, 0.35f, Mathf.Clamp01(distToHit / maxDist));
            Vector3 flatImpactDir = new Vector3(hitDirection.x, Mathf.Clamp(hitDirection.y, -0.05f, 0.22f), hitDirection.z).normalized;
            velocity += flatImpactDir * (shotPushSpeed * proximity * Random.Range(0.75f, 1.2f));
        }

        rb.AddForce(velocity, ForceMode.VelocityChange);
        rb.AddTorque(Random.insideUnitSphere * (pieceSpinSpeed * spinMultiplier), ForceMode.VelocityChange);
    }

    private static Mesh CreateDamagedWoodMesh(float length, float width, float thickness, WoodPieceType pieceType)
    {
        float hx = length * 0.5f;
        float hy = width * 0.5f;
        float hz = thickness * 0.5f;

        const int sliceCount = 7;
        float leftBaseX = -hx * 0.68f;
        float rightBaseX = hx * 0.68f;

        Vector2[] topPts = new Vector2[sliceCount];
        Vector2[] botPts = new Vector2[sliceCount];
        float[] sliceZShift = new float[sliceCount];
        float[] sliceTopHz = new float[sliceCount];
        float[] sliceBotHz = new float[sliceCount];

        bool taperLeft = Random.value < 0.5f;
        bool splitNotchTop = Random.value < 0.5f;
        int notchSlice = Random.Range(2, sliceCount - 2);
        float beamShearBias = Random.Range(-0.38f, 0.38f);
        float curvePhase = Random.Range(0f, Mathf.PI * 2f);

        for (int i = 0; i < sliceCount; i++)
        {
            float t = (float)i / (sliceCount - 1);
            float x = Mathf.Lerp(leftBaseX, rightBaseX, t);
            float grainWave = Mathf.Sin(t * Mathf.PI * 2f + curvePhase) * 0.08f;

            float topFactor;
            float botFactor;

            if (pieceType == WoodPieceType.WoodSplinter)
            {
                float taper = taperLeft ? Mathf.Lerp(0.18f, 1.0f, t) : Mathf.Lerp(1.0f, 0.18f, t);
                topFactor = taper * Random.Range(0.65f, 1.02f);
                botFactor = taper * Random.Range(0.65f, 1.02f);
            }
            else if (pieceType == WoodPieceType.BrokenBeam)
            {
                float shear = Mathf.Lerp(-beamShearBias, beamShearBias, t);
                topFactor = Mathf.Clamp(0.86f + shear + grainWave + Random.Range(-0.12f, 0.12f), 0.28f, 1.08f);
                botFactor = Mathf.Clamp(0.86f - shear - grainWave + Random.Range(-0.12f, 0.12f), 0.28f, 1.08f);

                if (i == notchSlice || i == notchSlice + 1)
                {
                    float cut = (i == notchSlice) ? Random.Range(0.45f, 0.72f) : Random.Range(0.65f, 0.88f);
                    if (splitNotchTop) topFactor *= cut;
                    else botFactor *= cut;
                }
            }
            else
            {
                topFactor = Mathf.Clamp(0.88f + grainWave + Random.Range(-0.14f, 0.12f), 0.35f, 1.06f);
                botFactor = Mathf.Clamp(0.88f - grainWave + Random.Range(-0.14f, 0.12f), 0.35f, 1.06f);

                if (i >= notchSlice && splitNotchTop)
                    topFactor *= Random.Range(0.42f, 0.78f);
                else if (i <= notchSlice && !splitNotchTop)
                    botFactor *= Random.Range(0.42f, 0.78f);
            }

            topPts[i] = new Vector2(x, Mathf.Max(hy * 0.14f, hy * topFactor));
            botPts[i] = new Vector2(x, -Mathf.Max(hy * 0.14f, hy * botFactor));

            sliceZShift[i] = hz * Random.Range(-0.12f, 0.12f);
            float thinScale = pieceType == WoodPieceType.BrokenBeam
                ? Mathf.Lerp(Random.Range(0.55f, 1.05f), 1.0f, 0.35f)
                : Random.Range(0.76f, 1.06f);
            sliceTopHz[i] = hz * thinScale;
            sliceBotHz[i] = hz * Random.Range(0.76f, 1.06f);
        }

        Vector2 cLeft = (topPts[0] + botPts[0]) * 0.5f;
        List<Vector2> leftTeeth = BuildJaggedEndTeeth(cLeft, topPts[0], botPts[0], hx, isLeft: true, pieceType);

        Vector2 cRight = (topPts[sliceCount - 1] + botPts[sliceCount - 1]) * 0.5f;
        List<Vector2> rightTeeth = BuildJaggedEndTeeth(cRight, topPts[sliceCount - 1], botPts[sliceCount - 1], hx, isLeft: false, pieceType);

        List<Vector3> frontRim = new List<Vector3>();
        List<Vector3> backRim = new List<Vector3>();

        int[] topRimIdx = new int[sliceCount];
        int[] botRimIdx = new int[sliceCount];

        for (int i = 0; i < sliceCount; i++)
        {
            topRimIdx[i] = frontRim.Count;
            AddBeveledPair(topPts[i], sliceZShift[i], sliceTopHz[i], hx * 0.02f, frontRim, backRim);
        }

        int[] rightToothRimIdx = new int[rightTeeth.Count];
        rightToothRimIdx[0] = topRimIdx[sliceCount - 1];
        for (int r = 1; r < rightTeeth.Count - 1; r++)
        {
            rightToothRimIdx[r] = frontRim.Count;
            float tipHz = hz * Random.Range(0.4f, 0.88f);
            AddBeveledPair(rightTeeth[r], sliceZShift[sliceCount - 1], tipHz, hx * 0.035f, frontRim, backRim);
        }

        for (int i = sliceCount - 1; i >= 0; i--)
        {
            botRimIdx[i] = frontRim.Count;
            if (i == sliceCount - 1)
                rightToothRimIdx[rightTeeth.Count - 1] = botRimIdx[i];
            AddBeveledPair(botPts[i], sliceZShift[i], sliceBotHz[i], hx * 0.02f, frontRim, backRim);
        }

        int[] leftToothRimIdx = new int[leftTeeth.Count];
        leftToothRimIdx[0] = topRimIdx[0];
        leftToothRimIdx[leftTeeth.Count - 1] = botRimIdx[0];
        for (int l = leftTeeth.Count - 2; l >= 1; l--)
        {
            leftToothRimIdx[l] = frontRim.Count;
            float tipHz = hz * Random.Range(0.4f, 0.88f);
            AddBeveledPair(leftTeeth[l], sliceZShift[0], tipHz, hx * 0.035f, frontRim, backRim);
        }

        int rimCount = frontRim.Count;

        Vector3 cLeftFront = new Vector3(cLeft.x, cLeft.y, sliceZShift[0] + hz * 0.92f);
        Vector3 cLeftBack = new Vector3(cLeft.x, cLeft.y, sliceZShift[0] - hz * 0.92f);
        Vector3 cRightFront = new Vector3(cRight.x, cRight.y, sliceZShift[sliceCount - 1] + hz * 0.92f);
        Vector3 cRightBack = new Vector3(cRight.x, cRight.y, sliceZShift[sliceCount - 1] - hz * 0.92f);

        List<(Vector3 a, Vector3 b, Vector3 c)> tris = new List<(Vector3, Vector3, Vector3)>();

        void AddFrontBackTri(Vector3 f0, Vector3 f1, Vector3 f2, Vector3 b0, Vector3 b1, Vector3 b2)
        {
            tris.Add((f0, f1, f2));
            tris.Add((b0, b2, b1));
        }

        for (int l = 0; l < leftTeeth.Count - 1; l++)
        {
            int i0 = leftToothRimIdx[l];
            int i1 = leftToothRimIdx[l + 1];
            AddFrontBackTri(cLeftFront, frontRim[i0], frontRim[i1], cLeftBack, backRim[i0], backRim[i1]);
        }

        AddFrontBackTri(cLeftFront, frontRim[botRimIdx[0]], frontRim[botRimIdx[1]], cLeftBack, backRim[botRimIdx[0]], backRim[botRimIdx[1]]);
        AddFrontBackTri(cLeftFront, frontRim[botRimIdx[1]], frontRim[topRimIdx[1]], cLeftBack, backRim[botRimIdx[1]], backRim[topRimIdx[1]]);
        AddFrontBackTri(cLeftFront, frontRim[topRimIdx[1]], frontRim[topRimIdx[0]], cLeftBack, backRim[topRimIdx[1]], backRim[topRimIdx[0]]);

        for (int i = 1; i < sliceCount - 2; i++)
        {
            int t0 = topRimIdx[i];
            int t1 = topRimIdx[i + 1];
            int b0 = botRimIdx[i];
            int b1 = botRimIdx[i + 1];

            AddFrontBackTri(frontRim[t0], frontRim[b0], frontRim[b1], backRim[t0], backRim[b0], backRim[b1]);
            AddFrontBackTri(frontRim[t0], frontRim[b1], frontRim[t1], backRim[t0], backRim[b1], backRim[t1]);
        }

        int last = sliceCount - 1;
        int prev = sliceCount - 2;
        AddFrontBackTri(cRightFront, frontRim[topRimIdx[last]], frontRim[topRimIdx[prev]], cRightBack, backRim[topRimIdx[last]], backRim[topRimIdx[prev]]);
        AddFrontBackTri(cRightFront, frontRim[topRimIdx[prev]], frontRim[botRimIdx[prev]], cRightBack, backRim[topRimIdx[prev]], backRim[botRimIdx[prev]]);
        AddFrontBackTri(cRightFront, frontRim[botRimIdx[prev]], frontRim[botRimIdx[last]], cRightBack, backRim[botRimIdx[prev]], backRim[botRimIdx[last]]);

        for (int r = rightTeeth.Count - 1; r >= 1; r--)
        {
            int i0 = rightToothRimIdx[r];
            int i1 = rightToothRimIdx[r - 1];
            AddFrontBackTri(cRightFront, frontRim[i0], frontRim[i1], cRightBack, backRim[i0], backRim[i1]);
        }

        for (int i = 0; i < rimCount; i++)
        {
            int next = (i + 1) % rimCount;
            tris.Add((frontRim[i], frontRim[next], backRim[next]));
            tris.Add((frontRim[i], backRim[next], backRim[i]));
        }

        Vector3[] vertices = new Vector3[tris.Count * 3];
        Vector2[] uvs = new Vector2[vertices.Length];
        int[] triangles = new int[vertices.Length];

        float uvScale = 1.4f / Mathf.Max(length, 0.01f);
        Vector2 uvOffset = new Vector2(Random.value, Random.value);

        for (int t = 0; t < tris.Count; t++)
        {
            int baseIdx = t * 3;
            Vector3 p0 = tris[t].a;
            Vector3 p1 = tris[t].b;
            Vector3 p2 = tris[t].c;

            vertices[baseIdx] = p0;
            vertices[baseIdx + 1] = p1;
            vertices[baseIdx + 2] = p2;

            // Proyeksi UV triplanar sederhana agar sisi ketebalan tidak tampak bergaris vertikal
            Vector3 normal = Vector3.Cross(p1 - p0, p2 - p0);
            float ax = Mathf.Abs(normal.x);
            float ay = Mathf.Abs(normal.y);
            float az = Mathf.Abs(normal.z);

            for (int v = 0; v < 3; v++)
            {
                Vector3 p = vertices[baseIdx + v];
                if (az >= ax && az >= ay)
                {
                    uvs[baseIdx + v] = new Vector2((p.x + hx) * uvScale + uvOffset.x, (p.y + hy) * uvScale + uvOffset.y);
                }
                else if (ay >= ax)
                {
                    uvs[baseIdx + v] = new Vector2((p.x + hx) * uvScale + uvOffset.x, (p.z + hz) * uvScale + uvOffset.y);
                }
                else
                {
                    uvs[baseIdx + v] = new Vector2((p.y + hy) * uvScale + uvOffset.x, (p.z + hz) * uvScale + uvOffset.y);
                }
            }

            triangles[baseIdx] = baseIdx;
            triangles[baseIdx + 1] = baseIdx + 1;
            triangles[baseIdx + 2] = baseIdx + 2;
        }

        Mesh mesh = new Mesh
        {
            name = "DamagedWoodMesh",
            vertices = vertices,
            uv = uvs,
            triangles = triangles
        };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static List<Vector2> BuildJaggedEndTeeth(
        Vector2 center,
        Vector2 topCorner,
        Vector2 botCorner,
        float hx,
        bool isLeft,
        WoodPieceType pieceType)
    {
        List<Vector2> teeth = new List<Vector2> { topCorner };

        int toothSteps = pieceType == WoodPieceType.WoodSplinter ? 2 : 4;
        float startAngle = Mathf.PI * 0.5f;
        float endAngle = isLeft ? Mathf.PI * 1.5f : -Mathf.PI * 0.5f;

        for (int s = 1; s <= toothSteps; s++)
        {
            float frac = (float)s / (toothSteps + 1) + Random.Range(-0.04f, 0.04f);
            float ang = Mathf.Lerp(startAngle, endAngle, Mathf.Clamp(frac, 0.08f, 0.92f));

            bool isSpike = (s % 2 == 1);
            float minReach = isSpike ? hx * 0.16f : hx * 0.03f;
            float maxReach = isSpike
                ? (pieceType == WoodPieceType.WoodSplinter ? hx * 0.4f : hx * 0.34f)
                : hx * 0.12f;

            float reachX = Random.Range(minReach, maxReach);
            float reachY = (topCorner.y - botCorner.y) * 0.5f * Random.Range(0.55f, 0.95f);

            Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
            teeth.Add(new Vector2(center.x + dir.x * reachX, center.y + dir.y * reachY));
        }

        teeth.Add(botCorner);
        return teeth;
    }

    private static void AddBeveledPair(
        Vector2 xy,
        float zShift,
        float halfZ,
        float bevelAmount,
        List<Vector3> frontRim,
        List<Vector3> backRim)
    {
        float xBevel = Random.Range(-bevelAmount, bevelAmount);
        frontRim.Add(new Vector3(xy.x + xBevel, xy.y, zShift + halfZ));
        backRim.Add(new Vector3(xy.x - xBevel, xy.y, zShift - halfZ));
    }

    private bool IsKeyPressed()
    {
        if (shatterKey == KeyCode.None) return false;
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null)
        {
            if (shatterKey == KeyCode.E && Keyboard.current.eKey.wasPressedThisFrame)
                return true;
            if (System.Enum.TryParse(shatterKey.ToString(), true, out Key inputKey))
            {
                var ctrl = Keyboard.current[inputKey];
                if (ctrl != null && ctrl.wasPressedThisFrame) return true;
            }
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(shatterKey))
            return true;
#endif
        return false;
    }

    private bool TryGetMouseShotHit(out Vector3 hitPoint, out Vector3 hitDir)
    {
        hitPoint = Vector3.zero;
        hitDir = Vector3.zero;

        bool clicked = false;
        Vector2 screenPos = Vector2.zero;

#if ENABLE_INPUT_SYSTEM
        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            clicked = true;
            screenPos = Mouse.current.position.ReadValue();
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (!clicked && Input.GetMouseButtonDown(0))
        {
            clicked = true;
            screenPos = Input.mousePosition;
        }
#endif

        if (!clicked || Camera.main == null) return false;

        Ray ray = Camera.main.ScreenPointToRay(screenPos);
        if (Physics.Raycast(ray, out RaycastHit hit, 100f))
        {
            if (hit.transform == transform || hit.transform.IsChildOf(transform))
            {
                hitPoint = hit.point;
                hitDir = ray.direction;
                return true;
            }
        }
        return false;
    }

    private class DebrisAutoCleanup : MonoBehaviour
    {
        private bool autoCleanup;
        private float holdDuration;
        private float fadeDuration;
        private List<Mesh> meshes;
        private Object physMat;
        private Material sourceMat;
        private Material fadeMat;

        public void Init(
            bool cleanup,
            float holdTime,
            float fadeTime,
            List<Mesh> generatedMeshes,
            Object physicsMat,
            Material woodMaterial)
        {
            autoCleanup = cleanup;
            holdDuration = Mathf.Max(0.2f, holdTime);
            fadeDuration = Mathf.Max(0.2f, fadeTime);
            meshes = generatedMeshes;
            physMat = physicsMat;
            sourceMat = woodMaterial;
        }

        private IEnumerator Start()
        {
            if (!autoCleanup) yield break;

            yield return new WaitForSeconds(holdDuration);

            MeshRenderer[] renderers = GetComponentsInChildren<MeshRenderer>();
            if (renderers.Length == 0)
            {
                Destroy(gameObject);
                yield break;
            }

            Material baseMat = sourceMat != null ? sourceMat : renderers[0].sharedMaterial;
            if (baseMat == null)
            {
                Destroy(gameObject);
                yield break;
            }

            fadeMat = new Material(baseMat);
            ConfigureMaterialForAlphaFade(fadeMat);

            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null)
                {
                    renderers[i].sharedMaterial = fadeMat;
                    renderers[i].shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }

            bool hasBaseColor = fadeMat.HasProperty("_BaseColor");
            bool hasColor = fadeMat.HasProperty("_Color");
            Color baseColorStart = hasBaseColor ? fadeMat.GetColor("_BaseColor") : Color.white;
            Color colorStart = hasColor ? fadeMat.GetColor("_Color") : Color.white;

            float elapsed = 0f;
            while (elapsed < fadeDuration)
            {
                elapsed += Time.deltaTime;
                float alpha = Mathf.SmoothStep(1f, 0f, Mathf.Clamp01(elapsed / fadeDuration));

                if (hasBaseColor)
                {
                    Color c = baseColorStart;
                    c.a = baseColorStart.a * alpha;
                    fadeMat.SetColor("_BaseColor", c);
                }

                if (hasColor)
                {
                    Color c = colorStart;
                    c.a = colorStart.a * alpha;
                    fadeMat.SetColor("_Color", c);
                }

                yield return null;
            }

            Destroy(gameObject);
        }

        private static void ConfigureMaterialForAlphaFade(Material mat)
        {
            if (mat.HasProperty("_Surface"))
            {
                mat.SetFloat("_Surface", 1f);
                if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
                if (mat.HasProperty("_AlphaClip")) mat.SetFloat("_AlphaClip", 0f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                mat.DisableKeyword("_ALPHAMODULATE_ON");
                mat.DisableKeyword("_ALPHATEST_ON");
            }
            else if (mat.HasProperty("_Mode"))
            {
                mat.SetFloat("_Mode", 2f);
                mat.EnableKeyword("_ALPHABLEND_ON");
                mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                mat.DisableKeyword("_ALPHATEST_ON");
            }

            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_SrcBlendAlpha")) mat.SetInt("_SrcBlendAlpha", (int)UnityEngine.Rendering.BlendMode.One);
            if (mat.HasProperty("_DstBlendAlpha")) mat.SetInt("_DstBlendAlpha", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);

            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            mat.SetShaderPassEnabled("ShadowCaster", false);
        }

        private void OnDestroy()
        {
            if (meshes != null)
            {
                for (int i = 0; i < meshes.Count; i++)
                {
                    if (meshes[i] != null)
                        Destroy(meshes[i]);
                }
            }

            if (physMat != null)
                Destroy(physMat);

            if (fadeMat != null)
                Destroy(fadeMat);
        }
    }
}