using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace Map1Environment
{
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class MapInstanceRenderer : MonoBehaviour
    {
        [Serializable]
        public sealed class Variant
        {
            public Mesh mesh;
            public Material material;
            public TextAsset transforms;
            public int[] batchCounts;
            public bool grass;
        }

        // Match the maximum bend in GrassLit.shader.
        private const float MaxGrassWindBend = 0.45f;

        [SerializeField] private Variant[] variants = Array.Empty<Variant>();
        public IReadOnlyList<Variant> Variants => variants;

        [Header("POV Performance Optimization")]
        [SerializeField] private bool enableFrustumCulling = true;
        [SerializeField] private bool allowShadows = true;
        [Tooltip("0 = tidak dibatasi jarak. Untuk rumput, 38m optimal sesuai batas kabut.")]
        [SerializeField] private float maxRenderDistance = 0f;
        [Tooltip("Khusus rumput: jarak mulai penipisan kepadatan halus di kejauhan (0 = nonaktif).")]
        [SerializeField] private float lodFadeStartDistance = 0f;
        [Range(0.2f, 1f)]
        [SerializeField] private float minLodDensity = 0.45f;

        /// <summary>
        /// Diaktifkan otomatis oleh POVPerformanceOptimizer saat kamera tertutup di dalam rumah.
        /// </summary>
        public static bool SuppressOutdoorInstances { get; set; }

        private static readonly Plane[] s_FrustumPlanes = new Plane[6];

        private sealed class Batch
        {
            public int Start;
            public int Count;
            public Bounds LocalBounds;
            public Bounds WorldBounds;
        }

        private sealed class InstanceData
        {
            public Variant Variant;
            public Matrix4x4[] Local;
            public Matrix4x4[] World;
            public Batch[] Batches;
        }

        private InstanceData[] instances;
        private Matrix4x4 cachedRoot;
        private bool worldReady;

#if UNITY_EDITOR
        private IReadOnlyDictionary<(Variant variant, int index), Vector3> editorTreeOffsets;

        public void SetEditorTreeOffsets(IReadOnlyDictionary<(Variant variant, int index), Vector3> offsets)
        {
            editorTreeOffsets = offsets;
            Invalidate();
        }
#endif

        public void SetVariants(Variant[] value)
        {
            variants = value;
            Invalidate();
        }

        private void OnEnable()
        {
            Invalidate();
            RenderPipelineManager.beginCameraRendering += RenderForCamera;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= RenderForCamera;
            Invalidate();
        }

        private void OnValidate() => Invalidate();

        private void Invalidate()
        {
            instances = null;
            worldReady = false;
        }

        public static Matrix4x4 ReadMatrix(BinaryReader reader)
        {
            Matrix4x4 matrix = Matrix4x4.identity;
            for (int row = 0; row < 3; row++)
                for (int col = 0; col < 4; col++)
                    matrix[row, col] = reader.ReadSingle();
            return matrix;
        }

        private static Bounds TransformBounds(Bounds bounds, Matrix4x4 matrix)
        {
            Vector3 e = bounds.extents;
            var scaled = new Vector3(
                Mathf.Abs(matrix.m00) * e.x + Mathf.Abs(matrix.m01) * e.y + Mathf.Abs(matrix.m02) * e.z,
                Mathf.Abs(matrix.m10) * e.x + Mathf.Abs(matrix.m11) * e.y + Mathf.Abs(matrix.m12) * e.z,
                Mathf.Abs(matrix.m20) * e.x + Mathf.Abs(matrix.m21) * e.y + Mathf.Abs(matrix.m22) * e.z);
            return new Bounds(matrix.MultiplyPoint3x4(bounds.center), scaled * 2f);
        }

        private void LoadInstances()
        {
            var loaded = new List<InstanceData>(variants.Length);
            foreach (Variant variant in variants)
            {
                if (variant == null || !variant.mesh || !variant.material || !variant.transforms)
                    continue;

                byte[] bytes = variant.transforms.bytes;
                int count = bytes.Length / 48;
                if (bytes.Length % 48 != 0)
                    throw new InvalidDataException($"Invalid matrix data for {variant.mesh.name}.");

                var data = new InstanceData
                {
                    Variant = variant,
                    Local = new Matrix4x4[count],
                    World = new Matrix4x4[count],
                    Batches = new Batch[variant.batchCounts.Length]
                };
                using var reader = new BinaryReader(new MemoryStream(bytes, false));
                int cursor = 0;
                for (int i = 0; i < variant.batchCounts.Length; i++)
                {
                    int batchCount = variant.batchCounts[i];
                    if (batchCount < 1 || batchCount > 511 || cursor + batchCount > count)
                        throw new InvalidDataException($"Invalid batch for {variant.mesh.name}.");

                    var batch = new Batch { Start = cursor, Count = batchCount };
                    for (int j = 0; j < batchCount; j++)
                    {
                        Matrix4x4 matrix = ReadMatrix(reader);
#if UNITY_EDITOR
                        if (!variant.grass && editorTreeOffsets != null &&
                            editorTreeOffsets.TryGetValue((variant, cursor), out Vector3 offset))
                        {
                            matrix.m03 += offset.x;
                            matrix.m13 += offset.y;
                            matrix.m23 += offset.z;
                        }
#endif
                        data.Local[cursor++] = matrix;
                        Bounds bounds = TransformBounds(variant.mesh.bounds, matrix);
                        if (j == 0) batch.LocalBounds = bounds;
                        else batch.LocalBounds.Encapsulate(bounds);
                    }
                    // Deterministic in-batch shuffle for grass so distance density LOD thins uniformly without holes.
                    if (variant.grass && batchCount > 2)
                    {
                        uint rng = (uint)((i + 1) * 73856093 ^ batchCount * 19349663 ^ 0x9E3779B9);
                        for (int k = batchCount - 1; k > 0; k--)
                        {
                            rng ^= rng << 13;
                            rng ^= rng >> 17;
                            rng ^= rng << 5;
                            int swapIdx = (int)(rng % (uint)(k + 1));
                            int a = batch.Start + k;
                            int b = batch.Start + swapIdx;
                            Matrix4x4 tmp = data.Local[a];
                            data.Local[a] = data.Local[b];
                            data.Local[b] = tmp;
                        }
                    }
                    data.Batches[i] = batch;
                }

                if (cursor != count)
                    throw new InvalidDataException($"Incomplete batches for {variant.mesh.name}.");
                loaded.Add(data);
            }
            instances = loaded.ToArray();
        }

        private void UpdateWorldMatrices()
        {
            Matrix4x4 root = transform.localToWorldMatrix;
            if (worldReady && cachedRoot == root)
                return;

            foreach (InstanceData data in instances)
            {
                float tallestBlade = data.Variant.grass ? Mathf.Max(0f, data.Variant.mesh.bounds.max.y) : 0f;
                foreach (Batch batch in data.Batches)
                {
                    float maxHeightScaleSquared = 0f;
                    for (int i = batch.Start; i < batch.Start + batch.Count; i++)
                    {
                        Matrix4x4 world = root * data.Local[i];
                        data.World[i] = world;
                        if (tallestBlade > 0f)
                        {
                            Vector3 axisY = new Vector3(world.m01, world.m11, world.m21);
                            maxHeightScaleSquared = Mathf.Max(maxHeightScaleSquared, axisY.sqrMagnitude);
                        }
                    }

                    Bounds bounds = TransformBounds(batch.LocalBounds, root);
                    float windMargin = MaxGrassWindBend * tallestBlade * Mathf.Sqrt(maxHeightScaleSquared);
                    bounds.Expand(new Vector3(windMargin * 2f, 0f, windMargin * 2f));
                    batch.WorldBounds = bounds;
                }
            }

            cachedRoot = root;
            worldReady = true;
        }

        // instance dan culling
        private void RenderForCamera(ScriptableRenderContext context, Camera camera)
        {
            if (!isActiveAndEnabled || !SystemInfo.supportsInstancing ||
                (camera.cullingMask & (1 << gameObject.layer)) == 0 ||
                camera.cameraType == CameraType.Preview || camera.cameraType == CameraType.Reflection)
                return;

            // Skip seluruh instanced outdoor ketika kamera tertutup penuh di dalam rumah.
            if (SuppressOutdoorInstances && camera.cameraType == CameraType.Game)
                return;

            if (instances == null)
                LoadInstances();
            UpdateWorldMatrices();

            bool useFrustum = enableFrustumCulling && camera.cameraType == CameraType.Game;
            if (useFrustum)
                GeometryUtility.CalculateFrustumPlanes(camera, s_FrustumPlanes);

            Vector3 camPos = camera.transform.position;
            float maxDistSq = maxRenderDistance > 0f ? maxRenderDistance * maxRenderDistance : 0f;
            bool useLodFade = lodFadeStartDistance > 0f && maxRenderDistance > lodFadeStartDistance;

            foreach (InstanceData data in instances)
            {
                bool castShadow = allowShadows && !data.Variant.grass;
                var parameters = new RenderParams(data.Variant.material)
                {
                    camera = camera,
                    layer = gameObject.layer,
                    shadowCastingMode = castShadow ? ShadowCastingMode.On : ShadowCastingMode.Off,
                    receiveShadows = true,
                    lightProbeUsage = LightProbeUsage.Off
                };
                foreach (Batch batch in data.Batches)
                {
                    Bounds wb = batch.WorldBounds;
                    if (useFrustum)
                    {
                        // Beri margin ekstra untuk pohon shadow-caster agar bayangan di tepi layar tidak hilang.
                        Bounds testBounds = castShadow
                            ? new Bounds(wb.center, wb.size + new Vector3(12f, 4f, 12f))
                            : wb;
                        if (!GeometryUtility.TestPlanesAABB(s_FrustumPlanes, testBounds))
                            continue;
                    }

                    int drawCount = batch.Count;
                    if (camera.cameraType == CameraType.Game && (maxDistSq > 0f || useLodFade))
                    {
                        float distSq = wb.SqrDistance(camPos);
                        if (maxDistSq > 0f && distSq > maxDistSq)
                            continue;

                        if (useLodFade && data.Variant.grass && distSq > lodFadeStartDistance * lodFadeStartDistance)
                        {
                            float dist = Mathf.Sqrt(distSq);
                            float t = Mathf.Clamp01((dist - lodFadeStartDistance) / (maxRenderDistance - lodFadeStartDistance));
                            float density = Mathf.Lerp(1f, minLodDensity, t);
                            drawCount = Mathf.Max(1, Mathf.CeilToInt(batch.Count * density));
                        }
                    }

                    parameters.worldBounds = wb;
                    Graphics.RenderMeshInstanced(parameters, data.Variant.mesh, 0,
                        data.World, drawCount, batch.Start);
                }
            }
        }
    }
}