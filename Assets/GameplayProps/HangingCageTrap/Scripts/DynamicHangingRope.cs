using UnityEngine;

namespace HangingCageTrap
{
    /// <summary>
    /// Simulates the thick 3-strand braided hanging rope tied to the top knot of the cage.
    /// - While hanging: pinned at both the knot and overhead anchor, taut with gentle wind sway.
    /// - When the trap triggers: the overhead end is RELEASED (unpinned) so gravity pulls the
    ///   entire heavy rope naturally down with the cage, draping/coiling across the cage roof
    ///   and onto the ground until it comes to complete rest.
    /// </summary>
    [DisallowMultipleComponent]
    public class DynamicHangingRope : MonoBehaviour
    {
        [Header("Rope Anchor & Geometry")]
        [Tooltip("Local point on the cage where the rope enters the top of the knot.")]
        [SerializeField] private Vector3 knotAttachLocalPos = new Vector3(0f, 1.62f, 0f);

        [Tooltip("Local height of the overhead anchor point relative to the cage's starting position.")]
        [SerializeField] private Vector3 topAnchorLocalOffset = new Vector3(0f, 5.40f, 0f);

        [Tooltip("Material applied to the dynamic braided rope (Mat_HempRope).")]
        [SerializeField] private Material ropeMaterial;

        [SerializeField] private int nodeCount = 36;
        [SerializeField] private float ropeRadius = 0.048f;

        [Header("Natural Gravity Fall Physics")]
        [Tooltip("Subtle horizontal direction the rope naturally folds toward once it piles onto the roof.")]
        [SerializeField] private Vector3 fallDrapeDirection = new Vector3(1f, 0f, 0.2f);

        [Tooltip("Gravity pulling the heavy braided rope downward (automatically synced with HangingCageDropTrap if present).")]
        [SerializeField] private float ropeGravity = 30f;

        [Tooltip("Subtle wind strength ONLY while hanging taut (turns off when fallen).")]
        [SerializeField] private float hangingWindStrength = 0.45f;

        private HangingCageDropTrap _dropTrap;
        private VerletRopeSim _sim;
        private GameObject _ropeVisualObj;
        private MeshFilter _meshFilter;
        private MeshRenderer _meshRenderer;

        private Vector3 _topAnchorWorld;
        private float _tautLength;
        private bool _isReleased;
        private bool _isInitialized;
        private float _groundY = 0f;

        private void Awake()
        {
            InitializeRope();
        }

        private void Start()
        {
            if (!_isInitialized)
                InitializeRope();
        }

        public void InitializeRope()
        {
            if (_isInitialized)
                return;

            _dropTrap = GetComponent<HangingCageDropTrap>();
            if (_dropTrap != null)
                ropeGravity = _dropTrap.DropGravity;

            Transform staticRope = transform.Find("HangingRope");
            if (staticRope != null)
            {
                if (ropeMaterial == null)
                {
                    MeshRenderer sr = staticRope.GetComponent<MeshRenderer>();
                    if (sr != null) ropeMaterial = sr.sharedMaterial;
                }
                staticRope.gameObject.SetActive(false);
            }

            _ropeVisualObj = new GameObject("DynamicHangingRope_Mesh");
            _ropeVisualObj.transform.SetParent(transform.parent, false);
            _ropeVisualObj.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            _ropeVisualObj.transform.localScale = Vector3.one;

            _meshFilter = _ropeVisualObj.AddComponent<MeshFilter>();
            _meshRenderer = _ropeVisualObj.AddComponent<MeshRenderer>();
            if (ropeMaterial != null)
                _meshRenderer.sharedMaterial = ropeMaterial;
            _meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            _meshRenderer.receiveShadows = true;

            _sim = new VerletRopeSim(
                "DynamicHangingRopeMesh",
                nodeCount: nodeCount,
                radius: ropeRadius,
                radialSegments: 10,
                braidStrands: 3,
                braidDepth: 0.17f,
                braidTwistPerMeter: 3.4f,
                uvTilingPerMeter: 2.8f
            );
            _meshFilter.sharedMesh = _sim.Mesh;

            ResetRope();
            _isInitialized = true;
        }

        public void ResetRope()
        {
            if (_sim == null) return;

            _isReleased = false;
            Vector3 knotWorld = transform.TransformPoint(knotAttachLocalPos);
            _topAnchorWorld = transform.TransformPoint(topAnchorLocalOffset);

            _tautLength = Vector3.Distance(knotWorld, _topAnchorWorld);

            Vector3 drapeDir = fallDrapeDirection.sqrMagnitude > 0.001f
                ? fallDrapeDirection.normalized
                : Vector3.right;

            _sim.InitializeLine(knotWorld, _topAnchorWorld, _tautLength * 1.005f, 0.03f, drapeDir);
            _sim.Pinned[0] = true;
            _sim.Pinned[_sim.NodeCount - 1] = true; // anchored overhead while hanging
            _sim.UpdateMesh(_ropeVisualObj.transform);
        }

        public void OnTrapReleased(float groundY)
        {
            _isReleased = true;
            _groundY = groundY;

            if (_sim == null) return;

            // RELEASE THE TOP END with ZERO sideways launch velocity so the rope falls straight down under pure gravity!
            _sim.Pinned[_sim.NodeCount - 1] = false;
            _sim.SetTotalLength(_tautLength);

            // Reset any residual wind velocity so it falls cleanly straight down with the cage;
            // keep only a tiny static geometric curve (applied equally to Pos & PrevPos -> 0 velocity)
            // so when it hits the cage roof it folds/coils naturally instead of balancing straight up.
            Vector3 drapeDir = fallDrapeDirection.sqrMagnitude > 0.001f
                ? fallDrapeDirection.normalized
                : Vector3.right;
            Vector3 perp = Vector3.Cross(Vector3.up, drapeDir);

            for (int i = 1; i < _sim.NodeCount; i++)
            {
                float f = i / (float)(_sim.NodeCount - 1);
                Vector3 tinyStaticCurve = drapeDir * (0.018f * Mathf.Sin(f * Mathf.PI))
                                        + perp * (0.012f * Mathf.Sin(f * Mathf.PI * 2.5f));
                _sim.Pos[i] += tinyStaticCurve;
                _sim.PrevPos[i] = _sim.Pos[i]; // exact zero sideways velocity!
            }
        }

        public void OnTrapLanded(float groundY)
        {
            _groundY = groundY;
        }

        private void LateUpdate()
        {
            if (!_isInitialized || _sim == null)
                return;

            float dt = Mathf.Min(Time.deltaTime, 0.033f);
            if (dt <= 0f) return;

            Vector3 knotWorld = transform.TransformPoint(knotAttachLocalPos);

            // Bottom node always stays tied solidly to RopeKnot on top of the cage
            _sim.Pos[0] = knotWorld;
            _sim.PrevPos[0] = knotWorld;
            _sim.Pinned[0] = true;

            Vector3 wind = Vector3.zero;

            if (!_isReleased)
            {
                // While hanging: top end stays pinned overhead & gentle breeze sways it slightly
                float directDist = Vector3.Distance(knotWorld, _topAnchorWorld);
                _sim.SetTotalLength(directDist * 1.005f);

                _sim.Pos[_sim.NodeCount - 1] = _topAnchorWorld;
                _sim.PrevPos[_sim.NodeCount - 1] = _topAnchorWorld;
                _sim.Pinned[_sim.NodeCount - 1] = true;

                float t = Time.time;
                wind = new Vector3(
                    Mathf.Sin(t * 1.15f) * hangingWindStrength,
                    0f,
                    Mathf.Cos(t * 0.85f + 1.2f) * hangingWindStrength * 0.6f
                );
            }
            else
            {
                // Released: top end is FREE under pure gravity (zero artificial swaying wind!)
                _sim.Pinned[_sim.NodeCount - 1] = false;
            }

            // Exact cage outer collision bounds so the falling rope drapes over the wooden roof & sides cleanly
            Bounds cageBounds = new Bounds(
                transform.TransformPoint(new Vector3(0f, 0.67f, 0f)),
                new Vector3(1.66f, 1.35f, 1.66f)
            );

            // Sync exact gravity with HangingCageDropTrap so rope & cage fall at identical acceleration!
            float activeGravity = _dropTrap != null ? _dropTrap.DropGravity : ropeGravity;

            // Use near-zero air drag (0.9985) while falling so it matches the cage's free-fall speed;
            // once the cage has landed and the rope hits roof/ground, surface friction + slightly higher damping calm it rapidly.
            float stepDamping = !_isReleased
                ? 0.96f
                : ((_dropTrap != null && _dropTrap.HasLanded) ? 0.992f : 0.9985f);

            int subSteps = 3;
            float subDt = dt / subSteps;
            for (int s = 0; s < subSteps; s++)
            {
                _sim.Step(
                    dt: subDt,
                    gravity: new Vector3(0f, -activeGravity, 0f),
                    damping: stepDamping,
                    windAccel: wind,
                    constraintIterations: 18,
                    groundY: _groundY,
                    useBoxObstacle: true,
                    obstacleBounds: cageBounds,
                    stiffnessBend: 0.14f
                );
            }

            _sim.UpdateMesh(_ropeVisualObj.transform);
        }

        private void OnDestroy()
        {
            if (_ropeVisualObj != null)
                Destroy(_ropeVisualObj);
        }
    }
}
