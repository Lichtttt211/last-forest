using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace LastForest
{
    /// <summary>
    /// Pure-UI plug-and-play Pause Menu Prefab controller (Little Nightmares II style).
    /// Includes shared floating Settings + Keyboard Mappings (Controls).
    /// Drop PF_PauseMenuUI into any gameplay scene; Esc pauses/resumes automatically.
    /// </summary>
    public class PauseMenuUI : MonoBehaviour
    {
        public static PauseMenuUI Instance { get; private set; }

        [Header("Scene Config")]
        public string mainMenuSceneName = "MainMenu";
        public bool listenForEscapeKey = true;
        [Tooltip("Enable only in PauseMenu preview scene. Keep FALSE in actual gameplay scenes!")]
        public bool openOnStart = false;
        public GameObject resumeHintOverlay;

        [Header("Panels")]
        public CanvasGroup rootGroup;
        public GameObject pauseTitleBlock;
        public CanvasGroup pauseButtonsPanel;
        public CanvasGroup settingsPanel;
        public CanvasGroup controlsPanel;
        public Image brightnessOverlay;
        public TMP_Text bottomHintText;
        public BottomKeyHintBarUI bottomHintBar;

        [Header("Shared Sub-Panels")]
        public SettingsPanelUI settingsUI;
        public ControlsPanelUI controlsUI;

        [Header("Pause Buttons")]
        public Button resumeButton;
        public Button restartCheckpointButton;
        public Button guideButton;
        public Button settingsButton;
        public Button exitToMainMenuButton;
        public Button exitToDesktopButton;

        [Header("Teammate Integration Hooks")]
        public UnityEvent onPaused;
        public UnityEvent onResumed;
        public UnityEvent onRestartCheckpoint;

        public System.Action customRestartHandler;
        public System.Action onBeforeExitMainMenu;

        public bool IsPaused { get; private set; }

        private enum PauseState { Buttons, Settings, Controls }
        private PauseState state = PauseState.Buttons;

        // Runtime URP Gaussian Blur Volume khusus saat Pause (memburamkan latar 3D saja, teks UI tetap tajam!)
        private Volume pauseBlurVolume;
        private VolumeProfile pauseBlurProfile;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            SettingsManager.OnBrightnessChanged += HandleBrightnessChanged;
            CreatePauseBlurVolume();
        }

        private void OnDestroy()
        {
            SettingsManager.OnBrightnessChanged -= HandleBrightnessChanged;
            if (pauseBlurProfile != null) Destroy(pauseBlurProfile);
            if (pauseBlurVolume != null) Destroy(pauseBlurVolume.gameObject);
            if (Instance == this) Instance = null;
        }

        private void CreatePauseBlurVolume()
        {
            GameObject volGo = new GameObject("_PauseBackgroundBlurVolume");
            volGo.transform.SetParent(transform, false);
            pauseBlurVolume = volGo.AddComponent<Volume>();
            pauseBlurVolume.isGlobal = true;
            pauseBlurVolume.priority = 120f;
            pauseBlurVolume.weight = 0f;

            pauseBlurProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            DepthOfField dof = pauseBlurProfile.Add<DepthOfField>(true);
            // Bokeh DoF fokus super dekat (0.1m) + focalLength tinggi menghasilkan blur penuh latar belakang yang jauh lebih kuat & lembut!
            dof.mode.Override(DepthOfFieldMode.Bokeh);
            dof.focusDistance.Override(0.1f);
            dof.focalLength.Override(190f);
            dof.aperture.Override(1.0f);
            dof.bladeCount.Override(7);

            pauseBlurVolume.sharedProfile = pauseBlurProfile;
        }

        private void Start()
        {
            BindUI();
            if (guideButton != null) guideButton.gameObject.SetActive(false);
            if (exitToDesktopButton != null) exitToDesktopButton.gameObject.SetActive(false);
            SetPaused(openOnStart, false);
            SettingsManager.ApplyAll();
            HandleBrightnessChanged(SettingsManager.Brightness);
        }

        private void Update()
        {
            if (!listenForEscapeKey) return;
            if (GameOverUI.Instance != null && GameOverUI.Instance.IsVisible) return;
            if (!IsPaused && GuideSystemUI.Instance != null && GuideSystemUI.Instance.IsFieldGuideOpen)
                return;
            if (IsPaused && state == PauseState.Controls && controlsUI != null && controlsUI.IsListeningForKey)
                return;

            var kb = Keyboard.current;
            if (kb == null || !kb.escapeKey.wasPressedThisFrame) return;

            if (!IsPaused)
            {
                SetPaused(true, true);
            }
            else if (state == PauseState.Controls)
            {
                MenuAudioController.Instance?.PlayBack();
                ShowState(PauseState.Settings);
            }
            else if (state == PauseState.Settings)
            {
                MenuAudioController.Instance?.PlayBack();
                ShowState(PauseState.Buttons);
            }
            else
            {
                SetPaused(false, true);
            }
        }

        private void BindUI()
        {
            if (resumeButton != null) resumeButton.onClick.AddListener(() => SetPaused(false, true));
            if (restartCheckpointButton != null) restartCheckpointButton.onClick.AddListener(OnRestartClicked);
            if (guideButton != null) guideButton.onClick.AddListener(OnGuideClicked);
            if (settingsButton != null) settingsButton.onClick.AddListener(() => ShowState(PauseState.Settings));
            if (exitToMainMenuButton != null) exitToMainMenuButton.onClick.AddListener(OnExitMainMenu);
            if (exitToDesktopButton != null) exitToDesktopButton.onClick.AddListener(OnExitDesktop);

            if (settingsUI != null)
            {
                settingsUI.onControlsRequested = () => ShowState(PauseState.Controls);
                settingsUI.onBackRequested = () => ShowState(PauseState.Buttons);
            }

            if (controlsUI != null)
            {
                controlsUI.onBackRequested = () => ShowState(PauseState.Settings);
            }
        }

        public void SetPaused(bool paused, bool playAudio = true)
        {
            IsPaused = paused;
            Time.timeScale = paused ? 0f : 1f;

            // Langsung aktif/nonaktif bersamaan di frame yang sama saat Esc ditekan (0 delay!)
            if (pauseBlurVolume != null)
            {
                pauseBlurVolume.weight = paused ? 1f : 0f;
            }

            if (paused)
            {
                Cursor.visible = true;
                Cursor.lockState = CursorLockMode.None;
                if (playAudio) MenuAudioController.Instance?.PlayConfirm();
                ShowState(PauseState.Buttons);
                onPaused?.Invoke();
            }
            else
            {
                if (playAudio) MenuAudioController.Instance?.PlayBack();
                state = PauseState.Buttons;
                onResumed?.Invoke();
            }

            if (rootGroup != null)
            {
                rootGroup.gameObject.SetActive(paused);
                rootGroup.alpha = paused ? 1f : 0f;
                rootGroup.interactable = paused;
                rootGroup.blocksRaycasts = paused;
            }

            if (resumeHintOverlay != null)
                resumeHintOverlay.SetActive(!paused);
        }

        private void ShowState(PauseState next)
        {
            state = next;
            if (pauseTitleBlock != null) pauseTitleBlock.SetActive(next == PauseState.Buttons);
            SetGroup(pauseButtonsPanel, next == PauseState.Buttons);
            SetGroup(settingsPanel, next == PauseState.Settings);
            SetGroup(controlsPanel, next == PauseState.Controls);

            if (bottomHintBar == null)
            {
                bottomHintBar = GetComponentInChildren<BottomKeyHintBarUI>(true);
            }

            if (bottomHintBar != null)
            {
                if (bottomHintText != null)
                {
                    bottomHintText.text = "";
                    bottomHintText.gameObject.SetActive(false);
                }

                if (next == PauseState.Buttons)
                    bottomHintBar.SetHints(true, "Enter", "Confirm", "Esc", "Resume");
                else if (next == PauseState.Controls)
                    bottomHintBar.SetHints(true, "Click", "Rebind", "Esc", "Back");
                else
                    bottomHintBar.SetHints(true, "Enter", "Confirm", "Esc", "Back");
            }
            else if (bottomHintText != null)
            {
                bottomHintText.text = "";
                bottomHintText.gameObject.SetActive(false);
            }

            if (next == PauseState.Buttons && resumeButton != null)
                EventSystem.current?.SetSelectedGameObject(resumeButton.gameObject);
        }

        private void OnGuideClicked()
        {
            if (GuideSystemUI.Instance != null)
            {
                SetPaused(false, false);
                GuideSystemUI.Instance.OpenFieldGuide(0);
            }
            else
            {
                ShowState(PauseState.Controls);
            }
        }

        private void OnRestartClicked()
        {
            SetPaused(false, false);
            if (customRestartHandler != null)
                customRestartHandler.Invoke();
            else if (onRestartCheckpoint != null && onRestartCheckpoint.GetPersistentEventCount() > 0)
                onRestartCheckpoint.Invoke();
            else
                SceneLoader.LoadScene(SceneManager.GetActiveScene().name);
        }

        private void OnExitMainMenu()
        {
            Time.timeScale = 1f;
            onBeforeExitMainMenu?.Invoke();
            SceneLoader.LoadScene(mainMenuSceneName);
        }

        private void OnExitDesktop()
        {
            Time.timeScale = 1f;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void HandleBrightnessChanged(float brightness)
        {
            if (brightnessOverlay == null) return;
            if (brightness <= 0.5f)
                brightnessOverlay.color = new Color(0f, 0f, 0f, Mathf.Lerp(0.45f, 0f, brightness / 0.5f));
            else
                brightnessOverlay.color = new Color(1f, 0.98f, 0.94f, Mathf.Lerp(0f, 0.10f, (brightness - 0.5f) / 0.5f));
        }

        private static void SetGroup(CanvasGroup g, bool visible)
        {
            if (g == null) return;
            g.gameObject.SetActive(visible);
            g.alpha = visible ? 1f : 0f;
            g.interactable = visible;
            g.blocksRaycasts = visible;
        }
    }
}
