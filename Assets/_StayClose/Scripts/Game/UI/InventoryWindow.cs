// Rozsirene zobrazenie existujuceho inventara. Obsah meni iba cez InventoryPanel.
using System.Collections.Generic;
using StayClose.Game.Inventory;
using StayClose.Game.Data;
using StayClose.Game.Core;
using UnityEngine;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    public class InventoryWindow : MonoBehaviour
    {
        private class SlotView
        {
            public RectTransform root;
            public Image icon, freshnessFill;
            public RectTransform freshness;
            public Text weight, count, name;
            public Button eat;
            public InventoryDragTarget input;
        }
        private InventoryPanel panel;
        private Font font;
        private RectTransform overlay, window, mouthRoot;
        private Text mouthHeading, message, dragCount;
        private RectTransform transferHint, dragHint;
        private RectTransform dragPreview;
        private RectTransform trash;
        private Image dragIcon;
        private int shownDragCount;
        private CanvasGroup overlayGroup;
        private readonly List<SlotView> slots = new List<SlotView>();
        private InventoryDragTarget hovered, dragSource;
        private ItemData hoveredDefinition;
        private int quantity;
        private readonly List<ItemInstance> heldPieces = new List<ItemInstance>();
        private float refreshAt;
        private bool wasOpen;
        private Canvas canvas;
        private readonly Color frameColor = new Color(0.16f, 0.23f, 0.18f, 1f);
        public void Initialize(InventoryPanel owner, Transform canvas, Font textFont)
        {
            panel = owner;
            font = textFont;
            this.canvas = canvas.GetComponentInParent<Canvas>();
            overlay = Box("InventoryOverlay", canvas, Vector2.zero, Vector2.zero, new Color(0, 0, 0, 0.65f));
            overlay.anchorMin = Vector2.zero;
            overlay.anchorMax = Vector2.one;
            overlay.sizeDelta = Vector2.zero;
            overlayGroup = overlay.gameObject.AddComponent<CanvasGroup>();
            window = Box("InventoryWindow", overlay, Vector2.zero, new Vector2(540, 260), new Color(0.055f, 0.08f, 0.065f, 0.98f));
            mouthRoot = Box("Mouth", window, Vector2.zero, new Vector2(480, 260), Color.clear);
            mouthRoot.GetComponent<Image>().raycastTarget = false;
            mouthHeading = Label("MouthHeading", mouthRoot, new Vector2(0, 82), new Vector2(460, 60), "PAPUĽA", 24, UIFonts.Heading);
            for (int i = 0; i < 4; i++) CreateSlot(i);
            Button close = Action(window, "×", Vector2.zero, panel.Close);
            close.GetComponent<RectTransform>().sizeDelta = new Vector2(40, 36);
            Anchor(close.GetComponent<RectTransform>(), Vector2.one, new Vector2(-12, -10), Vector2.one);
            var closeLabel = close.GetComponentInChildren<Text>();
            closeLabel.rectTransform.sizeDelta = new Vector2(38, 34);
            closeLabel.fontSize = 28;
            MenuButtonEffect.AddTo(close, closeLabel);
            message = Label("Error", window, new Vector2(0, -107), new Vector2(420, 32), "", 14);
            trash = UIFactory.TrashBin(window, frameColor);
            transferHint = CreateTransferHint("TransferHint", ("MouseLeft", "Ťahaním presuň"),
                (null, "Klikni na papuľu a zjedz"), ("Tab", "Zavrieť"));
            dragHint = CreateTransferHint("DragHint", ("MouseLeft", "Pusti na vloženie"),
                ("MouseRight", "Rozdeľ stoh"), (null, "Mimo okna polož na zem"));
            dragPreview = (RectTransform)new GameObject("DraggedItem", typeof(RectTransform)).transform;
            dragPreview.SetParent(overlay, false);
            dragCount = UIFactory.Label(dragPreview, font, string.Empty, new Vector2(-26, 0), new Vector2(46, 40),
                20, TextAnchor.MiddleRight);
            dragIcon = UIFactory.Box("Icon", dragPreview, new Vector2(23, 0), new Vector2(44, 44), Color.white, false)
                .GetComponent<Image>();
            dragIcon.preserveAspect = true;
            dragPreview.gameObject.SetActive(false);
            overlay.gameObject.SetActive(false);
        }

        private void CreateSlot(int index)
        {
            var slot = new SlotView();
            slot.root = Box("Slot" + index, mouthRoot, new Vector2((index - 1.5f) * 112f, -6), new Vector2(104, 96), frameColor);
            slot.icon = Box("Icon", slot.root, new Vector2(0, 9), new Vector2(46, 40), Color.white).GetComponent<Image>();
            slot.icon.preserveAspect = true;
            slot.icon.raycastTarget = false;
            slot.weight = Label("Weight", slot.root, Vector2.zero, new Vector2(60, 21), "", 12);
            slot.count = Label("Count", slot.root, Vector2.zero, new Vector2(40, 21), "", 12, UIFonts.Medium);
            Anchor(slot.weight.rectTransform, new Vector2(0, 1), new Vector2(5, -4), new Vector2(0, 1));
            Anchor(slot.count.rectTransform, Vector2.one, new Vector2(-5, -4), Vector2.one);
            slot.weight.alignment = TextAnchor.UpperLeft;
            slot.count.alignment = TextAnchor.UpperRight;
            slot.name = Label("Name", slot.root, new Vector2(0, -62), new Vector2(108, 23), "", 14);
            slot.name.resizeTextForBestFit = true;
            slot.name.resizeTextMinSize = 11;
            slot.name.resizeTextMaxSize = 14;
            slot.freshness = Box("Freshness", slot.root, new Vector2(0, -40), new Vector2(80, 4), panel.FreshnessBackgroundColor);
            slot.freshnessFill = Box("Fill", slot.freshness, Vector2.zero, Vector2.zero, Color.white).GetComponent<Image>();
            slot.freshnessFill.rectTransform.anchorMin = Vector2.zero;
            slot.freshness.GetComponent<Image>().raycastTarget = slot.freshnessFill.raycastTarget = false;
            slot.input = slot.root.gameObject.AddComponent<InventoryDragTarget>();
            slot.input.Initialize(this, index);
            slot.eat = IconAction(slot.root, "Eat", Vector2.zero, "Eat", () => Feedback(panel.TryEat(index)));
            ((RectTransform)slot.eat.transform).sizeDelta = new Vector2(32, 26);
            ((RectTransform)slot.eat.transform.GetChild(0)).sizeDelta = new Vector2(22, 22);
            Anchor((RectTransform)slot.eat.transform, new Vector2(1, 0), new Vector2(-4, 12), new Vector2(1, 0));
            slots.Add(slot);
        }

        private void LateUpdate()
        {
            if (panel == null || overlay == null) return;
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
            overlayGroup.interactable = overlayGroup.blocksRaycasts = panel.CanInteract;
            if (!wasOpen)
            {
                hovered = null;
                refreshAt = 0f;
                overlay.SetAsLastSibling();
            }
            UIFactory.FitToCanvas(window, 60);
            wasOpen = true;
            RemoveInvalidHeldPieces();
            if (Time.unscaledTime >= refreshAt) { Refresh(); refreshAt = Time.unscaledTime + 0.06f; }
        }

        private Camera CanvasCamera => canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        private void Refresh()
        {
            float carriedWeight = panel.PlayerInventory.GetCarriedWeight();
            float capacity = panel.PlayerInventory.CarryingCapacityKg;
            string weight = Weight(carriedWeight) + " / " + Weight(capacity) + " kg";
            if (carriedWeight > capacity)
                weight = "<color=#" + ColorUtility.ToHtmlStringRGB(GameHUD.OverloadColor) + ">" + weight + "</color>";
            mouthHeading.text = "PAPUĽA\n" + weight;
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
                slot.freshness.gameObject.SetActive(occupied && item.IsFood());
                if (occupied && item.IsFood())
                {
                    slot.freshnessFill.rectTransform.anchorMax = new Vector2(item.GetFreshness01(), 1);
                    slot.freshnessFill.color = Color.Lerp(new Color(0.85f, 0.32f, 0.18f), new Color(0.45f, 0.72f, 0.36f), item.GetFreshness01());
                }
                slot.name.gameObject.SetActive(true);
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
            transferHint.gameObject.SetActive(showHints && dragSource == null);
            dragHint.gameObject.SetActive(showHints && dragSource != null);
        }

        private RectTransform CreateTransferHint(string name, params (string Shortcut, string Text)[] actions)
        {
            var root = new GameObject(name, typeof(RectTransform), typeof(HorizontalLayoutGroup)).GetComponent<RectTransform>();
            root.SetParent(window, false);
            root.anchoredPosition = new Vector2(0f, -107f);
            root.sizeDelta = new Vector2(420f, 32f);
            var layout = root.GetComponent<HorizontalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
            layout.spacing = 6f;
            foreach (var action in actions)
            {
                if (action.Shortcut != null) ControlIcons.CreateShortcut(root, action.Shortcut, 20f, font);
                UIFactory.Label(root, font, action.Text, Vector2.zero, Vector2.zero, 14);
            }
            root.gameObject.SetActive(false);
            return root;
        }

        private static string Weight(float value) => value.ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("sk-SK"));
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
            if (success) StayClose.Game.Presentation.InterfaceAudio.PlayInventoryMove();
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
            RectTransformUtility.ScreenPointToLocalPointInRectangle(overlay, position, CanvasCamera, out Vector2 local);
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
                StayClose.Game.Presentation.InterfaceAudio.PlayInventoryMove();
                RemoveInvalidHeldPieces();
            }
            refreshAt = 0;
        }
        public void DropDrag(Vector2 position)
        {
            RemoveInvalidHeldPieces();
            if (dragSource != null && IsOverTrash(position))
                Feedback(panel.Discard(new List<ItemInstance>(heldPieces)));
            else if (dragSource != null && !RectTransformUtility.RectangleContainsScreenPoint(window, position, CanvasCamera))
                Feedback(panel.DropToGround(dragSource.Index, heldPieces.Count));
            else if (dragSource != null)
                foreach (var slot in slots)
                    if (slot.root.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(slot.root, position, CanvasCamera))
                    {
                        Feedback(panel.MoveToSlot(slot.input.Index, heldPieces));
                        break;
                    }
            EndDrag();
        }
        private bool IsOverTrash(Vector2 position) =>
            trash != null && RectTransformUtility.RectangleContainsScreenPoint(trash, position, CanvasCamera);

        public void EndDrag()
        {
            UIFactory.SetTrashState(trash, false, false);
            dragSource = null;
            heldPieces.Clear();
            if (dragPreview != null) dragPreview.gameObject.SetActive(false);
        }
        private static RectTransform Box(string name, Transform parent, Vector2 position, Vector2 size, Color color) =>
            UIFactory.Box(name, parent, position, size, color);

        private Text Label(string name, Transform parent, Vector2 position, Vector2 size, string text, int fontSize, Font face = null)
        {
            Text label = UIFactory.Label(parent, face != null ? face : font, text, position, size, fontSize);
            label.name = name;
            return label;
        }
        private Button Action(Transform parent, string text, Vector2 position, UnityEngine.Events.UnityAction callback)
        {
            var root = Box(text, parent, position, new Vector2(180, 34), frameColor);
            var button = root.gameObject.AddComponent<Button>();
            button.targetGraphic = root.GetComponent<Image>();
            Label("Label", root, Vector2.zero, new Vector2(175, 32), text, 16, UIFonts.Heading);
            button.onClick.AddListener(callback);
            return button;
        }
        private Button IconAction(Transform parent, string name, Vector2 position, string resource, UnityEngine.Events.UnityAction callback)
        {
            var root = Box(name, parent, position, new Vector2(36, 32), frameColor);
            var button = root.gameObject.AddComponent<Button>();
            button.targetGraphic = root.GetComponent<Image>();
            var image = Box("Icon", root, Vector2.zero, new Vector2(28, 28), Color.white).GetComponent<Image>();
            image.sprite = Resources.Load<Sprite>("UI/" + resource);
            image.preserveAspect = true;
            image.raycastTarget = false;
            button.onClick.AddListener(callback);
            return button;
        }
        private static void Anchor(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 pivot)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
        }
        private void OnDisable()
        {
            if (overlay != null) overlay.gameObject.SetActive(false);
            EndDrag();
            hovered = null;
            wasOpen = false;
        }
        private void OnDestroy() { if (overlay != null) Destroy(overlay.gameObject); }
    }
}
