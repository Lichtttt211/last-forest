using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace LastForest
{
    /// <summary>
    /// Pure-UI atmospheric loading screen & scene transition manager.
    /// Teammate usage: SceneLoader.LoadScene("Level_01");
    /// </summary>
    public class SceneLoader : MonoBehaviour
    {
        public static SceneLoader Instance { get; private set; }

        [Header("UI References")]
        public CanvasGroup rootGroup;
        public Slider progressBar;
        public TMP_Text progressText;
        public TMP_Text tipText;

        [Header("Settings")]
        public float fadeDuration = 0.45f;
        public float minimumShowTime = 1.0f;

        private static readonly string[] AtmosphericTips =
        {
            "Stay quiet when the floorboards creak...",
            "Not every door in the forest should be opened.",
            "Keep close to the dim lantern light.",
            "Shadows move faster when you look away.",
            "Listen carefully before stepping into the dark."
        };

        private bool isLoading;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);

            if (rootGroup != null)
            {
                rootGroup.alpha = 0f;
                rootGroup.blocksRaycasts = false;
                rootGroup.interactable = false;
                rootGroup.gameObject.SetActive(false);
            }
        }

        public static bool CanLoadScene(string sceneName)
        {
            return !string.IsNullOrEmpty(sceneName) && Application.CanStreamedLevelBeLoaded(sceneName);
        }

        public static void LoadScene(string sceneName)
        {
            if (!CanLoadScene(sceneName))
            {
                Debug.LogWarning($"[LastForest UI] Scene '{sceneName}' is not in Build Settings yet.");
                return;
            }

            if (Instance != null)
                Instance.StartLoad(sceneName);
            else
                SceneManager.LoadScene(sceneName);
        }

        public void StartLoad(string sceneName)
        {
            if (isLoading) return;
            StartCoroutine(LoadRoutine(sceneName));
        }

        private IEnumerator LoadRoutine(string sceneName)
        {
            isLoading = true;
            Time.timeScale = 1f;

            if (rootGroup != null)
            {
                rootGroup.gameObject.SetActive(true);
                rootGroup.blocksRaycasts = true;
                if (tipText != null)
                    tipText.text = AtmosphericTips[Random.Range(0, AtmosphericTips.Length)];
                SetProgress(0f);
                yield return Fade(0f, 1f, fadeDuration);
            }

            float startTime = Time.unscaledTime;

            // Map2_Showcase tidak menyimpan PlayerAru_Lengkap secara permanen di scene-nya (biasanya terbawa via
            // DontDestroyOnLoad dari Map1_Showcase). Jika kita Load Game langsung ke Map2_Showcase dari Main Menu,
            // ambil Aru + CameraMove + PathMoonlightFollow dari Map1_Showcase di balik layar loading secara mulus!
            bool needsPlayerStaging = sceneName == "Map2_Showcase"
                                   && FindFirstObjectByType<PlayerMovement>() == null
                                   && CanLoadScene("Map1_Showcase");

            if (needsPlayerStaging)
            {
                yield return LoadMap2WithPlayerStaging(sceneName, startTime);
            }
            else
            {
                AsyncOperation op = SceneManager.LoadSceneAsync(sceneName);
                if (op != null)
                {
                    op.allowSceneActivation = false;
                    while (!op.isDone)
                    {
                        float raw = Mathf.Clamp01(op.progress / 0.9f);
                        float timePct = Mathf.Clamp01((Time.unscaledTime - startTime) / minimumShowTime);
                        float display = Mathf.Min(raw, timePct);
                        SetProgress(display);

                        if (op.progress >= 0.9f && timePct >= 1f)
                        {
                            SetProgress(1f);
                            op.allowSceneActivation = true;
                        }
                        yield return null;
                    }
                }
            }

            if (rootGroup != null)
            {
                yield return Fade(1f, 0f, fadeDuration);
                rootGroup.blocksRaycasts = false;
                rootGroup.gameObject.SetActive(false);
            }

            isLoading = false;
        }

        private IEnumerator LoadMap2WithPlayerStaging(string targetSceneName, float startTime)
        {
            bool prevAudioPause = AudioListener.pause;
            AudioListener.pause = true;
            LastForestGameplayBridge.IsStagingPlayerForAnotherScene = true;

            // Tahap 1: Muat Map1_Showcase diam-diam di balik layar loading untuk mengambil PlayerAru, Kamera, & Lampu
            AsyncOperation stageOp = SceneManager.LoadSceneAsync("Map1_Showcase", LoadSceneMode.Single);
            if (stageOp != null)
            {
                while (!stageOp.isDone)
                {
                    SetProgress(Mathf.Clamp01(stageOp.progress / 0.9f) * 0.45f);
                    yield return null;
                }
            }

            PlayerMovement pm = FindFirstObjectByType<PlayerMovement>();
            CameraMove camMove = FindFirstObjectByType<CameraMove>();
            Camera mainCam = camMove != null ? camMove.GetComponent<Camera>() : Camera.main;
            PathMoonlightFollow moon = FindFirstObjectByType<PathMoonlightFollow>();

            // Matikan sementara BridgeDeathManager Map 1 agar tidak memicu apapun pada 1 frame staging
            BridgeDeathManager bdm = FindFirstObjectByType<BridgeDeathManager>();
            if (bdm != null) bdm.enabled = false;

            if (pm != null)
            {
                pm.enabled = false;
                pm.transform.SetParent(null, true);
                DontDestroyOnLoad(pm.gameObject);
            }
            if (mainCam != null)
            {
                mainCam.transform.SetParent(null, true);
                DontDestroyOnLoad(mainCam.gameObject);
            }
            if (moon != null)
            {
                moon.transform.SetParent(null, true);
                DontDestroyOnLoad(moon.gameObject);
            }

            yield return null;

            // Tahap 2: Muat scene target (Map2_Showcase)
            AsyncOperation targetOp = SceneManager.LoadSceneAsync(targetSceneName, LoadSceneMode.Single);
            if (targetOp != null)
            {
                targetOp.allowSceneActivation = false;
                while (!targetOp.isDone)
                {
                    float raw = 0.45f + Mathf.Clamp01(targetOp.progress / 0.9f) * 0.55f;
                    float timePct = Mathf.Clamp01((Time.unscaledTime - startTime) / minimumShowTime);
                    SetProgress(Mathf.Min(raw, Mathf.Max(0.45f, timePct)));

                    if (targetOp.progress >= 0.9f && timePct >= 1f)
                    {
                        SetProgress(1f);
                        targetOp.allowSceneActivation = true;
                    }
                    yield return null;
                }
            }

            // Tunggu 1 frame agar seluruh objek Map 2 selesai Awake/Start
            yield return null;

            // Hapus kamera & lampu pengikut placeholder bawaan Map 2 agar tidak bentrok dengan milik player
            if (mainCam != null)
            {
                Camera[] sceneCams = FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int i = 0; i < sceneCams.Length; i++)
                {
                    if (sceneCams[i] != null && sceneCams[i] != mainCam)
                        Destroy(sceneCams[i].gameObject);
                }
                mainCam.tag = "MainCamera";

                // Pastikan hanya ada 1 AudioListener aktif (milik mainCam) agar tidak muncul warning "2 audio listeners"
                AudioListener keepListener = mainCam.GetComponent<AudioListener>();
                AudioListener[] allListeners = FindObjectsByType<AudioListener>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int i = 0; i < allListeners.Length; i++)
                {
                    if (allListeners[i] != null && allListeners[i] != keepListener)
                        allListeners[i].enabled = false;
                }
            }

            if (moon != null)
            {
                PathMoonlightFollow[] sceneLights = FindObjectsByType<PathMoonlightFollow>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int i = 0; i < sceneLights.Length; i++)
                {
                    if (sceneLights[i] != null && sceneLights[i] != moon)
                        Destroy(sceneLights[i].gameObject);
                }
            }

            if (pm != null)
            {
                pm.aktifkanGantungJembatan = false;
                pm.ForceFallingState(false);
                pm.ResetFluidPhysicsState();
                Animator anim = pm.GetComponent<Animator>();
                if (anim != null)
                {
                    anim.SetBool("isFalling", false);
                    anim.SetBool("isMoving", false);
                    anim.CrossFade("Idle_3", 0.05f);
                }
            }

            if (camMove != null && pm != null)
            {
                camMove.target = pm.transform;
                camMove.ConfigureForNewMap(houseZoneEnabled: false, bridgeZoneEnabled: false, maxXEnabled: false);
            }

            if (moon != null && pm != null)
            {
                moon.target = pm.transform;
                moon.cameraMove = camMove;
                Light spot = moon.GetComponent<Light>();
                if (spot != null) spot.intensity = moon.outdoorIntensity;
            }

            // Sekarang lepaskan flag staging dan biarkan GameplayBridge memindahkan Aru tepat ke checkpoint tersimpan!
            LastForestGameplayBridge.IsStagingPlayerForAnotherScene = false;
            if (LastForestGameplayBridge.Instance != null)
            {
                LastForestGameplayBridge.Instance.ApplyLoadedSaveIfRequested();
            }

            if (pm != null)
            {
                pm.enabled = true;
            }

            if (camMove != null)
            {
                camMove.SnapToTargetImmediate();
            }

            if (moon != null && pm != null)
            {
                moon.transform.position = pm.transform.position + moon.lightOffset;
                moon.transform.LookAt(pm.transform.position + moon.lookOffset);
            }

            AudioListener.pause = prevAudioPause;
            yield return null;
        }

        private void SetProgress(float value)
        {
            if (progressBar != null) progressBar.value = value;
            if (progressText != null) progressText.text = $"{Mathf.RoundToInt(value * 100f)}%";
        }

        private IEnumerator Fade(float from, float to, float duration)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                rootGroup.alpha = Mathf.Lerp(from, to, Mathf.Clamp01(elapsed / duration));
                yield return null;
            }
            rootGroup.alpha = to;
        }
    }
}
