using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LastForest
{
    /// <summary>
    /// Little Nightmares II-style floating cardless Settings panel:
    /// Master Volume, Music Volume, SFX Volume, Brightness,
    /// Graphics Mode (Beauty / Performance), Fullscreen (On / Off),
    /// Resolution, Controls (opens Keyboard Mappings), Reset Settings, Back.
    /// Shared by both PF_MainMenuUI and PF_PauseMenuUI!
    /// </summary>
    public class SettingsPanelUI : MonoBehaviour
    {
        [Header("Sliders")]
        public Slider volumeSlider;
        public TMP_Text volumeValueText;
        public Slider musicSlider;
        public TMP_Text musicValueText;
        public Slider sfxSlider;
        public TMP_Text sfxValueText;
        public Slider brightnessSlider;
        public TMP_Text brightnessValueText;

        [Header("Graphics Mode (Beauty / Performance)")]
        public Button beautyButton;
        public TMP_Text beautyLabel;
        public Button performanceButton;
        public TMP_Text performanceLabel;

        [Header("Fullscreen (On / Off)")]
        public Button fullscreenOnButton;
        public TMP_Text fullscreenOnLabel;
        public Button fullscreenOffButton;
        public TMP_Text fullscreenOffLabel;

        [Header("Resolution")]
        public Button resolutionButton;
        public TMP_Text resolutionValueText;

        [Header("Navigation Buttons")]
        public Button controlsButton;
        public Button resetSettingsButton;
        public Button backButton;

        public Action onControlsRequested;
        public Action onBackRequested;

        private static readonly Color ActiveTextColor = new Color(0.98f, 0.96f, 0.91f, 1.0f);
        private static readonly Color InactiveTextColor = new Color(0.68f, 0.66f, 0.62f, 0.45f);

        private void Awake()
        {
            BindWidgets();
        }

        private void Start()
        {
            RefreshUI();
        }

        private void OnEnable()
        {
            RefreshUI();
            if (backButton != null)
                EventSystem.current?.SetSelectedGameObject(backButton.gameObject);
        }

        private void OnDisable()
        {
            PlayerPrefs.Save();
        }

        private void BindWidgets()
        {
            if (volumeSlider != null)
            {
                volumeSlider.onValueChanged.RemoveAllListeners();
                volumeSlider.onValueChanged.AddListener(val =>
                {
                    SettingsManager.MasterVolume = val;
                    if (volumeValueText != null) volumeValueText.text = $"{Mathf.RoundToInt(val * 100f)}%";
                    MenuAudioController.Instance?.PlaySliderTick();
                });
            }

            if (musicSlider != null)
            {
                musicSlider.onValueChanged.RemoveAllListeners();
                musicSlider.onValueChanged.AddListener(val =>
                {
                    SettingsManager.MusicVolume = val;
                    if (musicValueText != null) musicValueText.text = $"{Mathf.RoundToInt(val * 100f)}%";
                    MenuAudioController.Instance?.PlaySliderTick();
                });
            }

            if (sfxSlider != null)
            {
                sfxSlider.onValueChanged.RemoveAllListeners();
                sfxSlider.onValueChanged.AddListener(val =>
                {
                    SettingsManager.SfxVolume = val;
                    if (sfxValueText != null) sfxValueText.text = $"{Mathf.RoundToInt(val * 100f)}%";
                    MenuAudioController.Instance?.PlaySliderTick();
                });
            }

            if (brightnessSlider != null)
            {
                brightnessSlider.onValueChanged.RemoveAllListeners();
                brightnessSlider.onValueChanged.AddListener(val =>
                {
                    SettingsManager.Brightness = val;
                    if (brightnessValueText != null) brightnessValueText.text = $"{Mathf.RoundToInt(val * 100f)}%";
                    MenuAudioController.Instance?.PlaySliderTick();
                });
            }

            if (beautyButton != null)
            {
                beautyButton.onClick.RemoveAllListeners();
                beautyButton.onClick.AddListener(() =>
                {
                    SettingsManager.IsBeautyMode = true;
                    PlayerPrefs.Save();
                    RefreshUI();
                });
            }

            if (performanceButton != null)
            {
                performanceButton.onClick.RemoveAllListeners();
                performanceButton.onClick.AddListener(() =>
                {
                    SettingsManager.IsBeautyMode = false;
                    PlayerPrefs.Save();
                    RefreshUI();
                });
            }

            if (fullscreenOnButton != null)
            {
                fullscreenOnButton.onClick.RemoveAllListeners();
                fullscreenOnButton.onClick.AddListener(() =>
                {
                    SettingsManager.Fullscreen = true;
                    PlayerPrefs.Save();
                    RefreshUI();
                });
            }

            if (fullscreenOffButton != null)
            {
                fullscreenOffButton.onClick.RemoveAllListeners();
                fullscreenOffButton.onClick.AddListener(() =>
                {
                    SettingsManager.Fullscreen = false;
                    PlayerPrefs.Save();
                    RefreshUI();
                });
            }

            if (resolutionButton != null)
            {
                resolutionButton.onClick.RemoveAllListeners();
                resolutionButton.onClick.AddListener(() =>
                {
                    int count = Mathf.Max(1, SettingsManager.AvailableResolutions.Length);
                    SettingsManager.ResolutionIndex = (SettingsManager.ResolutionIndex + 1) % count;
                    PlayerPrefs.Save();
                    RefreshUI();
                });
            }

            if (controlsButton != null)
            {
                controlsButton.onClick.RemoveAllListeners();
                controlsButton.onClick.AddListener(() => onControlsRequested?.Invoke());
            }

            if (resetSettingsButton != null)
            {
                resetSettingsButton.onClick.RemoveAllListeners();
                resetSettingsButton.onClick.AddListener(() =>
                {
                    SettingsManager.ResetDefaults();
                    RefreshUI();
                });
            }

            if (backButton != null)
            {
                backButton.onClick.RemoveAllListeners();
                backButton.onClick.AddListener(() =>
                {
                    PlayerPrefs.Save();
                    MenuAudioController.Instance?.PlayBack();
                    onBackRequested?.Invoke();
                });
            }
        }

        public void RefreshUI()
        {
            if (volumeSlider != null)
            {
                volumeSlider.SetValueWithoutNotify(SettingsManager.MasterVolume);
                if (volumeValueText != null)
                    volumeValueText.text = $"{Mathf.RoundToInt(SettingsManager.MasterVolume * 100f)}%";
            }

            if (musicSlider != null)
            {
                musicSlider.SetValueWithoutNotify(SettingsManager.MusicVolume);
                if (musicValueText != null)
                    musicValueText.text = $"{Mathf.RoundToInt(SettingsManager.MusicVolume * 100f)}%";
            }

            if (sfxSlider != null)
            {
                sfxSlider.SetValueWithoutNotify(SettingsManager.SfxVolume);
                if (sfxValueText != null)
                    sfxValueText.text = $"{Mathf.RoundToInt(SettingsManager.SfxVolume * 100f)}%";
            }

            if (brightnessSlider != null)
            {
                brightnessSlider.SetValueWithoutNotify(SettingsManager.Brightness);
                if (brightnessValueText != null)
                    brightnessValueText.text = $"{Mathf.RoundToInt(SettingsManager.Brightness * 100f)}%";
            }

            bool beauty = SettingsManager.IsBeautyMode;
            if (beautyLabel != null) beautyLabel.color = beauty ? ActiveTextColor : InactiveTextColor;
            if (performanceLabel != null) performanceLabel.color = !beauty ? ActiveTextColor : InactiveTextColor;

            bool full = SettingsManager.Fullscreen;
            if (fullscreenOnLabel != null) fullscreenOnLabel.color = full ? ActiveTextColor : InactiveTextColor;
            if (fullscreenOffLabel != null) fullscreenOffLabel.color = !full ? ActiveTextColor : InactiveTextColor;

            if (resolutionValueText != null)
                resolutionValueText.text = SettingsManager.GetResolutionLabel(SettingsManager.ResolutionIndex);
        }
    }
}
