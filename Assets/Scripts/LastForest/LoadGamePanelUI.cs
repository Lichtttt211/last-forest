using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LastForest
{
    /// <summary>
    /// Panel Load Game bergaya Little Nightmares II:
    /// - 3 kartu potret save-slot dengan sudut membulat organik halus (tanpa border kotak kaku).
    /// - Slot kosong tampil sebagai kartu gelap transparan ber-opacity rendah tanpa gambar.
    /// - Slot terisi menampilkan screenshot asli Map 1 / Map 2 dengan gradasi gelap bawah + tanggal.
    /// - Kartu yang di-hover membesar halus (scale 0.94 -> 1.08) dan mencerah penuh.
    /// - Ikon tong sampah kapur putih di bawah kartu yang terisi + tombol Back di bawah tengah.
    /// </summary>
    public class LoadGamePanelUI : MonoBehaviour
    {
        [Serializable]
        public class SaveSlotCardUI
        {
            public int slotIndex;
            public RectTransform cardRoot;
            public Button cardButton;
            public Image emptyFillImage;
            public Image thumbnailImage;
            public Image scrimImage;
            public Image shadowImage;
            public TMP_Text areaNameText;
            public TMP_Text timestampText;
            public Button deleteButton;
            public Image deleteIconImage;
        }

        [Header("Thumbnail Screenshot Tiap Map")]
        public Sprite map1Thumbnail;
        public Sprite map2Thumbnail;

        [Header("3 Kartu Save Slot")]
        public SaveSlotCardUI[] slotCards = new SaveSlotCardUI[3];

        [Header("Tombol Kembali")]
        public Button backButton;

        [Header("Animasi Hover Kartu (Gaya Little Nightmares II)")]
        public float idleScale = 0.94f;
        public float focusScale = 1.08f;
        public float animSpeed = 10f;

        public Action<int, SaveData> onSlotSelected;
        public Action onBackRequested;

        private readonly float[] slotBlends = new float[3];
        private int hoveredSlot = -1;
        private bool bound = false;

        private static readonly Color IdleThumbTint = new Color(0.64f, 0.69f, 0.76f, 0.90f);
        private static readonly Color FocusThumbTint = new Color(1.0f, 1.0f, 1.0f, 1.0f);
        private static readonly Color EmptyIdleColor = new Color(0.02f, 0.05f, 0.09f, 0.34f);
        private static readonly Color EmptyFocusColor = new Color(0.04f, 0.09f, 0.15f, 0.52f);

        private void Awake()
        {
            BindAll();
        }

        private void OnEnable()
        {
            BindAll();
            hoveredSlot = -1;
            for (int i = 0; i < slotBlends.Length; i++) slotBlends[i] = 0f;
            RefreshSlots();
        }

        private void BindAll()
        {
            if (bound) return;
            bound = true;

            if (slotCards != null)
            {
                for (int i = 0; i < slotCards.Length; i++)
                {
                    var card = slotCards[i];
                    if (card == null) continue;
                    int idx = i;
                    card.slotIndex = idx;

                    if (card.cardButton != null)
                    {
                        card.cardButton.onClick.RemoveAllListeners();
                        card.cardButton.onClick.AddListener(() => OnSlotClicked(idx));
                        AttachHoverEvents(card.cardButton.gameObject, idx);
                    }

                    if (card.deleteButton != null)
                    {
                        card.deleteButton.onClick.RemoveAllListeners();
                        card.deleteButton.onClick.AddListener(() => OnDeleteSlotClicked(idx));
                    }
                }
            }

            if (backButton != null)
            {
                backButton.onClick.RemoveAllListeners();
                backButton.onClick.AddListener(() =>
                {
                    MenuAudioController.Instance?.PlayBack();
                    onBackRequested?.Invoke();
                });
            }
        }

        private void AttachHoverEvents(GameObject targetGo, int slotIdx)
        {
            EventTrigger et = targetGo.GetComponent<EventTrigger>();
            if (et == null) et = targetGo.AddComponent<EventTrigger>();
            et.triggers.Clear();

            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ => SetHoveredSlot(slotIdx, true));
            et.triggers.Add(enter);

            var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exit.callback.AddListener(_ =>
            {
                if (hoveredSlot == slotIdx) hoveredSlot = -1;
                if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == targetGo)
                    EventSystem.current.SetSelectedGameObject(null);
            });
            et.triggers.Add(exit);

            var select = new EventTrigger.Entry { eventID = EventTriggerType.Select };
            select.callback.AddListener(_ => SetHoveredSlot(slotIdx, true));
            et.triggers.Add(select);
        }

        private void SetHoveredSlot(int slotIdx, bool playSfx)
        {
            if (hoveredSlot != slotIdx)
            {
                hoveredSlot = slotIdx;
                if (playSfx) MenuAudioController.Instance?.PlayHover();
            }
        }

        public void RefreshSlots()
        {
            if (slotCards == null) return;

            for (int i = 0; i < slotCards.Length; i++)
            {
                var card = slotCards[i];
                if (card == null) continue;

                SaveData data = SaveSystem.Load(i);
                bool hasData = data != null;

                if (card.emptyFillImage != null)
                {
                    card.emptyFillImage.enabled = !hasData;
                    card.emptyFillImage.color = EmptyIdleColor;
                }

                if (card.thumbnailImage != null)
                {
                    card.thumbnailImage.enabled = hasData;
                    if (hasData)
                    {
                        bool isMap2 = !string.IsNullOrEmpty(data.sceneName) && data.sceneName.Contains("Map2");
                        card.thumbnailImage.sprite = isMap2
                            ? (map2Thumbnail != null ? map2Thumbnail : map1Thumbnail)
                            : (map1Thumbnail != null ? map1Thumbnail : map2Thumbnail);
                        card.thumbnailImage.color = IdleThumbTint;
                    }
                }

                if (card.scrimImage != null)
                {
                    card.scrimImage.enabled = hasData;
                }

                if (card.areaNameText != null)
                {
                    card.areaNameText.text = hasData ? SaveSystem.GetDisplayAreaName(data) : "Empty Slot";
                    card.areaNameText.color = hasData
                        ? new Color(0.95f, 0.94f, 0.90f, 0.96f)
                        : new Color(0.76f, 0.80f, 0.84f, 0.56f);
                }

                if (card.timestampText != null)
                {
                    card.timestampText.text = hasData ? data.savedAt : "";
                    card.timestampText.gameObject.SetActive(hasData);
                    card.timestampText.color = new Color(0.86f, 0.88f, 0.90f, 0.86f);
                }

                if (card.deleteButton != null)
                {
                    card.deleteButton.gameObject.SetActive(hasData);
                    card.deleteButton.interactable = hasData;
                }
            }
        }

        private void Update()
        {
            if (slotCards == null) return;

            GameObject selectedGo = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            float dt = Time.unscaledDeltaTime;

            for (int i = 0; i < slotCards.Length && i < slotBlends.Length; i++)
            {
                var card = slotCards[i];
                if (card == null || card.cardRoot == null) continue;

                bool isFocused = (hoveredSlot == i) || (selectedGo != null && card.cardButton != null && selectedGo == card.cardButton.gameObject);
                slotBlends[i] = Mathf.MoveTowards(slotBlends[i], isFocused ? 1f : 0f, dt * animSpeed);

                float eased = Mathf.SmoothStep(0f, 1f, slotBlends[i]);
                float s = Mathf.Lerp(idleScale, focusScale, eased);
                card.cardRoot.localScale = new Vector3(s, s, 1f);

                bool hasData = SaveSystem.HasSave(i);
                if (hasData)
                {
                    if (card.thumbnailImage != null)
                        card.thumbnailImage.color = Color.Lerp(IdleThumbTint, FocusThumbTint, eased);
                }
                else
                {
                    if (card.emptyFillImage != null)
                        card.emptyFillImage.color = Color.Lerp(EmptyIdleColor, EmptyFocusColor, eased);
                    if (card.areaNameText != null)
                        card.areaNameText.color = Color.Lerp(new Color(0.74f, 0.78f, 0.82f, 0.48f), new Color(0.95f, 0.94f, 0.90f, 0.88f), eased);
                }

                if (card.shadowImage != null)
                {
                    Color sc = card.shadowImage.color;
                    sc.a = Mathf.Lerp(hasData ? 0.45f : 0.22f, hasData ? 0.78f : 0.42f, eased);
                    card.shadowImage.color = sc;
                }
            }
        }

        private void OnSlotClicked(int slotIdx)
        {
            MenuAudioController.Instance?.PlayConfirm();
            SaveData data = SaveSystem.Load(slotIdx);
            SaveSystem.ActiveSlot = slotIdx;
            onSlotSelected?.Invoke(slotIdx, data);
        }

        private void OnDeleteSlotClicked(int slotIdx)
        {
            MenuAudioController.Instance?.PlayBack();
            SaveSystem.DeleteSave(slotIdx);
            RefreshSlots();
        }

        public GameObject GetFirstSelectable()
        {
            // Jangan otomatis menyorot slot kiri saat membuka Load Game — biar kartu baru membesar saat benar-benar di-hover!
            return null;
        }
    }
}
