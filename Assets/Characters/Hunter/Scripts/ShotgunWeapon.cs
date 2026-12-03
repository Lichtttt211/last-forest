using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class ShotgunWeapon : MonoBehaviour
{
    [Header("Referensi Shotgun")]
    public Transform muzzlePoint;
    public Light muzzleLight;
    public GameObject muzzleFlashVisual;
    public Transform pumpForend;
    public Transform ejectionPort;

    [Header("Senter Taktis Shotgun (Tekan F saat Play)")]
    public bool flashlightOn = true;
    public Light flashlightSpot;
    public GameObject flashlightBeam;
    public Renderer flashlightLensRenderer;
    public float flashlightIntensity = 95f;

    [Header("Statistik Shotgun (12-Gauge)")]
    public int pelletCount = 10;
    public float spreadAngle = 2.8f;
    public float damagePerPellet = 11f;
    public float maxRange = 32f;
    public float fireCooldown = 1.6f;
    public LayerMask hitLayers = ~0;

    [Header("Magasin & Reload (Tiap 3x Tembakan)")]
    public int maxAmmo = 3;
    public int currentAmmo = 3;
    public float reloadDuration = 5.0f;

    [Header("Recoil & Pump Action")]
    public float recoilKickBack = 0.15f;
    public float recoilPitchUp = 20f;
    public float recoilRecoverySpeed = 7.5f;
    public float pumpSlideDistance = 0.105f;

    [Header("Efek Kamera")]
    public bool enableCameraShake = true;
    public float cameraShakeIntensity = 0.045f;
    public float cameraShakeDuration = 0.15f;

    [Header("Visual Garis Kilat Peluru (Bullet Trail Kuning Glow)")]
    public float tracerTravelTime = 0.045f;
    public float tracerFadeDuration = 0.09f;
    public float tracerThickness = 0.018f;
    public float tracerBrightnessHDR = 8.5f;
    public Color tracerYellowColor = new Color(1f, 0.90f, 0.32f, 1f);
    public float tracerGlowWidthMultiplier = 2.7f;

    private float nextFireTime = 0f;
    private Vector3 restLocalPos;
    private Quaternion restLocalRot;
    private Vector3 pumpRestLocalPos;
    private float currentRecoil = 0f;
    private float recoilVelocity = 0f;
    private bool restCaptured = false;

    [Header("Audio Shotgun (Real CC0 Clips)")]
    public AudioClip shotgunBlastClip;
    public AudioClip pumpActionClip;
    public AudioClip shellClinkClip;
    public AudioClip flashlightClickClip;
    public AudioClip shellInsertClip;

    private AudioSource audioSource;
    private AudioSource blastAudioSource;
    private Material beamMat;
    private Material lensOnMat;
    private Material lensOffMat;

    private bool isReloading = false;
    private float reloadShellBump = 0f;

    // Procedural VFX assets
    private Material flameMat;
    private Material smokeMat;
    private Material sparkMat;
    private Material tracerMat;
    private Material tracerGlowMat;
    private Mesh sharedStreakMesh;
    private Material scorchMat;
    private Material shellRedMat;
    private Material shellBrassMat;

    private GameObject flashStarRig;
    private ParticleSystem muzzleSparksPS;
    private ParticleSystem muzzleSmokePS;
    private ParticleSystem barrelSmokePS;
    private ParticleSystem ejectionPortSmokePS;
    private ParticleSystem impactSparksPS;
    private ParticleSystem impactDustPS;

    private readonly Queue<GameObject> activeDecals = new Queue<GameObject>();
    private readonly Queue<GameObject> activeShells = new Queue<GameObject>();
    private const int MaxDecals = 40;
    private const int MaxShells = 12;

    private Coroutine cameraShakeRoutine;
    private Vector3 camLastOffset = Vector3.zero;

    public bool CanFire => !isReloading && currentAmmo > 0 && Time.time >= nextFireTime;
    public bool IsReloading => isReloading;
    public bool NeedsReload => !isReloading && currentAmmo <= 0;
    public float ReloadShellBump => reloadShellBump;
    public float CurrentRecoil => currentRecoil;

    private void OnDisable()
    {
        // Jika Hunter dinonaktifkan di tengah coroutine reload, pastikan isReloading tidak macet true selamanya!
        StopAllCoroutines();
        isReloading = false;
        reloadShellBump = 0f;
        if (currentAmmo <= 0) currentAmmo = maxAmmo;
    }

    public void ResetReadyState()
    {
        StopAllCoroutines();
        isReloading = false;
        reloadShellBump = 0f;
        currentAmmo = maxAmmo;
        nextFireTime = 0f;
    }

    private void Awake()
    {
        currentAmmo = maxAmmo;
        AutoFindParts();
        CaptureRestPose();
        SetupMaterials();
        SetupFlashlightRuntime();
        SetupMuzzleVFX();
        SetupImpactVFX();
        SetupAudio();

        if (muzzleLight != null)
        {
            muzzleLight.enabled = false;
            muzzleLight.color = new Color(1f, 0.68f, 0.26f);
            muzzleLight.range = 9.5f;
        }
        if (muzzleFlashVisual != null) muzzleFlashVisual.SetActive(false);
    }

    private void AutoFindParts()
    {
        if (pumpForend == null) pumpForend = transform.Find("Pump_Forend");
        Transform flRoot = transform.Find("Shotgun_Flashlight");
        if (flRoot != null)
        {
            if (flashlightSpot == null)
            {
                Transform sp = flRoot.Find("Flashlight_SpotLight");
                if (sp != null) flashlightSpot = sp.GetComponent<Light>();
            }
            if (flashlightBeam == null)
            {
                Transform bm = flRoot.Find("Flashlight_Beam");
                if (bm != null) flashlightBeam = bm.gameObject;
            }
            if (flashlightLensRenderer == null)
            {
                Transform ln = flRoot.Find("Flashlight_Lens");
                if (ln != null) flashlightLensRenderer = ln.GetComponent<Renderer>();
            }
        }
        if (ejectionPort == null)
        {
            Transform receiver = transform.Find("Receiver");
            if (receiver != null)
            {
                GameObject port = new GameObject("Ejection_Port");
                port.transform.SetParent(transform, false);
                port.transform.localPosition = receiver.localPosition + new Vector3(0.038f, 0.022f, 0.02f);
                ejectionPort = port.transform;
            }
        }
    }

    public void PlayTelegraphWarning()
    {
        if (audioSource != null && flashlightClickClip != null)
        {
            audioSource.pitch = 0.72f; // Hanya bunyi kokang pelatuk halus, tanpa kilatan/detektor oranye
            audioSource.PlayOneShot(flashlightClickClip, 0.65f);
        }
    }

    public void ToggleFlashlight()
    {
        SetFlashlight(!flashlightOn, true);
    }

    public void SetFlashlight(bool on, bool playSound = false)
    {
        flashlightOn = on;
        if (flashlightSpot != null)
        {
            flashlightSpot.enabled = on;
            if (on) flashlightSpot.intensity = flashlightIntensity;
        }
        if (flashlightBeam != null) flashlightBeam.SetActive(on);
        if (flashlightLensRenderer != null)
        {
            flashlightLensRenderer.sharedMaterial = on ? lensOnMat : lensOffMat;
        }
        if (playSound && audioSource != null && flashlightClickClip != null)
        {
            audioSource.pitch = on ? 1.08f : 0.92f;
            audioSource.PlayOneShot(flashlightClickClip, 0.45f);
        }
    }

    private void SetupFlashlightRuntime()
    {
        Shader particleUnlit = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                            ?? Shader.Find("Sprites/Default");
        Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? particleUnlit;

        // Material lensa menyala (HDR putih-hangat agar terlihat menyala jelas + sedikit bloom)
        lensOnMat = new Material(unlitShader);
        if (lensOnMat.HasProperty("_BaseColor")) lensOnMat.SetColor("_BaseColor", new Color(3.6f, 3.4f, 2.8f, 1f));
        if (lensOnMat.HasProperty("_Color")) lensOnMat.SetColor("_Color", new Color(3.6f, 3.4f, 2.8f, 1f));

        lensOffMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? unlitShader);
        if (lensOffMat.HasProperty("_BaseColor")) lensOffMat.SetColor("_BaseColor", new Color(0.18f, 0.20f, 0.22f, 1f));

        // Bangun mesh kerucut cahaya volumetrik halus dengan vertex-alpha fade
        if (flashlightBeam != null)
        {
            MeshFilter mf = flashlightBeam.GetComponent<MeshFilter>();
            if (mf == null) mf = flashlightBeam.AddComponent<MeshFilter>();
            mf.sharedMesh = CreateVolumetricConeMesh(7.2f, 0.024f, 1.55f, 24);

            MeshRenderer mr = flashlightBeam.GetComponent<MeshRenderer>();
            if (mr == null) mr = flashlightBeam.AddComponent<MeshRenderer>();

            Texture2D gradTex = GenerateBeamGradientTexture(64);
            beamMat = CreateParticleMat(particleUnlit, gradTex, new Color(1f, 0.95f, 0.80f, 0.13f), true);
            mr.sharedMaterial = beamMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        SetFlashlight(flashlightOn, false);
    }

    private static Mesh CreateVolumetricConeMesh(float length, float nearRadius, float farRadius, int segments)
    {
        Mesh mesh = new Mesh { name = "FlashlightVolumetricCone" };
        Vector3[] verts = new Vector3[(segments + 1) * 2];
        Vector2[] uvs = new Vector2[verts.Length];
        Color[] cols = new Color[verts.Length];
        int[] tris = new int[segments * 6];

        for (int i = 0; i <= segments; i++)
        {
            float ang = (i / (float)segments) * Mathf.PI * 2f;
            float cos = Mathf.Cos(ang);
            float sin = Mathf.Sin(ang);

            int idxNear = i * 2;
            int idxFar = i * 2 + 1;

            verts[idxNear] = new Vector3(cos * nearRadius, sin * nearRadius, 0f);
            verts[idxFar] = new Vector3(cos * farRadius, sin * farRadius, length);

            uvs[idxNear] = new Vector2(i / (float)segments, 0f);
            uvs[idxFar] = new Vector2(i / (float)segments, 1f);

            cols[idxNear] = new Color(1f, 1f, 1f, 0.95f);
            cols[idxFar] = new Color(1f, 1f, 1f, 0f);

            if (i < segments)
            {
                int t = i * 6;
                tris[t + 0] = idxNear;
                tris[t + 1] = idxFar;
                tris[t + 2] = idxNear + 2;
                tris[t + 3] = idxNear + 2;
                tris[t + 4] = idxFar;
                tris[t + 5] = idxFar + 2;
            }
        }

        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.colors = cols;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Texture2D GenerateBeamGradientTexture(int size)
    {
        Texture2D tex = new Texture2D(4, size, TextureFormat.RGBA32, false);
        for (int y = 0; y < size; y++)
        {
            float v = y / (float)(size - 1); // 0 = near lens, 1 = far end
            float fadeIn = Mathf.Clamp01(v / 0.06f);
            float fadeOut = Mathf.Pow(1f - v, 2.2f);
            float a = fadeIn * fadeOut;
            Color c = new Color(1f, 1f, 1f, a);
            for (int x = 0; x < 4; x++) tex.SetPixel(x, y, c);
        }
        tex.Apply();
        tex.wrapMode = TextureWrapMode.Clamp;
        return tex;
    }

    public void CaptureRestPose()
    {
        restLocalPos = transform.localPosition;
        restLocalRot = transform.localRotation;
        if (pumpForend != null) pumpRestLocalPos = pumpForend.localPosition;
        restCaptured = true;
    }

    private void Update()
    {
        if (reloadShellBump > 0.001f)
        {
            reloadShellBump = Mathf.MoveTowards(reloadShellBump, 0f, 5.2f * Time.deltaTime);
        }

        if (!restCaptured) return;

        if (currentRecoil > 0.0005f || Mathf.Abs(recoilVelocity) > 0.001f)
        {
            // Fisika pegas teredam (damped spring) untuk hentakan recoil shotgun 12-gauge yang berat & natural
            float stiffness = recoilRecoverySpeed * recoilRecoverySpeed * 1.45f;
            float damping = recoilRecoverySpeed * 1.65f;
            float accel = -stiffness * currentRecoil - damping * recoilVelocity;
            recoilVelocity += accel * Time.deltaTime;
            currentRecoil += recoilVelocity * Time.deltaTime;

            float r = Mathf.Clamp(currentRecoil, -0.15f, 1.25f);
            transform.localPosition = restLocalPos
                - Vector3.forward * (recoilKickBack * r)
                + Vector3.up * (recoilKickBack * 0.24f * r);
            transform.localRotation = restLocalRot * Quaternion.Euler(-recoilPitchUp * r, 0f, r * 2.5f);
        }
        else
        {
            currentRecoil = 0f;
            recoilVelocity = 0f;
            transform.localPosition = restLocalPos;
            transform.localRotation = restLocalRot;
        }
    }

    public bool Fire(Vector3? aimWorldTarget = null, Transform ignoreRoot = null, ShootableTarget guaranteedPlayerIfExposed = null)
    {
        if (!CanFire || muzzlePoint == null) return false;
        currentAmmo = Mathf.Max(0, currentAmmo - 1);
        nextFireTime = Time.time + fireCooldown;
        currentRecoil = 1f;
        recoilVelocity = 0f;

        Vector3 origin = muzzlePoint.position;
        Vector3 baseDir = aimWorldTarget.HasValue
            ? (aimWorldTarget.Value - origin).normalized
            : muzzlePoint.forward;

        if (baseDir.sqrMagnitude < 0.001f) baseDir = transform.forward;

        // Abaikan layer Ignore Raycast (2) agar pecahan kayu yang sudah hancur tidak pernah menghalangi peluru!
        int effectiveMask = hitLayers.value & ~(1 << 2);

        // Kumpulkan hit per pellet dulu SEBELUM memecahkan box, supaya sisa pellet di tembakan yang sama
        // TIDAK menembus box yang baru saja hancur lalu mengenai Aru di baliknya!
        var cratesToShatter = new Dictionary<WoodenCrateShatter, (Vector3 hitPt, Vector3 hitDir)>();
        var pendingPlayerHits = new List<(ShootableTarget target, Vector3 hitPt, Vector3 hitDir)>();
        bool anyCrateBlockedShot = false;

        // Tembakkan 10 pellet buckshot (pellet pertama lurus tepat sasaran 0 derajat!)
        for (int i = 0; i < pelletCount; i++)
        {
            Vector3 pelletDir = (i == 0) ? baseDir : ApplyRealisticSpread(baseDir, spreadAngle);
            Vector3 endPoint = origin + pelletDir * maxRange;
            bool didHit = false;
            Vector3 hitPoint = endPoint;
            Vector3 hitNormal = -pelletDir;
            Transform hitTransform = null;

            RaycastHit[] hits = Physics.RaycastAll(origin, pelletDir, maxRange, effectiveMask, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            foreach (var hit in hits)
            {
                if (ignoreRoot != null && hit.transform.IsChildOf(ignoreRoot)) continue;

                didHit = true;
                endPoint = hit.point;
                hitPoint = hit.point;
                hitNormal = hit.normal;
                hitTransform = hit.transform;

                WoodenCrateShatter crate = hit.collider.GetComponentInParent<WoodenCrateShatter>();
                if (crate != null)
                {
                    // Box menyerap tembakan ini! Tunda Shatter sampai semua 10 pellet selesai dicek
                    anyCrateBlockedShot = true;
                    if (!cratesToShatter.ContainsKey(crate))
                    {
                        cratesToShatter[crate] = (hit.point, pelletDir);
                    }
                    break;
                }

                ShootableTarget target = hit.collider.GetComponentInParent<ShootableTarget>();
                if (target != null)
                {
                    if (target.GetComponent<PlayerMovement>() != null)
                    {
                        // Tunda damage ke Aru untuk memastikan tidak ada box pelindung di depan Aru
                        pendingPlayerHits.Add((target, hit.point, pelletDir));
                    }
                    else
                    {
                        target.TakeShotgunHit(damagePerPellet, hit.point, pelletDir);
                    }
                }

                Rigidbody rb = hit.collider.attachedRigidbody;
                if (rb != null && !rb.isKinematic)
                {
                    rb.AddForceAtPosition(pelletDir * 4.5f, hit.point, ForceMode.Impulse);
                }
                break;
            }

            StartCoroutine(AnimatedPelletRoutine(origin, endPoint, didHit, hitPoint, hitNormal, hitTransform, i));
        }

        // Proses damage ke Aru: PASTI KENA jika Aru tidak berlindung di balik box, dan 100% AMAN jika di balik box!
        bool playerHitProcessed = false;
        Vector3 shooterPos = ignoreRoot != null ? ignoreRoot.position : origin;

        if (guaranteedPlayerIfExposed != null && guaranteedPlayerIfExposed.IsAlive)
        {
            WoodenCrateShatter coverCrate = FindCoverCrateBetween(shooterPos, guaranteedPlayerIfExposed.transform.position, ignoreRoot);
            if (coverCrate != null)
            {
                anyCrateBlockedShot = true;
                if (!cratesToShatter.ContainsKey(coverCrate))
                {
                    cratesToShatter[coverCrate] = (coverCrate.transform.position, baseDir);
                }
            }
            else if (!anyCrateBlockedShot)
            {
                // Tidak berlindung di balik box -> Boss PASTI kena!
                Vector3 hitPos = guaranteedPlayerIfExposed.transform.position + Vector3.up * 1.0f;
                guaranteedPlayerIfExposed.TakeShotgunHit(damagePerPellet * pelletCount, hitPos, baseDir);
                playerHitProcessed = true;
            }
        }

        if (!playerHitProcessed)
        {
            foreach (var ph in pendingPlayerHits)
            {
                if (ph.target == null || !ph.target.IsAlive) continue;

                WoodenCrateShatter coverCrate = FindCoverCrateBetween(shooterPos, ph.target.transform.position, ignoreRoot);
                if (coverCrate != null)
                {
                    anyCrateBlockedShot = true;
                    if (!cratesToShatter.ContainsKey(coverCrate))
                    {
                        cratesToShatter[coverCrate] = (coverCrate.transform.position, ph.hitDir);
                    }
                    continue;
                }

                if (!anyCrateBlockedShot)
                {
                    ph.target.TakeShotgunHit(damagePerPellet, ph.hitPt, ph.hitDir);
                }
            }
        }

        // Pecahkan box TEPAT saat garis kilat peluru sampai di permukaan box (sinkron ~0.045 detik!)
        float impactDelay = Mathf.Clamp(tracerTravelTime, 0.01f, 0.08f);
        foreach (var kvp in cratesToShatter)
        {
            if (kvp.Key != null && kvp.Key.gameObject.activeInHierarchy)
            {
                StartCoroutine(DelayedShatterCrateRoutine(kvp.Key, kvp.Value.hitPt, kvp.Value.hitDir, impactDelay));
            }
        }

        // Jalankan seluruh efek tembakan realistis
        StartCoroutine(MuzzleFlashRoutine());
        if (muzzleSparksPS != null) muzzleSparksPS.Emit(34);
        if (muzzleSmokePS != null) muzzleSmokePS.Emit(18);
        if (barrelSmokePS != null) StartCoroutine(BarrelSmokeTrailRoutine());
        // Setelah tembakan ke-1 & ke-2 langsung kokang (selongsong berasap keluar);
        // Setelah tembakan ke-3, selongsong berasap keluar saat membuka reload & mengokang!
        if (currentAmmo > 0)
        {
            StartCoroutine(PumpActionRoutine());
        }

        if (enableCameraShake) TriggerCameraShake();

        EnsureAudioReady();
        if (blastAudioSource != null && shotgunBlastClip != null)
        {
            if (shotgunBlastClip.loadState != AudioDataLoadState.Loaded)
                shotgunBlastClip.LoadAudioData();
            blastAudioSource.pitch = Random.Range(0.95f, 1.05f);
            blastAudioSource.PlayOneShot(shotgunBlastClip, 1.0f);
        }

        return true;
    }

    private WoodenCrateShatter FindCoverCrateBetween(Vector3 shooterPos, Vector3 playerPos, Transform ignoreRoot)
    {
        Vector3 start = new Vector3(shooterPos.x, playerPos.y + 0.85f, shooterPos.z);
        Vector3 end = new Vector3(playerPos.x, playerPos.y + 0.85f, playerPos.z);
        Vector3 delta = end - start;
        float dist = delta.magnitude;
        if (dist < 0.1f) return null;

        int effectiveMask = hitLayers.value & ~(1 << 2);
        RaycastHit[] hits = Physics.RaycastAll(start, delta.normalized, dist, effectiveMask, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (var h in hits)
        {
            if (ignoreRoot != null && h.transform.IsChildOf(ignoreRoot)) continue;
            WoodenCrateShatter crate = h.collider.GetComponentInParent<WoodenCrateShatter>();
            if (crate != null && crate.gameObject.activeInHierarchy) return crate;
            if (h.collider.GetComponentInParent<PlayerMovement>() != null) return null;
        }
        return null;
    }

    private static Vector3 ApplyRealisticSpread(Vector3 dir, float maxAngleDeg)
    {
        // Polar distribution (sqrt radius untuk pola buckshot alami)
        float angle = Random.Range(0f, Mathf.PI * 2f);
        float radius = Mathf.Pow(Random.value, 0.72f) * maxAngleDeg;
        float yaw = Mathf.Cos(angle) * radius;
        float pitch = Mathf.Sin(angle) * radius;
        Quaternion spreadRot = Quaternion.Euler(pitch, yaw, 0f);
        return (Quaternion.LookRotation(dir) * spreadRot) * Vector3.forward;
    }

    private IEnumerator MuzzleFlashRoutine()
    {
        if (flashStarRig != null)
        {
            flashStarRig.SetActive(true);
            flashStarRig.transform.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            float s = Random.Range(0.92f, 1.28f);
            flashStarRig.transform.localScale = new Vector3(s, s, s * Random.Range(1.0f, 1.35f));
        }

        if (muzzleLight != null)
        {
            muzzleLight.enabled = true;
            muzzleLight.intensity = 22f;
        }

        float duration = 0.095f;
        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            float n = t / duration;

            if (flashStarRig != null)
            {
                if (n > 0.58f)
                {
                    flashStarRig.SetActive(false);
                }
                else
                {
                    float flashScale = Mathf.Lerp(1.15f, 0.35f, n / 0.58f);
                    flashStarRig.transform.localScale = Vector3.one * flashScale;
                }
            }

            if (muzzleLight != null)
            {
                float flicker = Random.Range(0.82f, 1.12f);
                muzzleLight.intensity = 22f * Mathf.Exp(-n * 4.5f) * flicker;
            }
            yield return null;
        }

        if (flashStarRig != null) flashStarRig.SetActive(false);
        if (muzzleLight != null) muzzleLight.enabled = false;
    }

    private IEnumerator BarrelSmokeTrailRoutine()
    {
        float end = Time.time + 1.6f;
        while (Time.time < end)
        {
            if (barrelSmokePS != null) barrelSmokePS.Emit(1);
            yield return new WaitForSeconds(0.11f);
        }
    }

    private IEnumerator DelayedShatterCrateRoutine(WoodenCrateShatter crate, Vector3 hitPt, Vector3 hitDir, float delay)
    {
        if (delay > 0.001f) yield return new WaitForSeconds(delay);
        if (crate != null && crate.gameObject.activeInHierarchy)
        {
            crate.Shatter(hitPt, hitDir);
        }
    }

    private IEnumerator AnimatedPelletRoutine(Vector3 start, Vector3 end, bool didHit, Vector3 hitPoint, Vector3 hitNormal, Transform hitTransform, int index)
    {
        Vector3 delta = end - start;
        float dist = delta.magnitude;
        if (dist < 0.08f) yield break;
        Vector3 dir = delta / dist;

        float travel = Mathf.Clamp(tracerTravelTime, 0.015f, 0.08f);
        float fadeDur = Mathf.Clamp(tracerFadeDuration, 0.04f, 0.20f);

        // Tampilkan 6 garis kilat kuning terang yang tajam (semua 10 pellet tetap memicu impact sparks!)
        if (index >= 6 || sharedStreakMesh == null || tracerMat == null)
        {
            yield return new WaitForSeconds(travel);
            if (didHit) SpawnImpactEffects(hitPoint, hitNormal, hitTransform, index);
            yield break;
        }

        // Inti garis kilat kuning tipis menyala HDR
        GameObject streakGo = new GameObject("BulletFlashStreak");
        MeshFilter mf = streakGo.AddComponent<MeshFilter>();
        mf.sharedMesh = sharedStreakMesh;
        MeshRenderer mr = streakGo.AddComponent<MeshRenderer>();
        mr.sharedMaterial = tracerMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;

        // Lapisan luar aura glow kuning halus di sekeliling inti garis tipis
        GameObject glowGo = null;
        if (tracerGlowMat != null && tracerGlowWidthMultiplier > 1.05f)
        {
            glowGo = new GameObject("BulletFlashGlow");
            glowGo.transform.SetParent(streakGo.transform, false);
            MeshFilter gmf = glowGo.AddComponent<MeshFilter>();
            gmf.sharedMesh = sharedStreakMesh;
            MeshRenderer gmr = glowGo.AddComponent<MeshRenderer>();
            gmr.sharedMaterial = tracerGlowMat;
            gmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            gmr.receiveShadows = false;
            glowGo.transform.localScale = new Vector3(tracerGlowWidthMultiplier, tracerGlowWidthMultiplier, 1.04f);
        }

        Quaternion rot = Quaternion.LookRotation(dir);
        streakGo.transform.rotation = rot;

        float thick = Mathf.Max(0.008f, tracerThickness) * (index == 0 ? 1.2f : Random.Range(0.75f, 1.08f));
        float maxStreakLen = Mathf.Min(dist * 0.82f, 11.5f);

        // Fase 1 (0 -> ~0.045s): Melesat super cepat dari laras tepat sampai menyentuh box!
        float t = 0f;
        float lastTailDist = 0f;
        while (t < travel)
        {
            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / travel);
            float headDist = Mathf.Lerp(0.25f, dist, u);
            float tailDist = Mathf.Max(0f, headDist - maxStreakLen);
            lastTailDist = tailDist;

            float segLen = Mathf.Max(0.15f, headDist - tailDist);
            streakGo.transform.position = start + dir * ((headDist + tailDist) * 0.5f);
            streakGo.transform.localScale = new Vector3(thick, thick, segLen);
            yield return null;
        }

        // Tepat saat garis kilat sampai di target -> percikan api impact & box pecah di frame yang sama!
        if (didHit)
        {
            SpawnImpactEffects(hitPoint, hitNormal, hitTransform, index);
        }

        // Fase 2 (~0.09s): Ekor garis kilat melesat masuk ke titik impact sambil menipis cepat hingga hilang
        float ft = 0f;
        while (ft < fadeDur)
        {
            ft += Time.deltaTime;
            float u = Mathf.Clamp01(ft / fadeDur);
            float ease = u * u;
            float tailDist = Mathf.Lerp(lastTailDist, dist, ease);
            float segLen = Mathf.Max(0.02f, dist - tailDist);
            float curThick = thick * Mathf.Lerp(1.0f, 0.08f, u);

            streakGo.transform.position = start + dir * ((dist + tailDist) * 0.5f);
            streakGo.transform.localScale = new Vector3(curThick, curThick, segLen);
            yield return null;
        }

        Destroy(streakGo);
    }

    private void SpawnImpactEffects(Vector3 point, Vector3 normal, Transform hitTransform, int pelletIndex)
    {
        Quaternion rot = Quaternion.LookRotation(normal);

        if (impactSparksPS != null)
        {
            impactSparksPS.transform.SetPositionAndRotation(point + normal * 0.015f, rot);
            impactSparksPS.Emit(pelletIndex % 2 == 0 ? 7 : 4);
        }

        if (impactDustPS != null && pelletIndex % 2 == 0)
        {
            impactDustPS.transform.SetPositionAndRotation(point + normal * 0.02f, rot);
            impactDustPS.Emit(3);
        }

        // Bekas lubang peluru / scorch mark di permukaan target (sebagian pellet agar rapi)
        if (hitTransform != null && scorchMat != null && pelletIndex < 7)
        {
            GameObject decal = GameObject.CreatePrimitive(PrimitiveType.Quad);
            decal.name = "ShotgunPelletMark";
            Destroy(decal.GetComponent<Collider>());
            decal.transform.position = point + normal * 0.008f;
            decal.transform.rotation = Quaternion.LookRotation(-normal) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            float sz = Random.Range(0.045f, 0.075f);
            decal.transform.localScale = new Vector3(sz, sz, sz);
            decal.transform.SetParent(hitTransform, true);

            Renderer r = decal.GetComponent<Renderer>();
            r.sharedMaterial = scorchMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;

            activeDecals.Enqueue(decal);
            while (activeDecals.Count > MaxDecals)
            {
                GameObject old = activeDecals.Dequeue();
                if (old != null) Destroy(old);
            }
            Destroy(decal, 10f);
        }
    }

    public bool StartReload()
    {
        if (isReloading || currentAmmo >= maxAmmo) return false;
        StartCoroutine(ReloadRoutine());
        return true;
    }

    private IEnumerator ReloadRoutine()
    {
        isReloading = true;

        // Skala waktu seluruh tahap reload agar total durasinya TEPAT mengikuti reloadDuration di Inspector (misal 4.2 detik)
        float targetDur = Mathf.Max(1.2f, reloadDuration);
        float pumpFixedTime = 0.43f; // 0.13s tarik awal + 0.30s kokang akhir
        float scale = Mathf.Max(0.25f, (targetDur - pumpFixedTime) / 2.76f);

        // 1. Awal reload: tarik pump sebentar untuk mengeluarkan selongsong terakhir yang masih panas + kepulan asap!
        yield return new WaitForSeconds(0.26f * scale);
        if (audioSource != null && pumpActionClip != null)
        {
            audioSource.pitch = 0.88f;
            audioSource.PlayOneShot(pumpActionClip, 0.55f);
        }
        yield return StartCoroutine(SlidePumpRoutine(pullOnly: true));
        EjectShotgunShell(emitPortSmoke: true);

        yield return new WaitForSeconds(0.18f * scale);

        // 2. Masukkan peluru shotgun satu per satu ke receiver dengan efek visual + suara klik + goyangan senjata!
        int shellsToLoad = Mathf.Max(1, maxAmmo - currentAmmo);
        float shellInterval = (1.86f * scale) / shellsToLoad;
        for (int s = 0; s < shellsToLoad; s++)
        {
            yield return new WaitForSeconds(shellInterval * 0.52f);
            reloadShellBump = 1f;
            currentAmmo = Mathf.Min(maxAmmo, currentAmmo + 1);
            SpawnLoadingShellVisual();

            if (audioSource != null && shellInsertClip != null)
            {
                audioSource.pitch = Random.Range(0.95f, 1.07f);
                audioSource.PlayOneShot(shellInsertClip, 0.72f);
            }
            yield return new WaitForSeconds(shellInterval * 0.48f);
        }

        // 3. Kokang pump forend akhir (*CHK-CHK!*) + selongsong/asap panas dari lubang ejeksi tanda siap menembak lagi!
        yield return new WaitForSeconds(0.16f * scale);
        if (audioSource != null && pumpActionClip != null)
        {
            audioSource.pitch = 0.96f;
            audioSource.PlayOneShot(pumpActionClip, 0.78f);
        }

        // Dorong maju dulu lalu kokang penuh & keluarkan asap lubang ejeksi + selongsong berasap
        yield return StartCoroutine(SlidePumpRoutine(pullOnly: false));
        EmitEjectionPortSmoke(10);

        yield return new WaitForSeconds(0.30f * scale);
        currentAmmo = maxAmmo;
        nextFireTime = Time.time + 0.35f;
        isReloading = false;
    }

    private IEnumerator SlidePumpRoutine(bool pullOnly)
    {
        float pullTime = 0.13f;
        float t = 0f;
        while (t < pullTime)
        {
            t += Time.deltaTime;
            if (pumpForend != null)
                pumpForend.localPosition = pumpRestLocalPos - Vector3.forward * (pumpSlideDistance * Mathf.SmoothStep(0f, 1f, t / pullTime));
            yield return null;
        }
        if (pullOnly) yield break;

        yield return new WaitForSeconds(0.04f);
        float pushTime = 0.13f;
        t = 0f;
        while (t < pushTime)
        {
            t += Time.deltaTime;
            if (pumpForend != null)
                pumpForend.localPosition = pumpRestLocalPos - Vector3.forward * (pumpSlideDistance * Mathf.SmoothStep(1f, 0f, t / pushTime));
            yield return null;
        }
        if (pumpForend != null) pumpForend.localPosition = pumpRestLocalPos;
    }

    private void SpawnLoadingShellVisual()
    {
        // Efek visual selongsong merah-kuningan yang dimasukkan dari bawah receiver
        GameObject shell = new GameObject("ReloadingShellVisual");
        shell.transform.SetParent(transform, false);
        shell.transform.localPosition = new Vector3(0.01f, -0.14f, 0.08f);
        shell.transform.localRotation = Quaternion.Euler(78f, 0f, 0f);

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(body.GetComponent<Collider>());
        body.transform.SetParent(shell.transform, false);
        body.transform.localPosition = new Vector3(0f, 0.008f, 0f);
        body.transform.localScale = new Vector3(0.024f, 0.028f, 0.024f);
        body.GetComponent<Renderer>().sharedMaterial = shellRedMat;

        GameObject brass = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(brass.GetComponent<Collider>());
        brass.transform.SetParent(shell.transform, false);
        brass.transform.localPosition = new Vector3(0f, -0.024f, 0f);
        brass.transform.localScale = new Vector3(0.026f, 0.009f, 0.026f);
        brass.GetComponent<Renderer>().sharedMaterial = shellBrassMat;

        StartCoroutine(AnimateShellInsert(shell.transform));
    }

    private IEnumerator AnimateShellInsert(Transform shellT)
    {
        Vector3 start = new Vector3(0.02f, -0.16f, 0.05f);
        Vector3 end = new Vector3(0f, -0.015f, 0.11f);
        float dur = 0.22f;
        float t = 0f;
        while (t < dur && shellT != null)
        {
            t += Time.deltaTime;
            shellT.localPosition = Vector3.Lerp(start, end, Mathf.SmoothStep(0f, 1f, t / dur));
            yield return null;
        }
        if (shellT != null) Destroy(shellT.gameObject);
    }

    private IEnumerator PumpActionRoutine()
    {
        yield return new WaitForSeconds(0.30f);

        if (audioSource != null && pumpActionClip != null)
        {
            audioSource.pitch = Random.Range(0.96f, 1.05f);
            audioSource.PlayOneShot(pumpActionClip, 0.65f);
        }

        // Tarik pump forend ke belakang
        float pullTime = 0.13f;
        float t = 0f;
        while (t < pullTime)
        {
            t += Time.deltaTime;
            if (pumpForend != null)
            {
                float p = Mathf.SmoothStep(0f, 1f, t / pullTime);
                pumpForend.localPosition = pumpRestLocalPos - Vector3.forward * (pumpSlideDistance * p);
            }
            yield return null;
        }

        // Lontarkan selongsong peluru 12-gauge panas berasap dari lubang ejeksi saat mengokang!
        EjectShotgunShell(emitPortSmoke: true);

        yield return new WaitForSeconds(0.03f);

        // Dorong pump forend kembali ke depan
        float pushTime = 0.12f;
        t = 0f;
        while (t < pushTime)
        {
            t += Time.deltaTime;
            if (pumpForend != null)
            {
                float p = Mathf.SmoothStep(1f, 0f, t / pushTime);
                pumpForend.localPosition = pumpRestLocalPos - Vector3.forward * (pumpSlideDistance * p);
            }
            yield return null;
        }
        if (pumpForend != null) pumpForend.localPosition = pumpRestLocalPos;
    }

    private void EmitEjectionPortSmoke(int count)
    {
        if (ejectionPortSmokePS != null)
        {
            ejectionPortSmokePS.Emit(count);
        }
    }

    private void EjectShotgunShell(bool emitPortSmoke = true)
    {
        if (emitPortSmoke) EmitEjectionPortSmoke(12);

        Vector3 spawnPos = ejectionPort != null
            ? ejectionPort.position
            : transform.position + transform.right * 0.05f + Vector3.up * 0.04f;

        GameObject shell = new GameObject("ShotgunShell_12G");
        shell.layer = 2; // Ignore Raycast agar selongsong tidak mengganggu peluru/Aru
        shell.transform.position = spawnPos;
        shell.transform.rotation = transform.rotation * Quaternion.Euler(90f, 0f, 0f);

        // Skala selongsong mengikuti skala shotgun raksasa agar jelas terlihat melayang!
        float gunScale = Mathf.Clamp(transform.lossyScale.x, 1f, 2.6f);
        shell.transform.localScale = Vector3.one * gunScale;

        // Badan plastik merah selongsong
        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        body.name = "Shell_Plastic";
        Destroy(body.GetComponent<Collider>());
        body.transform.SetParent(shell.transform, false);
        body.transform.localPosition = new Vector3(0f, 0.008f, 0f);
        body.transform.localScale = new Vector3(0.022f, 0.026f, 0.022f);
        body.GetComponent<Renderer>().sharedMaterial = shellRedMat;

        // Pangkal kuningan (brass rim)
        GameObject brass = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        brass.name = "Shell_Brass";
        Destroy(brass.GetComponent<Collider>());
        brass.transform.SetParent(shell.transform, false);
        brass.transform.localPosition = new Vector3(0f, -0.022f, 0f);
        brass.transform.localScale = new Vector3(0.024f, 0.009f, 0.024f);
        brass.GetComponent<Renderer>().sharedMaterial = shellBrassMat;

        CapsuleCollider col = shell.AddComponent<CapsuleCollider>();
        col.radius = 0.012f;
        col.height = 0.065f;

        // Selongsong tembus terhadap Aru & Hunter, tetapi tetap memantul realistis di lantai
        foreach (var pm in FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None))
            foreach (var c in pm.GetComponentsInChildren<Collider>(true))
                if (c != null) Physics.IgnoreCollision(col, c, true);
        foreach (var hc in FindObjectsByType<HunterController>(FindObjectsSortMode.None))
            foreach (var c in hc.GetComponentsInChildren<Collider>(true))
                if (c != null) Physics.IgnoreCollision(col, c, true);

        Rigidbody rb = shell.AddComponent<Rigidbody>();
        rb.mass = 0.04f;
        rb.linearDamping = 0.30f;
        rb.angularDamping = 0.35f;

        Vector3 ejectDir = (transform.right * Random.Range(0.85f, 1.30f)
                          + Vector3.up * Random.Range(0.75f, 1.20f)
                          - transform.forward * Random.Range(0.10f, 0.40f)).normalized;
        rb.linearVelocity = ejectDir * Random.Range(2.4f, 3.4f);
        rb.angularVelocity = new Vector3(Random.Range(-24f, 24f), Random.Range(-20f, 20f), Random.Range(-26f, 26f));

        // Jejak asap tipis mengepul dari selongsong peluru panas saat melayang & di tanah!
        AttachShellSmokeTrail(shell.transform);

        StartCoroutine(PlayShellClinkDelayed(0.55f));

        activeShells.Enqueue(shell);
        while (activeShells.Count > MaxShells)
        {
            GameObject old = activeShells.Dequeue();
            if (old != null) Destroy(old);
        }
        Destroy(shell, 9f);
    }

    private void AttachShellSmokeTrail(Transform shellTransform)
    {
        if (smokeMat == null) return;
        GameObject smokeGo = new GameObject("ShellSmokeTrail");
        smokeGo.transform.SetParent(shellTransform, false);
        smokeGo.transform.localPosition = new Vector3(0f, 0.03f, 0f);

        ParticleSystem ps = smokeGo.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.duration = 2.2f;
        main.loop = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.05f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.08f, 0.28f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = -0.10f; // Asap panas naik halus ke atas
        main.startColor = new Color(0.86f, 0.85f, 0.82f, 0.48f);
        main.maxParticles = 45;

        var emission = ps.emission;
        emission.rateOverTime = 22f;

        var sizeOL = ps.sizeOverLifetime;
        sizeOL.enabled = true;
        sizeOL.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 3.0f));

        var colOL = ps.colorOverLifetime;
        colOL.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.85f, 0.85f, 0.85f), 1f) },
            new[] { new GradientAlphaKey(0.65f, 0f), new GradientAlphaKey(0f, 1f) }
        );
        colOL.color = g;

        var rend = smokeGo.GetComponent<ParticleSystemRenderer>();
        rend.sharedMaterial = smokeMat;
        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rend.receiveShadows = false;
        ps.Play();
    }

    private IEnumerator PlayShellClinkDelayed(float delay)
    {
        yield return new WaitForSeconds(delay);
        if (audioSource != null && shellClinkClip != null)
        {
            audioSource.pitch = Random.Range(0.92f, 1.12f);
            audioSource.PlayOneShot(shellClinkClip, 0.25f);
        }
    }

    private void TriggerCameraShake()
    {
        if (Camera.main == null) return;
        if (cameraShakeRoutine != null)
        {
            StopCoroutine(cameraShakeRoutine);
            Camera.main.transform.position -= camLastOffset;
            camLastOffset = Vector3.zero;
        }
        cameraShakeRoutine = StartCoroutine(CameraShakeRoutine(Camera.main.transform));
    }

    private IEnumerator CameraShakeRoutine(Transform cam)
    {
        float t = 0f;
        while (t < cameraShakeDuration && cam != null)
        {
            cam.position -= camLastOffset;
            t += Time.deltaTime;
            float decay = 1f - (t / cameraShakeDuration);
            decay *= decay;
            camLastOffset = new Vector3(
                Random.Range(-1f, 1f),
                Random.Range(-0.8f, 1f),
                Random.Range(-0.4f, 0.4f)
            ) * (cameraShakeIntensity * decay);
            cam.position += camLastOffset;
            yield return null;
        }
        if (cam != null) cam.position -= camLastOffset;
        camLastOffset = Vector3.zero;
        cameraShakeRoutine = null;
    }

    private void SetupMaterials()
    {
        Shader particleUnlit = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                            ?? Shader.Find("Universal Render Pipeline/Unlit")
                            ?? Shader.Find("Sprites/Default");
        Shader alphaSprite = Shader.Find("Sprites/Default") ?? particleUnlit;
        Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

        // 1. Flame texture (starburst + radial incandescent core)
        Texture2D flameTex = GenerateStarburstTexture(128);
        flameMat = CreateParticleMat(particleUnlit, flameTex, new Color(4.5f, 2.15f, 0.58f, 1f), true);

        // 2. Soft volumetric smoke texture (alpha-blended Sprites/Default agar asap selalu tampil lembut & jelas)
        Texture2D smokeTex = GenerateSoftCloudTexture(128);
        smokeMat = new Material(alphaSprite);
        smokeMat.mainTexture = smokeTex;
        smokeMat.color = new Color(0.86f, 0.84f, 0.80f, 0.72f);

        // 3. Hot glowing spark texture
        Texture2D sparkTex = GenerateGlowDotTexture(64);
        sparkMat = CreateParticleMat(particleUnlit, sparkTex, new Color(5.4f, 2.45f, 0.48f, 1f), true);

        // 4. Garis kilat peluru tipis + aura glow kuning terang HDR (URP/Unlit core + additive yellow glow halo)
        Shader unlitSolid = Shader.Find("Universal Render Pipeline/Unlit") ?? particleUnlit;
        tracerMat = new Material(unlitSolid);
        float hdr = Mathf.Max(2.0f, tracerBrightnessHDR);
        Color hdrYellow = new Color(tracerYellowColor.r * hdr, tracerYellowColor.g * hdr, tracerYellowColor.b * hdr, 1f);
        if (tracerMat.HasProperty("_BaseColor")) tracerMat.SetColor("_BaseColor", hdrYellow);
        if (tracerMat.HasProperty("_Color")) tracerMat.SetColor("_Color", hdrYellow);

        tracerGlowMat = new Material(unlitSolid);
        Color glowYellow = new Color(tracerYellowColor.r * 3.8f, tracerYellowColor.g * 3.1f, tracerYellowColor.b * 0.7f, 0.30f);
        if (tracerGlowMat.HasProperty("_BaseColor")) tracerGlowMat.SetColor("_BaseColor", glowYellow);
        if (tracerGlowMat.HasProperty("_Color")) tracerGlowMat.SetColor("_Color", glowYellow);
        if (tracerGlowMat.HasProperty("_Surface")) tracerGlowMat.SetFloat("_Surface", 1f);
        if (tracerGlowMat.HasProperty("_Blend")) tracerGlowMat.SetFloat("_Blend", 2f); // Additive glow
        if (tracerGlowMat.HasProperty("_SrcBlend")) tracerGlowMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (tracerGlowMat.HasProperty("_DstBlend")) tracerGlowMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
        if (tracerGlowMat.HasProperty("_ZWrite")) tracerGlowMat.SetFloat("_ZWrite", 0f);
        tracerGlowMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        tracerGlowMat.renderQueue = 3050;

        if (sharedStreakMesh == null)
        {
            GameObject tmpCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            sharedStreakMesh = tmpCube.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tmpCube);
        }

        // 5. Scorch bullet hole decal texture
        Texture2D scorchTex = GenerateScorchTexture(64);
        scorchMat = new Material(alphaSprite);
        scorchMat.mainTexture = scorchTex;
        scorchMat.color = new Color(0.12f, 0.10f, 0.09f, 0.92f);

        // 6. 12-Gauge shell materials
        shellRedMat = new Material(litShader);
        if (shellRedMat.HasProperty("_BaseColor")) shellRedMat.SetColor("_BaseColor", new Color(0.72f, 0.08f, 0.06f, 1f));
        if (shellRedMat.HasProperty("_Smoothness")) shellRedMat.SetFloat("_Smoothness", 0.55f);

        shellBrassMat = new Material(litShader);
        if (shellBrassMat.HasProperty("_BaseColor")) shellBrassMat.SetColor("_BaseColor", new Color(0.86f, 0.68f, 0.22f, 1f));
        if (shellBrassMat.HasProperty("_Metallic")) shellBrassMat.SetFloat("_Metallic", 0.9f);
        if (shellBrassMat.HasProperty("_Smoothness")) shellBrassMat.SetFloat("_Smoothness", 0.75f);
    }

    private static Material CreateParticleMat(Shader shader, Texture2D tex, Color color, bool additive)
    {
        Material m = new Material(shader);
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Color")) m.SetColor("_Color", color);

        // Configure URP transparent / additive blending cleanly
        if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f); // Transparent
        if (m.HasProperty("_Blend")) m.SetFloat("_Blend", additive ? 2f : 0f); // 2=Additive, 0=Alpha
        if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
        if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
        if (m.HasProperty("_Cull")) m.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);

        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        if (additive) m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
        m.renderQueue = 3000;
        return m;
    }

    private void SetupMuzzleVFX()
    {
        if (muzzlePoint == null) return;

        // 1. Multi-plane 3D starburst muzzle flash rig (terlihat keren dari segala sudut kamera!)
        flashStarRig = new GameObject("RealisticMuzzleFlashRig");
        flashStarRig.transform.SetParent(muzzlePoint, false);
        flashStarRig.transform.localPosition = new Vector3(0f, 0f, 0.08f);

        // 3 crossed longitudinal flame planes aligned cleanly along barrel axis (+Z)
        for (int i = 0; i < 3; i++)
        {
            GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(q.GetComponent<Collider>());
            q.transform.SetParent(flashStarRig.transform, false);
            q.transform.localPosition = new Vector3(0f, 0f, 0.16f);
            q.transform.localRotation = Quaternion.Euler(0f, 0f, i * 60f) * Quaternion.Euler(0f, 90f, 0f);
            q.transform.localScale = new Vector3(0.46f, 0.24f, 1f);
            Renderer r = q.GetComponent<Renderer>();
            r.sharedMaterial = flameMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        // Front-facing starburst flare quad
        GameObject front = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Destroy(front.GetComponent<Collider>());
        front.transform.SetParent(flashStarRig.transform, false);
        front.transform.localPosition = new Vector3(0f, 0f, 0.04f);
        front.transform.localScale = new Vector3(0.38f, 0.38f, 1f);
        Renderer fr = front.GetComponent<Renderer>();
        fr.sharedMaterial = flameMat;
        fr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        fr.receiveShadows = false;

        flashStarRig.SetActive(false);

        // 2. Muzzle Sparks Particle System (burning gunpowder embers)
        muzzleSparksPS = CreateBurstPS("MuzzleSparksPS", muzzlePoint, sparkMat, true);
        var mainS = muzzleSparksPS.main;
        mainS.startLifetime = new ParticleSystem.MinMaxCurve(0.12f, 0.32f);
        mainS.startSpeed = new ParticleSystem.MinMaxCurve(5.5f, 15.5f);
        mainS.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.065f);
        mainS.gravityModifier = 0.85f;
        mainS.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.92f, 0.55f, 1f), new Color(1f, 0.42f, 0.08f, 1f));
        var shapeS = muzzleSparksPS.shape;
        shapeS.shapeType = ParticleSystemShapeType.Cone;
        shapeS.angle = 20f;
        shapeS.radius = 0.02f;
        var dampS = muzzleSparksPS.limitVelocityOverLifetime;
        dampS.enabled = true;
        dampS.dampen = 0.22f;
        dampS.limit = 1.5f;
        var rendS = muzzleSparksPS.GetComponent<ParticleSystemRenderer>();
        rendS.renderMode = ParticleSystemRenderMode.Stretch;
        rendS.velocityScale = 0.06f;
        rendS.lengthScale = 1.4f;

        // 3. Muzzle Volumetric Smoke Plume
        muzzleSmokePS = CreateBurstPS("MuzzleSmokePS", muzzlePoint, smokeMat, false);
        var mainM = muzzleSmokePS.main;
        mainM.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.75f);
        mainM.startSpeed = new ParticleSystem.MinMaxCurve(2.0f, 5.4f);
        mainM.startSize = new ParticleSystem.MinMaxCurve(0.20f, 0.36f);
        mainM.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        mainM.gravityModifier = -0.09f; // Asap hangat naik perlahan
        mainM.startColor = new ParticleSystem.MinMaxGradient(new Color(0.88f, 0.86f, 0.82f, 0.65f), new Color(0.62f, 0.60f, 0.56f, 0.45f));
        var shapeM = muzzleSmokePS.shape;
        shapeM.shapeType = ParticleSystemShapeType.Cone;
        shapeM.angle = 26f;
        shapeM.radius = 0.03f;
        var dampM = muzzleSmokePS.limitVelocityOverLifetime;
        dampM.enabled = true;
        dampM.dampen = 0.35f;
        dampM.limit = 0.35f;
        var sizeM = muzzleSmokePS.sizeOverLifetime;
        sizeM.enabled = true;
        sizeM.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 3.8f));
        var colM = muzzleSmokePS.colorOverLifetime;
        colM.enabled = true;
        Gradient smokeGrad = new Gradient();
        smokeGrad.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.8f, 0.8f, 0.8f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.75f, 0.12f), new GradientAlphaKey(0f, 1f) }
        );
        colM.color = smokeGrad;

        // 4. Lingering Hot Barrel Smoke Wisp
        barrelSmokePS = CreateBurstPS("BarrelSmokePS", muzzlePoint, smokeMat, false);
        var mainB = barrelSmokePS.main;
        mainB.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.5f);
        mainB.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);
        mainB.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.11f);
        mainB.gravityModifier = -0.09f;
        mainB.startColor = new Color(0.78f, 0.78f, 0.78f, 0.28f);
        var sizeB = barrelSmokePS.sizeOverLifetime;
        sizeB.enabled = true;
        sizeB.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, 3.2f));
        var colB = barrelSmokePS.colorOverLifetime;
        colB.enabled = true;
        colB.color = smokeGrad;

        // 5. Ejection Port Smoke Puff (asap keluar dari lubang ejeksi tiap mengokang & reload!)
        Transform portParent = ejectionPort != null ? ejectionPort : transform;
        ejectionPortSmokePS = CreateBurstPS("EjectionPortSmokePS", portParent, smokeMat, false);
        ejectionPortSmokePS.transform.localRotation = Quaternion.Euler(-15f, 82f, 0f); // Menyembur ke kanan-atas dari receiver
        var mainE = ejectionPortSmokePS.main;
        mainE.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.35f);
        mainE.startSpeed = new ParticleSystem.MinMaxCurve(0.65f, 2.1f);
        mainE.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.26f);
        mainE.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        mainE.gravityModifier = -0.11f;
        mainE.startColor = new ParticleSystem.MinMaxGradient(new Color(0.90f, 0.88f, 0.84f, 0.65f), new Color(0.68f, 0.66f, 0.62f, 0.42f));
        var shapeE = ejectionPortSmokePS.shape;
        shapeE.shapeType = ParticleSystemShapeType.Cone;
        shapeE.angle = 32f;
        shapeE.radius = 0.025f;
        var dampE = ejectionPortSmokePS.limitVelocityOverLifetime;
        dampE.enabled = true;
        dampE.dampen = 0.38f;
        dampE.limit = 0.25f;
        var sizeE = ejectionPortSmokePS.sizeOverLifetime;
        sizeE.enabled = true;
        sizeE.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.55f, 1f, 3.4f));
        var colE = ejectionPortSmokePS.colorOverLifetime;
        colE.enabled = true;
        colE.color = smokeGrad;
    }

    private void SetupImpactVFX()
    {
        // Shared world-space impact emitters (hemat performa, langsung pindah & Emit saat peluru kena)
        impactSparksPS = CreateBurstPS("ShotgunImpactSparks", null, sparkMat, true);
        var mainIS = impactSparksPS.main;
        mainIS.startLifetime = new ParticleSystem.MinMaxCurve(0.14f, 0.34f);
        mainIS.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 6.8f);
        mainIS.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.055f);
        mainIS.gravityModifier = 1.1f;
        var shapeIS = impactSparksPS.shape;
        shapeIS.shapeType = ParticleSystemShapeType.Cone;
        shapeIS.angle = 48f;
        shapeIS.radius = 0.02f;
        var rendIS = impactSparksPS.GetComponent<ParticleSystemRenderer>();
        rendIS.renderMode = ParticleSystemRenderMode.Stretch;
        rendIS.velocityScale = 0.045f;
        rendIS.lengthScale = 1.2f;

        impactDustPS = CreateBurstPS("ShotgunImpactDust", null, smokeMat, false);
        var mainID = impactDustPS.main;
        mainID.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.75f);
        mainID.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 2.2f);
        mainID.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.24f);
        mainID.gravityModifier = -0.04f;
        mainID.startColor = new Color(0.75f, 0.70f, 0.62f, 0.55f);
        var shapeID = impactDustPS.shape;
        shapeID.shapeType = ParticleSystemShapeType.Cone;
        shapeID.angle = 55f;
        shapeID.radius = 0.03f;
        var sizeID = impactDustPS.sizeOverLifetime;
        sizeID.enabled = true;
        sizeID.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.7f, 1f, 2.4f));
        var colID = impactDustPS.colorOverLifetime;
        colID.enabled = true;
        Gradient dustGrad = new Gradient();
        dustGrad.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.7f, 0.65f, 0.6f), 1f) },
            new[] { new GradientAlphaKey(0.7f, 0f), new GradientAlphaKey(0f, 1f) }
        );
        colID.color = dustGrad;
    }

    private static ParticleSystem CreateBurstPS(string name, Transform parent, Material mat, bool isSpark)
    {
        GameObject go = new GameObject(name);
        if (parent != null)
        {
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
        }

        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = isSpark ? 160 : 80;

        var emission = ps.emission;
        emission.enabled = false;

        var rend = go.GetComponent<ParticleSystemRenderer>();
        rend.sharedMaterial = mat;
        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rend.receiveShadows = false;
        return ps;
    }

    private void OnDestroy()
    {
        if (impactSparksPS != null) Destroy(impactSparksPS.gameObject);
        if (impactDustPS != null) Destroy(impactDustPS.gameObject);
    }

    // --- Procedural Crisp Textures ---
    private static Texture2D GenerateStarburstTexture(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float half = size * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float ang = Mathf.Atan2(dy, dx);

                float core = Mathf.Exp(-r * r * 12f);
                float spikes = Mathf.Pow(Mathf.Abs(Mathf.Cos(ang * 3f)), 5f) * Mathf.Exp(-r * 2.6f);
                float spikes2 = Mathf.Pow(Mathf.Abs(Mathf.Sin(ang * 5f + 0.4f)), 6f) * Mathf.Exp(-r * 3.4f);
                float v = Mathf.Clamp01(core * 1.4f + spikes * 0.85f + spikes2 * 0.55f);
                if (r > 0.98f) v = 0f;

                Color c = Color.Lerp(new Color(1f, 0.35f, 0.04f, v), new Color(1f, 0.98f, 0.85f, v), Mathf.Clamp01(core * 1.5f));
                tex.SetPixel(x, y, c);
            }
        }
        tex.Apply();
        tex.wrapMode = TextureWrapMode.Clamp;
        return tex;
    }

    private static Texture2D GenerateSoftCloudTexture(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float half = size * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float n = Mathf.PerlinNoise(x * 0.07f + 3.1f, y * 0.07f + 7.4f) * 0.65f
                        + Mathf.PerlinNoise(x * 0.16f + 1.3f, y * 0.16f + 2.9f) * 0.35f;
                float falloff = Mathf.Clamp01(1f - r);
                falloff = falloff * falloff * (3f - 2f * falloff);
                float a = Mathf.Clamp01(falloff * (0.55f + n * 0.65f));
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();
        tex.wrapMode = TextureWrapMode.Clamp;
        return tex;
    }

    private static Texture2D GenerateGlowDotTexture(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float half = size * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float r2 = dx * dx + dy * dy;
                float a = Mathf.Clamp01(Mathf.Exp(-r2 * 6.5f) - 0.01f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();
        tex.wrapMode = TextureWrapMode.Clamp;
        return tex;
    }

    private static Texture2D GenerateScorchTexture(int size)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float half = size * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float hole = Mathf.Clamp01((0.42f - r) * 5f);
                float soot = Mathf.Clamp01(Mathf.Exp(-r * r * 3.8f) * 0.72f);
                float a = Mathf.Clamp01(Mathf.Max(hole, soot));
                float shade = Mathf.Lerp(0.18f, 0.02f, hole);
                tex.SetPixel(x, y, new Color(shade, shade * 0.9f, shade * 0.85f, a));
            }
        }
        tex.Apply();
        tex.wrapMode = TextureWrapMode.Clamp;
        return tex;
    }

    // --- Real CC0 Shotgun Audio Setup (Zero Procedural Generation) ---
    private void EnsureAudioReady()
    {
        if (audioSource == null || blastAudioSource == null || shotgunBlastClip == null)
        {
            SetupAudio();
        }
    }

    private void SetupAudio()
    {
        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        }
        audioSource.spatialBlend = 0.35f;
        audioSource.rolloffMode = AudioRolloffMode.Linear;
        audioSource.minDistance = 12f;
        audioSource.maxDistance = 65f;
        audioSource.dopplerLevel = 0f;
        audioSource.volume = 1f;
        audioSource.playOnAwake = false;

        // AudioSource khusus ledakan shotgun agar selalu terdengar lantang & tidak tenggelam jarak kamera!
        if (blastAudioSource == null)
        {
            AudioSource[] sources = GetComponents<AudioSource>();
            if (sources.Length >= 2)
                blastAudioSource = sources[1];
            else
                blastAudioSource = gameObject.AddComponent<AudioSource>();
        }
        blastAudioSource.spatialBlend = 0.0f;
        blastAudioSource.dopplerLevel = 0f;
        blastAudioSource.volume = 1f;
        blastAudioSource.playOnAwake = false;

        if (shotgunBlastClip == null)
            shotgunBlastClip = Resources.Load<AudioClip>("Audio/Map2/Hunter/shotgun_fire");
        if (pumpActionClip == null)
            pumpActionClip = Resources.Load<AudioClip>("Audio/Map2/Hunter/shotgun_pump_rack");
        if (pumpActionClip == null)
            pumpActionClip = Resources.Load<AudioClip>("Audio/Map2/Hunter/shotgun_cock");
        if (shellClinkClip == null)
            shellClinkClip = Resources.Load<AudioClip>("Audio/Map2/Hunter/shotgun_shell_clink");
        if (flashlightClickClip == null)
            flashlightClickClip = Resources.Load<AudioClip>("Audio/Map2/Hunter/flashlight_click");
        if (shellInsertClip == null)
            shellInsertClip = Resources.Load<AudioClip>("Audio/Map2/Hunter/shotgun_shell_insert");

        PreloadClip(shotgunBlastClip);
        PreloadClip(pumpActionClip);
        PreloadClip(shellClinkClip);
        PreloadClip(flashlightClickClip);
        PreloadClip(shellInsertClip);
    }

    private static void PreloadClip(AudioClip clip)
    {
        if (clip != null && clip.loadState == AudioDataLoadState.Unloaded)
        {
            clip.LoadAudioData();
        }
    }
}
