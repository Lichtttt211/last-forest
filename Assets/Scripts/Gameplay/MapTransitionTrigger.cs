using UnityEngine;

/// <summary>
/// Trigger di ujung Map 1 untuk memasuki Map 2 dengan transisi layar menghitam seperti animasi mati Map 1.
/// Mendeteksi lewat OnTriggerEnter maupun cek bounds CharacterController agar 100% responsif.
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class MapTransitionTrigger : MonoBehaviour
{
    [Header("Tujuan Scene & Titik Spawn")]
    public string targetSceneName = "Map2_Showcase";
    public string spawnPointObjectName = "Map2_SpawnPoint";
    public Vector3 fallbackSpawnPos = new Vector3(-126f, 22.0f, 5.4f);
    public Vector3 fallbackSpawnEuler = new Vector3(0f, 90f, 0f);

    [Header("Durasi Transisi (Sama Gaya Animasi Mati Map 1)")]
    public float fadeOutDuration = 1.45f;
    public float blackHoldDuration = 0.35f;
    public float fadeInDuration = 1.15f;
    public Material irisMaterial;

    [Header("Referensi Player (Otomatis Dicari Jika Kosong)")]
    public Transform playerTransform;
    public Camera mainCamera;
    public PathMoonlightFollow playerMoonlight;

    private BoxCollider triggerBox;
    private bool triggered;

    private void Awake()
    {
        triggerBox = GetComponent<BoxCollider>();
        if (triggerBox != null) triggerBox.isTrigger = true;
    }

    private void Start()
    {
        if (playerTransform == null)
        {
            PlayerMovement pm = FindFirstObjectByType<PlayerMovement>();
            if (pm != null) playerTransform = pm.transform;
        }
        if (mainCamera == null) mainCamera = Camera.main;
        if (playerMoonlight == null) playerMoonlight = FindFirstObjectByType<PathMoonlightFollow>();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (triggered) return;
        if (IsPlayerCollider(other))
        {
            BeginTransition();
        }
    }

    private void Update()
    {
        if (triggered || triggerBox == null || playerTransform == null) return;
        if (triggerBox.bounds.Contains(playerTransform.position + Vector3.up * 0.5f))
        {
            BeginTransition();
        }
    }

    private bool IsPlayerCollider(Collider other)
    {
        if (other == null) return false;
        if (other.CompareTag("Player")) return true;
        if (other.GetComponent<PlayerMovement>() != null) return true;
        if (playerTransform != null && (other.transform == playerTransform || other.transform.IsChildOf(playerTransform))) return true;
        return false;
    }

    private void BeginTransition()
    {
        if (triggered) return;
        triggered = true;

        MapTransitionManager manager = MapTransitionManager.GetOrCreate(irisMaterial);
        manager.StartMapTransition(
            targetSceneName,
            spawnPointObjectName,
            fallbackSpawnPos,
            fallbackSpawnEuler,
            playerTransform,
            mainCamera,
            playerMoonlight,
            fadeOutDuration,
            blackHoldDuration,
            fadeInDuration,
            irisMaterial);
    }

    private void OnDrawGizmosSelected()
    {
        BoxCollider box = triggerBox != null ? triggerBox : GetComponent<BoxCollider>();
        if (box == null) return;
        Gizmos.color = new Color(0.15f, 0.85f, 1f, 0.30f);
        Gizmos.DrawCube(box.bounds.center, box.bounds.size);
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireCube(box.bounds.center, box.bounds.size);
    }
}
