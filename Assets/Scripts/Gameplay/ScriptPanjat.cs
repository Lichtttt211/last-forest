using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Pasang komponen ini pada benda padat apa saja (peti kayu, kurungan, batu, platform, dll)
/// agar Aru otomatis bisa memanjat naik ke atas permukaannya dari sisi mana pun tanpa perlu memasang ZonaPanjat manual.
/// </summary>
public class ScriptPanjat : MonoBehaviour
{
    public static readonly List<ScriptPanjat> DaftarAktif = new List<ScriptPanjat>();

    [Header("Pengaturan Panjat Benda")]
    [Tooltip("Jarak maju dari bibir tepi ke atas permukaan tempat kaki Aru berdiri setelah selesai memanjat.")]
    public float jarakMasukBerdiri = 0.40f;

    [Tooltip("Penyesuaian tinggi vertikal titik berdiri akhir (meter).")]
    public float offsetTinggiBerdiri = 0.02f;

    [Tooltip("Jarak toleransi jangkauan tangan Aru di luar radius tubuhnya untuk menangkap tepi benda ini.")]
    public float jarakJangkauTepi = 0.36f;

    [Tooltip("Beda tinggi minimum tepi dari kaki Aru agar memicu panjat (langkah pendek di bawah ini tidak akan memicu panjat).")]
    public float tinggiMinPanjat = 0.40f;

    [Tooltip("Beda tinggi maksimum tepi dari kaki Aru saat melompat agar masih bisa diraih tangannya.")]
    public float tinggiMaksPanjat = 1.68f;

    [Tooltip("Biarkan 0 untuk memakai durasi panjat standar universal (2.25 detik).")]
    public float durasiOverride = 0f;

    [Header("Syarat Pemicu")]
    [Tooltip("Jika aktif, Aru harus menghadap ke arah benda ini untuk memicu panjat.")]
    public bool wajibMenghadap = true;

    [Range(-1f, 0.9f)]
    public float minDotMenghadap = 0.25f;

    [Tooltip("Cek apakah ruang berdiri di atas permukaan bebas dari dinding/atap penghalang.")]
    public bool cekRuangAtasBebas = true;

    [Header("Visual Gizmo di Scene View")]
    [Tooltip("Tampilkan garis tepi atas hijau saat objek ini dipilih di Scene View.")]
    public bool tampilkanGizmoSaatDipilih = true;

    private void OnEnable()
    {
        if (!DaftarAktif.Contains(this)) DaftarAktif.Add(this);
    }

    private void OnDisable()
    {
        DaftarAktif.Remove(this);
    }

    private void OnValidate()
    {
        jarakMasukBerdiri = Mathf.Max(0.15f, jarakMasukBerdiri);
        jarakJangkauTepi = Mathf.Max(0.10f, jarakJangkauTepi);
        tinggiMinPanjat = Mathf.Max(0.15f, tinggiMinPanjat);
        tinggiMaksPanjat = Mathf.Max(tinggiMinPanjat + 0.2f, tinggiMaksPanjat);
        durasiOverride = Mathf.Max(0f, durasiOverride);
    }

    /// <summary>
    /// Mencoba menghitung titik pegangan tepi & titik berdiri di atas benda ini berdasarkan posisi Aru saat di udara.
    /// </summary>
    public bool CobaHitungTitikPanjat(
        Vector3 posisiAru,
        Vector3 forwardAru,
        CharacterController cc,
        out Vector3 bibirUjung,
        out Vector3 arahMasuk,
        out Vector3 titikBerdiriAtas,
        out float jarakHorizSqr)
    {
        bibirUjung = Vector3.zero;
        arahMasuk = Vector3.forward;
        titikBerdiriAtas = Vector3.zero;
        jarakHorizSqr = float.MaxValue;

        if (cc == null || !cc.enabled) return false;

        // Jangan pernah izinkan panjat pada kurungan gantung yang sedang jatuh atau sudah pecah!
        HangingCageDropAndBreak hangingCage = GetComponentInParent<HangingCageDropAndBreak>();
        if (hangingCage != null && !hangingCage.IsHanging) return false;

        Collider[] cols = GetComponentsInChildren<Collider>(false);
        if (cols == null || cols.Length == 0) return false;

        Vector3 fwdFlat = forwardAru;
        fwdFlat.y = 0f;
        if (fwdFlat.sqrMagnitude > 0.0001f) fwdFlat.Normalize();
        else fwdFlat = Vector3.forward;

        float maxHorizReach = cc.radius + jarakJangkauTepi;
        Vector3 aruChest = posisiAru + Vector3.up * 0.95f;
        bool found = false;

        for (int i = 0; i < cols.Length; i++)
        {
            Collider col = cols[i];
            if (col == null || !col.enabled || col.isTrigger) continue;
            if (col is CharacterController) continue;
            if (col.gameObject.layer == 2) continue; // Ignore Raycast (misal pecahan kayu hancur)
            if (col.attachedRigidbody != null && !col.attachedRigidbody.isKinematic && col.attachedRigidbody.linearVelocity.y < -0.5f) continue;

            Bounds cb = col.bounds;
            // Filter cepat jarak bounding box agar hemat performa
            if (aruChest.y < cb.min.y - 1.2f || posisiAru.y > cb.max.y - 0.12f) continue;

            Vector3 closest = col.ClosestPoint(aruChest);
            Vector3 toClosest = closest - posisiAru;
            toClosest.y = 0f;
            float horizDist = toClosest.magnitude;

            if (horizDist > maxHorizReach) continue;

            Vector3 dirIn = horizDist > 0.02f ? (toClosest / horizDist) : fwdFlat;
            if (wajibMenghadap && Vector3.Dot(fwdFlat, dirIn) < minDotMenghadap) continue;

            // Cari permukaan atas yang datar tepat di dalam tepi benda ini
            float probeIn = Mathf.Min(jarakMasukBerdiri, Mathf.Max(0.18f, Mathf.Min(cb.size.x, cb.size.z) * 0.45f));
            Vector3 probeOrigin = new Vector3(closest.x, cb.max.y + 0.50f, closest.z) + dirIn * probeIn;
            float rayLen = Mathf.Max(1.2f, cb.size.y + 1.0f);

            if (!CariPermukaanAtasBendaIni(probeOrigin, rayLen, out float topY))
            {
                // Fallback cek tepat di titik closest jika benda cukup tipis
                Vector3 fallbackOrigin = new Vector3(closest.x, cb.max.y + 0.50f, closest.z);
                if (!CariPermukaanAtasBendaIni(fallbackOrigin, rayLen, out topY))
                    continue;
            }

            float deltaY = topY - posisiAru.y;
            if (deltaY < tinggiMinPanjat || deltaY > tinggiMaksPanjat) continue;
            if (posisiAru.y >= topY - 0.14f) continue;

            Vector3 edgePt = new Vector3(closest.x, topY, closest.z);
            Vector3 standPt = edgePt + dirIn * jarakMasukBerdiri + Vector3.up * offsetTinggiBerdiri;

            // Ratakan tinggi titik berdiri akhir dengan collider atas di titik mendarat
            if (CariPermukaanAtasUmum(standPt + Vector3.up * 0.40f, 0.85f, cc, out float standGroundY)
                && Mathf.Abs(standGroundY - topY) <= 0.28f)
            {
                standPt.y = standGroundY + offsetTinggiBerdiri;
            }

            if (!RuangAtasBebas(standPt, cc)) continue;

            float dSqr = horizDist * horizDist;
            if (dSqr < jarakHorizSqr)
            {
                jarakHorizSqr = dSqr;
                bibirUjung = edgePt;
                arahMasuk = dirIn;
                titikBerdiriAtas = standPt;
                found = true;
            }
        }

        return found;
    }

    private bool CariPermukaanAtasBendaIni(Vector3 origin, float maxDist, out float bestY)
    {
        bestY = float.NegativeInfinity;
        bool found = false;
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, maxDist, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            RaycastHit h = hits[i];
            if (h.collider == null || h.collider.isTrigger) continue;
            if (h.transform != transform && !h.transform.IsChildOf(transform)) continue;
            if (h.normal.y > 0.65f && h.point.y > bestY)
            {
                bestY = h.point.y;
                found = true;
            }
        }
        return found;
    }

    private static bool CariPermukaanAtasUmum(Vector3 origin, float maxDist, CharacterController cc, out float bestY)
    {
        bestY = float.NegativeInfinity;
        bool found = false;
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, maxDist, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            RaycastHit h = hits[i];
            if (h.collider == null || h.collider.isTrigger) continue;
            if (cc != null && (h.collider == cc || h.transform == cc.transform || h.transform.IsChildOf(cc.transform))) continue;
            if (h.normal.y > 0.65f && h.point.y > bestY)
            {
                bestY = h.point.y;
                found = true;
            }
        }
        return found;
    }

    private bool RuangAtasBebas(Vector3 titikBerdiriAtas, CharacterController cc)
    {
        if (!cekRuangAtasBebas) return true;
        Collider[] cols = Physics.OverlapSphere(titikBerdiriAtas + Vector3.up * 0.58f, 0.20f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < cols.Length; i++)
        {
            Collider c = cols[i];
            if (c == null || c == cc || (cc != null && (c.transform == cc.transform || c.transform.IsChildOf(cc.transform)))) continue;
            if (c.bounds.max.y <= titikBerdiriAtas.y + 0.14f) continue;
            return false;
        }
        return true;
    }

    private void OnDrawGizmosSelected()
    {
        if (!tampilkanGizmoSaatDipilih) return;

        Collider[] cols = GetComponentsInChildren<Collider>(false);
        Gizmos.color = new Color(0.25f, 1.0f, 0.55f, 0.85f);
        for (int i = 0; i < cols.Length; i++)
        {
            Collider c = cols[i];
            if (c == null || !c.enabled || c.isTrigger) continue;
            Bounds b = c.bounds;
            Vector3 topCenter = new Vector3(b.center.x, b.max.y + 0.01f, b.center.z);
            Vector3 topSize = new Vector3(b.size.x, 0.02f, b.size.z);
            Gizmos.DrawWireCube(topCenter, topSize);
        }
    }
}
