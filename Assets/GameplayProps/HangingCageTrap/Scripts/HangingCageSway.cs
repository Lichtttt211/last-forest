using UnityEngine;

namespace HangingCageTrap
{
    /// <summary>
    /// Subtle, weighty pendulum sway driven by gentle wind gusts.
    /// Pivots from the top of the hanging rope so the rope anchor stays fixed
    /// while the heavy cage swings smoothly underneath.
    /// </summary>
    [DisallowMultipleComponent]
    public class HangingCageSway : MonoBehaviour
    {
        [Header("Rope Anchor Pivot")]
        [Tooltip("Local-space offset from this object's origin to the top rope anchor point.")]
        [SerializeField] private Vector3 ropePivotLocalOffset = new Vector3(0f, 5.40f, 0f);

        [Header("Heavy Pendulum Sway (Degrees)")]
        [Tooltip("Maximum subtle side-to-side (Z-axis) tilt in degrees.")]
        [Range(0f, 10f)]
        [SerializeField] private float maxSwayZ = 2.0f;

        [Tooltip("Maximum subtle front-to-back (X-axis) tilt in degrees.")]
        [Range(0f, 10f)]
        [SerializeField] private float maxSwayX = 1.35f;

        [Tooltip("Very slow, subtle rope twist around the vertical Y-axis in degrees.")]
        [Range(0f, 10f)]
        [SerializeField] private float maxTwistY = 1.5f;

        [Header("Weight & Wind Timing")]
        [Tooltip("Natural pendulum frequency (rad/s). Lower values feel heavier (~1.1–1.4 for a ~5m heavy rope).")]
        [Range(0.2f, 3.0f)]
        [SerializeField] private float pendulumFrequency = 1.25f;

        [Tooltip("Speed at which gentle wind gusts swell and fade.")]
        [Range(0.02f, 1.0f)]
        [SerializeField] private float windGustSpeed = 0.16f;

        [Tooltip("Minimum sway multiplier during calm air (0 = completely still, 1 = constant swing).")]
        [Range(0f, 1f)]
        [SerializeField] private float calmFloor = 0.35f;

        [Tooltip("Randomizes start phase so multiple hanging traps don't swing in sync.")]
        [SerializeField] private bool randomizePhase = true;

        private Vector3 _initialPosition;
        private Quaternion _initialRotation;
        private Vector3 _worldPivot;
        private Vector3 _pivotToOriginLocal;

        private float _phaseZ;
        private float _phaseX;
        private float _phaseTwist;
        private float _noiseSeed;

        private bool _isSwinging = true;

        private void Awake()
        {
            CacheRestPose();

            if (randomizePhase)
            {
                _phaseZ = Random.Range(0f, Mathf.PI * 2f);
                _phaseX = Random.Range(0f, Mathf.PI * 2f);
                _phaseTwist = Random.Range(0f, Mathf.PI * 2f);
                _noiseSeed = Random.Range(0f, 100f);
            }
            else
            {
                _phaseX = 1.15f;
                _phaseTwist = 2.3f;
                _noiseSeed = 13.7f;
            }
        }

        /// <summary>
        /// Re-caches the current transform as the neutral hanging rest pose.
        /// Call this if you teleport/reposition the trap at runtime.
        /// </summary>
        public void CacheRestPose()
        {
            _initialPosition = transform.position;
            _initialRotation = transform.rotation;
            _worldPivot = transform.TransformPoint(ropePivotLocalOffset);
            _pivotToOriginLocal = -Vector3.Scale(ropePivotLocalOffset, transform.lossyScale);
        }

        /// <summary>
        /// Enable or disable the wind sway (e.g. set false when the trap drops).
        /// </summary>
        public void SetSwinging(bool active)
        {
            _isSwinging = active;
        }

        private void Update()
        {
            if (!_isSwinging)
                return;

            float t = Time.time;

            // Smooth organic wind envelope using Perlin noise (ebbs & swells slowly)
            float gustZ = Mathf.Lerp(calmFloor, 1f, Mathf.PerlinNoise(_noiseSeed, t * windGustSpeed));
            float gustX = Mathf.Lerp(calmFloor, 1f, Mathf.PerlinNoise(_noiseSeed + 31.4f, t * windGustSpeed * 0.85f));

            // Heavy damped-feeling primary pendulum waves + tiny secondary harmonic for realism
            float angleZ = (Mathf.Sin(t * pendulumFrequency + _phaseZ) * 0.82f
                          + Mathf.Sin(t * pendulumFrequency * 0.47f + _phaseZ * 1.7f) * 0.18f)
                          * maxSwayZ * gustZ;

            float angleX = (Mathf.Sin(t * pendulumFrequency * 0.91f + _phaseX) * 0.80f
                          + Mathf.Sin(t * pendulumFrequency * 0.41f + _phaseX * 1.3f) * 0.20f)
                          * maxSwayX * gustX;

            // Very slow, weighty rope twist
            float angleY = Mathf.Sin(t * pendulumFrequency * 0.32f + _phaseTwist) * maxTwistY;

            // Apply rotation around the fixed top rope anchor point
            Quaternion swayDelta = Quaternion.Euler(angleX, angleY, angleZ);
            Quaternion targetRot = _initialRotation * swayDelta;

            Vector3 targetPos = _worldPivot + targetRot * _pivotToOriginLocal;
            transform.SetPositionAndRotation(targetPos, targetRot);
        }

        private void OnDrawGizmosSelected()
        {
            Vector3 pivot = Application.isPlaying
                ? _worldPivot
                : transform.TransformPoint(ropePivotLocalOffset);

            Gizmos.color = new Color(1f, 0.78f, 0.2f, 0.95f);
            Gizmos.DrawWireSphere(pivot, 0.12f);
            Gizmos.DrawLine(pivot, transform.position);
        }
    }
}
