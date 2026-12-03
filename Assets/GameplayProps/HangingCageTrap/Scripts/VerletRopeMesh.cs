using UnityEngine;

namespace HangingCageTrap
{
    /// <summary>
    /// Reusable, zero-GC Verlet physics rope simulator + dynamic 3D braided tubular mesh builder.
    /// Supports pinning start/end nodes, variable rest length (rope payout/slack),
    /// ground + AABB obstacle collision, wind forces, and helical multi-strand visual sculpting.
    /// </summary>
    public class VerletRopeSim
    {
        public readonly int NodeCount;
        public readonly Vector3[] Pos;
        public readonly Vector3[] PrevPos;
        public readonly bool[] Pinned;

        public float SegmentLength;
        public float Radius;
        public int RadialSegments;
        public int BraidStrands;
        public float BraidDepth;
        public float BraidTwistPerMeter;
        public float UvTilingPerMeter;

        // Pre-allocated mesh buffers (zero per-frame GC)
        private readonly Mesh _mesh;
        private readonly Vector3[] _verts;
        private readonly Vector3[] _normals;
        private readonly Vector4[] _tangents;
        private readonly Vector2[] _uvs;
        private readonly int[] _tris;

        public Mesh Mesh => _mesh;

        public VerletRopeSim(
            string meshName,
            int nodeCount,
            float radius,
            int radialSegments = 10,
            int braidStrands = 3,
            float braidDepth = 0.16f,
            float braidTwistPerMeter = 3.2f,
            float uvTilingPerMeter = 2.6f)
        {
            NodeCount = Mathf.Max(3, nodeCount);
            Radius = radius;
            RadialSegments = Mathf.Max(6, radialSegments);
            BraidStrands = braidStrands;
            BraidDepth = braidDepth;
            BraidTwistPerMeter = braidTwistPerMeter;
            UvTilingPerMeter = uvTilingPerMeter;

            Pos = new Vector3[NodeCount];
            PrevPos = new Vector3[NodeCount];
            Pinned = new bool[NodeCount];

            int ringVerts = RadialSegments + 1; // +1 seam vertex for seamless UV wrap
            int totalVerts = NodeCount * ringVerts + 2; // +2 cap centers
            int sideQuads = (NodeCount - 1) * RadialSegments;
            int totalTris = (sideQuads * 2 + RadialSegments * 2) * 3;

            _verts = new Vector3[totalVerts];
            _normals = new Vector3[totalVerts];
            _tangents = new Vector4[totalVerts];
            _uvs = new Vector2[totalVerts];
            _tris = new int[totalTris];

            // Build static triangle index buffer once (Unity left-handed CW outward-facing winding!)
            int ti = 0;
            for (int i = 0; i < NodeCount - 1; i++)
            {
                int rowA = i * ringVerts;
                int rowB = (i + 1) * ringVerts;
                for (int j = 0; j < RadialSegments; j++)
                {
                    int a = rowA + j;
                    int b = rowA + j + 1;
                    int c = rowB + j + 1;
                    int d = rowB + j;

                    _tris[ti++] = a;
                    _tris[ti++] = b;
                    _tris[ti++] = c;

                    _tris[ti++] = a;
                    _tris[ti++] = c;
                    _tris[ti++] = d;
                }
            }

            int capStartIdx = NodeCount * ringVerts;
            int capEndIdx = capStartIdx + 1;
            int lastRow = (NodeCount - 1) * ringVerts;

            for (int j = 0; j < RadialSegments; j++)
            {
                // Start cap (outward along -tangent)
                _tris[ti++] = capStartIdx;
                _tris[ti++] = j + 1;
                _tris[ti++] = j;

                // End cap (outward along +tangent)
                _tris[ti++] = capEndIdx;
                _tris[ti++] = lastRow + j;
                _tris[ti++] = lastRow + j + 1;
            }

            _mesh = new Mesh { name = meshName };
            _mesh.MarkDynamic();
            _mesh.vertices = _verts;
            _mesh.normals = _normals;
            _mesh.tangents = _tangents;
            _mesh.uv = _uvs;
            _mesh.triangles = _tris;
        }

        public void InitializeLine(Vector3 startWorld, Vector3 endWorld, float totalLength = -1f, float initialBow = 0f, Vector3 bowDir = default)
        {
            float dist = Vector3.Distance(startWorld, endWorld);
            float len = totalLength > 0f ? totalLength : dist;
            SegmentLength = len / (NodeCount - 1);

            for (int i = 0; i < NodeCount; i++)
            {
                float f = i / (float)(NodeCount - 1);
                Vector3 p = Vector3.Lerp(startWorld, endWorld, f);
                if (initialBow != 0f)
                {
                    p += bowDir * (Mathf.Sin(f * Mathf.PI) * initialBow);
                }
                Pos[i] = p;
                PrevPos[i] = p;
                Pinned[i] = false;
            }
        }

        public void SetTotalLength(float totalLength)
        {
            SegmentLength = Mathf.Max(0.005f, totalLength / (NodeCount - 1));
        }

        public void AddVelocityImpulse(Vector3 impulse, float startFraction = 0f, float endFraction = 1f)
        {
            for (int i = 0; i < NodeCount; i++)
            {
                if (Pinned[i]) continue;
                float f = i / (float)(NodeCount - 1);
                if (f < startFraction || f > endFraction) continue;
                PrevPos[i] -= impulse;
            }
        }

        public void Step(
            float dt,
            Vector3 gravity,
            float damping,
            Vector3 windAccel,
            int constraintIterations,
            float groundY,
            bool useBoxObstacle = false,
            Bounds obstacleBounds = default,
            float stiffnessBend = 0.08f)
        {
            if (dt <= 0f) return;
            float dtSq = dt * dt;

            // 1. Verlet integration
            for (int i = 0; i < NodeCount; i++)
            {
                if (Pinned[i])
                {
                    PrevPos[i] = Pos[i];
                    continue;
                }

                Vector3 vel = (Pos[i] - PrevPos[i]) * damping;
                // Micro-sleep to stop tiny residual jitter once resting on roof/ground
                if (vel.sqrMagnitude < 1e-8f) vel = Vector3.zero;
                PrevPos[i] = Pos[i];

                // Slight per-node wind turbulence (zero when windAccel is zero)
                float f = i / (float)(NodeCount - 1);
                Vector3 acc = gravity + windAccel * Mathf.Sin(f * Mathf.PI);
                Pos[i] += vel + acc * dtSq;
            }

            // 2. Iterative distance + bending + collision constraints
            float minY = groundY + Radius * 1.05f;
            float bendDist = SegmentLength * 1.92f;

            for (int iter = 0; iter < constraintIterations; iter++)
            {
                // Distance constraints (keep rope inextensible)
                for (int i = 0; i < NodeCount - 1; i++)
                {
                    Vector3 delta = Pos[i + 1] - Pos[i];
                    float d = delta.magnitude;
                    if (d < 1e-6f) continue;

                    float diff = (d - SegmentLength) / d;
                    bool pinA = Pinned[i];
                    bool pinB = Pinned[i + 1];

                    if (pinA && pinB) continue;
                    if (pinA)
                    {
                        Pos[i + 1] -= delta * diff;
                    }
                    else if (pinB)
                    {
                        Pos[i] += delta * diff;
                    }
                    else
                    {
                        Vector3 corr = delta * (diff * 0.5f);
                        Pos[i] += corr;
                        Pos[i + 1] -= corr;
                    }
                }

                // Subtle bending stiffness (heavy thick rope resists sharp kinks!)
                if (stiffnessBend > 0.001f)
                {
                    for (int i = 0; i < NodeCount - 2; i++)
                    {
                        Vector3 delta = Pos[i + 2] - Pos[i];
                        float d = delta.magnitude;
                        if (d < 1e-6f || d >= bendDist) continue;
                        float diff = ((d - bendDist) / d) * stiffnessBend;
                        if (!Pinned[i] && !Pinned[i + 2])
                        {
                            Vector3 corr = delta * (diff * 0.5f);
                            Pos[i] += corr;
                            Pos[i + 2] -= corr;
                        }
                    }
                }

                // Ground + Box obstacle collision
                for (int i = 0; i < NodeCount; i++)
                {
                    if (Pinned[i]) continue;

                    if (Pos[i].y < minY)
                    {
                        Pos[i].y = minY;
                        // Strong floor friction so fallen rope coils and comes to rest naturally on ground
                        Vector3 horizVel = Pos[i] - PrevPos[i];
                        horizVel.y = 0f;
                        PrevPos[i] += horizVel * 0.52f;
                    }

                    if (useBoxObstacle)
                    {
                        PushOutOfBounds(ref Pos[i], ref PrevPos[i], obstacleBounds, Radius * 1.15f);
                    }
                }
            }
        }

        private static void PushOutOfBounds(ref Vector3 p, ref Vector3 prev, Bounds b, float pad)
        {
            Vector3 min = b.min - Vector3.one * pad;
            Vector3 max = b.max + Vector3.one * pad;

            if (p.x > min.x && p.x < max.x &&
                p.y > min.y && p.y < max.y &&
                p.z > min.z && p.z < max.z)
            {
                float dxMin = p.x - min.x;
                float dxMax = max.x - p.x;
                float dyMin = p.y - min.y;
                float dyMax = max.y - p.y;
                float dzMin = p.z - min.z;
                float dzMax = max.z - p.z;

                float best = dyMax;
                int axis = 3; // prefer pushing onto top of roof if close

                if (dxMin < best) { best = dxMin; axis = 0; }
                if (dxMax < best) { best = dxMax; axis = 1; }
                if (dyMin < best) { best = dyMin; axis = 2; }
                if (dzMin < best) { best = dzMin; axis = 4; }
                if (dzMax < best) { best = dzMax; axis = 5; }

                switch (axis)
                {
                    case 0: p.x = min.x; break;
                    case 1: p.x = max.x; break;
                    case 2: p.y = min.y; break;
                    case 3: p.y = max.y; break;
                    case 4: p.z = min.z; break;
                    case 5: p.z = max.z; break;
                }

                // Strong surface friction on cage roof/sides so rope settles calmly without sliding endlessly
                prev = Vector3.Lerp(prev, p, 0.45f);
            }
        }

        /// <summary>
        /// Rebuilds the 3D braided tubular mesh in the local space of `meshOwnerTransform`.
        /// </summary>
        public void UpdateMesh(Transform meshOwnerTransform)
        {
            Matrix4x4 worldToLocal = meshOwnerTransform.worldToLocalMatrix;
            int ringVerts = RadialSegments + 1;

            // Compute initial parallel-transport frame
            Vector3 t0 = (Pos[1] - Pos[0]);
            if (t0.sqrMagnitude < 1e-8f) t0 = Vector3.up;
            else t0.Normalize();

            Vector3 refUp = Mathf.Abs(Vector3.Dot(t0, Vector3.up)) < 0.9f ? Vector3.up : Vector3.right;
            Vector3 nrm = Vector3.Cross(t0, refUp).normalized;
            Vector3 binrm = Vector3.Cross(t0, nrm).normalized;
            Vector3 prevT = t0;

            float accumLen = 0f;

            for (int i = 0; i < NodeCount; i++)
            {
                if (i > 0)
                    accumLen += Vector3.Distance(Pos[i], Pos[i - 1]);

                Vector3 tang;
                if (i == 0) tang = Pos[1] - Pos[0];
                else if (i == NodeCount - 1) tang = Pos[NodeCount - 1] - Pos[NodeCount - 2];
                else tang = Pos[i + 1] - Pos[i - 1];

                if (tang.sqrMagnitude < 1e-8f) tang = prevT;
                else tang.Normalize();

                if (i > 0)
                {
                    Quaternion rot = Quaternion.FromToRotation(prevT, tang);
                    nrm = (rot * nrm).normalized;
                    binrm = Vector3.Cross(tang, nrm).normalized;
                }
                prevT = tang;

                Vector3 localCenter = worldToLocal.MultiplyPoint3x4(Pos[i]);
                Vector3 localN = worldToLocal.MultiplyVector(nrm).normalized;
                Vector3 localB = worldToLocal.MultiplyVector(binrm).normalized;
                Vector3 localT = worldToLocal.MultiplyVector(tang).normalized;

                float vCoord = accumLen * UvTilingPerMeter;
                float twistPhase = accumLen * BraidTwistPerMeter * Mathf.PI * 2f;
                int rowBase = i * ringVerts;

                for (int j = 0; j <= RadialSegments; j++)
                {
                    float uCoord = j / (float)RadialSegments;
                    float angle = uCoord * Mathf.PI * 2f;

                    // Multi-strand helical braid surface sculpting!
                    float braidWave = BraidStrands > 0
                        ? Mathf.Sin(angle * BraidStrands + twistPhase)
                        : 0f;
                    float r = Radius * (1f + BraidDepth * braidWave);

                    float c = Mathf.Cos(angle);
                    float s = Mathf.Sin(angle);
                    Vector3 radialDir = localN * c + localB * s;

                    int vi = rowBase + j;
                    _verts[vi] = localCenter + radialDir * r;

                    // Slightly tilt normal along braid slope for richer lighting on twisted strands
                    Vector3 circumDir = (-localN * s + localB * c);
                    float slope = BraidStrands > 0
                        ? Mathf.Cos(angle * BraidStrands + twistPhase) * BraidDepth * 1.4f
                        : 0f;
                    Vector3 vNorm = (radialDir - circumDir * slope).normalized;

                    _normals[vi] = vNorm;
                    _tangents[vi] = new Vector4(localT.x, localT.y, localT.z, 1f);
                    _uvs[vi] = new Vector2(uCoord, vCoord);
                }
            }

            // Cap centers
            int capStartIdx = NodeCount * ringVerts;
            int capEndIdx = capStartIdx + 1;
            Vector3 startLocal = worldToLocal.MultiplyPoint3x4(Pos[0]);
            Vector3 endLocal = worldToLocal.MultiplyPoint3x4(Pos[NodeCount - 1]);
            Vector3 startDir = worldToLocal.MultiplyVector((Pos[0] - Pos[1]).normalized).normalized;
            Vector3 endDir = worldToLocal.MultiplyVector((Pos[NodeCount - 1] - Pos[NodeCount - 2]).normalized).normalized;

            _verts[capStartIdx] = startLocal;
            _normals[capStartIdx] = startDir;
            _tangents[capStartIdx] = new Vector4(1f, 0f, 0f, 1f);
            _uvs[capStartIdx] = new Vector2(0.5f, 0f);

            _verts[capEndIdx] = endLocal;
            _normals[capEndIdx] = endDir;
            _tangents[capEndIdx] = new Vector4(1f, 0f, 0f, 1f);
            _uvs[capEndIdx] = new Vector2(0.5f, accumLen * UvTilingPerMeter);

            _mesh.vertices = _verts;
            _mesh.normals = _normals;
            _mesh.tangents = _tangents;
            _mesh.uv = _uvs;
            _mesh.RecalculateBounds();
        }
    }
}
