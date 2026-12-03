using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace HangingCageTrap
{
    /// <summary>
    /// Handles releasing and slamming the hanging cage trap straight down onto the ground
    /// so its bottom iron spikes stab into the earth while the attached DynamicHangingRope
    /// pays out slack and bows organically above the knot.
    /// </summary>
    [DisallowMultipleComponent]
    public class HangingCageDropTrap : MonoBehaviour
    {
        [Header("References (Auto-Found if Empty)")]
        [SerializeField] private HangingCageSway swayController;
        [SerializeField] private DynamicHangingRope dynamicRope;

        [Header("Drop Physics")]
        [Tooltip("Brief pause (seconds) between tripwire snap and the cage dropping.")]
        [Range(0f, 0.5f)]
        [SerializeField] private float releaseDelay = 0.06f;

        [Tooltip("Downward gravity acceleration (m/s^2). Higher feels heavier and snappier.")]
        [Range(9.81f, 60f)]
        [SerializeField] private float dropGravity = 30f;

        [Tooltip("Maximum terminal falling speed (m/s).")]
        [Range(5f, 40f)]
        [SerializeField] private float maxFallSpeed = 20f;

        [Tooltip("Layers considered solid ground for the cage bottom rim to slam into.")]
        [SerializeField] private LayerMask groundLayers = ~0;

        [Tooltip("Fallback world Y height if no ground collider is found directly underneath.")]
        [SerializeField] private float fallbackGroundY = 0f;

        [Tooltip("Vertical offset from ground surface to cage bottom rim (0 = rim flush on ground, spikes buried in earth).")]
        [SerializeField] private float landingRimOffset = 0.01f;

        [Header("Impact Feel")]
        [Tooltip("Subtle upward rebound (meters) when the heavy cage slams into the ground.")]
        [Range(0f, 0.12f)]
        [SerializeField] private float impactBounceHeight = 0.035f;

        [Tooltip("Duration of the heavy landing thud/settle in seconds.")]
        [Range(0.05f, 0.5f)]
        [SerializeField] private float impactSettleDuration = 0.16f;

        [Header("Events")]
        public UnityEvent onDropStarted;
        public UnityEvent onTrapLanded;

        public bool IsTriggered { get; private set; }
        public bool HasLanded { get; private set; }
        public float DropGravity => dropGravity;

        private Vector3 _startPosition;
        private Quaternion _startRotation;
        private Coroutine _dropRoutine;

        private void Awake()
        {
            if (swayController == null)
                swayController = GetComponent<HangingCageSway>();

            if (dynamicRope == null)
                dynamicRope = GetComponent<DynamicHangingRope>();

            _startPosition = transform.position;
            _startRotation = transform.rotation;
        }

        [ContextMenu("Test Drop Trap")]
        public void TriggerDrop()
        {
            if (IsTriggered)
                return;

            IsTriggered = true;
            HasLanded = false;
            _dropRoutine = StartCoroutine(DropSequence());
        }

        [ContextMenu("Reset Trap")]
        public void ResetTrap()
        {
            if (_dropRoutine != null)
            {
                StopCoroutine(_dropRoutine);
                _dropRoutine = null;
            }

            IsTriggered = false;
            HasLanded = false;

            transform.SetPositionAndRotation(_startPosition, _startRotation);

            if (swayController != null)
            {
                swayController.CacheRestPose();
                swayController.SetSwinging(true);
            }

            if (dynamicRope != null)
            {
                dynamicRope.ResetRope();
            }
        }

        private IEnumerator DropSequence()
        {
            if (releaseDelay > 0f)
                yield return new WaitForSeconds(releaseDelay);

            // Stop wind pendulum sway
            if (swayController != null)
                swayController.SetSwinging(false);

            float groundY = FindGroundY();
            float targetY = groundY + landingRimOffset;

            // Tell the dynamic braided rope to release slack from the overhead anchor
            if (dynamicRope != null)
                dynamicRope.OnTrapReleased(groundY);

            onDropStarted?.Invoke();

            // Fall straight down under heavy gravity while settling upright
            float speed = 0f;
            Vector3 pos = transform.position;
            Quaternion startRot = transform.rotation;
            Quaternion uprightRot = Quaternion.Euler(0f, startRot.eulerAngles.y, 0f);
            float fallElapsed = 0f;

            while (pos.y > targetY)
            {
                float dt = Time.deltaTime;
                fallElapsed += dt;
                speed = Mathf.Min(speed + dropGravity * dt, maxFallSpeed);
                pos.y -= speed * dt;

                if (pos.y <= targetY)
                    pos.y = targetY;

                float alignT = Mathf.Clamp01(fallElapsed * 8f);
                transform.SetPositionAndRotation(pos, Quaternion.Slerp(startRot, uprightRot, alignT));
                yield return null;
            }

            // Trigger slack rope bow & fire impact event IMMEDIATELY on the exact ground contact frame!
            if (dynamicRope != null)
                dynamicRope.OnTrapLanded(groundY);

            HasLanded = true;
            onTrapLanded?.Invoke();

            // Heavy landing thud micro-bounce & slight impact jolt
            if (impactBounceHeight > 0.001f && impactSettleDuration > 0.01f)
            {
                float elapsed = 0f;
                while (elapsed < impactSettleDuration)
                {
                    elapsed += Time.deltaTime;
                    float u = Mathf.Clamp01(elapsed / impactSettleDuration);
                    float hop = Mathf.Sin(u * Mathf.PI) * impactBounceHeight * (1f - u * 0.4f);
                    float jolt = Mathf.Sin(u * Mathf.PI * 2f) * 1.2f * (1f - u);
                    transform.SetPositionAndRotation(
                        new Vector3(pos.x, targetY + hop, pos.z),
                        uprightRot * Quaternion.Euler(jolt, 0f, -jolt * 0.7f)
                    );
                    yield return null;
                }
            }

            transform.SetPositionAndRotation(new Vector3(pos.x, targetY, pos.z), uprightRot);
            _dropRoutine = null;
        }

        private float FindGroundY()
        {
            Vector3 origin = transform.position + Vector3.up * 0.6f;
            RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 50f, groundLayers, QueryTriggerInteraction.Ignore);
            float highestGround = float.NegativeInfinity;

            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].transform.IsChildOf(transform) || hits[i].transform == transform)
                    continue;

                if (hits[i].point.y > highestGround)
                    highestGround = hits[i].point.y;
            }

            return float.IsNegativeInfinity(highestGround) ? fallbackGroundY : highestGround;
        }
    }
}
