using System.Collections;
using UnityEngine;

/// <summary>
/// Zona Trigger Spawn Hunter dengan Jalur Pathway & Kamera POV Luas:
/// - Saat Aru menyentuh zona ini:
///   1. Hunter muncul di TitikSpawn_HunterJalur (misal di balik pohon belakang pathway).
///   2. Kamera pemain mundur secara halus (SmoothDamp di CameraMove) untuk memberi POV lebih luas.
///   3. Jika kunciPemainSampaiMencapaiPathway aktif, gerak pemain dikunci sementara sampai Hunter
///      keluar menuju WP_01 (mencapai pathway), lalu kontrol pemain langsung terbuka kembali.
///   4. Hunter terus berjalan cepat menyusuri garis jalur waypoints (bisa digeser langsung di Scene View).
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(BoxCollider))]
public class ZonaSpawnHunterJalur : MonoBehaviour
{
    [Header("Referensi Hunter")]
    [Tooltip("Target HunterController di scene (misal Hunter_Boss). Jika kosong akan dicari otomatis termasuk yang sedang nonaktif.")]
    public HunterController hunterTarget;

    [Tooltip("Prefab cadangan jika tidak ada HunterController di scene.")]
    public GameObject hunterPrefabCadangan;

    [Tooltip("Hanya memicu spawn satu kali (otomatis reset jika Aru mati lalu respawn di belakang zona).")]
    public bool picuSekaliSaja = true;

    [Tooltip("Otomatis pastikan Aru punya ShootableTarget & AruRagdollDeath.")]
    public bool pastikanAruBisaDitembak = true;

    [Header("Titik Spawn & Jalur Pathway (Geser Bebas di Scene View!)")]
    [Tooltip("Titik awal munculnya Hunter (sebaiknya di luar kamera pemain di ujung pathway).")]
    public Transform titikSpawnHunter;

    [Tooltip("Urutan titik jalur pathway yang akan disusuri Hunter (digambar sebagai garis kuning di Scene View).")]
    public Transform[] jalurWaypoints;

    [Tooltip("Jika aktif, paksa geser titik spawn ke luar frustum kamera. Matikan agar Hunter spawn TEPAT di TitikSpawn_HunterJalur (misal di balik pohon).")]
    public bool paksaSpawnDiLuarKamera = false;

    [Tooltip("Jarak tambahan ke luar layar jika paksaSpawnDiLuarKamera aktif (meter).")]
    public float jarakTambahanLuarKamera = 7.5f;

    [Header("Kunci Kamera / Pemain Saat Kemunculan Hunter")]
    [Tooltip("Tahan posisi kamera sementara di titik ini (pemain tetap bebas bergerak!) sampai Hunter mencapai WP_01, lalu kamera kembali mengikuti pemain dengan halus.")]
    public bool kunciKameraSaatKemunculan = true;

    [Tooltip("Jika aktif, kunci gerak pemain juga selama kemunculan (default mati agar pemain tetap bebas lari/bersembunyi).")]
    public bool kunciPemainSampaiMencapaiPathway = false;

    [Tooltip("Batas waktu pengaman maksimal penahanan kamera/pemain (detik).")]
    public float batasWaktuKunciMaksimal = 6.5f;

    [Header("Pengaturan Jalan Hunter di Pathway")]
    [Tooltip("Kecepatan Hunter melangkah keluar dari titik spawn menuju WP_01 (pathway) saat pemain masih terkunci (m/s).")]
    public float kecepatanMunculKePathway = 4.2f;

    [Tooltip("Kecepatan dasar Hunter menyusuri pathway saat sudah dekat Aru (m/s). Aru jalan=3.8, lari=6.2.")]
    public float kecepatanJalanHunter = 4.3f;

    [Tooltip("Kecepatan kejar saat Aru mulai jauh di depan supaya Hunter tidak ketinggalan di belakang kamera (m/s).")]
    public float kecepatanKejarTertinggal = 5.7f;

    [Tooltip("Jika jarak Aru melebihi nilai ini (meter), Hunter mempercepat langkah hingga kecepatanKejarTertinggal.")]
    public float jarakMulaiKejarCepat = 13.5f;

    [Tooltip("Range tembakan khusus saat di jalur pathway ini (meter). <= 0 memakai shootRange default Hunter (22m).")]
    public float jarakTembakDiJalur = 25.0f;

    [Tooltip("Default mati (satu arah terus menyusuri pathway). Centang hanya jika ingin bolak-balik.")]
    public bool patroliBolakBalik = false;

    [Tooltip("Jika aktif, Hunter menghilang setelah mencapai titik waypoint terakhir.")]
    public bool hilangSetelahUjungJalur = false;

    [Tooltip("Jeda sapuan senter Hunter saat tiba di ujung jalur (detik).")]
    public float jedaDiUjungJalur = 1.6f;

    [Header("Kamera Menjauh (POV Lebih Luas)")]
    [Tooltip("Aktifkan kamera menjauh halus saat pemain memasuki zona ini.")]
    public bool aktifkanKameraPovLuas = true;

    [Tooltip("Tambahan jarak mundur kamera (-Z) dari posisi normal (meter). Makin besar makin luas.")]
    public float tambahanMundurKameraZ = 5.6f;

    [Tooltip("Tambahan ketinggian kamera (+Y) agar pathway & pepohonan terlihat luas.")]
    public float tambahanTinggiKameraY = 1.65f;

    [Tooltip("FOV kamera saat POV luas (normal 44 -> 54).")]
    public float fovPovLuas = 54f;

    [Tooltip("Tinggi titik fokus pandang saat POV luas.")]
    public float tinggiFokusPovLuas = 2.0f;

    [Tooltip("Tambahan look-ahead ke arah jalan pemain (meter).")]
    public float tambahanLookAheadX = 1.15f;

    [Tooltip("Kehalusan kamera saat mulai menjauh (detik).")]
    public float kehalusanKameraMenjauh = 1.05f;

    [Tooltip("Kehalusan kamera saat kembali normal (detik).")]
    public float kehalusanKameraKembali = 1.1f;

    [Tooltip("Kembalikan kamera ke normal otomatis jika Aru sudah melewati batas X akhir pathway.")]
    public bool kembalikanKameraSetelahLewatBatas = true;

    [Tooltip("Koordinat X ujung akhir zona POV luas (lewat kanan nilai ini kamera kembali normal).")]
    public float batasAkhirWidePovX = 224f;

    [Tooltip("Koordinat X batas mundur jauh ke kiri untuk mematikan POV luas jika pemain kembali ke arena sebelumnya.")]
    public float batasMundurResetKameraX = 152f;

    [Header("Visual Gizmo Jalur di Scene View")]
    public bool tampilkanGizmoSelalu = true;
    public Color warnaGarisJalur = new Color(1f, 0.85f, 0.2f, 0.95f);
    public float radiusBolaWaypoint = 0.65f;

    private bool sudahDipicu;
    private bool widePovSedangAktif;
    private bool sedangKunciPemain;
    private PlayerMovement trackedPlayer;
    private bool playerSempatMati;

    private void Reset()
    {
        BoxCollider col = GetComponent<BoxCollider>();
        col.isTrigger = true;
        col.size = new Vector3(4.5f, 6.0f, 12.0f);
        col.center = new Vector3(0f, 2.5f, 0f);
    }

    private void Awake()
    {
        BoxCollider col = GetComponent<BoxCollider>();
        if (col != null) col.isTrigger = true;
    }

    private void OnValidate()
    {
        BoxCollider col = GetComponent<BoxCollider>();
        if (col != null && !col.isTrigger) col.isTrigger = true;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!Application.isPlaying || other == null) return;

        PlayerMovement pm = other.GetComponentInParent<PlayerMovement>();
        if (pm == null) return;

        AruRagdollDeath rag = pm.GetComponent<AruRagdollDeath>();
        if (rag != null && rag.IsRagdollActive) return;

        trackedPlayer = pm;

        // Pastikan POV luas aktif setiap kali berada di area jalur ini
        if (aktifkanKameraPovLuas && !widePovSedangAktif)
        {
            AktifkanWidePov(true);
        }

        if (picuSekaliSaja && sudahDipicu) return;

        PicuSpawnHunterDiJalur(pm);
    }

    private void Update()
    {
        if (!Application.isPlaying) return;
        if (trackedPlayer == null) return;

        // Deteksi jika Aru mati & respawn agar zona ini bisa dipicu ulang dengan mulus jika respawn di belakang trigger
        ShootableTarget st = trackedPlayer.GetComponent<ShootableTarget>();
        AruRagdollDeath rag = trackedPlayer.GetComponent<AruRagdollDeath>();
        bool sedangMati = (st != null && !st.IsAlive) || (rag != null && rag.IsRagdollActive);

        if (sedangMati)
        {
            playerSempatMati = true;
            return;
        }

        if (playerSempatMati)
        {
            playerSempatMati = false;
            // Jika Aru respawn di kiri/belakang zona ini, reset zona & kamera supaya siap dimainkan ulang!
            if (trackedPlayer.transform.position.x < transform.position.x - 3.5f)
            {
                if (widePovSedangAktif) AktifkanWidePov(false);
                if (hunterTarget != null && hunterTarget.gameObject.activeInHierarchy && hunterTarget.SedangPatroliJalur)
                {
                    hunterTarget.HentikanPatroliJalur();
                    hunterTarget.gameObject.SetActive(false);
                }
                sudahDipicu = false;
                return;
            }
        }

        if (widePovSedangAktif && kembalikanKameraSetelahLewatBatas)
        {
            float px = trackedPlayer.transform.position.x;
            if (px > batasAkhirWidePovX || px < batasMundurResetKameraX)
            {
                AktifkanWidePov(false);
            }
        }
    }

    public void PicuSpawnHunterDiJalur(PlayerMovement pm)
    {
        if (pm != null && pastikanAruBisaDitembak)
        {
            PastikanKomponenTargetAru(pm.gameObject);
        }

        HunterController hc = CariAtauBuatHunter();
        if (hc == null)
        {
            Debug.LogWarning("[ZonaSpawnHunterJalur] HunterController tidak ditemukan di scene!");
            return;
        }

        Vector3 spawnPos = HitungPosisiSpawnLuarKamera();

        hc.gameObject.SetActive(true);
        if (pm != null) hc.playerAru = pm;

        bool pakaiFaseMuncul = (kunciKameraSaatKemunculan || kunciPemainSampaiMencapaiPathway)
            && jalurWaypoints != null && jalurWaypoints.Length > 0 && jalurWaypoints[0] != null;

        hc.MulaiPatroliJalur(
            waypoints: jalurWaypoints,
            posisiSpawn: spawnPos,
            walkSpeed: kecepatanJalanHunter,
            bolakBalik: patroliBolakBalik,
            hilangDiUjung: hilangSetelahUjungJalur,
            jedaUjung: jedaDiUjungJalur,
            tungguMasukPathwayDulu: pakaiFaseMuncul,
            emergeSpeed: kecepatanMunculKePathway,
            shootRangeJalur: jarakTembakDiJalur,
            catchUpSpeed: kecepatanKejarTertinggal,
            catchUpStartDist: jarakMulaiKejarCepat);

        sudahDipicu = true;

        if (pakaiFaseMuncul && pm != null && !sedangKunciPemain)
        {
            StartCoroutine(KunciPemainSampaiPathwayRoutine(pm, hc));
        }
    }

    private IEnumerator KunciPemainSampaiPathwayRoutine(PlayerMovement pm, HunterController hc)
    {
        sedangKunciPemain = true;

        bool kunciGerakPemain = kunciPemainSampaiMencapaiPathway;
        bool prevPmEnabled = pm.enabled;
        if (kunciGerakPemain)
        {
            Animator aruAnim = pm.GetComponent<Animator>();
            pm.ForceFallingState(false);
            pm.ResetFluidPhysicsState();
            pm.enabled = false;

            if (aruAnim != null)
            {
                aruAnim.SetBool("isMoving", false);
                aruAnim.SetBool("isFalling", false);
            }
        }

        Camera cam = Camera.main;
        CameraMove camMove = cam != null ? cam.GetComponent<CameraMove>() : null;
        Vector3 holdAnchor = pm.transform.position;
        if (kunciKameraSaatKemunculan && camMove != null)
        {
            camMove.SetTemporaryCameraHold(true, holdAnchor);
        }

        float elapsed = 0f;
        float maxWait = Mathf.Max(1.0f, batasWaktuKunciMaksimal);
        while (elapsed < maxWait)
        {
            if (hc == null || !hc.gameObject.activeInHierarchy || !hc.SedangMunculKePathway)
            {
                break;
            }
            // Jika pemain bebas bergerak & sudah lari jauh ke kanan (>12m), segera lepaskan kamera agar Aru tidak keluar frame kanan!
            if (kunciKameraSaatKemunculan && !kunciGerakPemain && pm != null && pm.transform.position.x > holdAnchor.x + 12f)
            {
                break;
            }
            elapsed += Time.deltaTime;
            yield return null;
        }

        if (kunciKameraSaatKemunculan && camMove != null)
        {
            camMove.SetTemporaryCameraHold(false);
        }

        if (hc != null && hc.SedangMunculKePathway && elapsed >= maxWait)
        {
            // Safety fallback jika batas waktu tercapai
            hc.MulaiPatroliJalur(
                waypoints: jalurWaypoints,
                posisiSpawn: hc.transform.position,
                walkSpeed: kecepatanJalanHunter,
                bolakBalik: patroliBolakBalik,
                hilangDiUjung: hilangSetelahUjungJalur,
                jedaUjung: jedaDiUjungJalur,
                tungguMasukPathwayDulu: false,
                emergeSpeed: kecepatanMunculKePathway,
                shootRangeJalur: jarakTembakDiJalur,
                catchUpSpeed: kecepatanKejarTertinggal,
                catchUpStartDist: jarakMulaiKejarCepat);
        }

        if (kunciGerakPemain && pm != null && prevPmEnabled)
        {
            pm.ForceFallingState(false);
            pm.ResetFluidPhysicsState();
            pm.enabled = true;
        }

        sedangKunciPemain = false;
    }

    private void OnDisable()
    {
        if (sedangKunciPemain)
        {
            Camera cam = Camera.main;
            CameraMove camMove = cam != null ? cam.GetComponent<CameraMove>() : null;
            if (camMove != null) camMove.SetTemporaryCameraHold(false);

            if (kunciPemainSampaiMencapaiPathway && trackedPlayer != null)
            {
                trackedPlayer.enabled = true;
            }
            sedangKunciPemain = false;
        }
    }

    private Vector3 HitungPosisiSpawnLuarKamera()
    {
        Vector3 spawnPos = titikSpawnHunter != null
            ? titikSpawnHunter.position
            : (jalurWaypoints != null && jalurWaypoints.Length > 0 && jalurWaypoints[0] != null
                ? jalurWaypoints[0].position
                : transform.position + Vector3.right * 26f);

        if (!paksaSpawnDiLuarKamera) return spawnPos;

        Camera cam = Camera.main;
        if (cam == null) return spawnPos;

        // Tentukan arah dorong menjauh ke luar layar jika posisi spawn masih terlihat di dalam kamera
        Vector3 arahKeluar = Vector3.right;
        if (jalurWaypoints != null && jalurWaypoints.Length > 0 && jalurWaypoints[0] != null)
        {
            Vector3 dariWp = spawnPos - jalurWaypoints[0].position;
            dariWp.y = 0f;
            if (dariWp.sqrMagnitude > 0.25f)
            {
                arahKeluar = dariWp.normalized;
            }
            else if (jalurWaypoints.Length > 1 && jalurWaypoints[1] != null)
            {
                Vector3 mundurJalur = jalurWaypoints[0].position - jalurWaypoints[1].position;
                mundurJalur.y = 0f;
                if (mundurJalur.sqrMagnitude > 0.25f) arahKeluar = mundurJalur.normalized;
            }
        }
        else if (trackedPlayer != null)
        {
            Vector3 dariPlayer = spawnPos - trackedPlayer.transform.position;
            dariPlayer.y = 0f;
            if (dariPlayer.sqrMagnitude > 0.25f) arahKeluar = dariPlayer.normalized;
        }

        // Cek apakah masih berada di dalam frustum kamera; jika ya, geser halus ke luar frame!
        int safety = 0;
        while (safety < 8)
        {
            Vector3 vp = cam.WorldToViewportPoint(spawnPos + Vector3.up * 1.5f);
            bool terlihatDiKamera = vp.z > 0f && vp.x >= -0.06f && vp.x <= 1.06f && vp.y >= -0.1f && vp.y <= 1.15f;
            if (!terlihatDiKamera) break;

            spawnPos += arahKeluar * Mathf.Max(2.5f, jarakTambahanLuarKamera * 0.5f);
            safety++;
        }

        return spawnPos;
    }

    private HunterController CariAtauBuatHunter()
    {
        if (hunterTarget != null) return hunterTarget;

        // Cari termasuk Hunter yang sedang nonaktif (karena sebelumnya sudah pergi lewat CutsceneHunterPergi!)
        HunterController[] semua = Resources.FindObjectsOfTypeAll<HunterController>();
        for (int i = 0; i < semua.Length; i++)
        {
            if (semua[i] == null) continue;
            if (!semua[i].gameObject.scene.IsValid()) continue;
            hunterTarget = semua[i];
            return hunterTarget;
        }

        if (hunterPrefabCadangan != null)
        {
            GameObject inst = Instantiate(hunterPrefabCadangan);
            inst.name = "Hunter_Boss_Jalur";
            hunterTarget = inst.GetComponent<HunterController>();
            return hunterTarget;
        }

        return null;
    }

    private void AktifkanWidePov(bool aktif)
    {
        Camera cam = Camera.main;
        CameraMove camMove = cam != null ? cam.GetComponent<CameraMove>() : null;
        if (camMove == null) return;

        widePovSedangAktif = aktif;
        if (aktif)
        {
            camMove.SetWidePovZone(
                active: true,
                extraPullBackZ: tambahanMundurKameraZ,
                extraHeightY: tambahanTinggiKameraY,
                targetFov: fovPovLuas,
                blendSmoothTime: kehalusanKameraMenjauh,
                lookAtHeightOverride: tinggiFokusPovLuas,
                extraLookAhead: tambahanLookAheadX);
        }
        else
        {
            camMove.SetWidePovZone(active: false, blendSmoothTime: kehalusanKameraKembali);
        }
    }

    private void PastikanKomponenTargetAru(GameObject aruObj)
    {
        if (aruObj == null) return;

        if (aruObj.GetComponent<AruRagdollDeath>() == null)
        {
            aruObj.AddComponent<AruRagdollDeath>();
        }

        ShootableTarget st = aruObj.GetComponent<ShootableTarget>();
        if (st == null)
        {
            st = aruObj.AddComponent<ShootableTarget>();
            st.instantKillOnHit = true;
            st.maxHealth = 1f;
            st.currentHealth = 1f;
            st.autoRespawn = true;
            st.respawnDelay = 4f;
        }
    }

    private void OnDrawGizmos()
    {
        if (!tampilkanGizmoSelalu) return;
        GambarGizmo(false);
    }

    private void OnDrawGizmosSelected()
    {
        GambarGizmo(true);
    }

    private void GambarGizmo(bool selected)
    {
        BoxCollider col = GetComponent<BoxCollider>();
        if (col != null)
        {
            Matrix4x4 prev = Gizmos.matrix;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(1f, 0.42f, 0.1f, selected ? 0.34f : 0.18f);
            Gizmos.DrawCube(col.center, col.size);
            Gizmos.color = new Color(1f, 0.55f, 0.12f, selected ? 1f : 0.85f);
            Gizmos.DrawWireCube(col.center, col.size);
            Gizmos.matrix = prev;
        }

        Vector3? prevPt = null;
        float lineYOffset = 0.75f;

        // Gambar titik spawn Hunter (luar kamera)
        if (titikSpawnHunter != null)
        {
            Vector3 sp = titikSpawnHunter.position + Vector3.up * lineYOffset;
            Gizmos.color = new Color(1f, 0.55f, 0.15f, 0.95f);
            Gizmos.DrawWireSphere(sp, radiusBolaWaypoint * 1.15f);
            Gizmos.color = warnaGarisJalur;
            Gizmos.DrawWireSphere(sp, radiusBolaWaypoint * 0.75f);
            prevPt = sp;
        }

        // Gambar garis & bola kuning menyusuri pathway (persis gaya Gizmo gambar 2)
        if (jalurWaypoints != null && jalurWaypoints.Length > 0)
        {
            Gizmos.color = warnaGarisJalur;
            for (int i = 0; i < jalurWaypoints.Length; i++)
            {
                if (jalurWaypoints[i] == null) continue;
                Vector3 wp = jalurWaypoints[i].position + Vector3.up * lineYOffset;

                Gizmos.DrawWireSphere(wp, radiusBolaWaypoint);

                if (prevPt.HasValue)
                {
                    Gizmos.DrawLine(prevPt.Value, wp);
                    GambarPanahArah(prevPt.Value, wp);
                }

                prevPt = wp;
            }
        }

        if (selected && kembalikanKameraSetelahLewatBatas)
        {
            Gizmos.color = new Color(0.25f, 0.9f, 1f, 0.7f);
            Vector3 endBase = new Vector3(batasAkhirWidePovX, transform.position.y, transform.position.z);
            Gizmos.DrawLine(endBase + Vector3.back * 6f, endBase + Vector3.forward * 6f);
            Gizmos.DrawLine(endBase, endBase + Vector3.up * 6f);
        }
    }

    private void GambarPanahArah(Vector3 dari, Vector3 ke)
    {
        Vector3 dir = ke - dari;
        float len = dir.magnitude;
        if (len < 1.2f) return;
        dir /= len;

        Vector3 mid = Vector3.Lerp(dari, ke, 0.52f);
        Vector3 right = Vector3.Cross(Vector3.up, dir).normalized;
        float headLen = 0.65f;
        float headWidth = 0.35f;

        Gizmos.DrawLine(mid, mid - dir * headLen + right * headWidth);
        Gizmos.DrawLine(mid, mid - dir * headLen - right * headWidth);
    }
}
