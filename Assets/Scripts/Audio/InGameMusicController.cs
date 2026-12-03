using System.Collections;
using LastForest;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Mengatur backsound musik in-game (The Iron Nursery — seamless loop 0-20s).
/// Hanya aktif di scene gameplay (Map 1 / Map 2), tidak pernah berbunyi di Main Menu
/// atau Intro Cutscene. Volume dasar ~20% dan mengikuti slider Music Volume
/// (serta Master Volume) secara langsung dari SettingsManager.
/// </summary>
public class InGameMusicController : MonoBehaviour
{
    public static InGameMusicController Instance { get; private set; }

    private const string DefaultResourcePath = "Audio/Music/the_iron_nursery_loop";

    [Header("Klip Musik In-Game")]
    [Tooltip("Jika kosong, otomatis memuat Resources/Audio/Music/the_iron_nursery_loop.")]
    public AudioClip musicClip;

    [Header("Level Volume & Transisi")]
    [Tooltip("Volume dasar BGM in-game sebelum dikalikan SettingsManager.MusicVolume (0.20 = 20%).")]
    [Range(0f, 1f)] public float baseVolume = 0.20f;
    [Tooltip("Durasi fade-in saat baru masuk ke scene gameplay (detik).")]
    public float fadeInDuration = 2.2f;
    [Tooltip("Durasi fade-out saat keluar menuju menu/cutscene (detik).")]
    public float fadeOutDuration = 0.8f;

    private AudioSource musicSource;
    private float fadeFactor = 0f;
    private Coroutine fadeCoroutine;
    private bool waitingForStagingFinish = false;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null) return;

        InGameMusicController existing = FindFirstObjectByType<InGameMusicController>();
        if (existing != null) return;

        GameObject go = new GameObject("InGameMusicController");
        go.AddComponent<InGameMusicController>();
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

        musicSource = gameObject.AddComponent<AudioSource>();
        musicSource.playOnAwake = false;
        musicSource.loop = true;
        musicSource.spatialBlend = 0f; // Pure 2D stereo BGM
        musicSource.priority = 64;     // Prioritas tinggi agar tidak terpotong SFX ramai
        musicSource.volume = 0f;

        if (musicClip == null)
        {
            musicClip = Resources.Load<AudioClip>(DefaultResourcePath);
        }

        if (musicClip != null)
        {
            musicSource.clip = musicClip;
        }
        else
        {
            Debug.LogWarning($"[InGameMusicController] AudioClip tidak ditemukan di Resources/{DefaultResourcePath}");
        }

        SettingsManager.OnAudioSettingsChanged += ApplyVolume;
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private void Start()
    {
        EvaluateScene(SceneManager.GetActiveScene().name);
    }

    private void OnDestroy()
    {
        SettingsManager.OnAudioSettingsChanged -= ApplyVolume;
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        // Jika Load Game ke Map 2 sedang staging player di balik layar loading, tunggu hingga selesai
        if (waitingForStagingFinish && !LastForestGameplayBridge.IsStagingPlayerForAnotherScene)
        {
            waitingForStagingFinish = false;
            EvaluateScene(SceneManager.GetActiveScene().name);
        }
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        EvaluateScene(scene.name);
    }

    private void EvaluateScene(string sceneName)
    {
        if (LastForestGameplayBridge.IsStagingPlayerForAnotherScene)
        {
            waitingForStagingFinish = true;
            StopImmediately();
            return;
        }

        if (IsGameplayScene(sceneName))
        {
            StartOrContinueMusic();
        }
        else
        {
            StopImmediately();
        }
    }

    private static bool IsGameplayScene(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName)) return false;

        // Jangan pernah berbunyi di Main Menu, Intro Cutscene, atau SampleScene
        if (sceneName == "MainMenu" || sceneName == "IntroCutscene" || sceneName == "SampleScene")
            return false;

        return true;
    }

    private void StartOrContinueMusic()
    {
        if (musicSource == null) return;

        if (musicSource.clip == null)
        {
            if (musicClip == null)
                musicClip = Resources.Load<AudioClip>(DefaultResourcePath);
            musicSource.clip = musicClip;
        }

        if (musicSource.clip == null) return;

        // Jika sudah berputar (misalnya transisi mulus Map 1 -> Map 2), lanjutkan tanpa memutus musik
        if (musicSource.isPlaying && fadeFactor >= 0.99f && fadeCoroutine == null)
        {
            ApplyVolume();
            return;
        }

        if (!musicSource.isPlaying)
        {
            fadeFactor = 0f;
            ApplyVolume();
            musicSource.Play();
        }

        StartFade(1f, fadeInDuration, stopWhenZero: false);
    }

    public void FadeOutAndStop(float duration = -1f)
    {
        if (musicSource == null || !musicSource.isPlaying)
        {
            StopImmediately();
            return;
        }

        float dur = duration >= 0f ? duration : fadeOutDuration;
        StartFade(0f, dur, stopWhenZero: true);
    }

    public void StopImmediately()
    {
        if (fadeCoroutine != null)
        {
            StopCoroutine(fadeCoroutine);
            fadeCoroutine = null;
        }

        fadeFactor = 0f;
        if (musicSource != null)
        {
            musicSource.volume = 0f;
            if (musicSource.isPlaying)
                musicSource.Stop();
        }
    }

    public static void StopMusicNow()
    {
        if (Instance != null)
            Instance.StopImmediately();
    }

    private void StartFade(float targetFactor, float duration, bool stopWhenZero)
    {
        if (fadeCoroutine != null)
            StopCoroutine(fadeCoroutine);

        fadeCoroutine = StartCoroutine(FadeRoutine(targetFactor, duration, stopWhenZero));
    }

    private IEnumerator FadeRoutine(float targetFactor, float duration, bool stopWhenZero)
    {
        float startFactor = fadeFactor;
        float dur = Mathf.Max(0.05f, duration);
        float elapsed = 0f;

        while (elapsed < dur)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / dur);
            float smooth = t * t * (3f - 2f * t);
            fadeFactor = Mathf.Lerp(startFactor, targetFactor, smooth);
            ApplyVolume();
            yield return null;
        }

        fadeFactor = targetFactor;
        ApplyVolume();

        if (stopWhenZero && targetFactor <= 0.001f && musicSource != null && musicSource.isPlaying)
        {
            musicSource.Stop();
        }

        fadeCoroutine = null;
    }

    private void ApplyVolume()
    {
        if (musicSource == null) return;
        float musicSetting = Mathf.Clamp01(SettingsManager.MusicVolume);
        musicSource.volume = Mathf.Clamp01(baseVolume) * musicSetting * fadeFactor;
    }
}
