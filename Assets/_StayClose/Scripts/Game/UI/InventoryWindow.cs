// Displays the inventory and sends item changes through InventoryPanel.
using System;
using System.Collections.Generic;
using StayClose.Game.Inventory;
using StayClose.Game.Data;
using StayClose.Game.Core;
using StayClose.Game.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    public class InventoryWindow : MonoBehaviour
    {
        [Serializable]
        private sealed class SlotView
        {
            public InventoryDragTarget input;
            public Image icon;
            public Text name, weight, count;
            public GameObject freshness;
            public Image freshnessFill;
            public Button eat;
        }

        [SerializeField] private InventoryPanel panel;
        [SerializeField, HideInInspector] private CanvasGroup overlay;
        [SerializeField] private RectTransform window;
        [SerializeField, HideInInspector] private Text mouthHeading;
        [SerializeField, HideInInspector] private Text message;
        [SerializeField, HideInInspector] private SlotView[] slots = new SlotView[0];
        [SerializeField, HideInInspector] private GameObject transferHint;
        [SerializeField, HideInInspector] private GameObject dragHint;
        [SerializeField, HideInInspector] private RectTransform trash;
        [SerializeField, HideInInspector] private RectTransform dragPreview;
        [SerializeField, HideInInspector] private Image dragIcon;
        [SerializeField, HideInInspector] private Text dragCount;

        private int shownDragCount;
        private InventoryDragTarget hovered, dragSource;
        private ItemData hoveredDefinition;
        private int quantity;
        private readonly List<ItemInstance> heldPieces = new List<ItemInstance>();
        private float refreshAt;
        private bool wasOpen;

        private void LateUpdate()
        {
            bool open = panel.IsOpen();
            overlay.gameObject.SetActive(open);
            if (!open)
            {
                if (!wasOpen) return;
                EndDrag();
                hovered = null;
                wasOpen = false;
                return;
            }
            overlay.interactable = overlay.blocksRaycasts = panel.CanInteract;
            if (!wasOpen)
            {
                hovered = null;
                refreshAt = 0f;
                overlay.transform.SetAsLastSibling();
            }
            UIFactory.FitToCanvas(window, 60);
            wasOpen = true;
            RemoveInvalidHeldPieces();
            if (Time.unscaledTime >= refreshAt) { Refresh(); refreshAt = Time.unscaledTime + 0.06f; }
        }

        private void Refresh()
        {
            float carriedWeight = panel.PlayerInventory.GetCarriedWeight();
            float capacity = panel.PlayerInventory.CarryingCapacityKg;
            string weight = Weight(carriedWeight) + " / " + Weight(capacity) + " kg";
            if (carriedWeight > capacity)
                weight = "<color=#" + ColorUtility.ToHtmlStringRGB(GameHUD.OverloadColor) + ">" + weight + "</color>";
            mouthHeading.text = "Papuľa\n" + weight;
            foreach (SlotView slot in slots)
            {
                ItemContainer container = panel.Mouth;
                var contents = container.GetSlot(slot.input.Index);
                ItemInstance item = container.GetOldestFood(slot.input.Index) ?? (contents.Count > 0 ? contents[0] : null);
                bool occupied = item != null;
                slot.icon.sprite = occupied ? item.GetDefinition().Icon : null;
                slot.icon.gameObject.SetActive(slot.icon.sprite != null);
                slot.name.text = occupied ? item.GetDefinition().DisplayName : string.Empty;
                slot.count.text = occupied ? contents.Count + " ks" : string.Empty;
                slot.weight.text = occupied ? Weight(item.GetDefinition().Weight * contents.Count) + " kg" : string.Empty;
                slot.freshness.SetActive(occupied && item.IsFood());
                if (occupied && item.IsFood())
                {
                    slot.freshnessFill.rectTransform.anchorMax = new Vector2(item.GetFreshness01(), 1);
                    slot.freshnessFill.color = Color.Lerp(new Color(0.85f, 0.32f, 0.18f), new Color(0.45f, 0.72f, 0.36f), item.GetFreshness01());
                }
                slot.eat.gameObject.SetActive(occupied && item.IsFood() && dragSource == null);
            }
            if (hovered != null)
            {
                var contents = panel.Mouth.GetSlot(hovered.Index);
                if (contents == null || contents.Count == 0) { hovered = null; }
                else
                {
                    if (hoveredDefinition != contents[0].GetDefinition()) ResetQuantity();
                    quantity = Mathf.Clamp(quantity, 1, contents.Count);
                }
            }
            message.text = panel.Message;
            bool showHints = GameSettings.ShowControlHints && string.IsNullOrEmpty(panel.Message);
            transferHint.SetActive(showHints && dragSource == null);
            dragHint.SetActive(showHints && dragSource != null);
        }

        private static string Weight(float value) => value.ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("sk-SK"));

        public void Eat(int index) => Feedback(panel.TryEat(index));

        public void Hover(InventoryDragTarget slot)
        {
            if (dragSource != null) return;
            hovered = slot;
            ResetQuantity();
            refreshAt = 0;
        }
        public void Leave(InventoryDragTarget slot)
        {
            if (hovered != slot || dragSource != null) return;
            hovered = null;
            refreshAt = 0;
        }
        private void ResetQuantity()
        {
            var contents = hovered != null ? panel.Mouth.GetSlot(hovered.Index) : null;
            quantity = contents != null ? contents.Count : 0;
            hoveredDefinition = quantity > 0 ? contents[0].GetDefinition() : null;
        }
        public void Click(InventoryDragTarget slot)
        {
            panel.Select(slot.Index);
        }

        private void Feedback(bool success)
        {
            if (success) InterfaceAudio.PlayInventoryMove();
            ResetQuantity();
            refreshAt = 0;
        }
        public void BeginDrag(InventoryDragTarget source)
        {
            if (!panel.CanInteract || dragSource != null) return;
            if (hovered != source) Hover(source);
            List<ItemInstance> selection = panel.Mouth.GetSelection(source.Index, quantity);
            if (selection == null) return;
            dragSource = source;
            heldPieces.Clear();
            heldPieces.AddRange(selection);
            dragIcon.sprite = heldPieces[0].GetDefinition().Icon;
            dragIcon.enabled = dragIcon.sprite != null;
            RefreshDragCount();
            dragPreview.SetAsLastSibling();
            dragPreview.gameObject.SetActive(true);
        }
        public void MoveDrag(Vector2 position)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)overlay.transform, position, null, out Vector2 local);
            dragPreview.anchoredPosition = local;
            UIFactory.SetTrashState(trash, dragSource != null, dragSource != null && IsOverTrash(position));
        }
        private void RefreshDragCount()
        {
            if (shownDragCount == heldPieces.Count) return;
            shownDragCount = heldPieces.Count;
            dragCount.text = shownDragCount + " \u00b7";
        }
        private void RemoveInvalidHeldPieces()
        {
            if (dragSource == null) return;
            var source = panel.Mouth;
            heldPieces.RemoveAll(item => source == null || !source.Contains(item) || item.IsSpoiled());
            if (heldPieces.Count == 0) EndDrag();
            else RefreshDragCount();
        }
        public void PlaceOne(InventoryDragTarget target)
        {
            RemoveInvalidHeldPieces();
            if (!panel.CanInteract || dragSource == null) return;
            var one = new[] { heldPieces[0] };
            if (panel.MoveToSlot(target.Index, one))
            {
                heldPieces.RemoveAt(0);
                InterfaceAudio.PlayInventoryMove();
                RemoveInvalidHeldPieces();
            }
            refreshAt = 0;
        }
        public void DropDrag(Vector2 position)
        {
            RemoveInvalidHeldPieces();
            if (dragSource != null && IsOverTrash(position))
                Feedback(panel.Discard(new List<ItemInstance>(heldPieces)));
            else if (dragSource != null && !RectTransformUtility.RectangleContainsScreenPoint(window, position, null))
                Feedback(panel.DropToGround(dragSource.Index, heldPieces.Count));
            else if (dragSource != null)
                foreach (SlotView slot in slots)
                {
                    var rect = (RectTransform)slot.input.transform;
                    if (rect.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(rect, position, null))
                    {
                        Feedback(panel.MoveToSlot(slot.input.Index, heldPieces));
                        break;
                    }
                }
            EndDrag();
        }
        private bool IsOverTrash(Vector2 position) =>
            RectTransformUtility.RectangleContainsScreenPoint(trash, position, null);

        public void EndDrag()
        {
            UIFactory.SetTrashState(trash, false, false);
            dragSource = null;
            heldPieces.Clear();
            dragPreview.gameObject.SetActive(false);
        }
        private void OnDisable()
        {
            overlay.gameObject.SetActive(false);
            EndDrag();
            hovered = null;
            wasOpen = false;
        }
    }
}
