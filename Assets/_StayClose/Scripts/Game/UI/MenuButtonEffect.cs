// zvyraznuje tlacidla menu pri vybere a prejdeni mysou

using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using StayClose.Game.Presentation;

namespace StayClose.Game.UI
{
    [RequireComponent(typeof(Button))]
    public sealed class MenuButtonEffect : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
        ISelectHandler, IDeselectHandler
    {
        [SerializeField] private Image background;
        [SerializeField] private Text label;
        [SerializeField, Min(0f)] private float transitionDuration = 0.15f;
        [SerializeField] private Color normalText = new Color(0.9f, 0.9f, 0.9f, 1f);
        [SerializeField] private Color highlightedText = Color.white;
        [SerializeField] private Color disabledText = new Color(0.3f, 0.3f, 0.3f, 1f);
        [SerializeField] private Color highlightedBackground = new Color(1f, 1f, 1f, 0.1f);

        private Button button;
        private bool hovered;
        private bool selected;
        private bool interactable;
        private float highlight;

        // the mouse is over the button or the keyboard selected it
        internal bool IsHighlighted => hovered || selected;

        internal static void AddTo(Button button, Text label)
        {
            RectTransform highlight = UIFactory.Overlay("Highlight", button.transform, Color.clear);
            highlight.SetAsFirstSibling();
            highlight.GetComponent<Image>().raycastTarget = false;
            var effect = button.gameObject.AddComponent<MenuButtonEffect>();
            effect.background = highlight.GetComponent<Image>();
            effect.label = label;
            effect.highlightedBackground = new Color(1f, 1f, 1f, 0.08f);
        }

        private void Awake()
        {
            button = GetComponent<Button>();
            button.onClick.AddListener(InterfaceAudio.PlayClick);
        }

        private void OnEnable()
        {
            hovered = false;
            selected = EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject;
            interactable = button.IsInteractable();
            highlight = selected && interactable ? 1f : 0f;
            ApplyColors(interactable);
        }

        private void Update()
        {
            bool canInteract = button.IsInteractable();
            float target = canInteract && (hovered || selected) ? 1f : 0f;
            if (canInteract == interactable && highlight == target)
                return;

            if (!canInteract || transitionDuration <= 0f)
                highlight = target;
            else
                highlight = Mathf.MoveTowards(highlight, target, Time.unscaledDeltaTime / transitionDuration);

            interactable = canInteract;
            ApplyColors(canInteract);
        }

        private void OnDisable()
        {
            hovered = false;
            selected = false;
            highlight = 0f;
            ApplyColors(button != null && button.IsInteractable());
        }

        private void ApplyColors(bool canInteract)
        {
            if (background != null)
                background.color = canInteract ? Color.Lerp(Color.clear, highlightedBackground, highlight) : Color.clear;
            if (label != null)
                label.color = canInteract ? Color.Lerp(normalText, highlightedText, highlight) : disabledText;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            // Mouse navigation replaces the remembered keyboard selection.
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(null);
            hovered = true;
            if (button.IsInteractable()) InterfaceAudio.PlayHover();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            hovered = false;
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject)
                EventSystem.current.SetSelectedGameObject(null);
        }

        public void OnSelect(BaseEventData eventData)
        {
            selected = true;
            // keyboard and gamepad navigation, a mouse click also selects the button
            if (eventData is AxisEventData) InterfaceAudio.PlayHover();
        }

        public void OnDeselect(BaseEventData eventData)
        {
            selected = false;
        }
    }
}
