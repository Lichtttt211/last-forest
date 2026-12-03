using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

namespace LastForest
{
    /// <summary>
    /// Pemutar cutscene intro (aru_game_intro_cutscene_subtitled.mp4) setelah New Game:
    /// 1. Mulai dari layar hitam pekat -> fade out halus saat video mulai berjalan.
    /// 2. Setelah video selesai -> fade in ke layar hitam selama 2.0 detik (tanpa loading bar!).
    /// 3. Muat Map1_Showcase di balik layar hitam -> fade out halus tepat di tempat spawn awal Aru!
    /// </summary>
    public class IntroCutscenePlayer : MonoBehaviour
    {
        [Header("Referensi Video & Tujuan")]
        public VideoClip introVideoClip;
        public string targetGameplayScene = "Map1_Showcase";

        [Header("Durasi Transisi Hitam")]
        [Tooltip("Fade out dari layar hitam saat video mulai diputar (detik).")]
        public float fadeInVideoDuration = 0.65f;
        [Tooltip("Fade in ke layar hitam setelah cutscene selesai sebelum pindah ke Map 1 (detik).")]
        public float fadeToBlackAfterCutscene = 2.0f;
        [Tooltip("Fade out dari layar hitam tepat di titik spawn awal Map 1 (detik).")]
        public float fadeOutAtSpawnDuration = 1.6f;

        private VideoPlayer videoPlayer;
        private AudioSource audioSource;
        private RenderTexture videoRT;
        private RawImage videoRawImage;
        private AspectRatioFitter aspectFitter;

        private GameObject persistentCurtainRoot;
        private CanvasGroup curtainGroup;
        private bool videoFinished = false;
        private bool videoError = false;

        private void Start()
        {
            Time.timeScale = 1f;
            Cursor.visible = false;
            Cursor.lockState = CursorLockMode.Locked;
            SettingsManager.ApplyAll();

            BuildVideoAndCurtainUI();
            StartCoroutine(PlayCutsceneAndTransitionRoutine());
        }

        private void OnDestroy()
        {
            if (videoRT != null)
            {
                videoRT.Release();
                Destroy(videoRT);
                videoRT = null;
            }
        }

        private void BuildVideoAndCurtainUI()
        {
            // 1. Canvas Video Penuh (latar hitam solid)
            GameObject videoCanvasGo = new GameObject("IntroCutscene_VideoCanvas");
            Canvas vCanvas = videoCanvasGo.AddComponent<Canvas>();
            vCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            vCanvas.sortingOrder = 500;
            CanvasScaler vScaler = videoCanvasGo.AddComponent<CanvasScaler>();
            vScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            vScaler.referenceResolution = new Vector2(1920f, 1080f);

            GameObject bgGo = new GameObject("SolidBlackBG", typeof(RectTransform));
            bgGo.transform.SetParent(videoCanvasGo.transform, false);
            StretchFull(bgGo.GetComponent<RectTransform>());
            Image bgImg = bgGo.AddComponent<Image>();
            bgImg.color = Color.black;
            bgImg.raycastTarget = false;

            GameObject rawGo = new GameObject("VideoSurface", typeof(RectTransform));
            rawGo.transform.SetParent(videoCanvasGo.transform, false);
            StretchFull(rawGo.GetComponent<RectTransform>());
            videoRawImage = rawGo.AddComponent<RawImage>();
            videoRawImage.color = Color.black; // Hitam sampai frame pertama siap
            videoRawImage.raycastTarget = false;

            aspectFitter = rawGo.AddComponent<AspectRatioFitter>();
            aspectFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            aspectFitter.aspectRatio = 16f / 9f;

            // 2. Tirai Hitam Persisten (DontDestroyOnLoad) agar transisi ke Map1 mulus tanpa layar loading!
            persistentCurtainRoot = new GameObject("IntroCutscene_BlackCurtain");
            DontDestroyOnLoad(persistentCurtainRoot);

            Canvas cCanvas = persistentCurtainRoot.AddComponent<Canvas>();
            cCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            cCanvas.sortingOrder = 10000;

            GameObject fadeGo = new GameObject("BlackOverlay", typeof(RectTransform));
            fadeGo.transform.SetParent(persistentCurtainRoot.transform, false);
            StretchFull(fadeGo.GetComponent<RectTransform>());
            Image fadeImg = fadeGo.AddComponent<Image>();
            fadeImg.color = Color.black;
            fadeImg.raycastTarget = false;

            curtainGroup = persistentCurtainRoot.AddComponent<CanvasGroup>();
            curtainGroup.alpha = 1f;
            curtainGroup.interactable = false;
            curtainGroup.blocksRaycasts = false;

            // 3. Setup AudioSource & VideoPlayer
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.loop = false;
            audioSource.spatialBlend = 0f;
            audioSource.volume = 1f;

            videoPlayer = gameObject.AddComponent<VideoPlayer>();
            videoPlayer.playOnAwake = false;
            videoPlayer.isLooping = false;
            videoPlayer.renderMode = VideoRenderMode.RenderTexture;
            videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
            videoPlayer.EnableAudioTrack(0, true);
            videoPlayer.SetTargetAudioSource(0, audioSource);
            videoPlayer.skipOnDrop = true;
            videoPlayer.clip = introVideoClip;

            videoPlayer.loopPointReached += _ => videoFinished = true;
            videoPlayer.errorReceived += (_, msg) =>
            {
                Debug.LogWarning($"[IntroCutscenePlayer] Video error: {msg}");
                videoError = true;
            };
        }

        private IEnumerator PlayCutsceneAndTransitionRoutine()
        {
            if (introVideoClip != null)
            {
                videoPlayer.Prepare();

                float prepTimeout = 8f;
                while (!videoPlayer.isPrepared && !videoError && prepTimeout > 0f)
                {
                    prepTimeout -= Time.unscaledDeltaTime;
                    yield return null;
                }

                if (videoPlayer.isPrepared && !videoError)
                {
                    int w = videoPlayer.width > 0 ? (int)videoPlayer.width : 1920;
                    int h = videoPlayer.height > 0 ? (int)videoPlayer.height : 1080;
                    videoRT = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32);
                    videoRT.Create();

                    videoPlayer.targetTexture = videoRT;
                    videoRawImage.texture = videoRT;
                    videoRawImage.color = Color.white;
                    if (h > 0) aspectFitter.aspectRatio = (float)w / h;

                    videoPlayer.Play();

                    // Tunggu 1-2 frame agar gambar video sudah tergambar ke RenderTexture sebelum buka tirai hitam
                    yield return null;
                    yield return null;

                    // Fade out halus dari hitam ke video cutscene
                    yield return FadeCurtain(1f, 0f, Mathf.Max(0.15f, fadeInVideoDuration));

                    // Tunggu sampai video benar-benar selesai
                    double clipLen = videoPlayer.length;
                    float safetyTimer = 0f;
                    float maxWait = clipLen > 1.0 ? (float)clipLen + 4.0f : 120f;
                    while (!videoFinished && !videoError && safetyTimer < maxWait)
                    {
                        safetyTimer += Time.unscaledDeltaTime;
                        yield return null;
                    }
                }
            }
            else
            {
                Debug.LogWarning("[IntroCutscenePlayer] introVideoClip belum terpasang, langsung lanjut ke gameplay.");
            }

            // Setelah cutscene selesai -> Fade IN ke layar hitam selama 2.0 detik!
            float startVol = audioSource != null ? audioSource.volume : 1f;
            float elapsed = 0f;
            float fadeDur = Mathf.Max(0.1f, fadeToBlackAfterCutscene);
            float startAlpha = curtainGroup != null ? curtainGroup.alpha : 0f;
            while (elapsed < fadeDur)
            {
                elapsed += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(elapsed / fadeDur);
                float smooth = u * u * (3f - 2f * u);
                if (curtainGroup != null) curtainGroup.alpha = Mathf.Lerp(startAlpha, 1f, smooth);
                if (audioSource != null) audioSource.volume = Mathf.Lerp(startVol, 0f, smooth);
                yield return null;
            }
            if (curtainGroup != null) curtainGroup.alpha = 1f;
            if (videoPlayer != null && videoPlayer.isPlaying) videoPlayer.Stop();

            // Lepaskan runner ke persistentCurtainRoot agar tetap hidup melewati perpindahan ke Map1_Showcase!
            var fader = persistentCurtainRoot.AddComponent<PersistentSpawnFadeOut>();
            fader.BeginLoadAndFadeOut(targetGameplayScene, fadeOutAtSpawnDuration, curtainGroup);
        }

        private IEnumerator FadeCurtain(float from, float to, float duration)
        {
            if (curtainGroup == null) yield break;
            float t = 0f;
            curtainGroup.alpha = from;
            while (t < duration)
            {
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / duration);
                curtainGroup.alpha = Mathf.Lerp(from, to, u * u * (3f - 2f * u));
                yield return null;
            }
            curtainGroup.alpha = to;
        }

        private static void StretchFull(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
    }

    /// <summary>
    /// Runner singkat di DontDestroyOnLoad: memuat Map1_Showcase di balik layar hitam penuh (tanpa loading bar),
    /// lalu melakukan fade-out halus tepat di tempat spawn awal Aru dan menghancurkan dirinya sendiri.
    /// </summary>
    public class PersistentSpawnFadeOut : MonoBehaviour
    {
        public void BeginLoadAndFadeOut(string targetScene, float fadeOutDuration, CanvasGroup curtainGroup)
        {
            StartCoroutine(LoadAndFadeOutRoutine(targetScene, fadeOutDuration, curtainGroup));
        }

        private IEnumerator LoadAndFadeOutRoutine(string targetScene, float fadeOutDuration, CanvasGroup curtainGroup)
        {
            if (curtainGroup != null) curtainGroup.alpha = 1f;

            AsyncOperation op = SceneManager.LoadSceneAsync(targetScene, LoadSceneMode.Single);
            if (op != null)
            {
                while (!op.isDone)
                {
                    yield return null;
                }
            }

            // Tunggu sejenak agar kamera & lighting di tempat spawn awal Map 1 stabil pada frame pertama
            yield return null;
            yield return new WaitForSecondsRealtime(0.18f);

            // Fade out halus di tempat spawn awal!
            if (curtainGroup != null)
            {
                float t = 0f;
                float dur = Mathf.Max(0.2f, fadeOutDuration);
                while (t < dur)
                {
                    t += Time.unscaledDeltaTime;
                    float u = Mathf.Clamp01(t / dur);
                    curtainGroup.alpha = 1f - (u * u * (3f - 2f * u));
                    yield return null;
                }
                curtainGroup.alpha = 0f;
            }

            Destroy(gameObject);
        }
    }
}
