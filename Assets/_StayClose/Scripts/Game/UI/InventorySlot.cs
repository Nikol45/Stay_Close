// zobrazuje jeden slot a rozlisuje kliknutie na predmet a sipku

using StayClose.Game.Inventory;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    public class InventorySlot : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        [SerializeField] private InventoryPanel panel;
        [SerializeField] private int slotIndex;
        [SerializeField] private bool storageSlot;
        [SerializeField] private Image background;
        [SerializeField] private Image[] borders;
        [SerializeField] private Text quantityText;
        [SerializeField] private Text weightText;
        [SerializeField] private Text itemNameText;
        [SerializeField] private RectTransform freshnessRoot;
        [SerializeField] private Image freshnessBackground;
        [SerializeField] private Image freshnessFill;
        [SerializeField] private Button dropButton;
        [SerializeField] private Text dropLabel;

        private bool occupied;
        private bool edible;
        private bool canInteract;
        private bool hovered;
        private int displayedQuantity = -1;
        private float displayedWeight = float.NaN;

        private void OnEnable()
        {
            hovered = false;
            if (dropButton != null)
                dropButton.onClick.AddListener(DropItem);
        }

        private void OnDisable()
        {
            if (dropButton != null)
                dropButton.onClick.RemoveListener(DropItem);
            hovered = false;
        }

        public void Refresh(ItemInstance item, int quantity, bool enabled)
        {
            occupied = item != null && quantity > 0;
            edible = occupied && item.GetDefinition().IsEdible;
            canInteract = enabled;
            if (!canInteract || !occupied)
                hovered = false;

            quantityText.gameObject.SetActive(occupied);
            weightText.gameObject.SetActive(occupied);
            if (itemNameText != null)
            {
                itemNameText.gameObject.SetActive(occupied);
                itemNameText.text = occupied ? item.GetDefinition().DisplayName : string.Empty;
            }
            freshnessRoot.gameObject.SetActive(occupied && item.IsFood());
            if (occupied)
            {
                if (quantity != displayedQuantity)
                {
                    quantityText.text = quantity + " ks";
                    displayedQuantity = quantity;
                }

                float weight = item.GetDefinition().Weight * quantity;
                if (weight != displayedWeight)
                {
                    weightText.text = weight.ToString("0.##") + " kg";
                    displayedWeight = weight;
                }
                freshnessFill.rectTransform.anchorMax = new Vector2(1f, item.GetFreshness01());
            }

            RefreshHover();
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            hovered = true;
            RefreshHover();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            hovered = false;
            RefreshHover();
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (!canInteract) return;
            GameObject clicked = eventData.pointerPressRaycast.gameObject;
            if (clicked != null && clicked.transform.IsChildOf(dropButton.transform)) return;
            panel.Select(slotIndex, storageSlot);
            if (occupied && edible && eventData.button == PointerEventData.InputButton.Right)
                panel.Eat(slotIndex, storageSlot);
        }

        public void DropItem()
        {
            if (canInteract && occupied) panel.SlotArrow(slotIndex, storageSlot);
        }

        public void ApplyLayout(InventoryPanel owner, float x)
        {
            RectTransform slotRect = (RectTransform)transform;
            slotRect.anchorMin = new Vector2(0.5f, 0.5f);
            slotRect.anchorMax = slotRect.anchorMin;
            slotRect.pivot = new Vector2(0.5f, 0.5f);
            slotRect.anchoredPosition = new Vector2(x, 0f);
            slotRect.sizeDelta = owner.SlotSize;
            background.color = owner.BackgroundColor;

            // poradie ramov je hore, vpravo, dole a vlavo
            SetBorder(borders[0], new Vector2(0f, 1f), Vector2.one, new Vector2(0f, -owner.FrameWidth), Vector2.zero);
            SetBorder(borders[1], new Vector2(1f, 0f), Vector2.one, new Vector2(-owner.FrameWidth, 0f), Vector2.zero);
            SetBorder(borders[2], Vector2.zero, new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, owner.FrameWidth));
            SetBorder(borders[3], Vector2.zero, new Vector2(0f, 1f), Vector2.zero, new Vector2(owner.FrameWidth, 0f));

            float textWidth = Mathf.Max(1f, owner.SlotSize.x - owner.TextInset * 2f);
            SetTopText(quantityText, owner, false, textWidth * 0.45f);
            SetTopText(weightText, owner, true, textWidth * 0.55f);

            freshnessRoot.anchorMin = new Vector2(0f, 1f);
            freshnessRoot.anchorMax = freshnessRoot.anchorMin;
            freshnessRoot.pivot = new Vector2(0f, 1f);
            freshnessRoot.anchoredPosition = new Vector2(owner.TextInset, -owner.TextInset - owner.TopTextHeight - owner.FreshnessGap);
            freshnessRoot.sizeDelta = owner.FreshnessSize;
            freshnessBackground.color = owner.FreshnessBackgroundColor;
            freshnessFill.color = owner.FreshnessColor;
            RectTransform fillRect = freshnessFill.rectTransform;
            fillRect.anchorMin = Vector2.zero;
            fillRect.pivot = new Vector2(0.5f, 0f);
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;

            RectTransform buttonRect = (RectTransform)dropButton.transform;
            buttonRect.anchorMin = new Vector2(1f, 0f);
            buttonRect.anchorMax = buttonRect.anchorMin;
            buttonRect.pivot = new Vector2(1f, 0f);
            buttonRect.anchoredPosition = new Vector2(-owner.DropButtonInset, owner.DropButtonInset);
            buttonRect.sizeDelta = owner.DropButtonSize;
            dropButton.image.color = owner.BackgroundColor;
            dropLabel.color = owner.TextColor;
            dropLabel.fontSize = owner.SlotFontSize;
            RefreshHover();
        }

        private void RefreshHover()
        {
            bool highlighted = hovered && occupied && canInteract;
            dropButton.gameObject.SetActive(highlighted);
            Color color = highlighted || panel.IsSelected(slotIndex, storageSlot) ? panel.HoverFrameColor : panel.FrameColor;
            for (int i = 0; i < borders.Length; i++)
                borders[i].color = color;
        }

        private static void SetBorder(Image border, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            RectTransform rect = border.rectTransform;
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
        }

        private static void SetTopText(Text text, InventoryPanel owner, bool right, float width)
        {
            float anchorX = right ? 1f : 0f;
            RectTransform rect = text.rectTransform;
            rect.anchorMin = new Vector2(anchorX, 1f);
            rect.anchorMax = rect.anchorMin;
            rect.pivot = rect.anchorMin;
            rect.anchoredPosition = new Vector2(right ? -owner.TextInset : owner.TextInset, -owner.TextInset);
            rect.sizeDelta = new Vector2(width, owner.TopTextHeight);
            text.alignment = right ? TextAnchor.UpperRight : TextAnchor.UpperLeft;
            text.color = owner.TextColor;
            text.fontSize = owner.SlotFontSize;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = Mathf.Min(10, owner.SlotFontSize);
            text.resizeTextMaxSize = owner.SlotFontSize;
        }
    }
}
