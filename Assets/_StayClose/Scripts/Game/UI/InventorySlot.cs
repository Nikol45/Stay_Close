// zobrazuje jeden slot maleho HUD, akcie predmetov patria do velkeho inventara

using StayClose.Game.Inventory;
using UnityEngine;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    public class InventorySlot : MonoBehaviour
    {
        [SerializeField] private InventoryPanel panel;
        [SerializeField] private int slotIndex;
        [SerializeField] private Image background;
        [SerializeField] private Image[] borders;
        [SerializeField] private Text quantityText;
        [SerializeField] private Text weightText;
        [SerializeField] private Text itemNameText;
        [SerializeField] private RectTransform freshnessRoot;
        [SerializeField] private Image freshnessBackground;
        [SerializeField] private Image freshnessFill;

        private Image itemIcon;
        private int displayedQuantity = -1;
        private float displayedWeight = float.NaN;

        public void Refresh(ItemInstance item, int quantity)
        {
            bool occupied = item != null && quantity > 0;
            if (itemIcon == null && Application.isPlaying)
            {
                GameObject iconObject = new GameObject("ItemIcon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                iconObject.transform.SetParent(transform, false);
                itemIcon = iconObject.GetComponent<Image>();
                itemIcon.raycastTarget = false;
                itemIcon.preserveAspect = true;
                itemIcon.rectTransform.anchoredPosition = new Vector2(0f, 3f);
                itemIcon.rectTransform.sizeDelta = new Vector2(52f, 40f);
                if (itemNameText != null)
                {
                    itemNameText.rectTransform.anchoredPosition = new Vector2(0f, -25f);
                    itemNameText.rectTransform.sizeDelta = new Vector2(120f, 22f);
                }
            }
            if (itemIcon != null)
            {
                itemIcon.sprite = occupied ? item.GetDefinition().Icon : null;
                itemIcon.gameObject.SetActive(occupied && itemIcon.sprite != null);
            }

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

            RefreshSelection();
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
            SetTopText(quantityText, owner, true, textWidth * 0.45f);
            SetTopText(weightText, owner, false, textWidth * 0.55f);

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

            RefreshSelection();
        }

        private void RefreshSelection()
        {
            Color color = panel.IsSelected(slotIndex, false) ? panel.HoverFrameColor : panel.FrameColor;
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
