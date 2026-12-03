using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Kotak trigger checkpoint respawn universal untuk Map 1, Map 2, dan map selanjutnya.
/// - Tarik Prefab ZonaCheckpoint ke lokasi aman mana saja (misal tepi pantai, sebelum area boss, dll).
/// - Panah biru (+Z lokal) = arah hadap Aru saat respawn.
/// - Saat Aru masuk ke kotak ini, titik respawn aktif langsung tersimpan dan otomatis dipakai oleh:
///   AruRagdollDeath (ditembak Hunter), Map2RiverCurrentManager (tenggelam), dan BridgeDeathManager (jatuh/jebakan).
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(BoxCollider))]
public class ZonaCheckpoint : MonoBehaviour
{
    public static event System.Action<string, string, Vector3, Quaternion> OnCheckpointActivated;

    public static bool AdaCheckpointAktif { get; private set; }
    public static Vector3 PosisiRespawnAktif { get; private set; }
    public static Quaternion RotasiRespawnAktif { get; private set; }
    public static string SceneCheckpointAktif { get; private set; }
    public static string NamaCheckpointAktif { get; private set; }
    public static string CheckpointObjectNameAktif { get; private set; }
    public static int UrutanCheckpointAktif { get; private set; } = int.MinValue;
    private static ZonaCheckpoint CheckpointObjekAktif;

    [Header("Pengaturan Checkpoint Respawn")]
    [Tooltip("Nama penanda checkpoint (untuk memudahkan pengecekan di Inspector/Console).")]
    public string namaCheckpoint = "Checkpoint";

    [Tooltip("Jika aktif, checkpoint dengan urutan lebih kecil tidak akan menimpa checkpoint yang lebih jauh.")]
    public bool hanyaMajuUrutan = false;

    [Tooltip("Nomor urut checkpoint (dipakai jika 'Hanya Maju Urutan' dicentang).")]
    public int urutanCheckpoint = 0;

    [Tooltip("Opsional: titik spawn khusus. Jika kosong, Aru respawn tepat di dasar tengah kotak checkpoint ini.")]
    public Transform titikSpawnKustom;

    [Tooltip("Otomatis tempelkan titik respawn ke permukaan tanah nyata (mengabaikan atap kurungan/peti).")]
    public bool tempelKeTanah = true;

    [Header("Visual Gizmo di Scene View")]
    public bool tampilkanGizmoSelalu = true;

    private BoxCollider boxCol;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticsOnDomainReload()
    {
        ResetCheckpoint();
    }

    public static void ResetCheckpoint()
    {
        AdaCheckpointAktif = false;
        PosisiRespawnAktif = Vector3.zero;
        RotasiRespawnAktif = Quaternion.identity;
        SceneCheckpointAktif = string.Empty;
        NamaCheckpointAktif = string.Empty;
        CheckpointObjectNameAktif = string.Empty;
        UrutanCheckpointAktif = int.MinValue;
        CheckpointObjekAktif = null;
    }

    /// <summary>
    /// Memulihkan status checkpoint aktif dari file Save saat player melakukan Load Game
    /// (tanpa memicu ulang event OnCheckpointActivated).
    /// </summary>
    public static void RestoreSavedCheckpoint(string sceneName, string checkpointName, string checkpointObjectName, Vector3 spawnPos, Quaternion spawnRot, int urutan = int.MinValue, ZonaCheckpoint objek = null)
    {
        AdaCheckpointAktif = true;
        PosisiRespawnAktif = spawnPos;
        RotasiRespawnAktif = spawnRot;
        SceneCheckpointAktif = sceneName ?? string.Empty;
        NamaCheckpointAktif = string.IsNullOrEmpty(checkpointName) ? sceneName : checkpointName;
        CheckpointObjectNameAktif = checkpointObjectName ?? string.Empty;
        UrutanCheckpointAktif = urutan;
        CheckpointObjekAktif = objek;
    }

    /// <summary>
    /// Ambil titik respawn aktif jika ada checkpoint yang sudah tersentuh pada scene yang sama.
    /// </summary>
    public static bool TryGetActiveRespawn(string sceneName, out Vector3 posisi, out Quaternion rotasi)
    {
        if (AdaCheckpointAktif && !string.IsNullOrEmpty(SceneCheckpointAktif) && SceneCheckpointAktif == sceneName)
        {
            posisi = PosisiRespawnAktif;
            rotasi = RotasiRespawnAktif;
            return true;
        }

        posisi = Vector3.zero;
        rotasi = Quaternion.identity;
        return false;
    }

    /// <summary>
    /// Ambil titik respawn dari kotak ZonaCheckpoint pertama di scene aktif (urutan terkecil) jika pemain belum menyentuh checkpoint mana pun.
    /// </summary>
    public static bool TryGetFallbackSpawnInScene(out Vector3 posisi, out Quaternion rotasi)
    {
        ZonaCheckpoint[] all = FindObjectsByType<ZonaCheckpoint>(FindObjectsSortMode.None);
        ZonaCheckpoint best = null;
        for (int i = 0; i < all.Length; i++)
        {
            ZonaCheckpoint z = all[i];
            if (z == null || !z.isActiveAndEnabled) continue;
            if (best == null || z.urutanCheckpoint < best.urutanCheckpoint)
            {
                best = z;
            }
        }

        if (best != null)
        {
            posisi = best.HitungPosisiSpawn();
            rotasi = best.HitungRotasiSpawn();
            return true;
        }

        posisi = Vector3.zero;
        rotasi = Quaternion.identity;
        return false;
    }

    /// <summary>
    /// Satu pintu untuk semua sistem respawn: pakai ZonaCheckpoint yang terakhir disentuh, atau ZonaCheckpoint pertama di scene.
    /// </summary>
    public static bool TryResolveRespawn(string sceneName, out Vector3 posisi, out Quaternion rotasi)
    {
        if (TryGetActiveRespawn(sceneName, out posisi, out rotasi))
        {
            if (CariTinggiTanahAman(posisi, out float safeY))
            {
                posisi.y = safeY + 0.04f;
            }
            return true;
        }

        if (TryGetFallbackSpawnInScene(out posisi, out rotasi))
        {
            if (CariTinggiTanahAman(posisi, out float safeY))
            {
                posisi.y = safeY + 0.04f;
            }
            return true;
        }

        return false;
    }

    /// <summary>
    /// Mencari tinggi tanah aman (mengabaikan Aru, Hunter, peti kayu, dan kurungan agar tidak pernah spawn di atas atap kurungan).
    /// </summary>
    public static bool CariTinggiTanahAman(Vector3 refPos, out float groundY, float tinggiAwalRaycast = 1.4f, float jarakMaks = 8f)
    {
        Vector3 origin = new Vector3(refPos.x, refPos.y + tinggiAwalRaycast, refPos.z);
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, jarakMaks, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        float bestY = float.NegativeInfinity;
        bool found = false;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider c = hits[i].collider;
            if (c == null) continue;
            if (c.GetComponentInParent<PlayerMovement>() != null) continue;
            if (c.GetComponentInParent<HunterController>() != null) continue;
            if (c.GetComponentInParent<WoodenCrateShatter>() != null) continue;
            if (c.GetComponentInParent<CageDoorUnity>() != null) continue;
            if (c.GetComponentInParent<HangingCageDropAndBreak>() != null) continue;

            if (hits[i].point.y > bestY)
            {
                bestY = hits[i].point.y;
                found = true;
            }
        }

        groundY = found ? bestY : refPos.y;
        return found;
    }

    private void Reset()
    {
        BoxCollider col = GetComponent<BoxCollider>();
        col.isTrigger = true;
        col.size = new Vector3(3.5f, 4.0f, 8.0f);
        col.center = new Vector3(0f, 2.0f, 0f);
    }

    private void Awake()
    {
        boxCol = GetComponent<BoxCollider>();
        if (boxCol != null) boxCol.isTrigger = true;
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

        AktifkanCheckpointIni();
    }

    public void AktifkanCheckpointIni()
    {
        string activeScene = SceneManager.GetActiveScene().name;
        if (AdaCheckpointAktif && SceneCheckpointAktif == activeScene && hanyaMajuUrutan && urutanCheckpoint < UrutanCheckpointAktif)
        {
            return;
        }

        Vector3 spawnPos = HitungPosisiSpawn();
        Quaternion spawnRot = HitungRotasiSpawn();

        string prevScene = SceneCheckpointAktif;
        ZonaCheckpoint prevObj = CheckpointObjekAktif;
        string prevObjName = CheckpointObjectNameAktif;
        bool wasActive = AdaCheckpointAktif;

        AdaCheckpointAktif = true;
        PosisiRespawnAktif = spawnPos;
        RotasiRespawnAktif = spawnRot;
        SceneCheckpointAktif = activeScene;
        NamaCheckpointAktif = string.IsNullOrEmpty(namaCheckpoint) ? gameObject.name : namaCheckpoint;
        CheckpointObjectNameAktif = gameObject.name;
        UrutanCheckpointAktif = urutanCheckpoint;
        CheckpointObjekAktif = this;

        bool changed = !wasActive || prevScene != activeScene || prevObj != this || prevObjName != gameObject.name;
        if (changed)
        {
            OnCheckpointActivated?.Invoke(activeScene, NamaCheckpointAktif, spawnPos, spawnRot);
        }
    }

    public Vector3 HitungPosisiSpawn()
    {
        Vector3 pos;
        if (titikSpawnKustom != null)
        {
            pos = titikSpawnKustom.position;
        }
        else
        {
            if (boxCol == null) boxCol = GetComponent<BoxCollider>();
            if (boxCol != null)
            {
                Vector3 localBottom = boxCol.center - new Vector3(0f, boxCol.size.y * 0.5f, 0f);
                pos = transform.TransformPoint(localBottom);
            }
            else
            {
                pos = transform.position;
            }
        }

        if (tempelKeTanah && Application.isPlaying)
        {
            if (CariTinggiTanahAman(pos, out float groundY))
            {
                pos.y = groundY + 0.04f;
            }
        }

        return pos;
    }

    public Quaternion HitungRotasiSpawn()
    {
        Transform src = titikSpawnKustom != null ? titikSpawnKustom : transform;
        Vector3 fwd = src.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.right;
        return Quaternion.LookRotation(fwd.normalized, Vector3.up);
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

        bool isActiveNow = Application.isPlaying && AdaCheckpointAktif
            && SceneCheckpointAktif == SceneManager.GetActiveScene().name
            && NamaCheckpointAktif == (string.IsNullOrEmpty(namaCheckpoint) ? gameObject.name : namaCheckpoint);

        Color fill = isActiveNow
            ? new Color(0.15f, 1.0f, 0.35f, selected ? 0.36f : 0.20f)
            : new Color(0.15f, 0.72f, 1.0f, selected ? 0.34f : 0.16f);
        Color wire = isActiveNow
            ? new Color(0.25f, 1.0f, 0.45f, 0.95f)
            : new Color(0.25f, 0.85f, 1.0f, selected ? 1.0f : 0.75f);

        Matrix4x4 prev = Gizmos.matrix;
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = fill;
        Gizmos.DrawCube(col.center, col.size);
        Gizmos.color = wire;
        Gizmos.DrawWireCube(col.center, col.size);
        Gizmos.matrix = prev;

        // Penanda titik berdiri & arah hadap Aru saat respawn
        Vector3 localBottom = col.center - new Vector3(0f, col.size.y * 0.5f, 0f);
        Vector3 spawnPt = titikSpawnKustom != null ? titikSpawnKustom.position : transform.TransformPoint(localBottom);
        Vector3 fwd = (titikSpawnKustom != null ? titikSpawnKustom.forward : transform.forward);
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.right;
        fwd.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(spawnPt + Vector3.up * 0.12f, 0.22f);
        Vector3 arrowStart = spawnPt + Vector3.up * 0.35f;
        Vector3 arrowTip = arrowStart + fwd * 1.1f;
        Gizmos.DrawLine(arrowStart, arrowTip);
        Gizmos.DrawLine(arrowTip, arrowTip - fwd * 0.25f + right * 0.16f);
        Gizmos.DrawLine(arrowTip, arrowTip - fwd * 0.25f - right * 0.16f);
    }
}
