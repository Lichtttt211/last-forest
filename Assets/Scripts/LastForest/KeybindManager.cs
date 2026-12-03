using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace LastForest
{
    /// <summary>
    /// Stores and manages keyboard/mouse bindings for LAST FOREST (New Input System).
    /// Persists in PlayerPrefs and provides 1-line helpers for teammate's gameplay scripts:
    ///   KeybindManager.IsPressed("MoveUp")
    ///   KeybindManager.WasPressedThisFrame("Jump")
    ///   KeybindManager.WasPressedThisFrame("PickUp")
    /// </summary>
    public static class KeybindManager
    {
        public struct ActionDef
        {
            public string id;
            public string label;
            public string defaultBinding;
            public bool gapBefore;
        }

        public static readonly ActionDef[] Actions =
        {
            new ActionDef { id = "MoveUp",    label = "Move Up",    defaultBinding = "W",          gapBefore = false },
            new ActionDef { id = "MoveLeft",  label = "Move Left",  defaultBinding = "A",          gapBefore = false },
            new ActionDef { id = "MoveDown",  label = "Move Down",  defaultBinding = "S",          gapBefore = false },
            new ActionDef { id = "MoveRight", label = "Move Right", defaultBinding = "D",          gapBefore = false },
            new ActionDef { id = "Jump",      label = "Jump",       defaultBinding = "Space",      gapBefore = true  },
            new ActionDef { id = "Crouch",    label = "Crouch",     defaultBinding = "Left Ctrl",  gapBefore = false },
            new ActionDef { id = "Run",       label = "Run",        defaultBinding = "Shift",      gapBefore = false },
            new ActionDef { id = "PickUp",    label = "Pick Up",    defaultBinding = "Left Click", gapBefore = false }
        };

        private const string PrefPrefix = "LF_Bind_";
        public static event Action OnBindingsChanged;

        public static string GetBinding(string actionId)
        {
            foreach (var def in Actions)
            {
                if (def.id == actionId)
                    return PlayerPrefs.GetString(PrefPrefix + actionId, def.defaultBinding);
            }
            return "";
        }

        public static void SetBinding(string actionId, string bindingDisplay)
        {
            if (string.IsNullOrEmpty(actionId) || string.IsNullOrEmpty(bindingDisplay)) return;
            PlayerPrefs.SetString(PrefPrefix + actionId, bindingDisplay);
            PlayerPrefs.Save();
            OnBindingsChanged?.Invoke();
        }

        public static void ResetDefaults()
        {
            foreach (var def in Actions)
                PlayerPrefs.SetString(PrefPrefix + def.id, def.defaultBinding);
            PlayerPrefs.Save();
            OnBindingsChanged?.Invoke();
        }

        /// <summary>
        /// Checks any pressed key or mouse button during live rebinding.
        /// Returns true and outputs friendly display name if a valid input was pressed.
        /// Pressing Escape cancels rebinding (returns false, sets cancelled = true).
        /// </summary>
        public static bool TryCaptureInput(out string capturedName, out bool cancelled)
        {
            capturedName = null;
            cancelled = false;

            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.escapeKey.wasPressedThisFrame)
                {
                    cancelled = true;
                    return false;
                }

                foreach (KeyControl key in kb.allKeys)
                {
                    if (key == null || !key.wasPressedThisFrame) continue;
                    capturedName = FormatKey(key.keyCode);
                    if (!string.IsNullOrEmpty(capturedName))
                        return true;
                }
            }

            var mouse = Mouse.current;
            if (mouse != null)
            {
                if (mouse.leftButton.wasPressedThisFrame) { capturedName = "Left Click"; return true; }
                if (mouse.rightButton.wasPressedThisFrame) { capturedName = "Right Click"; return true; }
                if (mouse.middleButton.wasPressedThisFrame) { capturedName = "Middle Click"; return true; }
            }

            return false;
        }

        /// <summary>
        /// Teammate helper: returns true while the bound key/mouse button is held down.
        /// </summary>
        public static bool IsPressed(string actionId)
        {
            return EvaluateBinding(GetBinding(actionId), false);
        }

        /// <summary>
        /// Teammate helper: returns true on the frame the bound key/mouse button is pressed.
        /// </summary>
        public static bool WasPressedThisFrame(string actionId)
        {
            return EvaluateBinding(GetBinding(actionId), true);
        }

        private static bool EvaluateBinding(string binding, bool thisFrameOnly)
        {
            if (string.IsNullOrEmpty(binding)) return false;

            var mouse = Mouse.current;
            if (mouse != null)
            {
                if (binding == "Left Click") return thisFrameOnly ? mouse.leftButton.wasPressedThisFrame : mouse.leftButton.isPressed;
                if (binding == "Right Click") return thisFrameOnly ? mouse.rightButton.wasPressedThisFrame : mouse.rightButton.isPressed;
                if (binding == "Middle Click") return thisFrameOnly ? mouse.middleButton.wasPressedThisFrame : mouse.middleButton.isPressed;
            }

            var kb = Keyboard.current;
            if (kb == null) return false;

            if (binding == "Shift")
                return thisFrameOnly
                    ? (kb.leftShiftKey.wasPressedThisFrame || kb.rightShiftKey.wasPressedThisFrame)
                    : (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed);

            if (TryParseKey(binding, out Key key) && kb[key] != null)
                return thisFrameOnly ? kb[key].wasPressedThisFrame : kb[key].isPressed;

            return false;
        }

        public static string FormatKey(Key key)
        {
            switch (key)
            {
                case Key.None: return null;
                case Key.Space: return "Space";
                case Key.LeftCtrl: return "Left Ctrl";
                case Key.RightCtrl: return "Right Ctrl";
                case Key.LeftShift:
                case Key.RightShift: return "Shift";
                case Key.LeftAlt: return "Left Alt";
                case Key.RightAlt: return "Right Alt";
                case Key.Tab: return "Tab";
                case Key.Enter:
                case Key.NumpadEnter: return "Enter";
                case Key.UpArrow: return "Up";
                case Key.DownArrow: return "Down";
                case Key.LeftArrow: return "Left";
                case Key.RightArrow: return "Right";
                default:
                    string s = key.ToString();
                    if (s.StartsWith("Digit") && s.Length == 6) return s.Substring(5);
                    return s;
            }
        }

        private static bool TryParseKey(string display, out Key key)
        {
            switch (display)
            {
                case "Space": key = Key.Space; return true;
                case "Left Ctrl": key = Key.LeftCtrl; return true;
                case "Right Ctrl": key = Key.RightCtrl; return true;
                case "Left Alt": key = Key.LeftAlt; return true;
                case "Right Alt": key = Key.RightAlt; return true;
                case "Tab": key = Key.Tab; return true;
                case "Enter": key = Key.Enter; return true;
                case "Up": key = Key.UpArrow; return true;
                case "Down": key = Key.DownArrow; return true;
                case "Left": key = Key.LeftArrow; return true;
                case "Right": key = Key.RightArrow; return true;
            }
            if (display.Length == 1 && char.IsDigit(display[0]))
                return Enum.TryParse("Digit" + display, out key);
            return Enum.TryParse(display, true, out key);
        }
    }
}
