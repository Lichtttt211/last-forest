using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LastForest
{
    /// <summary>
    /// Pure-UI animated On-Screen Controls & HUD overlays (zero gameplay logic).
    /// Styled in LAST FOREST / Little Nightmares aesthetic using The Wildeast font.
    ///
    /// Teammate usage:
    ///   HUDPromptsUI.Instance.ShowPrompt("E", "to Open");
    ///   HUDPromptsUI.Instance.ShowPrompt("Shift", "to Run");
    ///   HUDPromptsUI.Instance.ShowPrompt("Ctrl", "to Crouch");
    ///   HUDPromptsUI.Instance.TriggerPressAndHide();
    ///   HUDPromptsUI.Instance.HidePrompt();
    /// </summary>
    public class HUDPromptsUI : MonoBehaviour
    {
        public static HUDPromptsUI Instance { get; private set; }

        [Header("Animated On-Screen Control Prompt (Bottom Center)")]
        public CanvasGroup promptGroup;
        public RectTransform promptContainer;
        public TMP_Text prefixText;
        public RectTransform keycapRect;
        public Image keycapOutline;
        public Image keycapGlow;
        public TMP_Text keycapText;
        public TMP_Text actionText;

        [Header("Prompt Animation Tuning")]
        public float slideOffsetY = 22f;
        public float fadeInDuration = 0.42f;
        public float fadeOutDuration = 0.30f;
        public float floatAmplitude = 3.2f;
        public float floatSpeed = 2.1f;
        public float keycapPulseScale = 0.055f;
        public float keycapPulseSpeed = 2.6f;

        [Header("Subtitle")]
        public CanvasGroup subtitleGroup;
        public TMP_Text subtitleText;

        [Header("Checkpoint Toast")]
        public CanvasGroup toastGroup;
        public TMP_Text toastText;

        [Header("Area / Chapter Banner")]
        public CanvasGroup bannerGroup;
        public TMP_Text bannerChapterText;
        public TMP_Text bannerAreaText;

        [Header("Danger Vignette")]
        public Image dangerVignette;

        private Vector2 basePromptPos;
        private bool promptVisible;
        private bool isPressAnimating;
        private float promptBlend; // 0 = hidden, 1 = visible
        private float pressFlash;
        private float pressScaleBump = 1f;
        private float dangerLevel;

        private Coroutine switchCo;
        private Coroutine pressCo;
        private Coroutine subtitleCo;
        private Coroutine toastCo;
        private Coroutine bannerCo;

        private static readonly Color KeyOutlineIdle = new Color(0.95f, 0.93f, 0.88f, 0.92f);
        private static readonly Color KeyOutlineFlash = new Color(1f, 0.96f, 0.82f, 1f);

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            if (promptContainer != null)
                basePromptPos = promptContainer.anchoredPosition;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Start()
        {
            promptBlend = 0f;
            promptVisible = false;
            ApplyPromptPose(0f);
            SetAlpha(subtitleGroup, 0f);
            SetAlpha(toastGroup, 0f);
            SetAlpha(bannerGroup, 0f);
            SetDangerLevel(0f);
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;

            // Smooth fade/slide blend
            float target = promptVisible ? 1f : 0f;
            float speed = promptVisible ? (1f / Mathf.Max(0.05f, fadeInDuration)) : (1f / Mathf.Max(0.05f, fadeOutDuration));
            promptBlend = Mathf.MoveTowards(promptBlend, target, dt * speed);
            ApplyPromptPose(promptBlend);

            if (dangerVignette != null && dangerLevel > 0.01f)
            {
                float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 5.5f);
                Color c = dangerVignette.color;
                c.a = dangerLevel * 0.55f * pulse;
                dangerVignette.color = c;
            }
        }

        private void ApplyPromptPose(float linearBlend)
        {
            if (promptGroup == null || promptContainer == null) return;

            // EaseOutCubic for silky slide-up and fade
            float eased = 1f - Mathf.Pow(1f - Mathf.Clamp01(linearBlend), 3f);
            promptGroup.alpha = eased;

            float t = Time.unscaledTime;
            float idleFloat = promptVisible ? Mathf.Sin(t * floatSpeed) * floatAmplitude * eased : 0f;
            float slideY = Mathf.Lerp(-slideOffsetY, 0f, eased);
            promptContainer.anchoredPosition = basePromptPos + new Vector2(0f, slideY + idleFloat);

            float containerScale = Mathf.Lerp(0.92f, 1.0f, eased);
            promptContainer.localScale = new Vector3(containerScale, containerScale, 1f);

            if (keycapRect != null)
            {
                float idlePulse = 1f + Mathf.Sin(t * keycapPulseSpeed) * keycapPulseScale * eased;
                float s = isPressAnimating ? pressScaleBump : idlePulse;
                keycapRect.localScale = new Vector3(s, s, 1f);
            }

            if (keycapOutline != null)
            {
                keycapOutline.color = Color.Lerp(KeyOutlineIdle, KeyOutlineFlash, pressFlash);
            }

            if (keycapGlow != null)
            {
                float glowBreath = 0.14f + 0.10f * (0.5f + 0.5f * Mathf.Sin(t * keycapPulseSpeed));
                Color g = keycapGlow.color;
                g.a = (glowBreath + pressFlash * 0.55f) * eased;
                keycapGlow.color = g;
            }
        }

        /// <summary>
        /// Displays an animated on-screen control prompt at bottom-center, e.g.:
        ///   ShowPrompt("E", "to Open")
        ///   ShowPrompt("Shift", "to Run")
        ///   ShowPrompt("Ctrl", "to Crouch")
        /// </summary>
        public void ShowPrompt(string keyLabel, string actionDescription, string prefix = "Press")
        {
            if (switchCo != null) StopCoroutine(switchCo);
            if (pressCo != null) { StopCoroutine(pressCo); isPressAnimating = false; pressFlash = 0f; pressScaleBump = 1f; }

            if (promptBlend > 0.15f && promptVisible)
            {
                switchCo = StartCoroutine(SmoothSwapRoutine(prefix, keyLabel, actionDescription));
            }
            else
            {
                ApplyPromptTexts(prefix, keyLabel, actionDescription);
                promptVisible = true;
            }
        }

        public void HidePrompt()
        {
            if (switchCo != null) StopCoroutine(switchCo);
            promptVisible = false;
        }

        /// <summary>
        /// Plays a crisp tactile press-squish + glow flash animation on the keycap, then optionally hides it.
        /// </summary>
        public void TriggerPressFeedback(bool hideAfter = false)
        {
            if (pressCo != null) StopCoroutine(pressCo);
            pressCo = StartCoroutine(PressFeedbackRoutine(hideAfter));
        }

        // Backward-compatible aliases
        public void ShowInteract(string keyLabel, string actionDescription) => ShowPrompt(keyLabel, actionDescription);
        public void HideInteract() => HidePrompt();

        private void ApplyPromptTexts(string prefix, string keyLabel, string actionDescription)
        {
            if (prefixText != null) prefixText.text = prefix;
            if (keycapText != null) keycapText.text = keyLabel;
            if (actionText != null) actionText.text = actionDescription;

            // Dynamically size keycap: perfect sketchy circle for 1-char keys ("E"), sleek pill for "Shift" / "Ctrl"
            if (keycapRect != null)
            {
                int len = string.IsNullOrEmpty(keyLabel) ? 1 : keyLabel.Length;
                float targetW = len <= 1 ? 66f : Mathf.Max(104f, 44f + len * 20f);
                var le = keycapRect.GetComponent<LayoutElement>();
                if (le != null)
                {
                    le.preferredWidth = targetW;
                    le.minWidth = targetW;
                }
                keycapRect.sizeDelta = new Vector2(targetW, 66f);
            }

            if (promptContainer != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate(promptContainer);
        }

        private IEnumerator SmoothSwapRoutine(string prefix, string keyLabel, string actionDescription)
        {
            promptVisible = false;
            while (promptBlend > 0.04f)
                yield return null;

            ApplyPromptTexts(prefix, keyLabel, actionDescription);
            promptVisible = true;
            switchCo = null;
        }

        private IEnumerator PressFeedbackRoutine(bool hideAfter)
        {
            isPressAnimating = true;
            MenuAudioController.Instance?.PlayHover();

            // 1. Quick tactile squish down
            float t = 0f;
            while (t < 0.08f)
            {
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / 0.08f);
                pressScaleBump = Mathf.Lerp(1f, 0.84f, u);
                pressFlash = u;
                yield return null;
            }

            // 2. Elastic pop back up + fade flash
            t = 0f;
            while (t < 0.22f)
            {
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / 0.22f);
                pressScaleBump = Mathf.Lerp(0.84f, 1.0f, 1f - Mathf.Pow(1f - u, 3f)) + Mathf.Sin(u * Mathf.PI) * 0.12f;
                pressFlash = 1f - u;
                yield return null;
            }

            pressScaleBump = 1f;
            pressFlash = 0f;
            isPressAnimating = false;

            if (hideAfter)
                promptVisible = false;

            pressCo = null;
        }

        public void ShowSubtitle(string line, float duration = 3.5f)
        {
            if (subtitleGroup == null || subtitleText == null) return;
            subtitleText.text = line;
            if (subtitleCo != null) StopCoroutine(subtitleCo);
            subtitleCo = StartCoroutine(FadeHoldFade(subtitleGroup, 0.35f, duration, 0.55f));
        }

        public void ShowToast(string message, float duration = 2.2f)
        {
            if (toastGroup == null || toastText == null) return;
            toastText.text = message;
            if (toastCo != null) StopCoroutine(toastCo);
            toastCo = StartCoroutine(FadeHoldFade(toastGroup, 0.3f, duration, 0.6f));
        }

        public void ShowAreaBanner(string chapter, string areaName, float duration = 3.2f)
        {
            if (bannerGroup == null) return;
            if (bannerChapterText != null) bannerChapterText.text = chapter;
            if (bannerAreaText != null) bannerAreaText.text = areaName;
            if (bannerCo != null) StopCoroutine(bannerCo);
            bannerCo = StartCoroutine(FadeHoldFade(bannerGroup, 0.65f, duration, 0.9f));
        }

        public void SetDangerLevel(float normalized01)
        {
            dangerLevel = Mathf.Clamp01(normalized01);
            if (dangerVignette != null && dangerLevel <= 0.01f)
            {
                Color c = dangerVignette.color;
                c.a = 0f;
                dangerVignette.color = c;
            }
        }

        private IEnumerator FadeHoldFade(CanvasGroup g, float fadeIn, float hold, float fadeOut)
        {
            float t = 0f;
            while (t < fadeIn)
            {
                t += Time.unscaledDeltaTime;
                g.alpha = Mathf.Clamp01(t / fadeIn);
                yield return null;
            }
            g.alpha = 1f;
            yield return new WaitForSecondsRealtime(hold);
            t = 0f;
            while (t < fadeOut)
            {
                t += Time.unscaledDeltaTime;
                g.alpha = 1f - Mathf.Clamp01(t / fadeOut);
                yield return null;
            }
            g.alpha = 0f;
        }

        private static void SetAlpha(CanvasGroup g, float a)
        {
            if (g != null) g.alpha = a;
        }
    }
}
