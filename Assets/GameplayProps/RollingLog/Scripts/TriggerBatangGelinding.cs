using UnityEngine;

/// <summary>
/// Kotak trigger event untuk melepaskan BatangGelindingController agar mulai menggelinding menuruni lereng.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(BoxCollider))]
public class TriggerBatangGelinding : MonoBehaviour
{
    [Header("Target Batang Gelinding")]
    public BatangGelindingController batangTarget;
    public bool picuSekaliSaja = true;

    [Header("Visual Gizmo di Scene View")]
    public bool tampilkanGizmoSelalu = true;

    private bool sudahDipicu = false;

    private void Reset()
    {
        BoxCollider col = GetComponent<BoxCollider>();
        col.isTrigger = true;
        col.size = new Vector3(4.0f, 5.0f, 12.0f);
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
        if (picuSekaliSaja && sudahDipicu) return;

        PlayerMovement pm = other.GetComponentInParent<PlayerMovement>();
        if (pm == null) return;

        if (batangTarget == null)
        {
            batangTarget = FindAnyObjectByType<BatangGelindingController>();
        }

        if (batangTarget != null)
        {
            sudahDipicu = true;
            batangTarget.MulaiMenggelinding();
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
        if (col == null) return;

        Matrix4x4 prev = Gizmos.matrix;
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(1.0f, 0.55f, 0.08f, selected ? 0.36f : 0.18f);
        Gizmos.DrawCube(col.center, col.size);
        Gizmos.color = new Color(1.0f, 0.68f, 0.15f, selected ? 1.0f : 0.85f);
        Gizmos.DrawWireCube(col.center, col.size);
        Gizmos.matrix = prev;

        // Garis penghubung dari trigger -> batang -> pohon penahan
        if (batangTarget != null)
        {
            Gizmos.color = new Color(1.0f, 0.72f, 0.15f, 0.85f);
            Gizmos.DrawLine(transform.position + Vector3.up * 1.5f, batangTarget.transform.position);
            if (batangTarget.pohonPenahan != null)
            {
                Gizmos.color = new Color(1.0f, 0.25f, 0.15f, 0.90f);
                Gizmos.DrawLine(batangTarget.transform.position, batangTarget.pohonPenahan.position + Vector3.up * 1.2f);
                Gizmos.DrawWireSphere(batangTarget.pohonPenahan.position + Vector3.up * 1.2f, 1.1f);
            }
        }
    }
}
