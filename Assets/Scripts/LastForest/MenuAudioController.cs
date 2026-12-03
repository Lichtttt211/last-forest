using System.Collections;
using UnityEngine;

namespace LastForest
{
    /// <summary>
    /// Plays atmospheric dark-forest ambient loop and UI SFX clips.
    /// Clips are assignable in Inspector (pre-wired to Assets/Audio/LastForest/*.wav)
    /// and respect SettingsManager Master/Music/SFX volumes live.
    /// </summary>
    public class MenuAudioController : MonoBehaviour
    {
        public static MenuAudioController Instance { get; private set; }

        [Header("Audio Clips (Swap anytime in Inspector)")]
        public AudioClip ambientClip;
        public AudioClip hoverClip;
        public AudioClip confirmClip;
        public AudioClip backClip;
        public AudioClip sliderTickClip;

        [Header("Mix Levels")]
        [Range(0f, 1f)] public float ambientBaseVolume = 0.52f;
        [Range(0f, 1f)] public float sfxBaseVolume = 0.85f;
        public float ambientFadeInSeconds = 1.6f;

        private AudioSource ambientSource;
        private AudioSource sfxSource;
        private float ambientFadeFactor = 1f;
        private float lastSliderTickTime = -10f;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                // Hapus komponen duplikat saja (JANGAN hapus gameObject agar PF_MainMenuUI tidak ikut terhapus!)
                Destroy(this);
                return;
            }
            Instance = this;

            ambientSource = gameObject.AddComponent<AudioSource>();
            ambientSource.loop = true;
            ambientSource.playOnAwake = false;
            ambientSource.spatialBlend = 0f;

            sfxSource = gameObject.AddComponent<AudioSource>();
            sfxSource.loop = false;
            sfxSource.playOnAwake = false;
            sfxSource.spatialBlend = 0f;

            SettingsManager.OnAudioSettingsChanged += ApplyVolumes;
        }

        private void OnDestroy()
        {
            SettingsManager.OnAudioSettingsChanged -= ApplyVolumes;
            if (Instance == this) Instance = null;
        }

        private void Start()
        {
            ApplyVolumes();
            if (ambientClip != null)
            {
                ambientSource.clip = ambientClip;
                ambientFadeFactor = 0f;
                ApplyVolumes();
                ambientSource.Play();
                StartCoroutine(FadeInAmbient());
            }
        }

        private IEnumerator FadeInAmbient()
        {
            float t = 0f;
            float dur = Mathf.Max(0.1f, ambientFadeInSeconds);
            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                ambientFadeFactor = Mathf.Clamp01(t / dur);
                ApplyVolumes();
                yield return null;
            }
            ambientFadeFactor = 1f;
            ApplyVolumes();
        }

        private void ApplyVolumes()
        {
            if (ambientSource != null)
                ambientSource.volume = ambientBaseVolume * SettingsManager.MusicVolume * ambientFadeFactor;
            if (sfxSource != null)
                sfxSource.volume = sfxBaseVolume * SettingsManager.SfxVolume;
        }

        public void FadeOutAmbient(float duration)
        {
            if (ambientSource != null && ambientSource.isPlaying)
            {
                StartCoroutine(FadeOutAmbientRoutine(duration));
            }
        }

        private IEnumerator FadeOutAmbientRoutine(float duration)
        {
            float startFactor = ambientFadeFactor;
            float t = 0f;
            float dur = Mathf.Max(0.1f, duration);
            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                ambientFadeFactor = Mathf.Lerp(startFactor, 0f, Mathf.Clamp01(t / dur));
                ApplyVolumes();
                yield return null;
            }
            ambientFadeFactor = 0f;
            ApplyVolumes();
            if (ambientSource != null) ambientSource.Stop();
        }

        public void PlayHover()
        {
            if (sfxSource != null && hoverClip != null)
                sfxSource.PlayOneShot(hoverClip, 0.55f);
        }

        public void PlayConfirm()
        {
            if (sfxSource != null && confirmClip != null)
                sfxSource.PlayOneShot(confirmClip, 0.85f);
        }

        public void PlayBack()
        {
            if (sfxSource != null && backClip != null)
                sfxSource.PlayOneShot(backClip, 0.70f);
        }

        public void PlaySliderTick()
        {
            if (Time.unscaledTime - lastSliderTickTime < 0.07f) return;
            lastSliderTickTime = Time.unscaledTime;
            if (sfxSource != null && sliderTickClip != null)
                sfxSource.PlayOneShot(sliderTickClip, 0.45f);
        }

        public void PlayDoorSlide()
        {
            if (sfxSource != null && confirmClip != null)
                sfxSource.PlayOneShot(confirmClip, 0.65f);
        }
    }
}
