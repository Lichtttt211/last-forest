using UnityEngine;

namespace Map2Environment
{
    /// <summary>
    /// Simulasi Heightfield Air 2D Real-Time (Matthias Müller / GDC 2008 Column Heightfield + Semi-Lagrangian River Advection).
    /// - Grid 128x64 mencakup seluruh area sungai yang dapat dijelajahi player di Map 2.
    /// - Two-way coupling:
    ///   1) Character -> Water: langkah kaki, tubuh yang menerjang air, dan gerakan tenggelam mendorong kolom air
    ///      membentuk riak, V-wake, dan buih yang hanyut mengikuti arah arus sungai.
    ///   2) Water -> Character: menyediakan query zero-latency di CPU untuk tinggi permukaan air h(x,z),
    ///      normal gelombang, vektor arus sungai, dan profil kedalaman dasar sungai (dangkal di tepi -> dalam di tengah).
    /// - Mengunggah peta heightfield + slope normal + foam ke shader Map2RiverWater secara global.
    /// </summary>
    public class Map2WaterHeightfieldSim : MonoBehaviour
    {
        public static Map2WaterHeightfieldSim Instance { get; private set; }

        [Header("Domain Grid Sungai (World XZ)")]
        public int gridWidth = 128;
        public int gridHeight = 64;
        public float minX = -14f;
        public float maxX = 48f;
        public float minZ = -10f;
        public float maxZ = 14f;
        public float baseWaterY = 0.04f;

        [Header("Parameter Fisika Persamaan Gelombang (CFL-Safe)")]
        [Tooltip("Kecepatan rambat gelombang riak di grid (m/s)")]
        public float waveSpeed = 3.6f;
        [Tooltip("Redaman energi gelombang tiap detik (rendah agar riak menjalar jauh melingkar)")]
        public float waveDamping = 0.42f;
        [Tooltip("Kekuatan adveksi riak terbawa arus sungai")]
        public float advectionStrength = 0.45f;
        [Tooltip("Arah arus sungai utama sesuai Map2_River_FlowMap (-Z, sedikit -X)")]
        public Vector2 riverFlowDir = new Vector2(-0.16f, -0.987f);
        [Tooltip("Kecepatan arus maksimum di tengah sungai (m/s)")]
        public float maxFlowSpeed = 1.65f;

        [Header("Profil Kedalaman Sungai (Tepi Dangkal -> Tengah Dalam)")]
        public float westShoreX = -12.0f;
        public float westDeepStartX = -5.0f;
        public float eastDeepEndX = 41.5f;
        public float eastShoreX = 48.0f;
        [Tooltip("Kedalaman dasar sungai virtual di tengah sungai untuk fisika tenggelam (meter di bawah permukaan air)")]
        public float deepRiverbedDepth = 3.2f;

        [Header("Visual Output Ke Map2RiverWater.shader")]
        public float maxDisplacementMeters = 0.10f;
        public float foamDecayRate = 1.65f;

        private static readonly int PropHeightfieldTex = Shader.PropertyToID("_Map2HeightfieldTex");
        private static readonly int PropHeightfieldBounds = Shader.PropertyToID("_Map2HeightfieldBounds");
        private static readonly int PropHeightfieldActive = Shader.PropertyToID("_Map2HeightfieldActive");

        private float[] heightField;
        private float[] velocityField;
        private float[] tempHeight;
        private float[] tempVelocity;
        private float[] foamField;
        private float[] tempFoam;
        private Color32[] gpuPixels;
        private Texture2D heightfieldTex;

        private float cellSizeX;
        private float cellSizeZ;
        private float simAccumulator;
        private bool isInitialized;

        private void Awake()
        {
            Instance = this;
            InitializeGrid();
        }

        private void OnEnable()
        {
            Instance = this;
            if (!isInitialized) InitializeGrid();
            PushShaderGlobals();
        }

        private void OnDisable()
        {
            Shader.SetGlobalFloat(PropHeightfieldActive, 0f);
        }

        private void OnDestroy()
        {
            Shader.SetGlobalFloat(PropHeightfieldActive, 0f);
            if (heightfieldTex != null)
            {
                Destroy(heightfieldTex);
                heightfieldTex = null;
            }
            if (Instance == this) Instance = null;
        }

        private void InitializeGrid()
        {
            gridWidth = Mathf.Clamp(gridWidth, 32, 256);
            gridHeight = Mathf.Clamp(gridHeight, 32, 256);

            int count = gridWidth * gridHeight;
            heightField = new float[count];
            velocityField = new float[count];
            tempHeight = new float[count];
            tempVelocity = new float[count];
            foamField = new float[count];
            tempFoam = new float[count];
            gpuPixels = new Color32[count];

            cellSizeX = (maxX - minX) / (gridWidth - 1);
            cellSizeZ = (maxZ - minZ) / (gridHeight - 1);

            if (heightfieldTex == null)
            {
                heightfieldTex = new Texture2D(gridWidth, gridHeight, TextureFormat.RGBA32, false, true);
                heightfieldTex.name = "Map2_RuntimeHeightfield";
                heightfieldTex.wrapMode = TextureWrapMode.Clamp;
                heightfieldTex.filterMode = FilterMode.Bilinear;
            }

            // Neutral initial state (R=128 height=0, G=128 dHx=0, B=128 dHz=0, A=0 foam=0)
            Color32 neutral = new Color32(128, 128, 128, 0);
            for (int i = 0; i < count; i++) gpuPixels[i] = neutral;
            heightfieldTex.SetPixels32(gpuPixels);
            heightfieldTex.Apply(false, false);

            isInitialized = true;
            PushShaderGlobals();
        }

        private void PushShaderGlobals()
        {
            if (!isInitialized || heightfieldTex == null) return;
            Shader.SetGlobalTexture(PropHeightfieldTex, heightfieldTex);
            Shader.SetGlobalVector(PropHeightfieldBounds, new Vector4(
                minX,
                minZ,
                1f / Mathf.Max(0.01f, maxX - minX),
                1f / Mathf.Max(0.01f, maxZ - minZ)));
            Shader.SetGlobalFloat(PropHeightfieldActive, 1f);
        }

        private void Update()
        {
            if (!isInitialized) InitializeGrid();

            // Fixed-step heightfield integration (60 Hz) agar kondisi CFL selalu stabil 100%
            const float fixedStep = 1f / 60f;
            simAccumulator = Mathf.Min(simAccumulator + Time.deltaTime, fixedStep * 3f);

            bool stepped = false;
            while (simAccumulator >= fixedStep)
            {
                StepSimulation(fixedStep);
                simAccumulator -= fixedStep;
                stepped = true;
            }

            if (stepped)
            {
                UploadToGPU();
            }
        }

        private void StepSimulation(float dt)
        {
            int w = gridWidth;
            int h = gridHeight;

            // 1. Semi-Lagrangian advection: riak dan buih terbawa arus sungai ke hilir
            Vector2 flowN = riverFlowDir.sqrMagnitude > 0.0001f ? riverFlowDir.normalized : new Vector2(0f, -1f);
            float advectCellsX = (flowN.x * maxFlowSpeed * advectionStrength * dt) / cellSizeX;
            float advectCellsZ = (flowN.y * maxFlowSpeed * advectionStrength * dt) / cellSizeZ;

            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    // Arus lebih lemah di tepian dangkal, penuh di tengah sungai
                    float worldX = minX + x * cellSizeX;
                    float flowWeight = EvaluateFlowFactor(worldX);
                    float srcX = x - advectCellsX * flowWeight;
                    float srcY = y - advectCellsZ * flowWeight;

                    int idx = row + x;
                    tempHeight[idx] = SampleBilinear(heightField, srcX, srcY);
                    tempVelocity[idx] = SampleBilinear(velocityField, srcX, srcY);
                    tempFoam[idx] = Mathf.Max(0f, SampleBilinear(foamField, srcX, srcY) - foamDecayRate * dt);
                }
            }

            // 2. Matthias Müller Column Heightfield Wave Equation (d2h/dt2 = c^2 * Laplacian(h) - damping * v)
            float invDx2 = 1f / (cellSizeX * cellSizeX);
            float invDz2 = 1f / (cellSizeZ * cellSizeZ);
            // CFL stability clamp: c^2 * dt^2 * (1/dx^2 + 1/dz^2) <= 0.45
            float maxC2 = 0.42f / (dt * dt * (invDx2 + invDz2));
            float c2 = Mathf.Min(waveSpeed * waveSpeed, maxC2);
            float damp = Mathf.Exp(-waveDamping * dt);

            for (int y = 1; y < h - 1; y++)
            {
                int row = y * w;
                for (int x = 1; x < w - 1; x++)
                {
                    int idx = row + x;
                    float hc = tempHeight[idx];
                    float laplacian =
                        (tempHeight[idx - 1] + tempHeight[idx + 1] - 2f * hc) * invDx2 +
                        (tempHeight[idx - w] + tempHeight[idx + w] - 2f * hc) * invDz2;

                    float v = (tempVelocity[idx] + c2 * laplacian * dt) * damp;
                    float nh = Mathf.Clamp(hc + v * dt, -maxDisplacementMeters, maxDisplacementMeters);

                    heightField[idx] = nh;
                    velocityField[idx] = v;

                    // Hanya gelombang tumbukan berenergi tinggi yang memicu buih tipis (jalan biasa = 0 buih!)
                    float extraFoam = (Mathf.Abs(v) > 1.35f) ? Mathf.Clamp01((Mathf.Abs(v) - 1.35f) * 0.25f) * dt : 0f;
                    foamField[idx] = Mathf.Clamp01(tempFoam[idx] + extraFoam);
                }
            }

            // Absorbing open boundaries (redam di pinggir grid agar tidak memantul keras)
            for (int x = 0; x < w; x++)
            {
                heightField[x] = 0f;
                velocityField[x] = 0f;
                foamField[x] = 0f;
                int top = (h - 1) * w + x;
                heightField[top] = 0f;
                velocityField[top] = 0f;
                foamField[top] = 0f;
            }
            for (int y = 0; y < h; y++)
            {
                int left = y * w;
                heightField[left] = 0f;
                velocityField[left] = 0f;
                foamField[left] = 0f;
                int right = y * w + (w - 1);
                heightField[right] = 0f;
                velocityField[right] = 0f;
                foamField[right] = 0f;
            }
        }

        private float SampleBilinear(float[] field, float fx, float fy)
        {
            if (fx < 0f || fy < 0f || fx >= gridWidth - 1 || fy >= gridHeight - 1)
                return 0f;

            int x0 = (int)fx;
            int y0 = (int)fy;
            float tx = fx - x0;
            float ty = fy - y0;

            int row0 = y0 * gridWidth + x0;
            int row1 = row0 + gridWidth;

            float a = field[row0] + (field[row0 + 1] - field[row0]) * tx;
            float b = field[row1] + (field[row1 + 1] - field[row1]) * tx;
            return a + (b - a) * ty;
        }

        private void UploadToGPU()
        {
            int w = gridWidth;
            int h = gridHeight;
            float invMaxH = 1f / Mathf.Max(0.01f, maxDisplacementMeters);
            float inv2Dx = 0.5f / cellSizeX;
            float inv2Dz = 0.5f / cellSizeZ;

            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                int yPrev = y > 0 ? y - 1 : 0;
                int yNext = y < h - 1 ? y + 1 : h - 1;

                for (int x = 0; x < w; x++)
                {
                    int idx = row + x;
                    int xPrev = x > 0 ? x - 1 : 0;
                    int xNext = x < w - 1 ? x + 1 : w - 1;

                    float hc = heightField[idx];
                    float dhdx = (heightField[row + xNext] - heightField[row + xPrev]) * inv2Dx;
                    float dhdz = (heightField[yNext * w + x] - heightField[yPrev * w + x]) * inv2Dz;

                    byte r = (byte)Mathf.Clamp(Mathf.RoundToInt((hc * invMaxH * 0.5f + 0.5f) * 255f), 0, 255);
                    byte g = (byte)Mathf.Clamp(Mathf.RoundToInt((Mathf.Clamp(dhdx * 2.4f, -1f, 1f) * 0.5f + 0.5f) * 255f), 0, 255);
                    byte b = (byte)Mathf.Clamp(Mathf.RoundToInt((Mathf.Clamp(dhdz * 2.4f, -1f, 1f) * 0.5f + 0.5f) * 255f), 0, 255);
                    byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(foamField[idx]) * 255f), 0, 255);

                    gpuPixels[idx] = new Color32(r, g, b, a);
                }
            }

            heightfieldTex.SetPixels32(gpuPixels);
            heightfieldTex.Apply(false, false);
            PushShaderGlobals();
        }

        // ==================== TWO-WAY COUPLING API ====================

        /// <summary>
        /// Menyuntikkan impuls kawah + cincin puncak (Mexican-hat) saat karakter jatuh/loncat masuk air
        /// sehingga menghasilkan gelombang konsentris yang menjalar jauh melingkar di permukaan sungai!
        /// </summary>
        public void InjectSplashRing(Vector3 worldPos, float impactPower01)
        {
            if (!isInitialized) return;
            float p = Mathf.Clamp(impactPower01, 0.15f, 1.25f);
            float outerR = Mathf.Lerp(1.1f, 2.2f, Mathf.Clamp01(p));
            float innerR = outerR * 0.48f;

            float cx = (worldPos.x - minX) / cellSizeX;
            float cz = (worldPos.z - minZ) / cellSizeZ;
            int radX = Mathf.CeilToInt(outerR / cellSizeX);
            int radZ = Mathf.CeilToInt(outerR / cellSizeZ);

            int xMin = Mathf.Max(1, Mathf.FloorToInt(cx) - radX);
            int xMax = Mathf.Min(gridWidth - 2, Mathf.CeilToInt(cx) + radX);
            int zMin = Mathf.Max(1, Mathf.FloorToInt(cz) - radZ);
            int zMax = Mathf.Min(gridHeight - 2, Mathf.CeilToInt(cz) + radZ);

            for (int z = zMin; z <= zMax; z++)
            {
                float dz = (minZ + z * cellSizeZ) - worldPos.z;
                int row = z * gridWidth;
                for (int x = xMin; x <= xMax; x++)
                {
                    float dx = (minX + x * cellSizeX) - worldPos.x;
                    float dist = Mathf.Sqrt(dx * dx + dz * dz);
                    if (dist > outerR) continue;

                    int idx = row + x;
                    if (dist < innerR)
                    {
                        float t = 1f - dist / innerR;
                        float w = t * t;
                        heightField[idx] = Mathf.Clamp(heightField[idx] - 0.065f * p * w, -maxDisplacementMeters, maxDisplacementMeters);
                        velocityField[idx] = Mathf.Clamp(velocityField[idx] - 1.65f * p * w, -3.0f, 3.0f);
                        foamField[idx] = Mathf.Clamp01(foamField[idx] + 0.35f * p * w);
                    }
                    else
                    {
                        float ringT = (dist - innerR) / Mathf.Max(0.01f, outerR - innerR);
                        float ringBell = Mathf.Sin(ringT * Mathf.PI);
                        heightField[idx] = Mathf.Clamp(heightField[idx] + 0.048f * p * ringBell, -maxDisplacementMeters, maxDisplacementMeters);
                        velocityField[idx] = Mathf.Clamp(velocityField[idx] + 1.25f * p * ringBell, -3.0f, 3.0f);
                    }
                }
            }
        }

        /// <summary>
        /// Menyuntikkan impuls gangguan air (riak/gelombang/buih) dari tubuh atau kaki karakter ke grid heightfield.
        /// </summary>
        public void InjectDisturbance(Vector3 worldPos, float radiusMeters, float velocityImpulse, float foamAmount)
        {
            if (!isInitialized) return;

            float cx = (worldPos.x - minX) / cellSizeX;
            float cz = (worldPos.z - minZ) / cellSizeZ;
            int radX = Mathf.CeilToInt(radiusMeters / cellSizeX);
            int radZ = Mathf.CeilToInt(radiusMeters / cellSizeZ);

            int xMin = Mathf.Max(1, Mathf.FloorToInt(cx) - radX);
            int xMax = Mathf.Min(gridWidth - 2, Mathf.CeilToInt(cx) + radX);
            int zMin = Mathf.Max(1, Mathf.FloorToInt(cz) - radZ);
            int zMax = Mathf.Min(gridHeight - 2, Mathf.CeilToInt(cz) + radZ);
            float invR2 = 1f / Mathf.Max(0.01f, radiusMeters * radiusMeters);

            for (int z = zMin; z <= zMax; z++)
            {
                float dz = (minZ + z * cellSizeZ) - worldPos.z;
                int row = z * gridWidth;
                for (int x = xMin; x <= xMax; x++)
                {
                    float dx = (minX + x * cellSizeX) - worldPos.x;
                    float dist2 = dx * dx + dz * dz;
                    if (dist2 > radiusMeters * radiusMeters) continue;

                    float falloff = 1f - dist2 * invR2;
                    float w = falloff * falloff;
                    int idx = row + x;
                    velocityField[idx] = Mathf.Clamp(velocityField[idx] + velocityImpulse * w, -3.5f, 3.5f);
                    foamField[idx] = Mathf.Clamp01(foamField[idx] + foamAmount * w);
                }
            }
        }

        /// <summary>
        /// Menghasilkan V-wake realistis: mendorong air ke depan sedikit naik dan meninggalkan cekungan di belakang tubuh.
        /// </summary>
        public void InjectBodyWake(Vector3 worldPos, Vector3 worldVelocity, float bodyRadius, float submerged01)
        {
            if (!isInitialized || submerged01 <= 0.02f) return;

            float speed = new Vector2(worldVelocity.x, worldVelocity.z).magnitude;
            if (speed < 0.22f) return;

            // Skala energi kinetik (E_k ~ v^2): jalan pelan hanya membuat riak permukaan halus (0 buih!)
            float kinetic = Mathf.Clamp01((speed * speed) / 28.0f) * Mathf.Clamp01(submerged01 * 1.4f);
            Vector3 dir = new Vector3(worldVelocity.x, 0f, worldVelocity.z).normalized;

            InjectDisturbance(worldPos + dir * (bodyRadius * 0.45f), bodyRadius * 1.05f, +0.38f * kinetic, 0f);
            InjectDisturbance(worldPos - dir * (bodyRadius * 0.45f), bodyRadius * 1.15f, -0.45f * kinetic, 0f);
        }

        /// <summary>
        /// Tinggi permukaan air real-time (baseWaterY + simulasi gelombang heightfield) pada posisi world XZ.
        /// </summary>
        public float SampleWaterHeight(float worldX, float worldZ)
        {
            if (!isInitialized) return baseWaterY;
            float fx = (worldX - minX) / cellSizeX;
            float fz = (worldZ - minZ) / cellSizeZ;
            return baseWaterY + SampleBilinear(heightField, fx, fz);
        }

        /// <summary>
        /// Normal permukaan gelombang heightfield pada posisi world XZ (untuk olengan tubuh alami mengikuti riak).
        /// </summary>
        public Vector3 SampleWaterNormal(float worldX, float worldZ)
        {
            if (!isInitialized) return Vector3.up;
            float eps = 0.45f;
            float hL = SampleWaterHeight(worldX - eps, worldZ);
            float hR = SampleWaterHeight(worldX + eps, worldZ);
            float hD = SampleWaterHeight(worldX, worldZ - eps);
            float hU = SampleWaterHeight(worldX, worldZ + eps);
            return new Vector3(hL - hR, 2f * eps, hD - hU).normalized;
        }

        /// <summary>
        /// Kekuatan arus (0 di tepian dangkal -> 1 di tengah sungai deras).
        /// </summary>
        public float EvaluateFlowFactor(float worldX)
        {
            if (worldX <= westShoreX || worldX >= eastShoreX) return 0f;
            float westT = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(westShoreX, westDeepStartX, worldX));
            float eastT = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(eastShoreX, eastDeepEndX, worldX));
            return Mathf.Min(westT, eastT);
        }

        /// <summary>
        /// Vektor kecepatan arus sungai (m/s) di posisi world XZ.
        /// </summary>
        public Vector3 SampleFlowVelocity(float worldX, float worldZ)
        {
            float f = EvaluateFlowFactor(worldX);
            Vector2 dir = riverFlowDir.sqrMagnitude > 0.0001f ? riverFlowDir.normalized : new Vector2(0f, -1f);
            float speed = f * maxFlowSpeed;
            return new Vector3(dir.x * speed, 0f, dir.y * speed);
        }

        /// <summary>
        /// Kedalaman dasar sungai (meter di bawah permukaan air): melandai halus dari 0m di tepian hingga deepRiverbedDepth di tengah.
        /// </summary>
        public float SampleRiverDepthMeters(float worldX)
        {
            if (worldX <= westShoreX || worldX >= eastShoreX) return 0f;
            float westSlope = Mathf.InverseLerp(westShoreX, westDeepStartX, worldX);
            float eastSlope = Mathf.InverseLerp(eastShoreX, eastDeepEndX, worldX);
            float edgeT = Mathf.Min(westSlope, eastSlope);
            // Profil cekungan alami (curam halus mendekati tengah)
            float curved = edgeT * edgeT * (3f - 2f * edgeT);
            return curved * deepRiverbedDepth;
        }
    }
}
