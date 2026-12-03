using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace LastForest
{
    /// <summary>
    /// Modular, plug-and-play Main Menu controller for LAST FOREST:
    /// New Game, Load Game, Settings (with Controls / Keyboard Mappings), Quit.
    /// Teammates only need to set 'gameplaySceneName' in Inspector to hook their own level!
    /// </summary>
    public class MainMenuController : MonoBehaviour
    {
        [Header("Scene Config (Change to your teammate's first level name)")]
        public string gameplaySceneName = "Map1_Showcase";
        public string introCutsceneSceneName = "IntroCutscene";
        [Tooltip("Durasi fade in ke layar hitam sebelum masuk ke cutscene intro saat klik New Game (detik).")]
        public float newGameFadeToBlackDuration = 2.0f;

        [Header("Panels")]
        public GameObject titleBlock;
        public CanvasGroup mainMenuPanel;
        public CanvasGroup loadGamePanel;
        public CanvasGroup settingsPanel;
        public CanvasGroup controlsPanel;
        public CanvasGroup quitConfirmPanel;

        [Header("Shared Sub-Panel Controllers")]
        public SettingsPanelUI settingsUI;
        public ControlsPanelUI controlsUI;
        public LoadGamePanelUI loadGameUI;

        [Header("Overlays")]
        public CanvasGroup fadeOverlay;
        public Image brightnessOverlay;
        public TMP_Text bottomHintText;
        public BottomKeyHintBarUI bottomHintBar;
        public TMP_Text statusNoticeText;

        [Header("Main Buttons")]
        public Button newGameButton;
        public Button loadGameButton;
        public Button settingsButton;
        public Button quitButton;
        public TMP_Text loadGameSubtitle;

        [Header("Load Panel Widgets")]
        public TMP_Text saveInfoTitle;
        public TMP_Text saveInfoDetails;
        public Button loadConfirmButton;
        public Button deleteSaveButton;
        public Button loadBackButton;

        [Header("Quit Panel Widgets")]
        public Button quitYesButton;
        public Button quitNoButton;

        private enum MenuState { Main, Load, Settings, Controls, QuitConfirm }
        private MenuState currentState = MenuState.Main;
        private bool isTransitioning = false;

        private void Awake()
        {
            SettingsManager.OnBrightnessChanged += HandleBrightnessChanged;
        }

        private void OnDestroy()
        {
            SettingsManager.OnBrightnessChanged -= HandleBrightnessChanged;
        }

        private void Start()
        {
            LastForestGameplayBridge.CleanupPersistentGameplayBeforeMainMenu();
            Time.timeScale = 1f;
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;

            // Bind tombol LEBIH DULU sebelum SettingsManager agar tombol PASTI aktif 100%!
            BindButtons();
            RefreshLoadState();
            SwitchPanel(MenuState.Main);

            SettingsManager.ApplyAll();
            HandleBrightnessChanged(SettingsManager.Brightness);

            if (fadeOverlay != null)
            {
                fadeOverlay.alpha = 1f;
                fadeOverlay.blocksRaycasts = true;
                StartCoroutine(FadeCanvasGroup(fadeOverlay, 1f, 0f, 0.45f, false));
            }
        }

        private void Update()
        {
            if (isTransitioning) return;

            // Let ControlsPanelUI handle Escape while listening for a new keybind
            if (currentState == MenuState.Controls && controlsUI != null && controlsUI.IsListeningForKey)
                return;

            var kb = Keyboard.current;
            if (kb == null) return;

            if (kb.escapeKey.wasPressedThisFrame)
            {
                if (currentState == MenuState.Controls)
                {
                    MenuAudioController.Instance?.PlayBack();
                    ShowSettingsPanel();
                }
                else if (currentState != MenuState.Main)
                {
                    MenuAudioController.Instance?.PlayBack();
                    ShowMainMenu();
                }
                else
                {
                    MenuAudioController.Instance?.PlayConfirm();
                    ShowQuitConfirm();
                }
            }
        }

        private void BindButtons()
        {
            if (newGameButton != null) newGameButton.onClick.AddListener(OnNewGameClicked);
            if (loadGameButton != null) loadGameButton.onClick.AddListener(ShowLoadPanel);
            if (settingsButton != null) settingsButton.onClick.AddListener(ShowSettingsPanel);
            if (quitButton != null) quitButton.onClick.AddListener(ShowQuitConfirm);

            if (loadGameUI == null && loadGamePanel != null)
            {
                loadGameUI = loadGamePanel.GetComponentInChildren<LoadGamePanelUI>(true);
            }

            if (loadGameUI != null)
            {
                loadGameUI.onSlotSelected = OnLoadSlotSelected;
                loadGameUI.onBackRequested = ShowMainMenu;
                if (loadBackButton == null) loadBackButton = loadGameUI.backButton;
            }
            else
            {
                if (loadConfirmButton != null) loadConfirmButton.onClick.AddListener(OnLoadConfirmClicked);
                if (deleteSaveButton != null) deleteSaveButton.onClick.AddListener(OnDeleteSaveClicked);
                if (loadBackButton != null) loadBackButton.onClick.AddListener(() => { MenuAudioController.Instance?.PlayBack(); ShowMainMenu(); });
            }

            if (settingsUI != null)
            {
                settingsUI.onControlsRequested = ShowControlsPanel;
                settingsUI.onBackRequested = ShowMainMenu;
            }

            if (controlsUI != null)
            {
                controlsUI.onBackRequested = ShowSettingsPanel;
            }

            if (quitYesButton != null) quitYesButton.onClick.AddListener(OnQuitConfirmClicked);
            if (quitNoButton != null) quitNoButton.onClick.AddListener(() => { MenuAudioController.Instance?.PlayBack(); ShowMainMenu(); });
        }

        private void OnNewGameClicked()
        {
            if (isTransitioning) return;
            ZonaCheckpoint.ResetCheckpoint();
            SaveSystem.ShouldLoadSave = false;
            int slot = SaveSystem.FindSlotForNewGame();
            SaveSystem.CreateNewGameSave(slot, gameplaySceneName);
            StartCoroutine(TransitionNewGameToCutsceneRoutine());
        }

        private void OnLoadSlotSelected(int slotIdx, SaveData data)
        {
            if (isTransitioning) return;
            SaveSystem.ActiveSlot = slotIdx;

            if (data != null)
            {
                SaveSystem.ShouldLoadSave = true;
                string targetScene = string.IsNullOrEmpty(data.sceneName) ? gameplaySceneName : data.sceneName;
                StartCoroutine(TransitionToScene(targetScene));
            }
            else
            {
                ZonaCheckpoint.ResetCheckpoint();
                SaveSystem.ShouldLoadSave = false;
                SaveSystem.CreateNewGameSave(slotIdx, gameplaySceneName);
                StartCoroutine(TransitionNewGameToCutsceneRoutine());
            }
        }

        private IEnumerator TransitionNewGameToCutsceneRoutine()
        {
            isTransitioning = true;

            float fadeDur = Mathf.Max(0.2f, newGameFadeToBlackDuration);
            MenuAudioController.Instance?.FadeOutAmbient(fadeDur);

            if (fadeOverlay != null)
            {
                fadeOverlay.transform.SetAsLastSibling();
                fadeOverlay.gameObject.SetActive(true);
                yield return FadeCanvasGroup(fadeOverlay, fadeOverlay.alpha, 1f, fadeDur, true);
            }
            else
            {
                yield return new WaitForSecondsRealtime(fadeDur);
            }

            // Tanpa layar loading: langsung masuk ke scene IntroCutscene!
            if (SceneLoader.CanLoadScene(introCutsceneSceneName))
            {
                SceneManager.LoadScene(introCutsceneSceneName, LoadSceneMode.Single);
                yield break;
            }

            // Fallback jika IntroCutscene belum ada di Build Settings
            if (SceneLoader.CanLoadScene(gameplaySceneName))
            {
                SceneManager.LoadScene(gameplaySceneName, LoadSceneMode.Single);
                yield break;
            }

            isTransitioning = false;
        }

        private void ShowLoadPanel()
        {
            if (isTransitioning) return;
            RefreshLoadState();
            SwitchPanel(MenuState.Load);
        }

        private void OnLoadConfirmClicked()
        {
            if (isTransitioning) return;
            var data = SaveSystem.Load();
            if (data == null) return;

            SaveSystem.ShouldLoadSave = true;
            string targetScene = string.IsNullOrEmpty(data.sceneName) ? gameplaySceneName : data.sceneName;
            StartCoroutine(TransitionToScene(targetScene));
        }

        private void OnDeleteSaveClicked()
        {
            SaveSystem.DeleteSave();
            RefreshLoadState();
        }

        private void ShowSettingsPanel()
        {
            if (isTransitioning) return;
            SwitchPanel(MenuState.Settings);
        }

        private void ShowControlsPanel()
        {
            if (isTransitioning) return;
            SwitchPanel(MenuState.Controls);
        }

        private void ShowQuitConfirm()
        {
            if (isTransitioning) return;
            SwitchPanel(MenuState.QuitConfirm);
        }

        private void ShowMainMenu()
        {
            if (isTransitioning) return;
            RefreshLoadState();
            SwitchPanel(MenuState.Main);
        }

        private void OnQuitConfirmClicked()
        {
            if (isTransitioning) return;
            StartCoroutine(QuitRoutine());
        }

        private void RefreshLoadState()
        {
            bool hasSave = SaveSystem.HasSave();
            var data = hasSave ? SaveSystem.Load() : null;

            if (loadGameSubtitle != null)
            {
                loadGameSubtitle.text = "";
                loadGameSubtitle.gameObject.SetActive(false);
            }

            if (saveInfoTitle != null)
                saveInfoTitle.text = data != null ? data.checkpointName : "No Saved Journey";

            if (saveInfoDetails != null)
            {
                if (data != null)
                {
                    int mins = Mathf.FloorToInt(data.playTimeSeconds / 60f);
                    int secs = Mathf.FloorToInt(data.playTimeSeconds % 60f);
                    saveInfoDetails.text = $"Saved: {data.savedAt}   |   Play Time: {mins:00}:{secs:00}";
                }
                else
                {
                    saveInfoDetails.text = "Start a New Game first to create your checkpoint in the forest.";
                }
            }

            if (loadGameUI != null)
            {
                loadGameUI.RefreshSlots();
            }

            if (loadConfirmButton != null)
                loadConfirmButton.interactable = data != null;
            if (deleteSaveButton != null)
                deleteSaveButton.interactable = data != null;
        }

        private void SwitchPanel(MenuState nextState)
        {
            currentState = nextState;

            // Sembunyikan judul besar LAST FOREST di Load Game, Settings, & Controls agar tata letak persis Little Nightmares II!
            if (titleBlock != null)
                titleBlock.SetActive(nextState == MenuState.Main || nextState == MenuState.QuitConfirm);

            SetPanelImmediate(mainMenuPanel, nextState == MenuState.Main);
            SetPanelImmediate(loadGamePanel, nextState == MenuState.Load);
            SetPanelImmediate(settingsPanel, nextState == MenuState.Settings);
            SetPanelImmediate(controlsPanel, nextState == MenuState.Controls);
            SetPanelImmediate(quitConfirmPanel, nextState == MenuState.QuitConfirm);

            UpdateBottomHint();

            GameObject firstSelected = nextState switch
            {
                MenuState.Main => newGameButton != null ? newGameButton.gameObject : null,
                MenuState.Load => loadGameUI != null
                    ? loadGameUI.GetFirstSelectable()
                    : ((loadConfirmButton != null && loadConfirmButton.interactable)
                        ? loadConfirmButton.gameObject
                        : (loadBackButton != null ? loadBackButton.gameObject : null)),
                MenuState.Settings => settingsUI != null && settingsUI.backButton != null ? settingsUI.backButton.gameObject : null,
                MenuState.Controls => controlsUI != null && controlsUI.backButton != null ? controlsUI.backButton.gameObject : null,
                MenuState.QuitConfirm => quitNoButton != null ? quitNoButton.gameObject : null,
                _ => null
            };

            if (firstSelected != null)
                EventSystem.current?.SetSelectedGameObject(firstSelected);
            else if (nextState == MenuState.Load)
                EventSystem.current?.SetSelectedGameObject(null);
        }

        private void UpdateBottomHint()
        {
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

                if (currentState == MenuState.Main)
                {
                    bottomHintBar.SetVisible(false);
                }
                else if (currentState == MenuState.Controls)
                {
                    bottomHintBar.SetHints(true, "Click", "Rebind", "Esc", "Back");
                }
                else
                {
                    bottomHintBar.SetHints(true, "Enter", "Confirm", "Esc", "Back");
                }
                return;
            }

            if (bottomHintText == null) return;
            bottomHintText.text = "";
            bottomHintText.gameObject.SetActive(false);
        }

        private void HandleBrightnessChanged(float brightness)
        {
            if (brightnessOverlay == null) return;
            if (brightness <= 0.5f)
            {
                float darkness = Mathf.Lerp(0.45f, 0f, brightness / 0.5f);
                brightnessOverlay.color = new Color(0f, 0f, 0f, darkness);
            }
            else
            {
                float lift = Mathf.Lerp(0f, 0.10f, (brightness - 0.5f) / 0.5f);
                brightnessOverlay.color = new Color(1f, 0.98f, 0.94f, lift);
            }
        }

        private static void SetPanelImmediate(CanvasGroup group, bool visible)
        {
            if (group == null) return;
            group.gameObject.SetActive(visible);
            group.alpha = visible ? 1f : 0f;
            group.interactable = visible;
            group.blocksRaycasts = visible;
        }

        private IEnumerator FadeCanvasGroup(CanvasGroup group, float from, float to, float duration, bool blockAfter)
        {
            if (group == null) yield break;
            float elapsed = 0f;
            group.alpha = from;
            group.blocksRaycasts = true;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                group.alpha = Mathf.Lerp(from, to, Mathf.Clamp01(elapsed / duration));
                yield return null;
            }
            group.alpha = to;
            group.blocksRaycasts = blockAfter;
        }

        private IEnumerator TransitionToScene(string sceneName)
        {
            isTransitioning = true;

            if (!SceneLoader.CanLoadScene(sceneName))
            {
                if (statusNoticeText != null)
                    statusNoticeText.text = $"Ready to load '{sceneName}' — attach teammate's level in Build Settings.";
                Debug.Log($"[LastForest UI] '{sceneName}' belum ada di Build Settings. Ganti 'Gameplay Scene Name' di Inspector PF_MainMenuUI saat integrasi.");
                isTransitioning = false;
                yield break;
            }

            if (SceneLoader.Instance != null)
            {
                isTransitioning = false;
                SceneLoader.LoadScene(sceneName);
                yield break;
            }

            if (fadeOverlay != null)
                yield return FadeCanvasGroup(fadeOverlay, fadeOverlay.alpha, 1f, 0.65f, true);

            SceneManager.LoadScene(sceneName);
        }

        private IEnumerator QuitRoutine()
        {
            isTransitioning = true;
            if (fadeOverlay != null)
                yield return FadeCanvasGroup(fadeOverlay, fadeOverlay.alpha, 1f, 0.5f, true);

#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
