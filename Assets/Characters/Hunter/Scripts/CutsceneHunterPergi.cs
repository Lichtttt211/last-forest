using System.Collections;
using UnityEngine;

/// <summary>
/// Kotak trigger cutscene kepergian Hunter (gaya Little Nightmares 2 — TANPA black bar):
/// - Begitu player menyentuh kotak ini, gerak karakter dikunci penuh sampai Hunter selesai mencapai tujuannya.
/// - Kamera bergerak sangat halus (memakai sistem SmoothDamp bawaan CameraMove seperti di jembatan & sungai)
///   mendekat ke player — TIDAK langsung fokus ke musuh, cukup tetap membingkai player dengan suasana sinematik.
/// - Hunter berjalan pergi ke titik tujuan di belakang hutan; begitu Hunter mencapai titik tujuan,
///   Hunter langsung menghilang, kamera kembali mulus, dan player bisa bergerak lagi.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(BoxCollider))]
public class CutsceneHunterPergi : MonoBehaviour
{
    [Header("Referensi Hunter & Tujuan Pergi")]
    [Tooltip("Biarkan kosong untuk otomatis mencari Hunter_Boss di scene.")]
    public HunterController hunterTarget;

    [Tooltip("Titik tujuan Hunter berjalan pergi di belakang hutan. Begitu mencapai titik ini, Hunter langsung menghilang.")]
    public Transform titikTujuanHunter;

    [Tooltip("Dipakai jika Titik Tujuan Hunter kosong (default lurus ke belakang hutan +Z sejauh 36 meter).")]
    public Vector3 offsetTujuanDefault = new Vector3(4f, 0f, 36f);

    [Tooltip("Hanya memicu cutscene satu kali saja.")]
    public bool picuSekaliSaja = true;

    [Header("Gerakan Hunter Saat Pergi")]
    public float kecepatanJalanHunter = 3.0f;

    [Tooltip("Batas waktu pengaman maksimal jika Hunter tertahan (detik).")]
    public float batasWaktuMaksimal = 22f;

    [Header("Kamera Halus Ala Little Nightmares (Mendekat ke Player, Tidak Fokus Langsung ke Musuh)")]
    [Tooltip("Seberapa jauh kamera maju mendekat ke player (+Z, meter).")]
    public float jarakMendekatKePlayerZ = 3.1f;

    [Tooltip("Penyesuaian tinggi kamera saat mendekat ke player (negatif = sedikit lebih rendah/intimate).")]
    public float offsetTinggiKameraY = -0.85f;

    [Tooltip("Geseran samping halus kamera relatif terhadap player (meter).")]
    public float offsetSampingKameraX = -0.35f;

    [Tooltip("FOV halus selama kamera mendekat ke player.")]
    public float fovMendekat = 41f;

    [Tooltip("Kehalusan gerak kamera masuk (makin besar makin lembut, mirip bridge/river SmoothDamp).")]
    public float smoothTimeMasuk = 0.90f;

    [Tooltip("Kehalusan gerak kamera kembali ke normal sesudah Hunter menghilang.")]
    public float smoothTimeKembali = 0.95f;

    [Tooltip("Bobot lirikan sangat halus ke latar (0 = 100% tetap menatap player, 0.10 = sangat tipis saja).")]
    [Range(0f, 0.25f)]
    public float bobotLirikanLatar = 0.08f;

    [Header("Visual Gizmo di Scene View")]
    public bool tampilkanGizmoSelalu = true;

    private bool sudahDipicu = false;
    private bool sedangCutscene = false;

    private void Reset()
    {
        BoxCollider col = GetComponent<BoxCollider>();
        col.isTrigger = true;
        col.size = new Vector3(4.5f, 4.5f, 8.5f);
        col.center = new Vector3(0f, 2.0f, 0f);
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
        if (sedangCutscene) return;
        if (picuSekaliSaja && sudahDipicu) return;

        PlayerMovement pm = other.GetComponentInParent<PlayerMovement>();
        if (pm == null) return;

        AruRagdollDeath rag = pm.GetComponent<AruRagdollDeath>();
        if (rag != null && rag.IsRagdollActive) return;

        StartCoroutine(CutsceneRoutine(pm));
    }

    private IEnumerator CutsceneRoutine(PlayerMovement pm)
    {
        sudahDipicu = true;
        sedangCutscene = true;

        if (hunterTarget == null)
        {
            hunterTarget = FindAnyObjectByType<HunterController>();
        }

        if (hunterTarget == null || !hunterTarget.gameObject.activeInHierarchy)
        {
            sedangCutscene = false;
            yield break;
        }

        // 1. Kunci gerak player penuh sampai Hunter benar-benar mencapai tujuannya
        Animator aruAnim = pm.GetComponent<Animator>();
        bool prevPmEnabled = pm.enabled;
        pm.ForceFallingState(false);
        pm.ResetFluidPhysicsState();
        pm.enabled = false;
        if (aruAnim != null)
        {
            aruAnim.SetBool("isMoving", false);
            aruAnim.SetBool("isFalling", false);
            aruAnim.SetFloat("Speed", 0f);
        }

        // 2. Perintahkan Hunter berhenti menyerang & langsung berjalan pergi ke titik tujuan di belakang hutan
        Vector3 tujuanHunter = titikTujuanHunter != null
            ? titikTujuanHunter.position
            : (hunterTarget.transform.position + offsetTujuanDefault);
        hunterTarget.MulaiCutscenePergi(tujuanHunter, kecepatanJalanHunter);

        // 3. Aktifkan kamera mendekat sangat halus ke player lewat CameraMove (gaya jembatan/sungai Little Nightmares, tanpa black bar!)
        Camera cam = Camera.main;
        CameraMove camMove = cam != null ? cam.GetComponent<CameraMove>() : null;
        if (camMove != null)
        {
            camMove.SetCinematicCloseUp(
                active: true,
                pullInZ: jarakMendekatKePlayerZ,
                heightDeltaY: offsetTinggiKameraY,
                lateralOffsetX: offsetSampingKameraX,
                targetFov: fovMendekat,
                blendSmoothTime: smoothTimeMasuk,
                subtleGlanceTarget: bobotLirikanLatar > 0.001f ? hunterTarget.transform : null,
                subtleGlanceWeight: bobotLirikanLatar,
                maxYawDegrees: 5.5f);
        }

        // 4. Tunggu terus (player TETAP tidak bisa bergerak) SAMPAI Hunter mencapai titik tujuan!
        float elapsed = 0f;
        float maxWait = Mathf.Max(3f, batasWaktuMaksimal);
        while (elapsed < maxWait)
        {
            if (hunterTarget == null || !hunterTarget.gameObject.activeInHierarchy || hunterTarget.SudahSampaiTujuanPergi)
            {
                break;
            }
            elapsed += Time.deltaTime;
            yield return null;
        }

        // 5. Begitu Hunter mencapai titik tujuan -> Hunter langsung menghilang!
        if (hunterTarget != null && hunterTarget.gameObject.activeInHierarchy)
        {
            hunterTarget.gameObject.SetActive(false);
        }

        // 6. Kembalikan kamera secara sangat halus ke mode follow normal & buka kembali kontrol player
        if (camMove != null)
        {
            camMove.SetCinematicCloseUp(active: false, blendSmoothTime: smoothTimeKembali);
        }

        if (pm != null && prevPmEnabled)
        {
            pm.ForceFallingState(false);
            pm.ResetFluidPhysicsState();
            pm.enabled = true;
        }

        sedangCutscene = false;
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
        if (col == null) return;

        Matrix4x4 prev = Gizmos.matrix;
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(0.85f, 0.22f, 0.95f, selected ? 0.36f : 0.18f);
        Gizmos.DrawCube(col.center, col.size);
        Gizmos.color = new Color(0.95f, 0.35f, 1.0f, selected ? 1.0f : 0.80f);
        Gizmos.DrawWireCube(col.center, col.size);
        Gizmos.matrix = prev;

        Vector3 tujuan = titikTujuanHunter != null
            ? titikTujuanHunter.position
            : (hunterTarget != null ? hunterTarget.transform.position + offsetTujuanDefault : transform.position + offsetTujuanDefault);

        Vector3 startRef = hunterTarget != null ? hunterTarget.transform.position : transform.position;
        Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.9f);
        Gizmos.DrawLine(startRef + Vector3.up * 1.5f, tujuan + Vector3.up * 1.5f);
        Gizmos.DrawWireSphere(tujuan + Vector3.up * 1.0f, 0.75f);
    }
}
