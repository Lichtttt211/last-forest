using UnityEngine;

[RequireComponent(typeof(Collider))]
public class PushableObject : MonoBehaviour
{
    [Header("Pengaturan Geser Kotak")]
    [Tooltip("Jika aktif, kotak otomatis menyesuaikan tinggi lantai/lereng halus saat didorong atau ditarik.")]
    public bool ikutiLerengTanah = true;

    [Tooltip("Batas normal Y minimum permukaan yang dianggap lantai/lereng landai (bukan tebing/tembok).")]
    [Range(0.3f, 0.85f)]
    public float batasNormalLantai = 0.52f;

    [Header("Audio Dorong/Tarik Box (Real CC0 Clips)")]
    public AudioClip[] dragScrapeClips;
    [Range(0f, 1f)] public float dragVolume = 0.56f;

    private Collider col;
    private AudioSource dragAudioSource;
    private float lastMovedTime = -10f;
    private float lastMoveSpeed = 0f;
    private int lastScrapeIdx = -1;

    void Awake()
    {
        col = GetComponent<Collider>();
        SetupDragAudio();
    }

    private void SetupDragAudio()
    {
        dragAudioSource = GetComponent<AudioSource>();
        if (dragAudioSource == null) dragAudioSource = gameObject.AddComponent<AudioSource>();
        dragAudioSource.playOnAwake = false;
        dragAudioSource.loop = false;
        dragAudioSource.spatialBlend = 0.65f;
        dragAudioSource.minDistance = 3f;
        dragAudioSource.maxDistance = 24f;
        dragAudioSource.volume = 0f;

        if (dragScrapeClips == null || dragScrapeClips.Length == 0)
        {
            dragScrapeClips = Resources.LoadAll<AudioClip>("Audio/Map2/Crate");
            if (dragScrapeClips != null && dragScrapeClips.Length > 0)
            {
                var list = new System.Collections.Generic.List<AudioClip>();
                for (int i = 0; i < dragScrapeClips.Length; i++)
                {
                    if (dragScrapeClips[i] != null && dragScrapeClips[i].name.StartsWith("crate_drag"))
                        list.Add(dragScrapeClips[i]);
                }
                dragScrapeClips = list.ToArray();
            }
        }
    }

    private void Update()
    {
        if (dragAudioSource == null) return;

        bool isSlidingNow = (Time.time - lastMovedTime) <= 0.12f && lastMoveSpeed > 0.08f;
        if (isSlidingNow && dragScrapeClips != null && dragScrapeClips.Length > 0)
        {
            if (!dragAudioSource.isPlaying)
            {
                int idx = Random.Range(0, dragScrapeClips.Length);
                if (dragScrapeClips.Length > 1 && idx == lastScrapeIdx)
                    idx = (idx + 1) % dragScrapeClips.Length;
                lastScrapeIdx = idx;
                dragAudioSource.clip = dragScrapeClips[idx];
                dragAudioSource.pitch = Random.Range(0.76f, 0.90f);
                dragAudioSource.Play();
            }

            float spdFactor = Mathf.Clamp01(lastMoveSpeed / 0.85f);
            float targetVol = dragVolume * Mathf.Lerp(0.45f, 1.0f, spdFactor);
            dragAudioSource.volume = Mathf.MoveTowards(dragAudioSource.volume, targetVol, Time.deltaTime * 6.5f);
        }
        else if (dragAudioSource.isPlaying)
        {
            dragAudioSource.volume = Mathf.MoveTowards(dragAudioSource.volume, 0f, Time.deltaTime * 7.5f);
            if (dragAudioSource.volume <= 0.01f)
            {
                dragAudioSource.Stop();
            }
        }
    }

    // Mengecek apakah benda aman digeser (tidak menembus tembok/tebing di arah gerak & tidak keluar dari tepi jurang)
    public bool BisaBergerak(Vector3 pergeseran, Collider abaikanColliderPlayer)
    {
        if (col == null) col = GetComponent<Collider>();
        if (col == null) return false;
        if (pergeseran.sqrMagnitude < 0.000001f) return true;

        Bounds b = col.bounds;
        Vector3 arah = new Vector3(pergeseran.x, 0f, pergeseran.z);
        if (arah.sqrMagnitude < 0.000001f) return true;
        arah.Normalize();

        float jarakGerak = new Vector3(pergeseran.x, 0f, pergeseran.z).magnitude;
        Vector3 kanan = Vector3.Cross(Vector3.up, arah).normalized;

        // 1. Cek halangan HANYA di sisi depan arah gerak (leading face)
        // Agar kotak yang menempel di tebing kiri tetap BISA ditarik ke kanan, tapi tetap terblokir jika didorong ke tebing!
        float halfAlong = Mathf.Abs(arah.x) * b.extents.x + Mathf.Abs(arah.z) * b.extents.z;
        float halfPerp  = Mathf.Abs(kanan.x) * b.extents.x + Mathf.Abs(kanan.z) * b.extents.z;

        float bottomClearance = Mathf.Clamp(b.size.y * 0.16f, 0.18f, 0.55f);
        float topClearance = Mathf.Min(0.08f, b.size.y * 0.08f);
        float tinggiCek = Mathf.Max(0.2f, b.size.y - bottomClearance - topClearance);
        float centerY = b.min.y + bottomClearance + tinggiCek * 0.5f;

        float tebalSlab = Mathf.Max(jarakGerak + 0.06f, 0.12f);
        Vector3 pusatSlab = new Vector3(b.center.x, centerY, b.center.z)
                          + arah * (halfAlong + jarakGerak - tebalSlab * 0.35f);
        Vector3 halfExtentsSlab = new Vector3(Mathf.Max(0.05f, halfPerp * 0.88f), tinggiCek * 0.5f, tebalSlab * 0.5f);
        Quaternion rotSlab = Quaternion.LookRotation(arah, Vector3.up);

        Collider[] overlapDepan = Physics.OverlapBox(
            pusatSlab,
            halfExtentsSlab,
            rotSlab,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);

        foreach (Collider other in overlapDepan)
        {
            if (other == null || other.isTrigger) continue;
            if (other == col || other == abaikanColliderPlayer) continue;
            if (other.transform.IsChildOf(transform)) continue;
            if (abaikanColliderPlayer != null && other.transform.IsChildOf(abaikanColliderPlayer.transform)) continue;

            // Jika menyentuh MeshCollider/Terrain (bisa jadi lereng tanah landai atau dinding tebing curam),
            // pastikan apakah permukaannya benar-benar dinding/tebing atau hanya tanah miring yang boleh dilewati.
            if (other is MeshCollider || other is TerrainCollider)
            {
                if (ApakahDindingCuramDiDepan(other, b, arah, kanan, halfAlong, halfPerp, jarakGerak, bottomClearance))
                {
                    return false;
                }
                continue;
            }

            // Collider padat lain (kotak lain, tembok BoxCollider, kurungan, pohon, dll.) di sisi depan -> blokir!
            return false;
        }

        // 2. Cek apakah masih ada tanah/lantai di bawah pusat & sisi depan posisi baru (agar tidak jatuh ke jurang)
        Vector3 pusatBaru = b.center + new Vector3(pergeseran.x, 0f, pergeseran.z);
        float tinggiStartRay = b.min.y + Mathf.Max(0.8f, b.size.y * 0.35f);
        float panjangRay = b.size.y * 0.55f + 1.8f;

        Vector3 titikPusat = new Vector3(pusatBaru.x, tinggiStartRay, pusatBaru.z);
        if (!AdaLantaiDiTitik(titikPusat, panjangRay, abaikanColliderPlayer, out _))
        {
            return false;
        }

        // Cek 2 sudut depan arah gerak agar tidak meluncur keluar tepi jurang
        float marginDepan = 0.72f;
        float marginSamping = 0.65f;
        Vector3 sudutDepanKiri  = titikPusat + arah * (halfAlong * marginDepan) - kanan * (halfPerp * marginSamping);
        Vector3 sudutDepanKanan = titikPusat + arah * (halfAlong * marginDepan) + kanan * (halfPerp * marginSamping);

        bool kiriAda  = AdaLantaiDiTitik(sudutDepanKiri, panjangRay, abaikanColliderPlayer, out _);
        bool kananAda = AdaLantaiDiTitik(sudutDepanKanan, panjangRay, abaikanColliderPlayer, out _);
        if (!kiriAda && !kananAda)
        {
            return false;
        }

        return true;
    }

    private bool ApakahDindingCuramDiDepan(
        Collider targetMesh,
        Bounds b,
        Vector3 arah,
        Vector3 kanan,
        float halfAlong,
        float halfPerp,
        float jarakGerak,
        float bottomClearance)
    {
        // Raycast grid 3 lebar x 3 tinggi dari dalam kotak menuju permukaan depan untuk membaca normal aslinya
        float[] fraksiLebar = { -0.7f, 0f, 0.7f };
        float[] fraksiTinggi = { 0.15f, 0.50f, 0.85f };
        float tinggiAktif = Mathf.Max(0.2f, b.size.y - bottomClearance - 0.1f);
        float jarakRay = halfAlong + jarakGerak + 0.25f;

        for (int i = 0; i < fraksiLebar.Length; i++)
        {
            for (int j = 0; j < fraksiTinggi.Length; j++)
            {
                Vector3 asal = new Vector3(b.center.x, b.min.y + bottomClearance + tinggiAktif * fraksiTinggi[j], b.center.z)
                             + kanan * (halfPerp * fraksiLebar[i]);
                Ray ray = new Ray(asal, arah);
                if (targetMesh.Raycast(ray, out RaycastHit hit, jarakRay))
                {
                    if (hit.normal.y < batasNormalLantai)
                    {
                        return true; // Benar-benar tebing/dinding curam di arah gerak!
                    }
                }
            }
        }
        return false;
    }

    private bool AdaLantaiDiTitik(Vector3 titik, float panjangRay, Collider abaikanColliderPlayer, out float tinggiTanah)
    {
        tinggiTanah = float.NegativeInfinity;
        bool ketemu = false;

        RaycastHit[] hits = Physics.RaycastAll(titik, Vector3.down, panjangRay, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == null || hit.collider.isTrigger) continue;
            if (hit.collider == col || hit.collider == abaikanColliderPlayer) continue;
            if (hit.transform.IsChildOf(transform)) continue;
            if (abaikanColliderPlayer != null && hit.transform.IsChildOf(abaikanColliderPlayer.transform)) continue;
            if (hit.normal.y < batasNormalLantai) continue;

            if (hit.point.y > tinggiTanah)
            {
                tinggiTanah = hit.point.y;
                ketemu = true;
            }
        }
        return ketemu;
    }

    public void Gerakkan(Vector3 pergeseran)
    {
        Vector3 geserDatar = new Vector3(pergeseran.x, 0f, pergeseran.z);
        if (geserDatar.sqrMagnitude > 0.0000005f)
        {
            lastMovedTime = Time.time;
            lastMoveSpeed = geserDatar.magnitude / Mathf.Max(Time.deltaTime, 0.001f);
        }
        transform.position += geserDatar;

        if (ikutiLerengTanah && col != null)
        {
            Physics.SyncTransforms();
            Bounds b = col.bounds;
            float tinggiStartRay = b.min.y + Mathf.Max(0.8f, b.size.y * 0.35f);
            float panjangRay = b.size.y * 0.55f + 1.5f;
            Vector3 titikPusat = new Vector3(b.center.x, tinggiStartRay, b.center.z);

            if (AdaLantaiDiTitik(titikPusat, panjangRay, null, out float tinggiTanah))
            {
                float selisihY = tinggiTanah - b.min.y;
                // Hanya sesuaikan jika lereng halus (bukan lonjakan ekstrem)
                if (Mathf.Abs(selisihY) > 0.002f && Mathf.Abs(selisihY) < 0.65f)
                {
                    Vector3 p = transform.position;
                    p.y += Mathf.Lerp(0f, selisihY, 0.35f);
                    transform.position = p;
                }
            }
        }
    }

    public Bounds AmbilBounds()
    {
        if (col == null) col = GetComponent<Collider>();
        return col.bounds;
    }

    public Collider AmbilCollider()
    {
        if (col == null) col = GetComponent<Collider>();
        return col;
    }
}
