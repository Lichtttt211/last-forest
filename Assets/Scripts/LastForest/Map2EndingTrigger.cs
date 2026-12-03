using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace LastForest
{
    /// <summary>
    /// Trigger penutup di ujung jalur akhir Map 2 (Map2_Showcase):
    /// Saat Aru memasuki zona ini, layar fade-in ke hitam pekat, lalu di tengah layar muncul tulisan
    /// "The End..." menggunakan font UI resmi (The Wildeast SDF), kemudian kembali ke MainMenu dengan mulus.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class Map2EndingTrigger : MonoBehaviour
    {
        public static bool IsEndingActive { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetEndingFlag() => IsEndingActive = false;

        [Header("Teks & Font Ending")]
        public string endingMessage = "The End...";
        public TMP_FontAsset uiFont;
        public float fontSize = 96f;
        public Color textColor = new Color(0.95f, 0.94f, 0.90f, 1f);

        [Header("Durasi Animasi Ending")]
        [Tooltip("Durasi layar memudar ke hitam pekat (detik).")]
        public float fadeToBlackDuration = 2.0f;
        [Tooltip("Jeda singkat di layar hitam sebelum tulisan muncul (detik).")]
        public float delayBeforeText = 0.55f;
        [Tooltip("Durasi fade-in tulisan 'The End...' (detik).")]
        public float textFadeInDuration = 1.6f;
        [Tooltip("Lama tulisan bertahan di layar sebelum kembali ke Main Menu (detik).")]
        public float holdDuration = 4.0f;
        [Tooltip("Durasi fade-out tulisan sebelum pindah ke Main Menu (detik).")]
        public float textFadeOutDuration = 1.2f;

        [Header("Navigasi Setelah Ending")]
        public bool returnToMainMenuAfterHold = true;
        public string mainMenuSceneName = "MainMenu";

        [Header("Gizmo Scene View")]
        public bool showGizmo = true;

        private BoxCollider triggerBox;
        private Transform playerTransform;
        private bool triggered = false;
        private float savedAudioListenerVolume = 1f;
        private bool modifiedAudioVolume = false;

        private void Awake()
        {
            triggerBox = GetComponent<BoxCollider>();
            if (triggerBox != null) triggerBox.isTrigger = true;
        }

        private void OnValidate()
        {
            BoxCollider box = GetComponent<BoxCollider>();
            if (box != null && !box.isTrigger) box.isTrigger = true;
        }

        private void OnDestroy()
        {
            if (triggered) IsEndingActive = false;
            if (modifiedAudioVolume)
            {
                AudioListener.volume = savedAudioListenerVolume;
                modifiedAudioVolume = false;
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (triggered || other == null) return;
            if (IsPlayerCollider(other))
            {
                BeginEndingSequence();
            }
        }

        private void Update()
        {
            if (triggered || triggerBox == null) return;

            if (playerTransform == null)
            {
                PlayerMovement pm = FindFirstObjectByType<PlayerMovement>();
                if (pm != null) playerTransform = pm.transform;
            }

            if (playerTransform != null && triggerBox.bounds.Contains(playerTransform.position + Vector3.up * 0.5f))
            {
                BeginEndingSequence();
            }
        }

        private bool IsPlayerCollider(Collider other)
        {
            if (other.CompareTag("Player")) return true;
            if (other.GetComponentInParent<PlayerMovement>() != null) return true;
            if (playerTransform != null && (other.transform == playerTransform || other.transform.IsChildOf(playerTransform))) return true;
            return false;
        }

        private void BeginEndingSequence()
        {
            if (triggered) return;
            triggered = true;
            IsEndingActive = true;
            StartCoroutine(EndingSequenceRoutine());
        }

        private IEnumerator EndingSequenceRoutine()
        {
            // 1. Hentikan kontrol player & pastikan Pause/HUD bersih selama ending
            PlayerMovement pm = playerTransform != null
                ? playerTransform.GetComponent<PlayerMovement>()
                : FindFirstObjectByType<PlayerMovement>();

            if (pm != null)
            {
                pm.enabled = false;
                Animator anim = pm.GetComponent<Animator>();
                if (anim != null)
                {
                    anim.SetBool("isMoving", false);
                    anim.SetBool("isFalling", false);
                    anim.SetBool("isCrouching", false);
                }
            }

            if (HUDPromptsUI.Instance != null) HUDPromptsUI.Instance.HidePrompt();
            if (PauseMenuUI.Instance != null)
            {
                PauseMenuUI.Instance.SetPaused(false);
                PauseMenuUI.Instance.enabled = false;
            }

            // 2. Bangun Canvas layar hitam + tulisan "The End..." tepat di tengah layar
            TMP_FontAsset resolvedFont = ResolveUiFont();

            GameObject canvasGo = new GameObject("Map2_TheEnd_Canvas");
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10050;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // Tirai hitam full-screen
            GameObject bgGo = new GameObject("BlackCurtain");
            bgGo.transform.SetParent(canvasGo.transform, false);
            RectTransform bgRt = bgGo.AddComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;

            Image bgImg = bgGo.AddComponent<Image>();
            bgImg.color = new Color(0f, 0f, 0f, 0f);
            bgImg.raycastTarget = true;

            // Tulisan "The End..." di tengah
            GameObject textGo = new GameObject("TheEnd_Text");
            textGo.transform.SetParent(canvasGo.transform, false);
            RectTransform textRt = textGo.AddComponent<RectTransform>();
            textRt.anchorMin = new Vector2(0.5f, 0.5f);
            textRt.anchorMax = new Vector2(0.5f, 0.5f);
            textRt.pivot = new Vector2(0.5f, 0.5f);
            textRt.anchoredPosition = Vector2.zero;
            textRt.sizeDelta = new Vector2(1200f, 240f);

            TextMeshProUGUI tmp = textGo.AddComponent<TextMeshProUGUI>();
            if (resolvedFont != null) tmp.font = resolvedFont;
            tmp.text = string.IsNullOrEmpty(endingMessage) ? "The End..." : endingMessage;
            tmp.fontSize = fontSize;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.characterSpacing = 4f;
            tmp.raycastTarget = false;
            tmp.color = new Color(textColor.r, textColor.g, textColor.b, 0f);

            // 3. Fade in layar hitam + redam seluruh audio scene secara halus
            savedAudioListenerVolume = AudioListener.volume;
            modifiedAudioVolume = true;

            float elapsed = 0f;
            float fadeDur = Mathf.Max(0.2f, fadeToBlackDuration);
            while (elapsed < fadeDur)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / fadeDur);
                float smooth = t * t * (3f - 2f * t);
                bgImg.color = new Color(0f, 0f, 0f, smooth);
                AudioListener.volume = Mathf.Lerp(savedAudioListenerVolume, 0f, smooth);
                yield return null;
            }
            bgImg.color = Color.black;
            AudioListener.volume = 0f;

            // 4. Jeda singkat di layar hitam pekat
            if (delayBeforeText > 0f)
                yield return new WaitForSecondsRealtime(delayBeforeText);

            // 5. Fade in tulisan "The End..." di tengah layar
            elapsed = 0f;
            float textInDur = Mathf.Max(0.2f, textFadeInDuration);
            while (elapsed < textInDur)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / textInDur);
                float smooth = t * t * (3f - 2f * t);
                tmp.color = new Color(textColor.r, textColor.g, textColor.b, smooth);
                yield return null;
            }
            tmp.color = new Color(textColor.r, textColor.g, textColor.b, 1f);

            // 6. Tahan tulisan (bisa juga skip cepat setelah 1.2 detik dengan Enter/Space/Esc/Klik)
            float holdElapsed = 0f;
            float holdTarget = Mathf.Max(0.5f, holdDuration);
            while (holdElapsed < holdTarget)
            {
                holdElapsed += Time.unscaledDeltaTime;
                if (returnToMainMenuAfterHold && holdElapsed >= 1.2f && WasAnyContinueInputPressed())
                    break;
                yield return null;
            }

            if (!returnToMainMenuAfterHold)
                yield break;

            // 7. Fade out tulisan "The End..."
            elapsed = 0f;
            float textOutDur = Mathf.Max(0.2f, textFadeOutDuration);
            while (elapsed < textOutDur)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / textOutDur);
                float smooth = 1f - (t * t * (3f - 2f * t));
                tmp.color = new Color(textColor.r, textColor.g, textColor.b, smooth);
                yield return null;
            }
            tmp.color = new Color(textColor.r, textColor.g, textColor.b, 0f);

            yield return new WaitForSecondsRealtime(0.25f);

            // 8. Bersihkan objek gameplay DontDestroyOnLoad, pulihkan volume audio, & kembali ke Main Menu
            AudioListener.volume = savedAudioListenerVolume;
            modifiedAudioVolume = false;
            LastForestGameplayBridge.CleanupPersistentGameplayBeforeMainMenu();

            if (SceneLoader.CanLoadScene(mainMenuSceneName))
            {
                SceneManager.LoadScene(mainMenuSceneName, LoadSceneMode.Single);
            }
        }

        private TMP_FontAsset ResolveUiFont()
        {
            if (uiFont != null) return uiFont;

            // Cari font UI aktif (The Wildeast SDF) dari komponen UI yang sudah ada di scene
            if (HUDPromptsUI.Instance != null && HUDPromptsUI.Instance.actionText != null && HUDPromptsUI.Instance.actionText.font != null)
                return HUDPromptsUI.Instance.actionText.font;

            TMP_Text[] anyTexts = FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < anyTexts.Length; i++)
            {
                if (anyTexts[i] != null && anyTexts[i].font != null && anyTexts[i].font.name.Contains("Wildeast"))
                    return anyTexts[i].font;
            }

            return TMP_Settings.defaultFontAsset;
        }

        private static bool WasAnyContinueInputPressed()
        {
            var kb = Keyboard.current;
            if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame))
                return true;
            var mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame)
                return true;
            return false;
        }

        private void OnDrawGizmos()
        {
            if (!showGizmo) return;
            BoxCollider box = triggerBox != null ? triggerBox : GetComponent<BoxCollider>();
            if (box == null) return;

            Matrix4x4 prev = Gizmos.matrix;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(0.95f, 0.78f, 0.20f, 0.22f);
            Gizmos.DrawCube(box.center, box.size);
            Gizmos.color = new Color(1.0f, 0.85f, 0.30f, 0.92f);
            Gizmos.DrawWireCube(box.center, box.size);
            Gizmos.matrix = prev;
        }
    }
}
