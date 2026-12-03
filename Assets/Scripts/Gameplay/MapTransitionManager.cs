using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Menangani transisi antar map (contoh: Map1_Showcase -> Map2_Showcase) dengan animasi layar menghitam
/// bergaya animasi mati di Map 1 (Custom/DeathIrisSpotlight + redup exposure), serta membawa HANYA
/// objek yang dibutuhkan player (karakter, kamera, dan lampu cahaya bulan pengikut karakter) via DontDestroyOnLoad.
/// </summary>
public class MapTransitionManager : MonoBehaviour
{
    public static MapTransitionManager Instance { get; private set; }

    private static readonly int PropCenter = Shader.PropertyToID("_Center");
    private static readonly int PropRadius = Shader.PropertyToID("_Radius");
    private static readonly int PropSoftness = Shader.PropertyToID("_Softness");
    private static readonly int PropAspect = Shader.PropertyToID("_Aspect");
    private static readonly int PropDarkness = Shader.PropertyToID("_Darkness");

    private Canvas fadeCanvas;
    private Image fadeImage;
    private Material runtimeIrisMat;
    private bool isTransitioning;

    public static MapTransitionManager GetOrCreate(Material irisMaterialAsset)
    {
        if (Instance != null) return Instance;

        GameObject go = new GameObject("MapTransitionManager");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<MapTransitionManager>();
        Instance.BuildFadeOverlay(irisMaterialAsset);
        return Instance;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    private void OnDestroy()
    {
        if (runtimeIrisMat != null)
        {
            Destroy(runtimeIrisMat);
            runtimeIrisMat = null;
        }
        if (Instance == this) Instance = null;
    }

    private void BuildFadeOverlay(Material irisMaterialAsset)
    {
        if (fadeCanvas != null) return;

        GameObject canvasGo = new GameObject("TransitionFade_Canvas");
        canvasGo.transform.SetParent(transform, false);

        fadeCanvas = canvasGo.AddComponent<Canvas>();
        fadeCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        fadeCanvas.sortingOrder = 9999;

        CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);

        GameObject imgGo = new GameObject("BlackIrisOverlay");
        imgGo.transform.SetParent(canvasGo.transform, false);
        RectTransform rt = imgGo.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        fadeImage = imgGo.AddComponent<Image>();
        fadeImage.raycastTarget = false;
        fadeImage.color = Color.black;

        if (irisMaterialAsset != null)
        {
            runtimeIrisMat = new Material(irisMaterialAsset);
            fadeImage.material = runtimeIrisMat;
        }
        else
        {
            Shader s = Shader.Find("Custom/DeathIrisSpotlight");
            if (s != null)
            {
                runtimeIrisMat = new Material(s);
                fadeImage.material = runtimeIrisMat;
            }
        }

        SetIris(new Vector2(0.5f, 0.5f), 1.85f, 0.78f, 0f);
        fadeCanvas.gameObject.SetActive(false);
    }

    public void StartMapTransition(
        string targetSceneName,
        string spawnPointObjectName,
        Vector3 fallbackSpawnPos,
        Vector3 fallbackSpawnEuler,
        Transform player,
        Camera mainCamera,
        PathMoonlightFollow playerMoonlight,
        float fadeOutDuration,
        float blackHoldDuration,
        float fadeInDuration,
        Material irisMaterialAsset)
    {
        if (isTransitioning) return;
        isTransitioning = true;
        BuildFadeOverlay(irisMaterialAsset);
        StartCoroutine(TransitionRoutine(
            targetSceneName,
            spawnPointObjectName,
            fallbackSpawnPos,
            fallbackSpawnEuler,
            player,
            mainCamera,
            playerMoonlight,
            fadeOutDuration,
            blackHoldDuration,
            fadeInDuration));
    }

    private IEnumerator TransitionRoutine(
        string targetSceneName,
        string spawnPointObjectName,
        Vector3 fallbackSpawnPos,
        Vector3 fallbackSpawnEuler,
        Transform player,
        Camera mainCamera,
        PathMoonlightFollow playerMoonlight,
        float fadeOutDuration,
        float blackHoldDuration,
        float fadeInDuration)
    {
        const float irisStartRadius = 1.85f;
        const float irisEndRadius = 0.42f;
        const float irisStartSoftness = 0.78f;
        const float irisEndSoftness = 0.50f;
        const float spotlightStartNorm = 0.15f;
        const float minExposure = -3.8f;
        const float minSaturation = -35f;

        if (player == null)
        {
            PlayerMovement foundPm = FindFirstObjectByType<PlayerMovement>();
            if (foundPm != null) player = foundPm.transform;
        }
        if (mainCamera == null) mainCamera = Camera.main;
        if (playerMoonlight == null) playerMoonlight = FindFirstObjectByType<PathMoonlightFollow>();

        PlayerMovement playerMovement = player != null ? player.GetComponent<PlayerMovement>() : null;
        CharacterController controller = player != null ? player.GetComponent<CharacterController>() : null;
        Animator animator = player != null ? player.GetComponent<Animator>() : null;
        CameraMove cameraMove = mainCamera != null ? mainCamera.GetComponent<CameraMove>() : null;

        // Kunci kontrol player saat mulai transisi menghitam
        if (playerMovement != null) playerMovement.enabled = false;
        if (animator != null)
        {
            animator.SetBool("isMoving", false);
            animator.SetBool("isFalling", false);
        }

        // Ambil ColorAdjustments dari Volume scene asal (persis seperti BridgeDeathManager Map 1)
        ColorAdjustments srcColorAdj = null;
        float savedSrcExposure = 0f;
        float savedSrcSaturation = 0f;
        Volume srcVol = FindAnyObjectByType<Volume>();
        if (srcVol != null && srcVol.profile != null && srcVol.profile.TryGet(out srcColorAdj))
        {
            savedSrcExposure = srcColorAdj.postExposure.value;
            savedSrcSaturation = srcColorAdj.saturation.value;
        }

        fadeCanvas.gameObject.SetActive(true);
        Vector2 spotlightCenter = GetPlayerViewportCenter(mainCamera, player);

        // ================= FASE 1: LAYAR MENGHITAM PERSIS ANIMASI MATI MAP 1 =================
        float elapsed = 0f;
        float outDur = Mathf.Max(0.15f, fadeOutDuration);
        while (elapsed < outDur)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / outDur);

            float brightnessT = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.75f));
            if (srcColorAdj != null)
            {
                srcColorAdj.postExposure.overrideState = true;
                srcColorAdj.postExposure.value = Mathf.Lerp(savedSrcExposure, minExposure, brightnessT);
                srcColorAdj.saturation.overrideState = true;
                srcColorAdj.saturation.value = Mathf.Lerp(savedSrcSaturation, minSaturation, brightnessT);
            }

            float initialVeil = Mathf.SmoothStep(0f, 0.42f, Mathf.Clamp01(t / 0.48f));
            float finalBlackout = Mathf.SmoothStep(0f, 0.58f, Mathf.InverseLerp(0.45f, 1.0f, t));
            float baseDark = Mathf.Clamp01(initialVeil + finalBlackout);

            float spotT = Mathf.InverseLerp(spotlightStartNorm, 0.92f, t);
            float radiusCurve = Mathf.SmoothStep(0f, 1f, spotT);
            float radius = Mathf.Lerp(irisStartRadius, irisEndRadius, radiusCurve);
            float softness = Mathf.Lerp(irisStartSoftness, irisEndSoftness, radiusCurve);

            Vector2 targetCenter = GetPlayerViewportCenter(mainCamera, player);
            spotlightCenter = Vector2.Lerp(spotlightCenter, targetCenter, 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime));
            SetIris(spotlightCenter, radius, softness, baseDark);
            yield return null;
        }

        SetIris(spotlightCenter, irisEndRadius, irisEndSoftness, 1f);

        // Pulihkan nilai profile asset Map 1 sebelum pindah scene agar asset profile tidak tertinggal gelap
        if (srcColorAdj != null)
        {
            srcColorAdj.postExposure.value = savedSrcExposure;
            srcColorAdj.saturation.value = savedSrcSaturation;
        }

        // ================= FASE 2: DONT DESTROY ON LOAD (HANYA PLAYER + KAMERA + LAMPU PLAYER) =================
        if (player != null)
        {
            player.SetParent(null, true);
            DontDestroyOnLoad(player.gameObject);
        }
        if (mainCamera != null)
        {
            mainCamera.transform.SetParent(null, true);
            DontDestroyOnLoad(mainCamera.gameObject);
        }
        if (playerMoonlight != null)
        {
            playerMoonlight.transform.SetParent(null, true);
            DontDestroyOnLoad(playerMoonlight.gameObject);
        }

        if (blackHoldDuration > 0f)
        {
            yield return new WaitForSecondsRealtime(blackHoldDuration);
        }

        // Beri 1 frame bersih agar seluruh objek DontDestroyOnLoad selesai lepas dari hierarchy Map 1 sebelum unload scene
        yield return null;

        // ================= FASE 3: LOAD SCENE MAP 2 =================
        AsyncOperation loadOp = SceneManager.LoadSceneAsync(targetSceneName, LoadSceneMode.Single);
        if (loadOp == null)
        {
            Debug.LogError("[MapTransitionManager] Gagal memuat scene '" + targetSceneName + "'. Pastikan scene terdaftar di Build Settings!");
            if (playerMovement != null) playerMovement.enabled = true;
            SetIris(new Vector2(0.5f, 0.5f), irisStartRadius, irisStartSoftness, 0f);
            fadeCanvas.gameObject.SetActive(false);
            isTransitioning = false;
            yield break;
        }

        while (!loadOp.isDone)
        {
            yield return null;
        }

        // Tunggu 1 frame agar seluruh objek scene tujuan selesai Awake/Start
        yield return null;

        // Hapus kamera & lampu pengikut placeholder bawaan Map 2 agar tidak dobel dengan milik player
        if (mainCamera != null)
        {
            Camera[] sceneCams = FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < sceneCams.Length; i++)
            {
                if (sceneCams[i] != null && sceneCams[i] != mainCamera)
                {
                    Destroy(sceneCams[i].gameObject);
                }
            }
            mainCamera.tag = "MainCamera";
        }

        if (playerMoonlight != null)
        {
            PathMoonlightFollow[] sceneLights = FindObjectsByType<PathMoonlightFollow>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < sceneLights.Length; i++)
            {
                if (sceneLights[i] != null && sceneLights[i] != playerMoonlight)
                {
                    Destroy(sceneLights[i].gameObject);
                }
            }
        }

        // Tentukan titik spawn di Map 2
        Vector3 spawnPos = fallbackSpawnPos;
        Quaternion spawnRot = Quaternion.Euler(fallbackSpawnEuler);
        if (!string.IsNullOrEmpty(spawnPointObjectName))
        {
            GameObject sp = GameObject.Find(spawnPointObjectName);
            if (sp != null)
            {
                spawnPos = sp.transform.position;
                spawnRot = sp.transform.rotation;
            }
        }

        // Pindahkan player ke titik spawn Map 2 dengan aman
        if (player != null)
        {
            if (controller != null) controller.enabled = false;
            player.position = spawnPos;
            player.rotation = spawnRot;
            if (controller != null) controller.enabled = true;

            if (animator != null)
            {
                animator.SetBool("isFalling", false);
                animator.SetBool("isMoving", false);
                animator.CrossFade("Idle_3", 0.05f);
            }

            if (playerMovement != null)
            {
                playerMovement.aktifkanGantungJembatan = false;
                playerMovement.ForceFallingState(false);
                playerMovement.enabled = true;
            }
        }

        // Konfigurasi kamera & lampu pengikut untuk Map 2 (lepas batas ujung Map 1 & zona rumah/jembatan Map 1)
        if (cameraMove != null)
        {
            cameraMove.target = player;
            cameraMove.ConfigureForNewMap(houseZoneEnabled: false, bridgeZoneEnabled: false, maxXEnabled: false);
        }

        if (playerMoonlight != null && player != null)
        {
            playerMoonlight.target = player;
            playerMoonlight.cameraMove = cameraMove;
            playerMoonlight.transform.position = player.position + playerMoonlight.lightOffset;
            playerMoonlight.transform.LookAt(player.position + playerMoonlight.lookOffset);
            Light spot = playerMoonlight.GetComponent<Light>();
            if (spot != null) spot.intensity = playerMoonlight.outdoorIntensity;
        }

        yield return new WaitForSecondsRealtime(0.12f);

        // ================= FASE 4: BUKA LAYAR DARI HITAM (KEBALIKAN ANIMASI MATI MAP 1) =================
        float openElapsed = 0f;
        float inDur = Mathf.Max(0.15f, fadeInDuration);
        while (openElapsed < inDur)
        {
            openElapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(openElapsed / inDur);
            float r = 1f - t;

            Vector2 center = GetPlayerViewportCenter(mainCamera, player);
            float spotR = Mathf.InverseLerp(spotlightStartNorm, 0.92f, r);
            float radiusCurve = Mathf.SmoothStep(0f, 1f, spotR);
            float radius = Mathf.Lerp(irisStartRadius, irisEndRadius, radiusCurve);
            float softness = Mathf.Lerp(irisStartSoftness, irisEndSoftness, radiusCurve);

            float initialVeil = Mathf.SmoothStep(0f, 0.42f, Mathf.Clamp01(r / 0.48f));
            float finalBlackout = Mathf.SmoothStep(0f, 0.58f, Mathf.InverseLerp(0.45f, 1.0f, r));
            float baseDark = Mathf.Clamp01(initialVeil + finalBlackout);

            SetIris(center, radius, softness, baseDark);
            yield return null;
        }

        SetIris(new Vector2(0.5f, 0.5f), irisStartRadius, irisStartSoftness, 0f);
        fadeCanvas.gameObject.SetActive(false);
        isTransitioning = false;
    }

    private Vector2 GetPlayerViewportCenter(Camera cam, Transform player)
    {
        if (cam == null || player == null) return new Vector2(0.5f, 0.5f);
        Vector3 vp = cam.WorldToViewportPoint(player.position + Vector3.up * 0.95f);
        if (vp.z < 0f) return new Vector2(0.5f, 0.5f);
        return new Vector2(Mathf.Clamp(vp.x, 0.04f, 0.96f), Mathf.Clamp(vp.y, 0.04f, 0.96f));
    }

    private void SetIris(Vector2 centerUV, float radius, float softness, float baseDarkness)
    {
        if (runtimeIrisMat != null)
        {
            float aspect = (Screen.height > 0) ? ((float)Screen.width / Screen.height) : 1.777f;
            runtimeIrisMat.SetVector(PropCenter, new Vector4(centerUV.x, centerUV.y, 0f, 0f));
            runtimeIrisMat.SetFloat(PropRadius, radius);
            runtimeIrisMat.SetFloat(PropSoftness, softness);
            runtimeIrisMat.SetFloat(PropAspect, aspect);
            runtimeIrisMat.SetFloat(PropDarkness, baseDarkness);
        }
        else if (fadeImage != null)
        {
            Color c = fadeImage.color;
            c.a = baseDarkness;
            fadeImage.color = c;
        }
    }
}
