using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace LastForest
{
    /// <summary>
    /// Pure-UI Game Over / Caught screen Prefab controller.
    /// Teammate usage: GameOverUI.Instance.Show(); or GameOverUI.Instance.Show("YOU WERE CAUGHT");
    /// </summary>
    public class GameOverUI : MonoBehaviour
    {
        public static GameOverUI Instance { get; private set; }

        [Header("Scene Config")]
        public string mainMenuSceneName = "MainMenu";

        [Header("UI References")]
        public CanvasGroup rootGroup;
        public TMP_Text titleText;
        public TMP_Text subtitleText;
        public Button restartButton;
        public Button exitToMainMenuButton;

        [Header("Teammate Hook")]
        public UnityEvent onRestartCheckpoint;

        public System.Action customRestartHandler;
        public System.Action onBeforeExitMainMenu;
        public bool IsVisible => rootGroup != null && rootGroup.gameObject.activeSelf;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Start()
        {
            if (restartButton != null) restartButton.onClick.AddListener(OnRestartClicked);
            if (exitToMainMenuButton != null) exitToMainMenuButton.onClick.AddListener(OnExitMainMenu);

            if (rootGroup != null)
            {
                rootGroup.alpha = 0f;
                rootGroup.interactable = false;
                rootGroup.blocksRaycasts = false;
                rootGroup.gameObject.SetActive(false);
            }
        }

        public void Show(string customTitle = "LOST IN THE FOREST", string customSubtitle = "The darkness claimed you.")
        {
            if (titleText != null) titleText.text = customTitle;
            if (subtitleText != null) subtitleText.text = customSubtitle;

            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            Time.timeScale = 0f;

            if (rootGroup != null)
            {
                rootGroup.gameObject.SetActive(true);
                rootGroup.interactable = true;
                rootGroup.blocksRaycasts = true;
                StartCoroutine(FadeIn());
            }

            if (restartButton != null)
                EventSystem.current?.SetSelectedGameObject(restartButton.gameObject);
        }

        public void Hide()
        {
            Time.timeScale = 1f;
            if (rootGroup != null)
            {
                rootGroup.alpha = 0f;
                rootGroup.interactable = false;
                rootGroup.blocksRaycasts = false;
                rootGroup.gameObject.SetActive(false);
            }
        }

        private IEnumerator FadeIn()
        {
            float t = 0f;
            const float dur = 0.8f;
            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                rootGroup.alpha = Mathf.Clamp01(t / dur);
                yield return null;
            }
            rootGroup.alpha = 1f;
        }

        private void OnRestartClicked()
        {
            Hide();
            if (customRestartHandler != null)
                customRestartHandler.Invoke();
            else if (onRestartCheckpoint != null && onRestartCheckpoint.GetPersistentEventCount() > 0)
                onRestartCheckpoint.Invoke();
            else
                SceneLoader.LoadScene(SceneManager.GetActiveScene().name);
        }

        private void OnExitMainMenu()
        {
            Hide();
            onBeforeExitMainMenu?.Invoke();
            SceneLoader.LoadScene(mainMenuSceneName);
        }
    }
}
