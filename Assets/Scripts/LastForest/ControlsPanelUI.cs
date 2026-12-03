using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LastForest
{
    /// <summary>
    /// Little Nightmares II-style Keyboard Mappings screen:
    /// Move Up (W), Move Left (A), Move Down (S), Move Right (D),
    /// Jump (Space), Crouch (Left Ctrl), Run (Shift), Pick Up (Left Click).
    /// Click any keycap badge to live-rebind with keyboard or mouse button!
    /// </summary>
    public class ControlsPanelUI : MonoBehaviour
    {
        [Serializable]
        public class KeybindRowUI
        {
            public string actionId;
            public Button keycapButton;
            public TMP_Text keycapText;
            public Image keycapBorder;
        }

        [Header("Rows")]
        public List<KeybindRowUI> rows = new List<KeybindRowUI>();

        [Header("Actions")]
        public Button resetControlsButton;
        public Button backButton;
        public TMP_Text statusHintText;

        public Action onBackRequested;

        public bool IsListeningForKey => !string.IsNullOrEmpty(listeningActionId);

        private string listeningActionId;
        private int ignoreInputFrames;

        private static readonly Color BorderIdle = new Color(0.84f, 0.82f, 0.78f, 0.72f);
        private static readonly Color BorderListening = new Color(1f, 0.96f, 0.80f, 1f);
        private static readonly Color TextIdle = new Color(0.95f, 0.93f, 0.88f, 0.96f);
        private static readonly Color TextListening = new Color(1f, 0.90f, 0.62f, 1f);

        private void Awake()
        {
            KeybindManager.OnBindingsChanged += RefreshAll;
            BindButtons();
        }

        private void OnDestroy()
        {
            KeybindManager.OnBindingsChanged -= RefreshAll;
        }

        private void Start()
        {
            RefreshAll();
        }

        private void OnEnable()
        {
            listeningActionId = null;
            RefreshAll();
            if (rows.Count > 0 && rows[0].keycapButton != null)
                EventSystem.current?.SetSelectedGameObject(rows[0].keycapButton.gameObject);
        }

        private void Update()
        {
            if (string.IsNullOrEmpty(listeningActionId)) return;

            // Skip the click/enter frame that started listening
            if (ignoreInputFrames > 0)
            {
                ignoreInputFrames--;
                return;
            }

            if (KeybindManager.TryCaptureInput(out string captured, out bool cancelled))
            {
                KeybindManager.SetBinding(listeningActionId, captured);
                listeningActionId = null;
                MenuAudioController.Instance?.PlayConfirm();
                RefreshAll();
            }
            else if (cancelled)
            {
                listeningActionId = null;
                MenuAudioController.Instance?.PlayBack();
                RefreshAll();
            }
        }

        private void BindButtons()
        {
            foreach (var row in rows)
            {
                if (row == null || row.keycapButton == null) continue;
                string id = row.actionId;
                row.keycapButton.onClick.RemoveAllListeners();
                row.keycapButton.onClick.AddListener(() => StartListening(id));
            }

            if (resetControlsButton != null)
            {
                resetControlsButton.onClick.RemoveAllListeners();
                resetControlsButton.onClick.AddListener(() =>
                {
                    listeningActionId = null;
                    KeybindManager.ResetDefaults();
                    RefreshAll();
                });
            }

            if (backButton != null)
            {
                backButton.onClick.RemoveAllListeners();
                backButton.onClick.AddListener(() =>
                {
                    listeningActionId = null;
                    MenuAudioController.Instance?.PlayBack();
                    onBackRequested?.Invoke();
                });
            }
        }

        private void StartListening(string actionId)
        {
            listeningActionId = actionId;
            ignoreInputFrames = 2;
            RefreshAll();
        }

        public void RefreshAll()
        {
            foreach (var row in rows)
            {
                if (row == null) continue;
                bool listening = row.actionId == listeningActionId;
                if (row.keycapText != null)
                {
                    row.keycapText.text = listening ? "..." : KeybindManager.GetBinding(row.actionId);
                    row.keycapText.color = listening ? TextListening : TextIdle;
                }
                if (row.keycapBorder != null)
                    row.keycapBorder.color = listening ? BorderListening : BorderIdle;
            }

            if (statusHintText != null)
            {
                statusHintText.text = string.IsNullOrEmpty(listeningActionId)
                    ? "Click any keycap to rebind"
                    : "Press any key or mouse button...  (Esc to cancel)";
            }
        }
    }
}
