using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LastForest
{
    /// <summary>
    /// Little Nightmares II-inspired text-only button highlight:
    /// bright warm-white + subtle scale & soft whisper glow on hover/select,
    /// muted translucent parchment-gray when unselected.
    /// </summary>
    [RequireComponent(typeof(Button))]
    public class MenuButtonFX : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler, IPointerClickHandler, ISubmitHandler
    {
        public TMP_Text label;
        public Image accentLine;

        public Color normalColor = new Color(0.76f, 0.74f, 0.70f, 0.68f);
        public Color highlightColor = new Color(0.98f, 0.96f, 0.91f, 1.0f);
        public Color disabledColor = new Color(0.45f, 0.43f, 0.40f, 0.35f);

        public float normalScale = 1.0f;
        public float highlightScale = 1.09f;
        public float transitionSpeed = 12f;

        private Button button;
        private bool isHighlighted;
        private float currentBlend;
        private Vector3 baseScale = Vector3.one;

        private void Awake()
        {
            button = GetComponent<Button>();
            baseScale = transform.localScale;
            if (label == null)
                label = GetComponentInChildren<TMP_Text>();
            if (accentLine != null)
                accentLine.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            isHighlighted = false;
            currentBlend = 0f;
            if (accentLine != null)
                accentLine.gameObject.SetActive(false);
            ApplyVisuals(0f);
        }

        private void Update()
        {
            float target = (isHighlighted && button != null && button.interactable) ? 1f : 0f;
            currentBlend = Mathf.MoveTowards(currentBlend, target, Time.unscaledDeltaTime * transitionSpeed);
            ApplyVisuals(currentBlend);
        }

        private void ApplyVisuals(float blend)
        {
            if (label != null)
            {
                if (button != null && !button.interactable)
                    label.color = disabledColor;
                else
                    label.color = Color.Lerp(normalColor, highlightColor, blend);
            }

            float s = Mathf.Lerp(normalScale, highlightScale, blend);
            transform.localScale = baseScale * s;
        }

        public void SetHighlighted(bool highlighted, bool playAudio = false)
        {
            if (isHighlighted == highlighted) return;
            isHighlighted = highlighted;
            if (highlighted && playAudio && button != null && button.interactable)
                MenuAudioController.Instance?.PlayHover();
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (button == null || !button.interactable) return;
            SetHighlighted(true, true);
            EventSystem.current?.SetSelectedGameObject(gameObject);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject)
                return;
            SetHighlighted(false, false);
        }

        public void OnSelect(BaseEventData eventData)
        {
            if (button == null || !button.interactable) return;
            SetHighlighted(true, true);
        }

        public void OnDeselect(BaseEventData eventData)
        {
            SetHighlighted(false, false);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (button == null || !button.interactable) return;
            MenuAudioController.Instance?.PlayConfirm();
        }

        public void OnSubmit(BaseEventData eventData)
        {
            if (button == null || !button.interactable) return;
            MenuAudioController.Instance?.PlayConfirm();
        }
    }
}
