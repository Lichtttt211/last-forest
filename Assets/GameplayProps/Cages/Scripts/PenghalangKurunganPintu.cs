using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// BoxCollider penghalang padat (IsTrigger = false) yang menghalangi player melintas
/// sampai SEMUA Kurungan Pintu (CageDoorUnity) di scene sudah terbuka pintunya.
/// Hanya menghitung CageDoorUnity — TIDAK menghitung kurungan gantung (HangingCageDropAndBreak).
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(BoxCollider))]
public class PenghalangKurunganPintu : MonoBehaviour
{
    [Header("Target Kurungan Pintu (Hanya CageDoorUnity)")]
    [Tooltip("Jika aktif, otomatis mendeteksi semua Kurungan Pintu (CageDoorUnity) aktif di scene ini.")]
    public bool cariSemuaKurunganOtomatis = true;

    [Tooltip("Dipakai jika 'Cari Semua Kurungan Otomatis' dimatikan.")]
    public CageDoorUnity[] daftarKurunganManual;

    [Header("Perilaku Saat Semua Pintu Terbuka")]
    [Tooltip("Jika dicentang, seluruh GameObject ikut nonaktif. Jika tidak, hanya BoxCollider yang dimatikan (player langsung bebas lewat).")]
    public bool nonaktifkanGameObject = false;

    [Header("Status (Read-Only saat Play)")]
    [SerializeField] private int jumlahKurunganTerpantau = 0;
    [SerializeField] private int jumlahPintuTerbuka = 0;
    [SerializeField] private bool penghalangTerbuka = false;

    [Header("Visual Gizmo di Scene View")]
    public bool tampilkanGizmoSelalu = true;

    public bool PenghalangTerbuka => penghalangTerbuka;

    private BoxCollider boxCol;
    private readonly List<CageDoorUnity> trackedCages = new List<CageDoorUnity>();
    private float nextRefreshCheckTime = 0f;

    private void Reset()
    {
        BoxCollider col = GetComponent<BoxCollider>();
        col.isTrigger = false;
        col.size = new Vector3(1.2f, 5.0f, 12.0f);
        col.center = new Vector3(0f, 2.5f, 0f);
    }

    private void Awake()
    {
        boxCol = GetComponent<BoxCollider>();
        if (boxCol != null) boxCol.isTrigger = false;
    }

    private void OnValidate()
    {
        BoxCollider col = GetComponent<BoxCollider>();
        if (col != null && col.isTrigger) col.isTrigger = false;
    }

    private void Start()
    {
        if (!Application.isPlaying) return;
        KumpulkanKurunganPintu();
        EvaluasiStatusPenghalang();
    }

    private void OnDestroy()
    {
        LepasEventKurungan();
    }

    private void Update()
    {
        if (!Application.isPlaying) return;

        // Pengecekan ringan berkala agar tetap akurat jika ada kurungan baru/diubah saat runtime
        if (Time.time >= nextRefreshCheckTime)
        {
            nextRefreshCheckTime = Time.time + 0.2f;
            if (cariSemuaKurunganOtomatis && trackedCages.Count == 0)
            {
                KumpulkanKurunganPintu();
            }
            EvaluasiStatusPenghalang();
        }
    }

    private void KumpulkanKurunganPintu()
    {
        LepasEventKurungan();
        trackedCages.Clear();

        if (cariSemuaKurunganOtomatis)
        {
            // Hanya cari CageDoorUnity (kurungan berpintu), BUKAN HangingCageDropAndBreak!
            CageDoorUnity[] semua = FindObjectsByType<CageDoorUnity>(FindObjectsSortMode.None);
            for (int i = 0; i < semua.Length; i++)
            {
                if (semua[i] != null && semua[i].gameObject.activeInHierarchy)
                {
                    trackedCages.Add(semua[i]);
                }
            }
        }
        else if (daftarKurunganManual != null)
        {
            for (int i = 0; i < daftarKurunganManual.Length; i++)
            {
                if (daftarKurunganManual[i] != null)
                {
                    trackedCages.Add(daftarKurunganManual[i]);
                }
            }
        }

        for (int i = 0; i < trackedCages.Count; i++)
        {
            trackedCages[i].OnDoorStateChanged += OnAdaPintuKurunganBerubah;
        }
    }

    private void LepasEventKurungan()
    {
        for (int i = 0; i < trackedCages.Count; i++)
        {
            if (trackedCages[i] != null)
            {
                trackedCages[i].OnDoorStateChanged -= OnAdaPintuKurunganBerubah;
            }
        }
    }

    private void OnAdaPintuKurunganBerubah(bool isOpen)
    {
        EvaluasiStatusPenghalang();
    }

    public void EvaluasiStatusPenghalang()
    {
        if (boxCol == null) boxCol = GetComponent<BoxCollider>();

        int total = 0;
        int terbuka = 0;

        for (int i = 0; i < trackedCages.Count; i++)
        {
            CageDoorUnity cage = trackedCages[i];
            if (cage == null || !cage.gameObject.activeInHierarchy) continue;
            total++;
            if (cage.IsOpen) terbuka++;
        }

        jumlahKurunganTerpantau = total;
        jumlahPintuTerbuka = terbuka;

        bool semuaTerbuka = total > 0 && terbuka >= total;
        penghalangTerbuka = semuaTerbuka;

        if (boxCol != null)
        {
            boxCol.enabled = !semuaTerbuka;
        }

        if (semuaTerbuka && nonaktifkanGameObject && gameObject.activeSelf)
        {
            gameObject.SetActive(false);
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
        BoxCollider col = boxCol != null ? boxCol : GetComponent<BoxCollider>();
        if (col == null) return;

        bool terbuka = Application.isPlaying && penghalangTerbuka;
        Color fill = terbuka
            ? new Color(0.15f, 0.95f, 0.35f, 0.10f)
            : new Color(1.0f, 0.18f, 0.18f, selected ? 0.38f : 0.22f);
        Color wire = terbuka
            ? new Color(0.25f, 1.0f, 0.45f, 0.85f)
            : new Color(1.0f, 0.30f, 0.25f, selected ? 1.0f : 0.85f);

        Matrix4x4 prev = Gizmos.matrix;
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = fill;
        Gizmos.DrawCube(col.center, col.size);
        Gizmos.color = wire;
        Gizmos.DrawWireCube(col.center, col.size);
        Gizmos.matrix = prev;
    }
}
