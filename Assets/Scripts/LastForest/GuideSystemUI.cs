using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace LastForest
{
    /// <summary>
    /// Complete Modular Guide System UI for LAST FOREST (Pure UI, zero gameplay logic):
    /// 1) Dynamic Objective Tracker (top-left)
    /// 2) Interactive Tutorial Checklist synced with KeybindManager (auto check-off + chime)
    /// 3) World-Space / Screen-Projected Waypoint Marker with live distance in meters
    /// 4) Contextual Hint System ([H] Hint + automatic idle hint)
    /// 5) 3-Tab In-Game Field Guide / How to Play ([Tab] / [F1] / Pause Menu -> Guide)
    ///
    /// Teammate 1-line API:
    ///   GuideSystemUI.Instance.SetObjective("Find the Key", "Check the wooden table");
    ///   GuideSystemUI.Instance.SetWaypoint(targetTransform, "Exit Door");
    ///   GuideSystemUI.Instance.ClearWaypoint();
    ///   GuideSystemUI.Instance.CompleteStep("Open");
    ///   GuideSystemUI.Instance.ShowHint("Hold Shift to escape danger!", 5f);
    ///   GuideSystemUI.Instance.OpenFieldGuide(0);
    /// </summary>
    public class GuideSystemUI : MonoBehaviour
    {
        public static GuideSystemUI Instance { get; private set; }

        [Serializable]
        public class TutorialStepRow
        {
            public string stepId;
            public string actionDescription;
            public string keybindId;        // Optional KeybindManager id (e.g. "Run", "Crouch", "Jump", "PickUp")
            public string fixedKeyLabel;    // Fallback key label if not a single KeybindManager id (e.g. "WASD", "E")
            public string promptAction;     // Text for bottom-center HUDPromptsUI (e.g. "to Run", "to Crouch", "to Open")
            public TMP_Text checkIconText;
            public TMP_Text labelText;
            public TMP_Text keyBadgeText;
            public Image checkboxBg;
            [HideInInspector] public bool completed;
        }

        [Header("Behavior")]
        public bool listenForTutorialInputs = true;
        public bool syncBottomPromptWithActiveStep = true;
        public float idleHintSeconds = 11f;

        [Header("1. Objective Tracker")]
        public CanvasGroup objectiveGroup;
        public TMP_Text objectiveTitleText;
        public TMP_Text objectiveSubText;
        public Image objectiveDiamondIcon;

        [Header("2. Interactive Tutorial Checklist")]
        public CanvasGroup checklistGroup;
        public TMP_Text checklistProgressText;
        public List<TutorialStepRow> tutorialSteps = new List<TutorialStepRow>();

        [Header("3. World-Space Waypoint Marker")]
        public Transform waypointTarget;
        public string waypointLabel = "Exit Door";
        public CanvasGroup waypointGroup;
        public RectTransform waypointMarkerRect;
        public TMP_Text waypointLabelText;
        public Image waypointDiamondImage;

        [Header("4. Contextual Hint Banner")]
        public CanvasGroup hintBannerGroup;
        public TMP_Text hintBannerText;

        [Header("5. In-Game Field Guide Modal ([Tab] / [F1])")]
        public CanvasGroup fieldGuideGroup;
        public Button tabControlsBtn;
        public TMP_Text tabControlsLabel;
        public Button tabTipsBtn;
        public TMP_Text tabTipsLabel;
        public Button tabIndicatorsBtn;
        public TMP_Text tabIndicatorsLabel;
        public GameObject controlsTabContent;
        public GameObject tipsTabContent;
        public GameObject indicatorsTabContent;
        public TMP_Text dynamicControlsBodyText;
        public Button closeFieldGuideBtn;

        [Header("Quick Bottom-Left Key Legend")]
        public TMP_Text quickLegendText;

        [Header("Teammate Events")]
        public UnityEvent<string> onTutorialStepCompleted;
        public UnityEvent onAllTutorialStepsCompleted;

        public bool IsFieldGuideOpen { get; private set; }

        private float idleTimer = 0f;
        private int hintCursor = 0;
        private int activeTabIndex = 0;
        private Coroutine hintCo;
        private Coroutine objPulseCo;
        private bool allCompletedFired = false;

        private static readonly string[] DefaultHints =
        {
            "Hint: Press  [W A S D]  to move carefully through the shadows.",
            "Hint: Hold  [Shift]  to run quickly when something chases you.",
            "Hint: Hold  [Left Ctrl]  to crouch quietly and hide behind objects.",
            "Hint: Press  [Space]  to leap across gaps and low obstacles.",
            "Hint: Approach doors or levers and press  [E]  to interact.",
            "Hint: Press  [Left Click]  to pick up items and keys along the way.",
            "Hint: Press  [Tab]  anytime to open the Survival Field Guide."
        };

        private static readonly Color ActiveTabColor = new Color(0.98f, 0.96f, 0.91f, 1f);
        private static readonly Color InactiveTabColor = new Color(0.68f, 0.66f, 0.62f, 0.45f);
        private static readonly Color StepActiveColor = new Color(0.96f, 0.94f, 0.89f, 0.96f);
        private static readonly Color StepDoneColor = new Color(0.62f, 0.66f, 0.58f, 0.55f);
        private static readonly Color CheckDoneColor = new Color(0.86f, 0.94f, 0.72f, 0.95f);

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            KeybindManager.OnBindingsChanged += RefreshDynamicKeyLabels;

            BindFieldGuideUI();
        }

        private void OnDestroy()
        {
            KeybindManager.OnBindingsChanged -= RefreshDynamicKeyLabels;
            if (Instance == this) Instance = null;
        }

        private void Start()
        {
            RefreshDynamicKeyLabels();
            RefreshChecklistVisuals();
            CloseFieldGuide(false);

            if (hintBannerGroup != null) hintBannerGroup.alpha = 0f;

            // Default HUD Guide bersih: jangan paksa memunculkan prompt tutorial otomatis saat gameplay dimulai
            listenForTutorialInputs = false;
            syncBottomPromptWithActiveStep = false;
            if (objectiveGroup != null) objectiveGroup.gameObject.SetActive(false);
            if (checklistGroup != null) checklistGroup.gameObject.SetActive(false);
            if (waypointGroup != null) waypointGroup.gameObject.SetActive(false);
            if (hintBannerGroup != null) hintBannerGroup.gameObject.SetActive(false);
            if (quickLegendText != null) quickLegendText.gameObject.SetActive(false);
        }

        private void Update()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;

            bool isPaused = PauseMenuUI.Instance != null && PauseMenuUI.Instance.IsPaused;

            // Toggle Field Guide via Tab (F1 dibiarkan bebas untuk DeveloperDebugPanel)
            if (kb != null && !isPaused)
            {
                bool gameOverOpen = GameOverUI.Instance != null && GameOverUI.Instance.IsVisible;
                if (!gameOverOpen && kb.tabKey.wasPressedThisFrame)
                {
                    if (IsFieldGuideOpen) CloseFieldGuide(true);
                    else OpenFieldGuide(activeTabIndex);
                    return;
                }

                if (IsFieldGuideOpen && kb.escapeKey.wasPressedThisFrame)
                {
                    CloseFieldGuide(true);
                    return;
                }
            }

            if (IsFieldGuideOpen || isPaused) return;

            // Contextual Hint on [H]
            if (kb != null && kb.hKey.wasPressedThisFrame)
            {
                idleTimer = 0f;
                ShowNextContextualHint();
            }

            // World-space Waypoint projection
            UpdateWaypointMarker();

            // Gentle diamond pulse on Objective Tracker
            if (objectiveDiamondIcon != null)
            {
                float s = 1f + 0.08f * Mathf.Sin(Time.unscaledTime * 2.4f);
                objectiveDiamondIcon.transform.localScale = new Vector3(s, s, 1f);
            }

            // Interactive tutorial step detection (syncs live with KeybindManager!)
            if (listenForTutorialInputs && !allCompletedFired)
            {
                DetectTutorialStepInputs(kb, mouse);

                idleTimer += Time.deltaTime;
                if (idleHintSeconds > 0f && idleTimer >= idleHintSeconds)
                {
                    idleTimer = 0f;
                    ShowNextContextualHint();
                }
            }
        }

        private void BindFieldGuideUI()
        {
            if (tabControlsBtn != null)
            {
                tabControlsBtn.onClick.RemoveAllListeners();
                tabControlsBtn.onClick.AddListener(() => SelectFieldGuideTab(0, true));
            }
            if (tabTipsBtn != null)
            {
                tabTipsBtn.onClick.RemoveAllListeners();
                tabTipsBtn.onClick.AddListener(() => SelectFieldGuideTab(1, true));
            }
            if (tabIndicatorsBtn != null)
            {
                tabIndicatorsBtn.onClick.RemoveAllListeners();
                tabIndicatorsBtn.onClick.AddListener(() => SelectFieldGuideTab(2, true));
            }
            if (closeFieldGuideBtn != null)
            {
                closeFieldGuideBtn.onClick.RemoveAllListeners();
                closeFieldGuideBtn.onClick.AddListener(() => CloseFieldGuide(true));
            }
        }

        // ==================== PUBLIC TEAMMATE API ====================

        public void SetObjective(string title, string detail = "")
        {
            if (objectiveTitleText != null) objectiveTitleText.text = title;
            if (objectiveSubText != null) objectiveSubText.text = detail;

            MenuAudioController.Instance?.PlayHover();
            if (objPulseCo != null) StopCoroutine(objPulseCo);
            objPulseCo = StartCoroutine(PulseObjectiveBanner());
        }

        public void SetWaypoint(Transform target, string label)
        {
            waypointTarget = target;
            waypointLabel = label;
        }

        public void ClearWaypoint()
        {
            waypointTarget = null;
            if (waypointGroup != null) waypointGroup.alpha = 0f;
        }

        public void CompleteStep(string stepId)
        {
            bool changed = false;
            foreach (var step in tutorialSteps)
            {
                if (step == null || step.completed) continue;
                if (string.Equals(step.stepId, stepId, StringComparison.OrdinalIgnoreCase))
                {
                    step.completed = true;
                    changed = true;
                    idleTimer = 0f;
                    MenuAudioController.Instance?.PlayConfirm();
                    HUDPromptsUI.Instance?.TriggerPressFeedback(false);
                    onTutorialStepCompleted?.Invoke(step.stepId);
                    break;
                }
            }

            if (!changed) return;

            RefreshChecklistVisuals();

            // Check if all steps finished
            bool allDone = true;
            foreach (var s in tutorialSteps)
            {
                if (s != null && !s.completed) { allDone = false; break; }
            }

            if (allDone && !allCompletedFired)
            {
                allCompletedFired = true;
                HUDPromptsUI.Instance?.ShowToast("Guide Complete — Ready for the Forest", 3.2f);
                HUDPromptsUI.Instance?.HidePrompt();
                onAllTutorialStepsCompleted?.Invoke();
            }
            else if (syncBottomPromptWithActiveStep)
            {
                PushActiveStepPrompt();
            }
        }

        public void ResetTutorialChecklist()
        {
            allCompletedFired = false;
            idleTimer = 0f;
            foreach (var s in tutorialSteps)
                if (s != null) s.completed = false;
            RefreshChecklistVisuals();
            if (syncBottomPromptWithActiveStep) PushActiveStepPrompt();
        }

        public void ShowHint(string message, float duration = 4.5f)
        {
            if (hintBannerGroup == null || hintBannerText == null) return;
            hintBannerText.text = message;
            MenuAudioController.Instance?.PlayHover();
            if (hintCo != null) StopCoroutine(hintCo);
            hintCo = StartCoroutine(FadeHoldFade(hintBannerGroup, 0.35f, duration, 0.65f));
        }

        public void ShowNextContextualHint()
        {
            // Prioritize hint for first incomplete tutorial step if any
            foreach (var s in tutorialSteps)
            {
                if (s != null && !s.completed)
                {
                    string key = ResolveStepKey(s);
                    ShowHint($"Hint: Press  [ {key} ]  —  {s.actionDescription}", 4.5f);
                    return;
                }
            }

            string msg = DefaultHints[hintCursor % DefaultHints.Length];
            hintCursor++;
            ShowHint(msg, 4.5f);
        }

        public void OpenFieldGuide(int tabIndex = 0)
        {
            IsFieldGuideOpen = true;
            RefreshDynamicKeyLabels();
            SelectFieldGuideTab(tabIndex, false);
            MenuAudioController.Instance?.PlayConfirm();

            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;

            if (fieldGuideGroup != null)
            {
                fieldGuideGroup.gameObject.SetActive(true);
                fieldGuideGroup.alpha = 1f;
                fieldGuideGroup.interactable = true;
                fieldGuideGroup.blocksRaycasts = true;
            }
        }

        public void CloseFieldGuide(bool playAudio = true)
        {
            IsFieldGuideOpen = false;
            if (playAudio) MenuAudioController.Instance?.PlayBack();

            if (fieldGuideGroup != null)
            {
                fieldGuideGroup.alpha = 0f;
                fieldGuideGroup.interactable = false;
                fieldGuideGroup.blocksRaycasts = false;
                fieldGuideGroup.gameObject.SetActive(false);
            }
        }

        public void SelectFieldGuideTab(int index, bool playAudio)
        {
            activeTabIndex = Mathf.Clamp(index, 0, 2);
            if (playAudio) MenuAudioController.Instance?.PlayHover();

            if (controlsTabContent != null) controlsTabContent.SetActive(activeTabIndex == 0);
            if (tipsTabContent != null) tipsTabContent.SetActive(activeTabIndex == 1);
            if (indicatorsTabContent != null) indicatorsTabContent.SetActive(activeTabIndex == 2);

            if (tabControlsLabel != null) tabControlsLabel.color = activeTabIndex == 0 ? ActiveTabColor : InactiveTabColor;
            if (tabTipsLabel != null) tabTipsLabel.color = activeTabIndex == 1 ? ActiveTabColor : InactiveTabColor;
            if (tabIndicatorsLabel != null) tabIndicatorsLabel.color = activeTabIndex == 2 ? ActiveTabColor : InactiveTabColor;
        }

        // ==================== INTERNALS ====================

        private void DetectTutorialStepInputs(Keyboard kb, Mouse mouse)
        {
            if (kb == null && mouse == null) return;

            if (KeybindManager.WasPressedThisFrame("MoveUp") ||
                KeybindManager.WasPressedThisFrame("MoveLeft") ||
                KeybindManager.WasPressedThisFrame("MoveDown") ||
                KeybindManager.WasPressedThisFrame("MoveRight"))
            {
                CompleteStep("Move");
            }

            if (KeybindManager.WasPressedThisFrame("Run"))
                CompleteStep("Run");

            if (KeybindManager.WasPressedThisFrame("Crouch"))
                CompleteStep("Crouch");

            if (KeybindManager.WasPressedThisFrame("Jump"))
                CompleteStep("Jump");

            if (kb != null && kb.eKey.wasPressedThisFrame)
                CompleteStep("Open");

            if (KeybindManager.WasPressedThisFrame("PickUp"))
                CompleteStep("PickUp");
        }

        private void PushActiveStepPrompt()
        {
            if (HUDPromptsUI.Instance == null) return;
            foreach (var step in tutorialSteps)
            {
                if (step == null || step.completed) continue;
                string key = ResolveStepKey(step);
                string action = string.IsNullOrEmpty(step.promptAction) ? step.actionDescription : step.promptAction;
                HUDPromptsUI.Instance.ShowPrompt(key, action);
                return;
            }
        }

        private void RefreshChecklistVisuals()
        {
            int done = 0;
            int total = tutorialSteps.Count;

            foreach (var step in tutorialSteps)
            {
                if (step == null) continue;
                if (step.completed) done++;

                if (step.checkIconText != null)
                {
                    step.checkIconText.text = step.completed ? "•" : "";
                    step.checkIconText.fontSize = 26f;
                    step.checkIconText.color = CheckDoneColor;
                }
                if (step.labelText != null)
                {
                    step.labelText.text = step.completed ? $"<s>{step.actionDescription}</s>" : step.actionDescription;
                    step.labelText.color = step.completed ? StepDoneColor : StepActiveColor;
                }
                if (step.keyBadgeText != null)
                {
                    step.keyBadgeText.text = $"[ {ResolveStepKey(step)} ]";
                    step.keyBadgeText.color = step.completed ? StepDoneColor : new Color(0.95f, 0.90f, 0.78f, 0.92f);
                }
                if (step.checkboxBg != null)
                {
                    step.checkboxBg.color = step.completed
                        ? new Color(0.75f, 0.88f, 0.65f, 0.85f)
                        : new Color(0.86f, 0.84f, 0.79f, 0.65f);
                }
            }

            if (checklistProgressText != null)
                checklistProgressText.text = done >= total ? "GUIDE COMPLETE" : $"GUIDE  {done} / {total}";
        }

        private void RefreshDynamicKeyLabels()
        {
            RefreshChecklistVisuals();

            if (dynamicControlsBodyText != null)
            {
                string up = KeybindManager.GetBinding("MoveUp");
                string left = KeybindManager.GetBinding("MoveLeft");
                string down = KeybindManager.GetBinding("MoveDown");
                string right = KeybindManager.GetBinding("MoveRight");
                string jump = KeybindManager.GetBinding("Jump");
                string crouch = KeybindManager.GetBinding("Crouch");
                string run = KeybindManager.GetBinding("Run");
                string pickup = KeybindManager.GetBinding("PickUp");

                dynamicControlsBodyText.text =
                    $"<b>Movement</b><pos=260>[ {up} ] [ {left} ] [ {down} ] [ {right} ]\n" +
                    $"<b>Run</b><pos=260>[ {run} ]\n" +
                    $"<b>Crouch</b><pos=260>[ {crouch} ]\n" +
                    $"<b>Jump</b><pos=260>[ {jump} ]\n" +
                    $"<b>Interact / Open</b><pos=260>[ E ]\n" +
                    $"<b>Pick Up</b><pos=260>[ {pickup} ]\n" +
                    $"<b>Show Hint</b><pos=260>[ H ]\n" +
                    $"<b>Survival Guide</b><pos=260>[ Tab ]  /  [ F1 ]\n" +
                    $"<b>Pause Menu</b><pos=260>[ Esc ]";
            }
        }

        private static string ResolveStepKey(TutorialStepRow step)
        {
            if (step == null) return "";
            if (!string.IsNullOrEmpty(step.keybindId))
            {
                string bound = KeybindManager.GetBinding(step.keybindId);
                if (!string.IsNullOrEmpty(bound))
                    return bound == "Left Ctrl" ? "Ctrl" : bound;
            }
            return step.fixedKeyLabel;
        }

        private void UpdateWaypointMarker()
        {
            if (waypointGroup == null || waypointMarkerRect == null) return;

            Camera cam = Camera.main;
            if (waypointTarget == null || cam == null)
            {
                waypointGroup.alpha = 0f;
                return;
            }

            Vector3 worldPos = waypointTarget.position + Vector3.up * 0.35f;
            Vector3 screenPos = cam.WorldToScreenPoint(worldPos);
            float dist = Vector3.Distance(cam.transform.position, waypointTarget.position);

            // If target is behind camera, mirror to screen edge
            if (screenPos.z < 0f)
            {
                screenPos.x = Screen.width - screenPos.x;
                screenPos.y = 60f;
            }

            float margin = 64f;
            screenPos.x = Mathf.Clamp(screenPos.x, margin, Screen.width - margin);
            screenPos.y = Mathf.Clamp(screenPos.y, margin, Screen.height - margin);

            float bob = Mathf.Sin(Time.unscaledTime * 2.8f) * 5f;
            waypointMarkerRect.position = new Vector3(screenPos.x, screenPos.y + bob, 0f);
            waypointGroup.alpha = Mathf.MoveTowards(waypointGroup.alpha, 0.92f, Time.unscaledDeltaTime * 4f);

            if (waypointLabelText != null)
                waypointLabelText.text = $"{waypointLabel}  •  {dist:F1}m";

            if (waypointDiamondImage != null)
            {
                float s = 1f + 0.12f * Mathf.Sin(Time.unscaledTime * 3.4f);
                waypointDiamondImage.transform.localScale = new Vector3(s, s, 1f);
            }
        }

        private IEnumerator PulseObjectiveBanner()
        {
            if (objectiveGroup == null) yield break;
            float t = 0f;
            while (t < 0.45f)
            {
                t += Time.unscaledDeltaTime;
                objectiveGroup.alpha = Mathf.Lerp(0.45f, 1f, t / 0.45f);
                yield return null;
            }
            objectiveGroup.alpha = 1f;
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
    }
}
