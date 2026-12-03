using UnityEngine;

namespace HangingCageTrap
{
    /// <summary>
    /// Simulates the ankle-height tripwire rope between the two wooden stakes using real Verlet rope physics.
    /// - Before tripping: continuous taut twisted rope stretched cleanly between the two coiled stakes.
    /// - When tripped: snaps cleanly at the center into two soft, flexible hemp rope ends that whip apart,
    ///   curl organically, collide with the ground & fallen cage, and rest limply on the dirt.
    /// </summary>
    [DisallowMultipleComponent]
    public class DynamicTripwireRope : MonoBehaviour
    {
        [Header("Stake Anchor Points (Local Space)")]
        [SerializeField] private Vector3 frontAnchorLocal = new Vector3(0f, 0.115f, -0.92f);
        [SerializeField] private Vector3 backAnchorLocal = new Vector3(0f, 0.115f, 0.92f);

        [Header("Rope Appearance & Physics")]
        [SerializeField] private Material ropeMaterial;
        [SerializeField] private int nodesPerHalf = 16;
        [SerializeField] private float ropeRadius = 0.017f;
        [Tooltip("Gentle tension recoil when the rope snaps cleanly at the middle.")]
        [SerializeField] private float snapRecoilStrength = 0.028f;
        [SerializeField] private float ropeGravity = 18f;
        [SerializeField] private float groundY = 0f;

        private VerletRopeSim _frontSim;
        private VerletRopeSim _backSim;

        private GameObject _frontObj;
        private GameObject _backObj;

        private bool _isSnapped;
        private bool _isInitialized;
        private Transform _cageObstacle;

        private void Awake()
        {
            InitializeRopes();
        }

        public void SetCageObstacle(Transform cageTransform)
        {
            _cageObstacle = cageTransform;
        }

        public void InitializeRopes()
        {
            if (_isInitialized)
                return;

            // Hide the rigid static FBX rope halves (keep stakes + stake rope coils!)
            Transform oldFront = transform.Find("TripwireLine_Front");
            Transform oldBack = transform.Find("TripwireLine_Back");

            if (oldFront != null)
            {
                if (ropeMaterial == null)
                {
                    MeshRenderer mr = oldFront.GetComponent<MeshRenderer>();
                    if (mr != null) ropeMaterial = mr.sharedMaterial;
                }
                oldFront.gameObject.SetActive(false);
            }
            if (oldBack != null)
                oldBack.gameObject.SetActive(false);

            _frontSim = new VerletRopeSim(
                "TripwireHalf_Front",
                nodeCount: nodesPerHalf,
                radius: ropeRadius,
                radialSegments: 8,
                braidStrands: 2,
                braidDepth: 0.18f,
                braidTwistPerMeter: 6.5f,
                uvTilingPerMeter: 5.0f
            );

            _backSim = new VerletRopeSim(
                "TripwireHalf_Back",
                nodeCount: nodesPerHalf,
                radius: ropeRadius,
                radialSegments: 8,
                braidStrands: 2,
                braidDepth: 0.18f,
                braidTwistPerMeter: 6.5f,
                uvTilingPerMeter: 5.0f
            );

            _frontObj = CreateMeshChild("DynamicTripwire_Front", _frontSim.Mesh);
            _backObj = CreateMeshChild("DynamicTripwire_Back", _backSim.Mesh);

            ResetRope();
            _isInitialized = true;
        }

        private GameObject CreateMeshChild(string objName, Mesh mesh)
        {
            GameObject go = new GameObject(objName);
            go.transform.SetParent(transform, false);
            go.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            MeshFilter mf = go.AddComponent<MeshFilter>();
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mf.sharedMesh = mesh;
            if (ropeMaterial != null)
                mr.sharedMaterial = ropeMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            mr.receiveShadows = true;
            return go;
        }

        public void ResetRope()
        {
            if (_frontSim == null || _backSim == null) return;

            _isSnapped = false;
            Vector3 fStart = transform.TransformPoint(frontAnchorLocal);
            Vector3 bStart = transform.TransformPoint(backAnchorLocal);
            Vector3 mid = (fStart + bStart) * 0.5f + Vector3.down * 0.012f;

            float halfLen = Vector3.Distance(fStart, mid) * 1.003f;

            _frontSim.InitializeLine(fStart, mid, halfLen);
            _frontSim.Pinned[0] = true;
            _frontSim.Pinned[_frontSim.NodeCount - 1] = true; // stitched at center while taut

            _backSim.InitializeLine(bStart, mid, halfLen);
            _backSim.Pinned[0] = true;
            _backSim.Pinned[_backSim.NodeCount - 1] = true; // stitched at center while taut

            _frontSim.UpdateMesh(transform);
            _backSim.UpdateMesh(transform);
        }

        public void Snap(float whipDirection = 1f)
        {
            if (!_isInitialized)
                InitializeRopes();
            if (_isSnapped)
                return;

            _isSnapped = true;

            // Unpin the center ends so both rope halves become free soft Verlet tails!
            _frontSim.Pinned[_frontSim.NodeCount - 1] = false;
            _backSim.Pinned[_backSim.NodeCount - 1] = false;

            // Natural snap in the middle: gentle tension recoil back toward each stake + tiny organic curl as it drops onto the ground
            Vector3 sideAxis = transform.right * (whipDirection >= 0f ? 1f : -1f);

            for (int i = 1; i < _frontSim.NodeCount; i++)
            {
                float f = i / (float)(_frontSim.NodeCount - 1); // 0 at stake -> 1 at broken center tip
                // Natural recoil pulls the snapped tip slightly back toward its own stake (-forward for front, +forward for back)
                float tipWeight = f * f;
                float gentleCurlF = Mathf.Sin(f * Mathf.PI * 1.8f) * 0.28f;
                Vector3 fImp = -transform.forward * (snapRecoilStrength * tipWeight)
                             + sideAxis * (snapRecoilStrength * 0.25f * gentleCurlF)
                             + Vector3.up * (snapRecoilStrength * 0.12f * tipWeight);
                _frontSim.PrevPos[i] -= fImp;

                float gentleCurlB = Mathf.Sin(f * Mathf.PI * 1.9f + 0.8f) * 0.28f;
                Vector3 bImp = transform.forward * (snapRecoilStrength * tipWeight)
                             - sideAxis * (snapRecoilStrength * 0.25f * gentleCurlB)
                             + Vector3.up * (snapRecoilStrength * 0.12f * tipWeight);
                _backSim.PrevPos[i] -= bImp;
            }
        }

        private void LateUpdate()
        {
            if (!_isInitialized || _frontSim == null || _backSim == null)
                return;

            float dt = Mathf.Min(Time.deltaTime, 0.033f);
            if (dt <= 0f) return;

            Vector3 fAnchor = transform.TransformPoint(frontAnchorLocal);
            Vector3 bAnchor = transform.TransformPoint(backAnchorLocal);

            _frontSim.Pos[0] = fAnchor;
            _frontSim.PrevPos[0] = fAnchor;
            _backSim.Pos[0] = bAnchor;
            _backSim.PrevPos[0] = bAnchor;

            if (!_isSnapped)
            {
                // Keep taut rope cleanly stitched at center (follows if stakes are moved in Play Mode)
                Vector3 mid = (fAnchor + bAnchor) * 0.5f + Vector3.down * 0.012f;
                float halfLen = Vector3.Distance(fAnchor, mid) * 1.003f;
                _frontSim.SetTotalLength(halfLen);
                _backSim.SetTotalLength(halfLen);

                _frontSim.Pos[_frontSim.NodeCount - 1] = mid;
                _frontSim.PrevPos[_frontSim.NodeCount - 1] = mid;
                _backSim.Pos[_backSim.NodeCount - 1] = mid;
                _backSim.PrevPos[_backSim.NodeCount - 1] = mid;
            }

            bool hasCage = _cageObstacle != null;
            Bounds cageBounds = default;
            if (hasCage)
            {
                cageBounds = new Bounds(
                    _cageObstacle.TransformPoint(new Vector3(0f, 0.66f, 0f)),
                    new Vector3(1.70f, 1.36f, 1.70f)
                );
            }

            int subSteps = _isSnapped ? 2 : 1;
            float subDt = dt / subSteps;
            float floorY = transform.position.y + groundY;

            for (int s = 0; s < subSteps; s++)
            {
                _frontSim.Step(
                    dt: subDt,
                    gravity: new Vector3(0f, -ropeGravity, 0f),
                    damping: 0.992f,
                    windAccel: Vector3.zero,
                    constraintIterations: 12,
                    groundY: floorY,
                    useBoxObstacle: hasCage,
                    obstacleBounds: cageBounds,
                    stiffnessBend: 0.04f
                );

                _backSim.Step(
                    dt: subDt,
                    gravity: new Vector3(0f, -ropeGravity, 0f),
                    damping: 0.992f,
                    windAccel: Vector3.zero,
                    constraintIterations: 12,
                    groundY: floorY,
                    useBoxObstacle: hasCage,
                    obstacleBounds: cageBounds,
                    stiffnessBend: 0.04f
                );
            }

            _frontSim.UpdateMesh(transform);
            _backSim.UpdateMesh(transform);
        }
    }
}
