using UnityEngine;
using UnityEngine.Events;

namespace HangingCageTrap
{
    /// <summary>
    /// Tripwire trigger stretched between two low wooden stakes.
    /// Triggers when a player, CharacterController, or Rigidbody touches/crosses the rope,
    /// snapping the Verlet tripwire rope in two and dropping the linked HangingCageDropTrap.
    /// </summary>
    [DisallowMultipleComponent]
    public class TripwireTrigger : MonoBehaviour
    {
        [Header("Linked Trap")]
        [Tooltip("The HangingCageDropTrap that will fall when this tripwire is tripped.")]
        [SerializeField] private HangingCageDropTrap targetTrap;

        [Header("Dynamic Rope Physics (Auto-Found if Empty)")]
        [SerializeField] private DynamicTripwireRope dynamicRope;

        [Header("Trigger Detection")]
        [Tooltip("If true, only objects with Required Tag can trip the wire. If false, any Player, CharacterController, or Rigidbody can trip it.")]
        [SerializeField] private bool requireSpecificTag = false;

        [SerializeField] private string requiredTag = "Player";

        [Tooltip("Layers allowed to trip the wire.")]
        [SerializeField] private LayerMask triggerLayers = ~0;

        [Header("Events")]
        public UnityEvent onTripwireSnapped;

        public bool IsTripped { get; private set; }

        private void Awake()
        {
            if (dynamicRope == null)
                dynamicRope = GetComponent<DynamicTripwireRope>();

            if (targetTrap == null)
            {
                targetTrap = GetComponentInParent<HangingCageDropTrap>();
                if (targetTrap == null && transform.parent != null)
                    targetTrap = transform.parent.GetComponentInChildren<HangingCageDropTrap>();
                if (targetTrap == null)
                    targetTrap = FindAnyObjectByType<HangingCageDropTrap>();
            }

            if (dynamicRope != null && targetTrap != null)
                dynamicRope.SetCageObstacle(targetTrap.transform);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (IsTripped || other == null)
                return;

            // Ignore self and the linked cage's own colliders
            if (other.transform.IsChildOf(transform) || other.transform == transform)
                return;
            if (targetTrap != null && (other.transform.IsChildOf(targetTrap.transform) || other.transform == targetTrap.transform))
                return;

            // Layer filter
            if ((triggerLayers.value & (1 << other.gameObject.layer)) == 0)
                return;

            if (requireSpecificTag)
            {
                if (!other.CompareTag(requiredTag))
                    return;
            }
            else
            {
                // Ignore static floor/walls; trigger on Player tag, CharacterController, or Rigidbody
                bool isDynamicOrPlayer =
                    (!string.IsNullOrEmpty(requiredTag) && other.CompareTag(requiredTag)) ||
                    other.attachedRigidbody != null ||
                    other.GetComponent<CharacterController>() != null ||
                    other.GetComponentInParent<CharacterController>() != null;

                if (!isDynamicOrPlayer)
                    return;
            }

            Vector3 localHit = transform.InverseTransformPoint(other.transform.position);
            float whipDir = localHit.x >= 0f ? -1f : 1f;
            Trip(whipDir);

            // Buat Aru kesandung ke depan (ke arah melintasi tali) & kunci kontrol selama kesandung
            PlayerMovement pm = other.GetComponent<PlayerMovement>() ?? other.GetComponentInParent<PlayerMovement>();
            if (pm != null)
            {
                Vector3 crossDir = transform.position - other.transform.position;
                crossDir.y = 0f;
                if (crossDir.sqrMagnitude < 0.01f) crossDir = pm.transform.forward;
                pm.TriggerStumble(crossDir);
            }
        }

        [ContextMenu("Test Trip Wire")]
        public void TestTripWire()
        {
            Trip(1f);
        }

        public void Trip(float whipDirection = 1f)
        {
            if (IsTripped)
                return;

            IsTripped = true;

            if (dynamicRope != null)
            {
                if (targetTrap != null)
                    dynamicRope.SetCageObstacle(targetTrap.transform);
                dynamicRope.Snap(whipDirection);
            }

            onTripwireSnapped?.Invoke();

            if (targetTrap != null)
                targetTrap.TriggerDrop();
        }

        [ContextMenu("Reset Tripwire & Trap")]
        public void ResetTripwire()
        {
            IsTripped = false;

            if (dynamicRope != null)
                dynamicRope.ResetRope();

            if (targetTrap != null)
                targetTrap.ResetTrap();
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = IsTripped ? new Color(0.5f, 0.5f, 0.5f, 0.4f) : new Color(1f, 0.25f, 0.2f, 0.85f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(new Vector3(0f, 0.14f, 0f), new Vector3(0.20f, 0.24f, 1.84f));
        }
    }
}
