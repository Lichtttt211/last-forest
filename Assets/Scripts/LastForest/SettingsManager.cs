using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LastForest
{
    /// <summary>
    /// Persistent, live-applied game settings for LAST FOREST:
    /// Master Volume, Music/Ambient Volume, SFX Volume, Brightness (URP Exposure + Overlay),
    /// Graphics Quality (Low/Medium/High with real URP & QualitySettings changes),
    /// Resolution (real monitor resolutions), and Fullscreen.
    /// </summary>
    public static class SettingsManager
    {
        private const string KeyVolume = "LF_MasterVolume";
        private const string KeyMusicVolume = "LF_MusicVolume";
        private const string KeySfxVolume = "LF_SfxVolume";
        private const string KeyBrightness = "LF_Brightness";
        private const string KeyQuality = "LF_QualityPreset";
        private const string KeyFullscreen = "LF_Fullscreen";
        private const string KeyResIndex = "LF_ResolutionIndex";

        public static event Action<float> OnBrightnessChanged;
        public static event Action OnAudioSettingsChanged;

        private static readonly string[] QualityPresetNames = { "Performance", "Beauty" };

        private static readonly Vector2Int[] FallbackResolutions =
        {
            new Vector2Int(1920, 1080),
            new Vector2Int(1600, 900),
            new Vector2Int(1280, 720)
        };

        private static Vector2Int[] cachedResolutions;

        public static Vector2Int[] AvailableResolutions
        {
            get
            {
                if (cachedResolutions != null && cachedResolutions.Length > 0)
                    return cachedResolutions;

                var list = new List<Vector2Int>();
                var seen = new HashSet<long>();
                var raw = Screen.resolutions;
                if (raw != null)
                {
                    for (int i = raw.Length - 1; i >= 0; i--)
                    {
                        int w = raw[i].width;
                        int h = raw[i].height;
                        if (w < 800 || h < 600) continue;
                        long key = ((long)w << 32) | (uint)h;
                        if (seen.Add(key))
                            list.Add(new Vector2Int(w, h));
                    }
                }

                if (list.Count == 0)
                    list.AddRange(FallbackResolutions);

                cachedResolutions = list.ToArray();
                return cachedResolutions;
            }
        }

        public static int QualityOptionCount =>
            QualitySettings.names != null && QualitySettings.names.Length >= 2
                ? QualitySettings.names.Length
                : QualityPresetNames.Length;

        public static float MasterVolume
        {
            get => PlayerPrefs.GetFloat(KeyVolume, 1.0f);
            set
            {
                float v = Mathf.Clamp01(value);
                PlayerPrefs.SetFloat(KeyVolume, v);
                AudioListener.volume = v;
                OnAudioSettingsChanged?.Invoke();
            }
        }

        public static float MusicVolume
        {
            get => PlayerPrefs.GetFloat(KeyMusicVolume, 0.75f);
            set
            {
                float v = Mathf.Clamp01(value);
                PlayerPrefs.SetFloat(KeyMusicVolume, v);
                OnAudioSettingsChanged?.Invoke();
            }
        }

        public static float SfxVolume
        {
            get => PlayerPrefs.GetFloat(KeySfxVolume, 0.85f);
            set
            {
                float v = Mathf.Clamp01(value);
                PlayerPrefs.SetFloat(KeySfxVolume, v);
                OnAudioSettingsChanged?.Invoke();
            }
        }

        public static float Brightness
        {
            get => PlayerPrefs.GetFloat(KeyBrightness, 0.5f);
            set
            {
                float v = Mathf.Clamp01(value);
                PlayerPrefs.SetFloat(KeyBrightness, v);
                ApplyVolumeBrightness(v);
                OnBrightnessChanged?.Invoke(v);
            }
        }

        public static int QualityLevel
        {
            get
            {
                int max = Mathf.Max(0, QualityOptionCount - 1);
                return Mathf.Clamp(PlayerPrefs.GetInt(KeyQuality, max), 0, max);
            }
            set
            {
                int max = Mathf.Max(0, QualityOptionCount - 1);
                int clamped = Mathf.Clamp(value, 0, max);
                PlayerPrefs.SetInt(KeyQuality, clamped);
                ApplyQuality(clamped);
            }
        }

        public static bool Fullscreen
        {
            get => PlayerPrefs.GetInt(KeyFullscreen, 1) == 1;
            set
            {
                PlayerPrefs.SetInt(KeyFullscreen, value ? 1 : 0);
                ApplyDisplay(ResolutionIndex, value);
            }
        }

        public static int ResolutionIndex
        {
            get
            {
                int max = Mathf.Max(0, AvailableResolutions.Length - 1);
                return Mathf.Clamp(PlayerPrefs.GetInt(KeyResIndex, 0), 0, max);
            }
            set
            {
                int max = Mathf.Max(0, AvailableResolutions.Length - 1);
                int idx = Mathf.Clamp(value, 0, max);
                PlayerPrefs.SetInt(KeyResIndex, idx);
                ApplyDisplay(idx, Fullscreen);
            }
        }

        public static string GetResolutionLabel(int index)
        {
            var resList = AvailableResolutions;
            int idx = Mathf.Clamp(index, 0, resList.Length - 1);
            var r = resList[idx];
            return $"{r.x} x {r.y}";
        }

        public static string GetQualityLabel(int index)
        {
            if (QualitySettings.names != null && QualitySettings.names.Length >= 2)
            {
                int idx = Mathf.Clamp(index, 0, QualitySettings.names.Length - 1);
                return QualitySettings.names[idx];
            }
            int pIdx = Mathf.Clamp(index, 0, QualityPresetNames.Length - 1);
            return QualityPresetNames[pIdx];
        }

        public static void ApplyAll()
        {
            AudioListener.volume = MasterVolume;
            ApplyQuality(QualityLevel);
            ApplyVolumeBrightness(Brightness);
            OnAudioSettingsChanged?.Invoke();
            OnBrightnessChanged?.Invoke(Brightness);
#if !UNITY_EDITOR
            ApplyDisplay(ResolutionIndex, Fullscreen);
#endif
            PlayerPrefs.Save();
        }

        public static bool IsBeautyMode
        {
            get => QualityLevel >= Mathf.Max(0, QualityOptionCount - 1);
            set => QualityLevel = value ? Mathf.Max(0, QualityOptionCount - 1) : 0;
        }

        public static void ResetDefaults()
        {
            MasterVolume = 1.0f;
            MusicVolume = 0.75f;
            SfxVolume = 0.85f;
            Brightness = 0.5f;
            QualityLevel = Mathf.Max(0, QualityOptionCount - 1);
            Fullscreen = true;
            ResolutionIndex = 0;
            KeybindManager.ResetDefaults();
            PlayerPrefs.Save();
        }

        private static void ApplyDisplay(int resIndex, bool fullscreen)
        {
            var resList = AvailableResolutions;
            if (resList.Length == 0) return;
            var res = resList[Mathf.Clamp(resIndex, 0, resList.Length - 1)];
            FullScreenMode mode = fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
            Screen.SetResolution(res.x, res.y, mode);
            Screen.fullScreen = fullscreen;
        }

        private static void ApplyQuality(int level)
        {
            if (QualitySettings.names != null && QualitySettings.names.Length >= 2)
            {
                QualitySettings.SetQualityLevel(Mathf.Clamp(level, 0, QualitySettings.names.Length - 1), true);
            }

            // Apply real URP & rendering preset parameters (0 = Performance, highest = Beauty)
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            bool beauty = level >= Mathf.Max(1, QualityOptionCount - 1);
            if (!beauty)
            {
                // Performance mode
                QualitySettings.globalTextureMipmapLimit = 1;
                QualitySettings.lodBias = 0.7f;
                QualitySettings.shadows = UnityEngine.ShadowQuality.HardOnly;
                QualitySettings.shadowResolution = UnityEngine.ShadowResolution.Low;
                if (urp != null)
                {
                    urp.renderScale = 0.78f;
                    urp.msaaSampleCount = 1;
                    urp.shadowDistance = 18f;
                }
            }
            else
            {
                // Beauty mode
                QualitySettings.globalTextureMipmapLimit = 0;
                QualitySettings.lodBias = 1.5f;
                QualitySettings.shadows = UnityEngine.ShadowQuality.All;
                QualitySettings.shadowResolution = UnityEngine.ShadowResolution.High;
                if (urp != null)
                {
                    urp.renderScale = 1.0f;
                    urp.msaaSampleCount = 4;
                    urp.shadowDistance = Mathf.Max(urp.shadowDistance, 85f);
                }
            }
        }

        private static readonly Dictionary<Volume, float> baseVolumeExposures = new Dictionary<Volume, float>();

        private static void ApplyVolumeBrightness(float brightness)
        {
            // Relative EV offset so default brightness (0.5) preserves each scene's tuned exposure!
            float deltaEV = Mathf.Lerp(-1.35f, 1.15f, Mathf.Clamp01(brightness)) - (-0.10f);
            if (Mathf.Abs(brightness - 0.5f) < 0.005f) deltaEV = 0f;

            var volumes = UnityEngine.Object.FindObjectsByType<Volume>(FindObjectsSortMode.None);
            foreach (var vol in volumes)
            {
                if (vol == null || !vol.isGlobal || vol.sharedProfile == null) continue;
                try
                {
                    // Guard against any broken/null VolumeComponent inside a profile asset
                    var sharedComps = vol.sharedProfile.components;
                    if (sharedComps == null) continue;
                    bool hasBrokenComponent = false;
                    for (int i = 0; i < sharedComps.Count; i++)
                    {
                        if (sharedComps[i] == null) { hasBrokenComponent = true; break; }
                    }
                    if (hasBrokenComponent) continue;

                    VolumeProfile runtimeProfile = vol.profile;
                    if (runtimeProfile != null && runtimeProfile.TryGet<ColorAdjustments>(out var colorAdj) && colorAdj != null)
                    {
                        if (!baseVolumeExposures.TryGetValue(vol, out float baseEv))
                        {
                            baseEv = colorAdj.postExposure.value;
                            baseVolumeExposures[vol] = baseEv;
                        }
                        colorAdj.postExposure.Override(baseEv + deltaEV);
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[SettingsManager] Skipped brightness adjustment on volume '{vol.name}': {ex.Message}");
                }
            }
        }
    }
}
