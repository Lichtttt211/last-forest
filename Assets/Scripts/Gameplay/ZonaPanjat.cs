using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Area box kecil memanjang (IsTrigger) untuk menandai tepi mana saja yang bisa dipanjat Aru.
/// - Sumbu +Z lokal (panah biru di Scene View) = arah Aru naik ke atas permukaan.
/// - Sumbu X lokal (panah merah) = panjang area tepi yang bisa digenggam sepanjang garisnya.
/// - Sisi atas BoxCollider = garis bibir pegangan tangan.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(BoxCollider))]
public class ZonaPanjat : MonoBehaviour
{
    public static readonly List<ZonaPanjat> DaftarAktif = new List<ZonaPanjat>();

    [Header("Pengaturan Area Panjat")]
    [Tooltip("Jarak maju ke atas permukaan dari bibir tepi tempat kaki Aru mendarat berdiri.")]
    public float jarakMasukBerdiri = 0.38f;

    [Tooltip("Penyesuaian tinggi vertikal titik berdiri akhir (meter).")]
    public float offsetTinggiBerdiri = 0.02f;

    [Tooltip("Margin dari ujung kiri/kanan box agar Aru tidak bergantung di sudut luar.")]
    public float marginUjungSamping = 0.15f;

    [Tooltip("Biarkan 0 untuk memakai durasi standar universal (2.25 detik).")]
    public float durasiOverride = 0f;

    [Header("Syarat Pemicu")]
    [Tooltip("Jika aktif, Aru harus menghadap kira-kira ke arah panah masuk zona untuk memicu panjat.")]
    public bool wajibMenghadap = true;

    [Range(-1f, 0.9f)]
    public float minDotMenghadap = 0.20f;

    [Tooltip("Cek apakah ruang berdiri di atas bebas dari dinding/atap penghalang.")]
    public bool cekRuangAtasBebas = true;

    [Header("Visual Gizmo di Scene View")]
    public bool tampilkanGizmoSelalu = true;

    private BoxCollider boxCol;

    public BoxCollider Box
    {
        get
        {
            if (boxCol == null) boxCol = GetComponent<BoxCollider>();
            return boxCol;
        }
    }

    public Vector3 ArahMasuk
    {
        get
        {
            Vector3 f = transform.forward;
            f.y = 0f;
            return f.sqrMagnitude > 0.0001f ? f.normalized : Vector3.forward;
        }
    }

    void Reset()
    {
        BoxCollider col = GetComponent<BoxCollider>();
        col.isTrigger = true;
        col.size = new Vector3(1.6f, 0.32f, 0.36f);
        col.center = new Vector3(0f, -0.16f, 0f);
    }

    void OnValidate()
    {
        BoxCollider col = GetComponent<BoxCollider>();
        if (col != null && !col.isTrigger)
        {
            col.isTrigger = true;
        }
        jarakMasukBerdiri = Mathf.Max(0.15f, jarakMasukBerdiri);
        marginUjungSamping = Mathf.Max(0f, marginUjungSamping);
        durasiOverride = Mathf.Max(0f, durasiOverride);
    }

    void OnEnable()
    {
        boxCol = GetComponent<BoxCollider>();
        if (boxCol != null) boxCol.isTrigger = true;
        if (!DaftarAktif.Contains(this)) DaftarAktif.Add(this);
    }

    void OnDisable()
    {
        DaftarAktif.Remove(this);
    }

    /// <summary>
    /// Memeriksa apakah tubuh CharacterController Aru benar-benar menyentuh / beririsan dengan BoxCollider trigger ini
    /// dalam ruang lokal ZonaPanjat (akurat pada rotasi berapa pun).
    /// </summary>
    public bool MenyentuhKarakter(CharacterController cc)
    {
        if (cc == null || !cc.enabled || Box == null || !Box.enabled) return false;

        Bounds b = cc.bounds;
        // Konversi titik pusat & ekstensi karakter ke ruang lokal ZonaPanjat (OBB test akurat)
        Vector3 localCenter = transform.InverseTransformPoint(b.center);
        Vector3 half = Box.size * 0.5f;
        Vector3 boxCenter = Box.center;

        // Ubah half-extents world karakter ke batas proyeksi lokal
        Vector3 ext = b.extents;
        Vector3 sx = transform.InverseTransformVector(new Vector3(ext.x, 0f, 0f));
        Vector3 sy = transform.InverseTransformVector(new Vector3(0f, ext.y, 0f));
        Vector3 sz = transform.InverseTransformVector(new Vector3(0f, 0f, ext.z));
        Vector3 localExt = new Vector3(
            Mathf.Abs(sx.x) + Mathf.Abs(sy.x) + Mathf.Abs(sz.x),
            Mathf.Abs(sx.y) + Mathf.Abs(sy.y) + Mathf.Abs(sz.y),
            Mathf.Abs(sx.z) + Mathf.Abs(sy.z) + Mathf.Abs(sz.z)
        );

        Vector3 d = localCenter - boxCenter;
        return Mathf.Abs(d.x) <= (half.x + localExt.x)
            && Mathf.Abs(d.y) <= (half.y + localExt.y)
            && Mathf.Abs(d.z) <= (half.z + localExt.z);
    }

    /// <summary>
    /// Menghitung titik bibir pegangan tangan terdekat sepanjang garis memanjang box serta titik berdiri akhir di atas permukaan.
    /// </summary>
    public void HitungTitikPanjat(Vector3 posisiAru, CharacterController cc, out Vector3 bibirUjung, out Vector3 arahMasuk, out Vector3 titikBerdiriAtas)
    {
        arahMasuk = ArahMasuk;
        BoxCollider col = Box;
        Vector3 half = col.size * 0.5f;
        Vector3 c = col.center;

        Vector3 localAru = transform.InverseTransformPoint(posisiAru);
        float scaleX = Mathf.Max(0.01f, Mathf.Abs(transform.lossyScale.x));
        float marginLocal = Mathf.Min(half.x * 0.85f, marginUjungSamping / scaleX);
        float clampedX = Mathf.Clamp(localAru.x, c.x - half.x + marginLocal, c.x + half.x - marginLocal);

        // Garis bibir pegangan tepat di sisi ATAS box trigger
        Vector3 localEdge = new Vector3(clampedX, c.y + half.y, c.z);
        bibirUjung = transform.TransformPoint(localEdge);

        titikBerdiriAtas = bibirUjung + arahMasuk * jarakMasukBerdiri + Vector3.up * offsetTinggiBerdiri;

        // Pastikan tinggi titik berdiri rata dengan permukaan collider di atas (jika ada)
        RaycastHit[] hits = Physics.RaycastAll(titikBerdiriAtas + Vector3.up * 0.35f, Vector3.down, 0.70f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float bestY = float.MinValue;
        for (int i = 0; i < hits.Length; i++)
        {
            RaycastHit h = hits[i];
            if (h.collider == null || h.collider == cc || (cc != null && h.transform == cc.transform)) continue;
            if (h.normal.y > 0.65f && h.point.y > bestY)
            {
                bestY = h.point.y;
            }
        }
        if (bestY > float.MinValue + 1f && Mathf.Abs(bestY - bibirUjung.y) <= 0.25f)
        {
            titikBerdiriAtas.y = bestY + offsetTinggiBerdiri;
        }
    }

    /// <summary>
    /// Memeriksa ruang kepala/tubuh di titik berdiri atas agar tidak menembus dinding.
    /// </summary>
    public bool RuangAtasBebas(Vector3 titikBerdiriAtas, CharacterController cc)
    {
        if (!cekRuangAtasBebas) return true;
        Collider[] cols = Physics.OverlapSphere(titikBerdiriAtas + Vector3.up * 0.58f, 0.20f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < cols.Length; i++)
        {
            Collider c = cols[i];
            if (c == null || c == cc || (cc != null && c.transform == cc.transform)) continue;
            // Abaikan lantai/kotak yang sedang kita panjat jika sedikit menyentuh bagian bawah sphere
            if (c.bounds.max.y <= titikBerdiriAtas.y + 0.12f) continue;
            return false;
        }
        return true;
    }

    void OnDrawGizmos()
    {
        if (!tampilkanGizmoSelalu) return;
        GambarGizmo(false);
    }

    void OnDrawGizmosSelected()
    {
        GambarGizmo(true);
    }

    private void GambarGizmo(bool selected)
    {
        BoxCollider col = Box;
        if (col == null) return;

        Color baseCol = new Color(0.15f, 0.92f, 0.55f, selected ? 0.42f : 0.22f);
        Color wireCol = new Color(0.20f, 1.0f, 0.62f, selected ? 1.0f : 0.80f);

        Matrix4x4 oldMat = Gizmos.matrix;
        Gizmos.matrix = transform.localToWorldMatrix;

        // 1. Kotak Area Trigger Memanjang
        Gizmos.color = baseCol;
        Gizmos.DrawCube(col.center, col.size);
        Gizmos.color = wireCol;
        Gizmos.DrawWireCube(col.center, col.size);

        // 2. Garis Bibir Pegangan Tangan (Sisi Atas Box)
        Vector3 half = col.size * 0.5f;
        Vector3 pL = new Vector3(col.center.x - half.x, col.center.y + half.y, col.center.z);
        Vector3 pR = new Vector3(col.center.x + half.x, col.center.y + half.y, col.center.z);
        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(pL, pR);

        Gizmos.matrix = oldMat;

        // 3. Panah Arah Masuk Panjat (di dunia nyata)
        Vector3 edgeCenter = transform.TransformPoint(new Vector3(col.center.x, col.center.y + half.y, col.center.z));
        Vector3 fwd = ArahMasuk;
        Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
        Vector3 tip = edgeCenter + fwd * Mathf.Min(0.55f, jarakMasukBerdiri);

        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(edgeCenter, tip);
        Gizmos.DrawLine(tip, tip - fwd * 0.14f + right * 0.10f);
        Gizmos.DrawLine(tip, tip - fwd * 0.14f - right * 0.10f);

        // 4. Saat dipilih di Scene View, tampilkan garis titik berdiri akhir di atas permukaan
        if (selected)
        {
            Vector3 standL = transform.TransformPoint(pL) + fwd * jarakMasukBerdiri + Vector3.up * offsetTinggiBerdiri;
            Vector3 standR = transform.TransformPoint(pR) + fwd * jarakMasukBerdiri + Vector3.up * offsetTinggiBerdiri;
            Gizmos.color = new Color(0.3f, 0.85f, 1.0f, 0.95f);
            Gizmos.DrawLine(standL, standR);
            Gizmos.DrawWireSphere((standL + standR) * 0.5f, 0.08f);
        }
    }
}
