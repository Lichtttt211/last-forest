using UnityEngine;

[RequireComponent(typeof(BoxCollider))]
public class ZonaSpawnHunter : MonoBehaviour
{
    [Header("Target Boss Hunter")]
    [Tooltip("Drag objek Hunter_Boss di scene ke sini. Otomatis nonaktif saat mulai dan langsung aktif saat Aru menyentuh zona ini.")]
    public GameObject hunterTarget;

    [Tooltip("Hanya memicu spawn satu kali saja.")]
    public bool aktifkanSekali = true;

    [Tooltip("Otomatis pastikan Aru memiliki ShootableTarget & AruRagdollDeath saat memasuki area Hunter.")]
    public bool pastikanAruBisaDitembak = true;

    private bool sudahSpawn;

    private void Awake()
    {
        BoxCollider box = GetComponent<BoxCollider>();
        if (box != null) box.isTrigger = true;
    }

    private void Start()
    {
        if (hunterTarget != null && !sudahSpawn)
        {
            hunterTarget.SetActive(false);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (sudahSpawn && aktifkanSekali) return;
        if (other == null) return;

        PlayerMovement pm = other.GetComponentInParent<PlayerMovement>();
        if (pm == null) return;

        AktifkanHunterSekarang(pm);
    }

    public void AktifkanHunterSekarang(PlayerMovement pm)
    {
        if (pm != null && pastikanAruBisaDitembak)
        {
            PastikanKomponenTargetAru(pm.gameObject);
        }

        if (hunterTarget != null)
        {
            hunterTarget.SetActive(true);
            HunterController hc = hunterTarget.GetComponent<HunterController>();
            if (hc != null && pm != null)
            {
                hc.playerAru = pm;
            }
        }

        sudahSpawn = true;
    }

    private void PastikanKomponenTargetAru(GameObject aruObj)
    {
        if (aruObj == null) return;

        AruRagdollDeath rag = aruObj.GetComponent<AruRagdollDeath>();
        if (rag == null)
        {
            rag = aruObj.AddComponent<AruRagdollDeath>();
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
        BoxCollider box = GetComponent<BoxCollider>();
        if (box == null) return;

        Matrix4x4 prev = Gizmos.matrix;
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(1f, 0.35f, 0.1f, 0.22f);
        Gizmos.DrawCube(box.center, box.size);
        Gizmos.color = new Color(1f, 0.45f, 0.1f, 0.9f);
        Gizmos.DrawWireCube(box.center, box.size);
        Gizmos.matrix = prev;
    }
}
