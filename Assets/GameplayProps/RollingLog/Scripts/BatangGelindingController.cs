using System.Collections;
using UnityEngine;

/// <summary>
/// Mengendalikan batang pohon raksasa yang menggelinding menuruni lereng saat dipicu oleh TriggerBatangGelinding:
/// - Diam di puncak lereng sebelum dipicu.
/// - Menggelinding nyata mengikuti kontur tanah turunan dengan rotasi fisika, suara gemuruh kayu, & getaran kamera.
/// - Menabrak keras dan berhenti di pohon penahan (pohon gambar kedua) dengan efek pantulan, getaran pohon, suara hantaman, & ledakan debu.
/// - Jika mengenai Aru saat menggelinding -> langsung memicu mati ragdoll (AruRagdollDeath) + respawn ke checkpoint!
/// </summary>
public class BatangGelindingController : MonoBehaviour
{
    [System.Serializable]
    public struct TahapKecepatanGelinding
    {
        [Tooltip("Waktu (detik) sejak batang mulai menggelinding untuk masuk ke tahap ini.")]
        public float detikMulai;
        [Tooltip("Target kecepatan batang pada tahap ini (m/s).")]
        public float targetKecepatan;
        [Tooltip("Seberapa cepat kecepatan berubah menuju target tahap ini (m/s^2).")]
        public float percepatanTransisi;
    }

    [Header("Referensi Visual & Pohon Penahan")]
    [Tooltip("Transform visual batang yang akan berputar saat menggelinding (jika kosong otomatis memakai child pertama).")]
    public Transform visualBatang;

    [Tooltip("Pohon di bawah lereng tempat batang akan menabrak keras lalu berhenti (Tree_West_06).")]
    public Transform pohonPenahan;

    [Tooltip("Fallback arah gelinding jika Pohon Penahan kosong.")]
    public Vector3 arahGelindingDefault = Vector3.right;

    [Header("Ukuran & Fisika Gelinding")]
    [Tooltip("Otomatis ukur radius, panjang, & CapsuleCollider dari mesh batang asli supaya 100% padat (tidak tembus) & seluruh badan batang mematikan.")]
    public bool sesuaikanUkuranOtomatisDariMesh = true;

    [Tooltip("Jari-jari batang untuk posisi menapak tanah & kecepatan putar realistis (meter).")]
    public float radiusBatang = 1.65f;

    [Tooltip("Setengah panjang batang kiri-kanan (sumbu Z lokal) untuk deteksi tabrakan ke player.")]
    public float setengahPanjangBatang = 4.6f;

    [Tooltip("Jarak berhenti dari pusat batang pohon penahan (radius batang + radius pohon).")]
    public float jarakBerhentiDiPohon = 2.75f;

    [Header("Kecepatan Dinamis (Array Bebas Diubah di Inspector)")]
    [Tooltip("Kecepatan luncur awal (v0) tepat saat batang lepas dari puncak lereng (m/s). Dipakai sebagai titik start sebelum mengikuti array tahapan.")]
    public float kecepatanAwal = 13.8f;

    [Tooltip("Jika dicentang, kecepatan bergerak dari Kecepatan Awal mengikuti array Tahapan Kecepatan (bisa naik maupun melambat!).")]
    public bool pakaiTahapanKecepatan = true;

    public TahapKecepatanGelinding[] tahapanKecepatan = new TahapKecepatanGelinding[]
    {
        new TahapKecepatanGelinding { detikMulai = 0.0f, targetKecepatan = 5.9f, percepatanTransisi = 2.4f }
    };

    [Tooltip("Fallback percepatan jika Pakai Tahapan Kecepatan dimatikan (m/s^2).")]
    public float akselerasiTurunan = 2.4f;

    [Tooltip("Fallback kecepatan target jika Pakai Tahapan Kecepatan dimatikan (m/s).")]
    public float kecepatanMaksimal = 5.9f;

    [Tooltip("Jeda singkat sesudah trigger disentuh sebelum kayu lepas menggelinding (detik).")]
    public float jedaLepas = 0.12f;

    [Header("Tabrakan Mematikan ke Player (Ragdoll)")]
    [Tooltip("Kecepatan minimal agar batang dianggap mematikan saat menabrak player.")]
    public float kecepatanMinimalMematikan = 0.8f;

    [Tooltip("Toleransi tambahan radius tabrak terhadap badan Aru (meter).")]
    public float toleransiTabrakPlayer = 0.22f;

    [Tooltip("Dorongan hentakan ragdoll saat Aru terlindas/tertabrak batang.")]
    public float kekuatanDorongRagdoll = 2.2f;

    [Header("Audio & Efek Hantaman (Real CC0 Clips)")]
    public AudioSource audioSource;
    public AudioClip rollingRumbleClip;
    public AudioClip crashImpactClip;
    public AudioClip secondarySlamClip;
    public Material dustMaterial;
    public float intensitasGetarKamera = 0.22f;

    public bool SedangMenggelinding => state == LogState.Rolling;
    public bool SudahMenabrak => state == LogState.Settling || state == LogState.Stopped;

    private enum LogState
    {
        Idle,
        Starting,
        Rolling,
        Settling,
        Stopped
    }

    private LogState state = LogState.Idle;
    private float currentSpeed = 0f;
    private float rollElapsedTime = 0f;
    private Vector3 rollDir = Vector3.right;
    private float totalRollAngle = 0f;
    private Quaternion visualBaseLocalRot = Quaternion.identity;
    private Vector3 treeBasePos;
    private Quaternion treeBaseRot;
    private bool hasTreeBasePose;
    private float treeShakeTimer = 0f;
    private float treeShakeAmp = 0f;
    private bool playerAlreadyKilled = false;

    private PlayerMovement cachedPlayer;
    private CapsuleCollider logCapsule;
    private CharacterController ignoredPlayerCC;
    private ParticleSystem impactDustPS;
    private Vector3 localMeshCenterOffset = Vector3.zero;
    private int localLengthAxis = 2; // 2 = Z lokal, 0 = X lokal

    private void Awake()
    {
        if (visualBatang == null && transform.childCount > 0)
        {
            visualBatang = transform.GetChild(0);
        }
        if (visualBatang != null)
        {
            visualBaseLocalRot = visualBatang.localRotation;
        }
        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        }
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0.45f;
        audioSource.minDistance = 8f;
        audioSource.maxDistance = 65f;

        if (rollingRumbleClip == null)
            rollingRumbleClip = Resources.Load<AudioClip>("Audio/Map2/RollingLog/log_rolling_rumble");
        if (crashImpactClip == null)
            crashImpactClip = Resources.Load<AudioClip>("Audio/Map2/RollingLog/log_tree_crash");
        if (secondarySlamClip == null)
            secondarySlamClip = Resources.Load<AudioClip>("Audio/Map2/RollingLog/log_wood_slam");

        if (pohonPenahan != null)
        {
            treeBasePos = pohonPenahan.position;
            treeBaseRot = pohonPenahan.rotation;
            hasTreeBasePose = true;
        }

        if (sesuaikanUkuranOtomatisDariMesh)
        {
            SesuaikanUkuranDariMesh();
        }

        SnapToTerrain(immediate: true);
        SetupDustVFX();
    }

    /// <summary>
    /// Mengukur ukuran nyata mesh batang kayu dalam ruang lokal agar CapsuleCollider & area tabrak player 100% padat (tidak tembus).
    /// </summary>
    private void SesuaikanUkuranDariMesh()
    {
        if (visualBatang == null) return;
        MeshFilter[] filters = visualBatang.GetComponentsInChildren<MeshFilter>(false);
        if (filters == null || filters.Length == 0) return;

        Vector3 minL = new Vector3(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
        Vector3 maxL = new Vector3(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
        bool any = false;

        for (int i = 0; i < filters.Length; i++)
        {
            MeshFilter mf = filters[i];
            if (mf == null || mf.sharedMesh == null) continue;
            Bounds mb = mf.sharedMesh.bounds;
            Vector3 c = mb.center;
            Vector3 e = mb.extents;

            for (int sx = -1; sx <= 1; sx += 2)
            for (int sy = -1; sy <= 1; sy += 2)
            for (int sz = -1; sz <= 1; sz += 2)
            {
                Vector3 cornerWorld = mf.transform.TransformPoint(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                Vector3 cornerLocal = transform.InverseTransformPoint(cornerWorld);
                minL = Vector3.Min(minL, cornerLocal);
                maxL = Vector3.Max(maxL, cornerLocal);
                any = true;
            }
        }

        if (!any) return;

        Vector3 sizeL = maxL - minL;
        localMeshCenterOffset = (minL + maxL) * 0.5f;

        // Deteksi otomatis sumbu terpanjang batang (Z atau X) agar collider & zona tabrak selalu 100% pas dengan mesh!
        bool alongZ = sizeL.z >= sizeL.x;
        localLengthAxis = alongZ ? 2 : 0;
        float fullLen = alongZ ? sizeL.z : sizeL.x;
        float crossW = alongZ ? sizeL.x : sizeL.z;

        float measuredRadius = Mathf.Max(crossW, sizeL.y) * 0.45f;
        float measuredHalfLen = fullLen * 0.49f;

        if (measuredRadius > 0.35f) radiusBatang = measuredRadius;
        if (measuredHalfLen > 0.8f) setengahPanjangBatang = measuredHalfLen;
        jarakBerhentiDiPohon = Mathf.Max(jarakBerhentiDiPohon, radiusBatang + 1.05f);

        CapsuleCollider cap = GetComponent<CapsuleCollider>();
        if (cap == null) cap = gameObject.AddComponent<CapsuleCollider>();
        logCapsule = cap;
        cap.isTrigger = false;
        cap.direction = localLengthAxis;
        cap.center = localMeshCenterOffset;
        cap.radius = radiusBatang * 0.98f;
        cap.height = Mathf.Max(radiusBatang * 2.1f, fullLen * 0.99f);
    }

    private void SetIgnorePlayerControllerCollision(bool ignore)
    {
        if (logCapsule == null) logCapsule = GetComponent<CapsuleCollider>();
        if (cachedPlayer == null) cachedPlayer = FindAnyObjectByType<PlayerMovement>();
        if (logCapsule == null || cachedPlayer == null) return;

        CharacterController cc = cachedPlayer.GetComponent<CharacterController>();
        if (cc == null) return;

        Physics.IgnoreCollision(logCapsule, cc, ignore);
        ignoredPlayerCC = ignore ? cc : null;
    }

    public void MulaiMenggelinding()
    {
        if (state != LogState.Idle) return;

        if (pohonPenahan != null)
        {
            Vector3 toTree = pohonPenahan.position - transform.position;
            toTree.y = 0f;
            rollDir = toTree.sqrMagnitude > 0.01f ? toTree.normalized : arahGelindingDefault.normalized;
            if (!hasTreeBasePose)
            {
                treeBasePos = pohonPenahan.position;
                treeBaseRot = pohonPenahan.rotation;
                hasTreeBasePose = true;
            }
        }
        else
        {
            Vector3 d = arahGelindingDefault;
            d.y = 0f;
            rollDir = d.sqrMagnitude > 0.01f ? d.normalized : Vector3.right;
        }

        // Arahkan sumbu X root sepanjang arah gelinding supaya putaran lokal sumbu Z selalu tegak lurus arah jalan
        transform.rotation = Quaternion.LookRotation(Vector3.Cross(rollDir, Vector3.up).normalized, Vector3.up);
        StartCoroutine(StartRollRoutine());
    }

    private IEnumerator StartRollRoutine()
    {
        state = LogState.Starting;

        // Sedikit getaran goyang awal tanda kayu mulai lepas
        if (jedaLepas > 0.01f)
        {
            yield return new WaitForSeconds(jedaLepas);
        }

        state = LogState.Rolling;
        rollElapsedTime = 0f;
        currentSpeed = Mathf.Max(0.1f, kecepatanAwal);
        playerAlreadyKilled = false;

        // Jangan biarkan CharacterController Aru terdorong ke depan oleh CapsuleCollider batang saat menggelinding —
        // begitu bersentuhan dengan kulit kayu, langsung mati kelindas ragdoll!
        SetIgnorePlayerControllerCollision(true);

        if (audioSource != null && rollingRumbleClip != null)
        {
            audioSource.clip = rollingRumbleClip;
            audioSource.loop = true;
            audioSource.volume = 0.45f;
            audioSource.pitch = 0.85f;
            audioSource.Play();
        }
    }

    // Batang Gelinding
    private void Update()
    {
        UpdateTreeShake();

        if (state != LogState.Rolling) return;

        float dt = Mathf.Min(Time.deltaTime, 0.05f);

        // Perbarui arah sedikit agar selalu mengarah tepat ke pohon penahan di bawah lereng
        float distToTree = float.MaxValue;
        if (pohonPenahan != null)
        {
            Vector3 toTree = pohonPenahan.position - transform.position;
            toTree.y = 0f;
            distToTree = toTree.magnitude;
            if (distToTree > 0.25f)
            {
                rollDir = Vector3.Slerp(rollDir, toTree / distToTree, 4f * dt).normalized;
            }
        }

        // Hitung kecepatan berdasarkan array Tahapan Kecepatan (atau fallback akselerasi biasa)
        rollElapsedTime += dt;
        float targetSpd = kecepatanMaksimal;
        float accelRate = akselerasiTurunan;

        if (pakaiTahapanKecepatan && tahapanKecepatan != null && tahapanKecepatan.Length > 0)
        {
            int activeIdx = -1;
            float bestStartTime = float.NegativeInfinity;
            for (int i = 0; i < tahapanKecepatan.Length; i++)
            {
                if (tahapanKecepatan[i].detikMulai <= rollElapsedTime && tahapanKecepatan[i].detikMulai >= bestStartTime)
                {
                    bestStartTime = tahapanKecepatan[i].detikMulai;
                    activeIdx = i;
                }
            }
            if (activeIdx < 0) activeIdx = 0;
            targetSpd = Mathf.Max(0f, tahapanKecepatan[activeIdx].targetKecepatan);
            accelRate = Mathf.Max(0.1f, tahapanKecepatan[activeIdx].percepatanTransisi);
            currentSpeed = Mathf.MoveTowards(currentSpeed, targetSpd, accelRate * dt);
        }
        else
        {
            // Mode tanpa array pun sekarang mendukung baik percepatan maupun perlambatan menuju kecepatanMaksimal
            currentSpeed = Mathf.MoveTowards(currentSpeed, kecepatanMaksimal, Mathf.Max(0.1f, akselerasiTurunan) * dt);
        }

        float step = currentSpeed * dt;

        // Cek apakah langkah ini menabrak pohon penahan
        if (pohonPenahan != null && distToTree - step <= jarakBerhentiDiPohon)
        {
            float clampedStep = Mathf.Max(0f, distToTree - jarakBerhentiDiPohon);
            AdvanceLog(clampedStep);
            HandleTreeCrash();
            return;
        }

        // Cek sebelum & sesudah bergerak agar tidak mungkin terlewat di 1 frame
        CheckPlayerHit();
        AdvanceLog(step);
        CheckPlayerHit();

        // Update volume & pitch suara gemuruh mengikuti kecepatan & kedekatan dengan Aru
        if (audioSource != null && audioSource.isPlaying && audioSource.loop)
        {
            float spd01 = Mathf.Clamp01(currentSpeed / Mathf.Max(1f, kecepatanMaksimal));
            audioSource.pitch = Mathf.Lerp(0.82f, 1.15f, spd01);
            audioSource.volume = Mathf.Lerp(0.38f, 0.88f, spd01);
        }
    }

    private void AdvanceLog(float stepDist)
    {
        if (stepDist <= 0.00001f) return;

        transform.position += rollDir * stepDist;
        SnapToTerrain(immediate: false);

        // Putar visual batang sesuai jarak tempuh nyata (angle = s / r)
        float deltaDeg = (stepDist / Mathf.Max(0.25f, radiusBatang)) * Mathf.Rad2Deg;
        totalRollAngle += deltaDeg;

        if (visualBatang != null)
        {
            // Rotasi mengitari sumbu horizontal tegak lurus arah rollDir
            Vector3 rollAxisWorld = Vector3.Cross(Vector3.up, rollDir).normalized;
            Vector3 rollAxisLocal = transform.InverseTransformDirection(rollAxisWorld);
            visualBatang.localRotation = Quaternion.AngleAxis(totalRollAngle, rollAxisLocal) * visualBaseLocalRot;
        }
    }

    private void SnapToTerrain(bool immediate)
    {
        Vector3 origin = new Vector3(transform.position.x, transform.position.y + 6.0f, transform.position.z);
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 18.0f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float bestY = float.NegativeInfinity;
        bool found = false;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i].collider;
            if (c == null) continue;
            if (c.transform == transform || c.transform.IsChildOf(transform)) continue;
            if (c.GetComponentInParent<PlayerMovement>() != null) continue;
            if (pohonPenahan != null && (c.transform == pohonPenahan || c.transform.IsChildOf(pohonPenahan))) continue;
            if (hits[i].normal.y < 0.45f) continue;

            if (hits[i].point.y > bestY)
            {
                bestY = hits[i].point.y;
                found = true;
            }
        }

        if (found)
        {
            Vector3 p = transform.position;
            float targetY = bestY + radiusBatang * 0.92f;
            p.y = immediate ? targetY : Mathf.Lerp(p.y, targetY, Mathf.Clamp01(Time.deltaTime * 22f));
            transform.position = p;
        }
    }

    private void CheckPlayerHit()
    {
        if (playerAlreadyKilled || currentSpeed < kecepatanMinimalMematikan) return;

        if (cachedPlayer == null) cachedPlayer = FindAnyObjectByType<PlayerMovement>();
        if (cachedPlayer == null || !cachedPlayer.gameObject.activeInHierarchy) return;

        // Pastikan CC Aru tidak didorong saat batang sedang menggelinding
        if (ignoredPlayerCC == null) SetIgnorePlayerControllerCollision(true);

        AruRagdollDeath existingRag = cachedPlayer.GetComponent<AruRagdollDeath>();
        if (existingRag != null && existingRag.IsRagdollActive) return;

        // Hitung jarak HORIZONTAL (XZ) murni ke garis sumbu penuh batang kayu + overlap vertikal tubuh Aru
        // (supaya tidak pernah gagal terpicu hanya karena beda ketinggian Y pusat batang vs pusat badan Aru!)
        Vector3 logCenterWorld = transform.TransformPoint(localMeshCenterOffset);
        Vector3 logAxis = (localLengthAxis == 2 ? transform.forward : transform.right);
        logAxis.y = 0f;
        if (logAxis.sqrMagnitude > 0.0001f) logAxis.Normalize();
        else logAxis = Vector3.Cross(Vector3.up, rollDir).normalized;

        Vector3 pA = new Vector3(logCenterWorld.x, 0f, logCenterWorld.z) - logAxis * (setengahPanjangBatang + 0.15f);
        Vector3 pB = new Vector3(logCenterWorld.x, 0f, logCenterWorld.z) + logAxis * (setengahPanjangBatang + 0.15f);

        Vector3 aruPos = cachedPlayer.transform.position;
        Vector3 aruFlat = new Vector3(aruPos.x, 0f, aruPos.z);
        Vector3 closestFlat = ClosestPointOnSegment(pA, pB, aruFlat);

        float horizDist = Vector3.Distance(aruFlat, closestFlat);
        CharacterController cc = cachedPlayer.GetComponent<CharacterController>();
        float aruRadius = cc != null ? cc.radius : 0.30f;
        float aruHeight = cc != null ? cc.height : 1.60f;

        float hitRadius = radiusBatang + aruRadius + toleransiTabrakPlayer;
        float logBottomY = logCenterWorld.y - radiusBatang - 0.35f;
        float logTopY = logCenterWorld.y + radiusBatang + 0.15f;
        bool verticalOverlap = (aruPos.y <= logTopY) && ((aruPos.y + aruHeight) >= logBottomY);

        if (horizDist <= hitRadius && verticalOverlap)
        {
            playerAlreadyKilled = true;
            Vector3 hitPoint = new Vector3(closestFlat.x, aruPos.y + aruHeight * 0.5f, closestFlat.z);
            BunuhPlayerDenganRagdoll(cachedPlayer, hitPoint);
        }
    }

    private void BunuhPlayerDenganRagdoll(PlayerMovement pm, Vector3 hitPoint)
    {
        if (pm == null) return;

        // Pastikan Aru punya AruRagdollDeath (otomatis pasang jika belum sampai area Hunter)
        AruRagdollDeath rag = pm.GetComponent<AruRagdollDeath>();
        if (rag == null)
        {
            rag = pm.gameObject.AddComponent<AruRagdollDeath>();
        }

        // Hentakan keras searah gelinding batang + sedikit ke atas agar ragdoll terpelanting dramatis
        Vector3 knockDir = (rollDir * kekuatanDorongRagdoll + Vector3.up * 0.45f).normalized;
        rag.TriggerRagdollDeath(hitPoint, knockDir);

        if (audioSource != null && crashImpactClip != null)
        {
            audioSource.PlayOneShot(crashImpactClip, 0.72f);
        }
    }

    private void HandleTreeCrash()
    {
        state = LogState.Settling;
        float impactSpeed = currentSpeed;
        currentSpeed = 0f;

        if (audioSource != null)
        {
            if (audioSource.loop) audioSource.Stop();
            if (crashImpactClip != null)
            {
                audioSource.pitch = Random.Range(0.92f, 1.04f);
                audioSource.PlayOneShot(crashImpactClip, 1.0f);
            }
            if (secondarySlamClip != null)
            {
                audioSource.pitch = Random.Range(0.84f, 0.96f);
                audioSource.PlayOneShot(secondarySlamClip, 0.85f);
            }
        }

        // Efek getaran pada pohon yang ditabrak
        if (pohonPenahan != null)
        {
            treeShakeTimer = 0.65f;
            treeShakeAmp = Mathf.Clamp(impactSpeed / 12f, 0.5f, 1.25f);
        }

        // Ledakan asap debu tanah di titik tabrakan
        if (impactDustPS != null)
        {
            Vector3 impactPt = pohonPenahan != null
                ? Vector3.Lerp(transform.position, pohonPenahan.position, 0.55f)
                : (transform.position + rollDir * radiusBatang);
            impactPt.y = transform.position.y - radiusBatang * 0.35f;
            impactDustPS.transform.position = impactPt;
            impactDustPS.Emit(36);
        }

        StartCoroutine(ImpactBounceAndCameraShakeRoutine());
    }

    private IEnumerator ImpactBounceAndCameraShakeRoutine()
    {
        // Pantulan kecil realistis ke belakang saat batang berat menghantam pohon besar
        Vector3 hitPos = transform.position;
        float bounceBackDist = 0.55f;
        float dur = 0.48f;
        float t = 0f;

        Camera cam = Camera.main;
        Vector3 lastCamShake = Vector3.zero;

        while (t < dur)
        {
            t += Time.deltaTime;
            float u = Mathf.Clamp01(t / dur);
            // Kurva pantul teredam: mundur cepat lalu sedikit maju dan berhenti diam
            float back = Mathf.Sin(u * Mathf.PI) * bounceBackDist * (1f - u * 0.45f) + bounceBackDist * 0.22f * u;
            transform.position = hitPos - rollDir * back;
            SnapToTerrain(immediate: true);

            if (cam != null && intensitasGetarKamera > 0.001f)
            {
                cam.transform.position -= lastCamShake;
                float decay = (1f - u) * (1f - u);
                lastCamShake = new Vector3(
                    Random.Range(-1f, 1f),
                    Random.Range(-0.8f, 1f),
                    0f) * (intensitasGetarKamera * decay);
                cam.transform.position += lastCamShake;
            }

            yield return null;
        }

        if (cam != null)
        {
            cam.transform.position -= lastCamShake;
        }

        // Setelah batang berhenti menabrak pohon, aktifkan lagi tabrakan padatnya agar Aru tidak bisa menembus batang yang diam!
        SetIgnorePlayerControllerCollision(false);
        state = LogState.Stopped;
    }

    private void UpdateTreeShake()
    {
        if (treeShakeTimer <= 0f || pohonPenahan == null || !hasTreeBasePose) return;

        treeShakeTimer -= Time.deltaTime;
        if (treeShakeTimer <= 0f)
        {
            pohonPenahan.position = treeBasePos;
            pohonPenahan.rotation = treeBaseRot;
            return;
        }

        float n = treeShakeTimer / 0.65f;
        float wave = Mathf.Sin(Time.time * 42f) * n * n * treeShakeAmp;
        pohonPenahan.rotation = treeBaseRot * Quaternion.Euler(0f, 0f, wave * 2.2f);
        pohonPenahan.position = treeBasePos + rollDir * (wave * 0.08f);
    }

    private void SetupDustVFX()
    {
        GameObject psGo = new GameObject("LogCrashDustVFX");
        psGo.transform.SetParent(transform, false);
        impactDustPS = psGo.AddComponent<ParticleSystem>();
        impactDustPS.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = impactDustPS.main;
        main.playOnAwake = false;
        main.loop = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.8f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4.8f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.9f, 2.2f);
        main.gravityModifier = 0.15f;
        main.startColor = new Color(0.72f, 0.68f, 0.60f, 0.58f);
        main.maxParticles = 60;

        var em = impactDustPS.emission;
        em.enabled = false;

        var shape = impactDustPS.shape;
        shape.shapeType = ParticleSystemShapeType.Hemisphere;
        shape.radius = 1.2f;

        var colOL = impactDustPS.colorOverLifetime;
        colOL.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.8f, 0.78f, 0.74f), 1f) },
            new[] { new GradientAlphaKey(0.65f, 0f), new GradientAlphaKey(0f, 1f) }
        );
        colOL.color = g;

        var rend = psGo.GetComponent<ParticleSystemRenderer>();
        if (dustMaterial != null) rend.sharedMaterial = dustMaterial;
        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rend.receiveShadows = false;
    }

    private static Vector3 ClosestPointOnSegment(Vector3 a, Vector3 b, Vector3 pt)
    {
        Vector3 ab = b - a;
        float lenSqr = ab.sqrMagnitude;
        if (lenSqr < 0.0001f) return a;
        float t = Mathf.Clamp01(Vector3.Dot(pt - a, ab) / lenSqr);
        return a + ab * t;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.45f, 0.1f, 0.9f);
        Vector3 dir = pohonPenahan != null
            ? (pohonPenahan.position - transform.position)
            : arahGelindingDefault;
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.01f) dir.Normalize();

        Vector3 dest = pohonPenahan != null
            ? (pohonPenahan.position - dir * jarakBerhentiDiPohon)
            : (transform.position + dir * 20f);

        Gizmos.DrawLine(transform.position, dest);
        Gizmos.DrawWireSphere(dest, radiusBatang);
    }
}
