using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LastForest
{
    /// <summary>
    /// Baris petunjuk tombol bawah-kanan bergaya Little Nightmares II:
    /// Keycap kapur membulat (SketchyKeycap + KeycapGlow) + teks seragam The Wildeast SDF.
    /// Contoh: (Enter) Confirm    (Esc) Back
    /// </summary>
    public class BottomKeyHintBarUI : MonoBehaviour
    {
        public GameObject group1Root;
        public RectTransform keycap1Rect;
        public TMP_Text keycap1Text;
        public TMP_Text action1Text;

        public GameObject group2Root;
        public RectTransform keycap2Rect;
        public TMP_Text keycap2Text;
        public TMP_Text action2Text;

        public void SetVisible(bool visible)
        {
            if (gameObject.activeSelf != visible)
                gameObject.SetActive(visible);
        }

        public void SetHints(bool visible, string key1, string action1, string key2, string action2)
        {
            SetVisible(visible);
            if (!visible) return;

            ApplySlot(group1Root, keycap1Rect, keycap1Text, action1Text, key1, action1);
            ApplySlot(group2Root, keycap2Rect, keycap2Text, action2Text, key2, action2);

            LayoutRebuilder.ForceRebuildLayoutImmediate(transform as RectTransform);
        }

        private static void ApplySlot(GameObject root, RectTransform keyRect, TMP_Text keyTxt, TMP_Text actTxt, string key, string action)
        {
            bool show = !string.IsNullOrEmpty(key) || !string.IsNullOrEmpty(action);
            if (root != null) root.SetActive(show);
            if (!show) return;

            if (keyTxt != null) keyTxt.text = key;
            if (actTxt != null) actTxt.text = action;

            if (keyRect != null)
            {
                // Lebar pil menyesuaikan panjang teks tombol (Esc = lebih bulat, Enter/Click = pil lembut)
                float targetW = string.IsNullOrEmpty(key) ? 54f : (key.Length <= 3 ? 64f : 92f);
                keyRect.sizeDelta = new Vector2(targetW, 42f);
                LayoutElement le = keyRect.GetComponent<LayoutElement>();
                if (le != null)
                {
                    le.preferredWidth = targetW;
                    le.minWidth = targetW;
                }
            }
        }
    }
}
