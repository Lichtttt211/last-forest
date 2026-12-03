using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Map1Environment;

/// <summary>
/// Optimisasi performa dinamis berbasis sudut POV kamera (zero visual loss):
/// - Culling instanced grass/pebbles & volumetric fog saat pintu rumah masih tertutup penuh.
/// - Skip Ravine Fog ketika kamera jauh dari area jembatan.
/// - Culling shadow & light untuk lampu jauh di luar frustum / belakang dinding rumah.
/// - Memperketat farClipPlane sesuai batas terjauh scene.
/// </summary>
[DisallowMultipleComponent]
public class POVPerformanceOptimizer : MonoBehaviour
{
    [Header("Referensi (Otomatis Dicari Jika Kosong)")]
    public Camera targetCamera;
    public CameraMove cameraMove;
    public SlidingShojiDoor frontDoor;

    [Header("Camera Clip Optimization")]
    public float optimalFarClipPlane = 115f;

    [Header("Dynamic Light & Shadow Culling")]
    [Tooltip("Jarak X maksimum dari kamera untuk lampu interior rumah masih menyalakan shadow 6-sisi")]
    public float houseLightShadowDist = 14f;
    [Tooltip("Jarak X maksimum dari kamera untuk lampu interior rumah masih aktif")]
    public float houseLightActiveDist = 24f;
    [Tooltip("Jarak X maksimum dari kamera untuk Spot Light hutan/jembatan masih menyalakan shadow")]
    public float spotLightShadowDist = 42f;
    [Tooltip("Jarak X maksimum dari kamera untuk Spot Light jauh masih aktif")]
    public float spotLightActiveDist = 58f;

    [Header("Ravine Fog Frustum Culling (Anti Pop-In)")]
    [Tooltip("Margin ekstra (meter) di sekitar volume Ravine Fog agar aktif SEBELUM masuk tepi layar kamera")]
    public float ravineFrustumMargin = 6f;

    private static readonly Bounds s_RavineBaseBounds = new Bounds(
        new Vector3(21.5f, -8.5f, 20.5f),   // center of (3..-65..-1) .. (40..48..42)
        new Vector3(37f, 113f, 43f));
    private readonly Plane[] frustumPlanes = new Plane[6];

    private struct TrackedLight
    {
        public Light light;
        public LightShadows originalShadows;
        public bool isHouseInterior;
        public bool isPlayerMoonlight;
    }

    private readonly List<TrackedLight> trackedLights = new List<TrackedLight>();
    private static readonly int IndoorFogSuppressId = Shader.PropertyToID("_Map1IndoorFogSuppress");
    private static readonly int RavineFogSuppressId = Shader.PropertyToID("_Map1RavineFogSuppress");

    private void Awake()
    {
        if (targetCamera == null) targetCamera = GetComponent<Camera>();
        if (targetCamera == null) targetCamera = Camera.main;
        if (cameraMove == null) cameraMove = GetComponent<CameraMove>();
        if (cameraMove == null) cameraMove = FindFirstObjectByType<CameraMove>();
        if (frontDoor == null) frontDoor = FindFirstObjectByType<SlidingShojiDoor>();

        if (targetCamera != null && optimalFarClipPlane > 20f)
        {
            targetCamera.farClipPlane = optimalFarClipPlane;
        }
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private void Start()
    {
        CacheSceneLights();
        UpdatePOVOptimizations();
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        frontDoor = FindFirstObjectByType<SlidingShojiDoor>();
        if (targetCamera != null)
        {
            targetCamera.farClipPlane = scene.name == "Map2_Showcase" ? 260f : optimalFarClipPlane;
        }
        MapInstanceRenderer.SuppressOutdoorInstances = false;
        Shader.SetGlobalFloat(IndoorFogSuppressId, 0f);
        CacheSceneLights();
        UpdatePOVOptimizations();
    }

    private void CacheSceneLights()
    {
        trackedLights.Clear();
        Light[] lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
        for (int i = 0; i < lights.Length; i++)
        {
            Light l = lights[i];
            if (l == null || l.type == LightType.Directional) continue;

            string lname = l.name;
            trackedLights.Add(new TrackedLight
            {
                light = l,
                originalShadows = l.shadows,
                isHouseInterior = lname.Contains("Rumah_Interior"),
                isPlayerMoonlight = lname.Contains("Player_PathMoonlight")
            });
        }
    }

    private void LateUpdate()
    {
        UpdatePOVOptimizations();
    }
    // Indoor culling saat pintu tertutup
    private void UpdatePOVOptimizations()
    {
        if (targetCamera == null) return;

        Vector3 camPos = targetCamera.transform.position;
        bool inHouse = cameraMove != null && cameraMove.IsInHouseMode;
        bool doorClosed = frontDoor != null && frontDoor.IsCompletelyClosed;
        bool sealedIndoors = inHouse && doorClosed;

        // 1. Indoor culling: jendela & pintu shoji 100% opaque saat pintu tertutup penuh.
        // Begitu pemain menekan E (doorClosed -> false), seluruh rumput & kabut luar langsung hidup sebelum pintu bergeser 1mm.
        MapInstanceRenderer.SuppressOutdoorInstances = sealedIndoors;
        Shader.SetGlobalFloat(IndoorFogSuppressId, sealedIndoors ? 1f : 0f);

        // 2. Skip Ravine Fog HANYA jika volume jurang (+ margin aman) benar-benar di luar frustum kamera
        // sehingga kabut selalu sudah aktif SEBELUM masuk ke tepi POV kamera (zero pop-in).
        bool ravineVisible = false;
        if (!sealedIndoors)
        {
            GeometryUtility.CalculateFrustumPlanes(targetCamera, frustumPlanes);
            Bounds paddedRavine = s_RavineBaseBounds;
            paddedRavine.Expand(ravineFrustumMargin * 2f);
            ravineVisible = GeometryUtility.TestPlanesAABB(frustumPlanes, paddedRavine);
        }
        Shader.SetGlobalFloat(RavineFogSuppressId, ravineVisible ? 0f : 1f);

        // 3. Dynamic Light & Shadow Culling berdasarkan jarak POV kamera.
        // Culling lampu dan bayangan jarak jauh.
        for (int i = 0; i < trackedLights.Count; i++)
        {
            TrackedLight item = trackedLights[i];
            if (item.light == null) continue;

            if (item.isPlayerMoonlight)
            {
                // Jangan alokasikan slice shadow map saat intensity == 0 (di dalam rumah)
                bool visible = !sealedIndoors && item.light.intensity > 0.005f;
                if (item.light.shadows != (visible ? item.originalShadows : LightShadows.None))
                    item.light.shadows = visible ? item.originalShadows : LightShadows.None;
                continue;
            }

            float dx = Mathf.Abs(camPos.x - item.light.transform.position.x);

            if (item.isHouseInterior)
            {
                bool shouldBeActive = inHouse || dx <= houseLightActiveDist;
                if (item.light.enabled != shouldBeActive)
                    item.light.enabled = shouldBeActive;

                if (shouldBeActive)
                {
                    // Point Light soft shadow = 6 cubemap passes! Matikan shadow begitu kamera menjauh dari rumah.
                    bool shouldCastShadow = inHouse || dx <= houseLightShadowDist;
                    LightShadows desired = shouldCastShadow ? item.originalShadows : LightShadows.None;
                    if (item.light.shadows != desired)
                        item.light.shadows = desired;
                }
                continue;
            }

            // Spot lights di luar ruangan (hutan & jembatan)
            bool spotActive = !sealedIndoors && dx <= spotLightActiveDist;
            if (item.light.enabled != spotActive)
                item.light.enabled = spotActive;

            if (spotActive && item.originalShadows != LightShadows.None)
            {
                bool spotShadow = dx <= spotLightShadowDist;
                LightShadows desired = spotShadow ? item.originalShadows : LightShadows.None;
                if (item.light.shadows != desired)
                    item.light.shadows = desired;
            }
        }
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        MapInstanceRenderer.SuppressOutdoorInstances = false;
        Shader.SetGlobalFloat(IndoorFogSuppressId, 0f);
        Shader.SetGlobalFloat(RavineFogSuppressId, 0f);

        for (int i = 0; i < trackedLights.Count; i++)
        {
            if (trackedLights[i].light != null)
            {
                trackedLights[i].light.enabled = true;
                trackedLights[i].light.shadows = trackedLights[i].originalShadows;
            }
        }
    }
}
