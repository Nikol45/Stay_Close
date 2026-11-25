// Rozsirene zobrazenie existujuceho inventara. Obsah meni iba cez InventoryPanel.
using System;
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
            public Image background, icon, freshnessFill;
            public RectTransform freshness;
            public Text weight, count, name;
            public Button eat;
            public InventoryDragTarget input;
        }
        private InventoryPanel panel;
        private Font font;
        private const float DenWindowWidth = 1000f;
        private const float DenMargin = 12f;
        private const float DenHeaderHeight = 56f;
        private const float DenFooterHeight = 42f;
        public const float DenColumnWidth = (DenWindowWidth - 3 * DenMargin) * 0.5f;
        private RectTransform overlay, window, mouthRoot, storageRoot, tooltipRoot, storageFrame, denArea, denFooter;
        private Text mouthHeading, storageHeading, message, transferHint, tooltip, dragCount;
        private RectTransform dragPreview;
        private Image dragIcon;
        private int shownDragCount;
        private Button storeAll, takeAll;
        private Button feedCub, nurseCub;
        private Image cooling;
        private CanvasGroup overlayGroup;
        private AudioSource audioSource;
        private AudioClip moveSound;
        private readonly List<SlotView> slots = new List<SlotView>();
        private InventoryDragTarget hovered, dragSource;
        private ItemData hoveredDefinition;
        private int quantity;
        private readonly List<ItemInstance> heldPieces = new List<ItemInstance>();
        private float scroll, refreshAt;
        private bool wasOpen;
        private int layoutMouthCapacity, layoutStorageCapacity;
        private Vector2 canvasSize;
        private Canvas canvas;
        private Func<string> tooltipText;
        private readonly Color frameColor = new Color(0.16f, 0.23f, 0.18f, 1f);
        private bool StorageOpen => panel.CurrentDen != null;
        private bool CanDropToGround => dragSource != null && !dragSource.InStorage && !StorageOpen && panel.Care == null;
        public RectTransform DenArea => denArea;
        public RectTransform DenFooter => denFooter;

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
            window = Box("InventoryWindow", overlay, Vector2.zero, new Vector2(1020, 300), new Color(0.055f, 0.08f, 0.065f, 0.98f));
            storageFrame = Box("StorageFrame", window, Vector2.zero, Vector2.zero, UIFactory.PanelColor);
            denArea = Box("Den", window, Vector2.zero, Vector2.zero, UIFactory.PanelColor);
            denFooter = Box("DenActions", window, Vector2.zero, new Vector2(DenWindowWidth - 2 * DenMargin, DenFooterHeight), Color.clear);
            mouthRoot = Box("Mouth", window, Vector2.zero, new Vector2(480, 360), Color.clear);
            storageRoot = Box("Storage", window, Vector2.zero, new Vector2(480, 360), Color.clear);
            foreach (RectTransform area in new[] { storageFrame, denArea, denFooter, mouthRoot, storageRoot })
                area.GetComponent<Image>().raycastTarget = false;
            mouthHeading = Label("MouthHeading", mouthRoot, new Vector2(0, 130), new Vector2(460, 60), "PAPUĽA", 24);
            storageHeading = Label("StorageHeading", storageRoot, new Vector2(0, 130), new Vector2(460, 60), "SKLAD", 24);
            for (int i = 0; i < 4; i++) CreateSlot(mouthRoot, i, false);
            for (int i = 0; i < 8; i++) CreateSlot(storageRoot, i, true);
            storeAll = Action(mouthRoot, "Odložiť všetko", new Vector2(0, -165), () => Feedback(panel.TransferAll(true)));
            takeAll = Action(storageRoot, "Zobrať všetko", new Vector2(0, -165), () => Feedback(panel.TransferAll(false)));
            feedCub = Action(window, "Nakŕmiť vybraným", Vector2.zero, panel.FeedSelected);
            nurseCub = Action(window, "Kojiť", Vector2.zero, panel.NurseCub);
            Button cold = IconAction(storageRoot, "Cooling", Vector2.zero, "Snowflake", () => { }, true);
            cooling = cold.transform.GetChild(0).GetComponent<Image>();
            AddTooltip(cold, CoolingDescription);
            Button close = Action(window, "×", Vector2.zero, panel.Close);
            close.GetComponent<RectTransform>().sizeDelta = new Vector2(40, 36);
            Anchor(close.GetComponent<RectTransform>(), new Vector2(0, 1), new Vector2(12, -10), new Vector2(0, 1));
            var closeLabel = close.GetComponentInChildren<Text>();
            closeLabel.rectTransform.sizeDelta = new Vector2(38, 34);
            closeLabel.fontSize = 28;
            message = Label("Error", window, new Vector2(-95, -210), new Vector2(730, 32), "", 14);
            transferHint = Label("TransferHint", window, new Vector2(0, -195), new Vector2(960, 25), "", 13);
            tooltipRoot = Box("Tooltip", overlay, Vector2.zero, new Vector2(350, 95), new Color(0.1f, 0.14f, 0.11f, 1f));
            tooltipRoot.GetComponent<Image>().raycastTarget = false;
            tooltip = Label("Text", tooltipRoot, Vector2.zero, new Vector2(325, 80), "", 17);
            tooltip.alignment = TextAnchor.MiddleLeft;
            tooltipRoot.gameObject.SetActive(false);
            dragPreview = (RectTransform)new GameObject("DraggedItem", typeof(RectTransform)).transform;
            dragPreview.SetParent(overlay, false);
            dragCount = UIFactory.Label(dragPreview, font, string.Empty, new Vector2(-26, 0), new Vector2(46, 40),
                20, TextAnchor.MiddleRight);
            dragIcon = UIFactory.Box("Icon", dragPreview, new Vector2(23, 0), new Vector2(44, 44), Color.white, false)
                .GetComponent<Image>();
            dragIcon.preserveAspect = true;
            dragPreview.gameObject.SetActive(false);
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            moveSound = Resources.Load<AudioClip>("UI/InventoryMove");
            overlay.gameObject.SetActive(false);
        }

        private void CreateSlot(RectTransform parent, int index, bool inStorage)
        {
            var slot = new SlotView();
            slot.root = Box("Slot" + index, parent, Vector2.zero, new Vector2(104, 96), frameColor);
            slot.background = slot.root.GetComponent<Image>();
            slot.icon = Box("Icon", slot.root, new Vector2(0, 9), new Vector2(46, 40), Color.white).GetComponent<Image>();
            slot.icon.preserveAspect = true;
            slot.icon.raycastTarget = false;
            slot.weight = Label("Weight", slot.root, Vector2.zero, new Vector2(60, 21), "", 12);
            slot.count = Label("Count", slot.root, Vector2.zero, new Vector2(40, 21), "", 12);
            Anchor(slot.weight.rectTransform, new Vector2(0, 1), new Vector2(5, -4), new Vector2(0, 1));
            Anchor(slot.count.rectTransform, Vector2.one, new Vector2(-5, -4), Vector2.one);
            slot.weight.alignment = TextAnchor.UpperLeft;
            slot.count.alignment = TextAnchor.UpperRight;
            slot.name = Label("Name", slot.root, new Vector2(0, -62), new Vector2(108, 23), "", 16);
            slot.freshness = Box("Freshness", slot.root, new Vector2(0, -40), new Vector2(80, 4), panel.FreshnessBackgroundColor);
            slot.freshnessFill = Box("Fill", slot.freshness, Vector2.zero, Vector2.zero, Color.white).GetComponent<Image>();
            slot.freshnessFill.rectTransform.anchorMin = Vector2.zero;
            slot.freshness.GetComponent<Image>().raycastTarget = slot.freshnessFill.raycastTarget = false;
            slot.input = slot.root.gameObject.AddComponent<InventoryDragTarget>();
            slot.input.Initialize(this, index, inStorage);
            slot.eat = IconAction(slot.root, "Eat", Vector2.zero, "Eat", () => Feedback(panel.TryEat(index, inStorage)));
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
                HideTooltip();
                wasOpen = false;
                return;
            }
            overlayGroup.interactable = overlayGroup.blocksRaycasts = panel.CanInteract;
            if (panel.CanInteract && StorageOpen && hovered != null && dragSource == null && GameInput.WasInteractPressed()) Click(hovered);
            if (!wasOpen) { hovered = null; refreshAt = 0; overlay.SetAsLastSibling(); }
            int mouthCapacity = panel.Mouth?.GetCapacity() ?? 0;
            int storageCapacity = StorageOpen || panel.Care != null ? panel.Storage?.GetCapacity() ?? 0 : -1;
            Vector2 size = overlay.rect.size;
            if (!wasOpen || layoutMouthCapacity != mouthCapacity || layoutStorageCapacity != storageCapacity || canvasSize != size)
            {
                layoutMouthCapacity = mouthCapacity;
                layoutStorageCapacity = storageCapacity;
                canvasSize = size;
                ApplyLayout();
                refreshAt = 0f;
            }
            wasOpen = true;
            RemoveInvalidHeldPieces();
            if (Time.unscaledTime >= refreshAt) { Refresh(); refreshAt = Time.unscaledTime + 0.06f; }
            if (tooltipText != null)
            {
                tooltip.text = tooltipText();
                tooltipRoot.gameObject.SetActive(!string.IsNullOrEmpty(tooltip.text));
                RectTransformUtility.ScreenPointToLocalPointInRectangle(overlay, Input.mousePosition, CanvasCamera, out Vector2 point);
                point += new Vector2(195, -65);
                point.x = Mathf.Clamp(point.x, overlay.rect.xMin + 180, overlay.rect.xMax - 180);
                point.y = Mathf.Clamp(point.y, overlay.rect.yMin + 55, overlay.rect.yMax - 55);
                tooltipRoot.anchoredPosition = point;
                tooltipRoot.SetAsLastSibling();
            }
        }
        private Camera CanvasCamera => canvas == null || canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        private ItemContainer Items(bool inStorage) => inStorage ? panel.Storage : panel.Mouth;
        private void ApplyLayout()
        {
            if (panel.Care != null)
            {
                ApplyCareLayout();
                return;
            }
            mouthHeading.fontSize = storageHeading.fontSize = 24;
            storageHeading.rectTransform.sizeDelta = new Vector2(460f, 60f);
            storageRoot.gameObject.SetActive(StorageOpen);
            cooling.transform.parent.gameObject.SetActive(StorageOpen);
            foreach (RectTransform area in new[] { storageRoot, storageFrame, denArea, denFooter })
                area.gameObject.SetActive(StorageOpen);
            storeAll.gameObject.SetActive(StorageOpen);
            int rows = Mathf.CeilToInt(Mathf.Max(0, layoutStorageCapacity) / 4f);
            float columnHeight = StorageOpen ? 362 + rows * 120 : 180;
            float height = StorageOpen ? DenHeaderHeight + columnHeight + 2 * DenMargin + DenFooterHeight : columnHeight + 80;
            float top = height * 0.5f;
            ((RectTransform)feedCub.transform).anchoredPosition = new Vector2(-100, top + 25);
            ((RectTransform)nurseCub.transform).anchoredPosition = new Vector2(120, top + 25);
            float columnTop = top - DenHeaderHeight;
            float contentTop = StorageOpen ? columnTop + 10 : top;
            float mouthTop = StorageOpen ? contentTop - 80 - rows * 120 : top;
            float columnX = StorageOpen ? -DenWindowWidth * 0.5f + DenMargin + DenColumnWidth * 0.5f : 0;
            window.sizeDelta = new Vector2(StorageOpen ? DenWindowWidth : 540, height);
            UIFactory.FitToCanvas(window, 60);
            mouthRoot.sizeDelta = storageRoot.sizeDelta = new Vector2(480, height);
            mouthRoot.anchoredPosition = storageRoot.anchoredPosition = new Vector2(columnX, 0);
            storageFrame.sizeDelta = denArea.sizeDelta = new Vector2(DenColumnWidth, columnHeight);
            storageFrame.anchoredPosition = new Vector2(columnX, columnTop - columnHeight * 0.5f);
            denArea.anchoredPosition = new Vector2(-columnX, columnTop - columnHeight * 0.5f);
            denFooter.anchoredPosition = new Vector2(0, columnTop - columnHeight - DenMargin - DenFooterHeight * 0.5f);
            storageHeading.rectTransform.anchoredPosition = new Vector2(0, contentTop - 48);
            mouthHeading.rectTransform.anchoredPosition = new Vector2(0, mouthTop - 48);
            transferHint.rectTransform.sizeDelta = new Vector2(StorageOpen ? DenColumnWidth - 20 : 480, 32);
            message.rectTransform.sizeDelta = new Vector2(StorageOpen ? DenWindowWidth - 160 : 480, 32);
            transferHint.rectTransform.anchoredPosition = StorageOpen ? new Vector2(columnX, mouthTop - 272) : new Vector2(0, -top + 23);
            message.rectTransform.anchoredPosition = StorageOpen ? new Vector2(0, top - DenHeaderHeight * 0.5f) : transferHint.rectTransform.anchoredPosition;
            ((RectTransform)storeAll.transform).anchoredPosition = new Vector2(-95, mouthTop - 236);
            ((RectTransform)takeAll.transform).anchoredPosition = new Vector2(95, mouthTop - 236);
            cooling.transform.parent.GetComponent<RectTransform>().anchoredPosition = new Vector2(206, contentTop - 43);
            foreach (SlotView slot in slots)
            {
                ItemContainer container = Items(slot.input.InStorage);
                bool visible = container != null && slot.input.Index < container.GetCapacity();
                slot.root.gameObject.SetActive(visible);
                if (!visible) continue;
                const int columns = 4;
                float stride = 112f;
                float width = 104f;
                slot.root.sizeDelta = new Vector2(width, 96);
                slot.root.anchoredPosition = new Vector2((slot.input.Index % columns - (columns - 1) * 0.5f) * stride,
                    (slot.input.InStorage ? contentTop : mouthTop) - 136 - slot.input.Index / columns * 120);
                slot.name.rectTransform.sizeDelta = new Vector2(width + 6, 23);
                slot.name.resizeTextForBestFit = true;
                slot.name.resizeTextMinSize = 11;
                slot.name.resizeTextMaxSize = 14;
                slot.weight.rectTransform.sizeDelta = new Vector2(width * 0.55f, 20);
                slot.count.rectTransform.sizeDelta = new Vector2(width * 0.35f, 20);
            }
        }

        private void ApplyCareLayout()
        {
            window.sizeDelta = new Vector2(760f, 350f);
            UIFactory.FitToCanvas(window, 60f);
            foreach (var area in new[] { storageFrame, denArea, denFooter })
                area.gameObject.SetActive(false);
            storageRoot.gameObject.SetActive(true);
            storeAll.gameObject.SetActive(false);
            takeAll.gameObject.SetActive(false);
            cooling.transform.parent.gameObject.SetActive(false);
            mouthRoot.anchoredPosition = new Vector2(-120f, 0f);
            storageRoot.anchoredPosition = new Vector2(260f, 0f);
            mouthHeading.rectTransform.anchoredPosition = new Vector2(0f, 110f);
            mouthHeading.rectTransform.sizeDelta = new Vector2(470f, 60f);
            storageHeading.rectTransform.anchoredPosition = new Vector2(0f, 110f);
            storageHeading.rectTransform.sizeDelta = new Vector2(190f, 60f);
            mouthHeading.fontSize = storageHeading.fontSize = 21;
            foreach (var slot in slots)
            {
                bool visible = !slot.input.InStorage || slot.input.Index == 0;
                slot.root.gameObject.SetActive(visible);
                if (!visible) continue;
                slot.root.sizeDelta = new Vector2(104f, 96f);
                slot.root.anchoredPosition = slot.input.InStorage ? new Vector2(0f, 0f)
                    : new Vector2((slot.input.Index - 1.5f) * 112f, 0f);
            }
            ((RectTransform)nurseCub.transform).anchoredPosition = new Vector2(0f, -125f);
            transferHint.rectTransform.anchoredPosition = new Vector2(0f, -85f);
            transferHint.rectTransform.sizeDelta = new Vector2(700f, 32f);
            message.rectTransform.anchoredPosition = new Vector2(0f, -155f);
            message.rectTransform.sizeDelta = new Vector2(700f, 30f);
        }

        private void Refresh()
        {
            feedCub.gameObject.SetActive(false);
            nurseCub.gameObject.SetActive(panel.Care != null);
            nurseCub.interactable = panel.Care != null && panel.Care.NursingAvailable;
            mouthHeading.text = "PAPUĽA\n" + Weight(panel.PlayerInventory.GetCarriedWeight()) + " / "
                + Weight(panel.PlayerInventory.CarryingCapacityKg) + " kg";
            if (panel.Care != null)
                storageHeading.text = "MLÁĎA";
            if (StorageOpen)
            {
                storageHeading.text = "SKLAD\n" + Weight(panel.Storage.GetTotalWeight()) + " / ∞ kg";
                cooling.color = panel.CurrentDen.Upgrades != null && panel.CurrentDen.Upgrades.DecayRate < 1f
                    ? new Color(0.65f, 0.86f, 0.96f) : new Color(0.45f, 0.49f, 0.44f);
            }
            foreach (SlotView slot in slots)
            {
                if (!slot.root.gameObject.activeSelf) continue;
                ItemContainer container = Items(slot.input.InStorage);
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
                bool selected = panel.Care != null && panel.IsSelected(slot.input.Index, slot.input.InStorage);
                slot.background.color = selected ? panel.HoverFrameColor : frameColor;
                SetContentColors(slot, selected);
            }
            if (hovered != null)
            {
                var contents = Items(hovered.InStorage)?.GetSlot(hovered.Index);
                if (contents == null || contents.Count == 0) { hovered = null; HideTooltip(); }
                else
                {
                    if (hoveredDefinition != contents[0].GetDefinition()) ResetQuantity();
                    quantity = Mathf.Clamp(quantity, 1, contents.Count);
                }
            }
            transferHint.text = GetTransferHint();
            message.text = panel.Message;
            transferHint.gameObject.SetActive(StorageOpen || string.IsNullOrEmpty(panel.Message));
        }
        private string GetTransferHint()
        {
            bool showHints = GameSettings.ShowControlHints;
            if (dragSource != null) return showHints ? "Pustiť MB1: vložiť   ·   MB2: rozdeliť stoh"
                + (CanDropToGround ? "   ·   Mimo okna: položiť na zem" : string.Empty) : string.Empty;
            if (panel.Care != null) return "Presuň jedlo do slotu mláďaťa. Hneď ho zje.";
            if (StorageOpen && hovered != null)
            {
                string action = hovered.InStorage ? "Zobrať " : "Odložiť ";
                int count = Items(hovered.InStorage).GetSlot(hovered.Index).Count;
                string hint = showHints ? "   ·   Klik / E: presun   ·   Koliesko: počet" : string.Empty;
                return action + quantity + " z " + count + " ks" + hint;
            }
            if (!showHints) return string.Empty;
            return StorageOpen ? "Klik / E: presun   ·   Koliesko: počet   ·   Ťahanie: premiestniť" : "Ťahanie: presun   ·   Papuľa: zjesť   ·   Tab: zavrieť";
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
            HideTooltip();
            refreshAt = 0;
        }
        private void ResetQuantity()
        {
            var contents = hovered != null ? Items(hovered.InStorage)?.GetSlot(hovered.Index) : null;
            quantity = contents != null ? contents.Count : 0;
            hoveredDefinition = quantity > 0 ? contents[0].GetDefinition() : null;
            scroll = 0;
        }
        public void Scroll(InventoryDragTarget slot, float amount)
        {
            if (!panel.CanInteract || !StorageOpen || dragSource != null) return;
            if (hovered != slot) Hover(slot);
            var contents = Items(slot.InStorage).GetSlot(slot.Index);
            if (contents.Count == 0) return;
            scroll += amount;
            int change = (int)scroll;
            scroll -= change;
            quantity = Mathf.Clamp(quantity + change, 1, contents.Count);
            refreshAt = 0;
        }
        public void Click(InventoryDragTarget slot)
        {
            if (!panel.CanInteract) return;
            panel.Select(slot.Index, slot.InStorage);
            if (panel.Care != null) { refreshAt = 0; return; }
            if (!StorageOpen) return;
            int count = hovered == slot ? quantity : Items(slot.InStorage).GetSlot(slot.Index).Count;
            Feedback(count > 0 && panel.TransferQuantity(slot.Index, slot.InStorage, count));
        }
        private void Feedback(bool success)
        {
            if (success && moveSound != null) audioSource.PlayOneShot(moveSound, 0.2f);
            ResetQuantity();
            refreshAt = 0;
        }
        private string CoolingDescription()
        {
            float rate = panel.CurrentDen != null && panel.CurrentDen.Upgrades != null ? panel.CurrentDen.Upgrades.DecayRate : 1f;
            return rate >= 1f ? "Chladenie nie je aktivované.\nRýchlosť kazenia je normálna."
                : "Chladenie je aktivované.\nRýchlosť kazenia: " + (rate * 100).ToString("0") + " %.";
        }
        public void ShowTooltip(Func<string> text) { tooltipText = text; }
        public void HideTooltip() { tooltipText = null; if (tooltipRoot != null) tooltipRoot.gameObject.SetActive(false); }
        public void BeginDrag(InventoryDragTarget source)
        {
            if (!panel.CanInteract || dragSource != null) return;
            if (hovered != source) Hover(source);
            List<ItemInstance> selection = Items(source.InStorage)?.GetSelection(source.Index, quantity);
            if (selection == null) return;
            dragSource = source;
            heldPieces.Clear();
            heldPieces.AddRange(selection);
            dragIcon.sprite = heldPieces[0].GetDefinition().Icon;
            dragIcon.enabled = dragIcon.sprite != null;
            RefreshDragCount();
            HideTooltip();
            dragPreview.SetAsLastSibling();
            dragPreview.gameObject.SetActive(true);
        }
        public void MoveDrag(Vector2 position)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(overlay, position, CanvasCamera, out Vector2 local);
            dragPreview.anchoredPosition = local;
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
            var source = Items(dragSource.InStorage);
            heldPieces.RemoveAll(item => source == null || !source.Contains(item) || item.IsSpoiled());
            if (heldPieces.Count == 0) EndDrag();
            else RefreshDragCount();
        }
        public void PlaceOne(InventoryDragTarget target)
        {
            RemoveInvalidHeldPieces();
            if (!panel.CanInteract || dragSource == null) return;
            var one = new[] { heldPieces[0] };
            if (panel.MoveToSlot(dragSource.InStorage, target.InStorage, target.Index, one))
            {
                heldPieces.RemoveAt(0);
                if (moveSound != null) audioSource.PlayOneShot(moveSound, 0.2f);
                RemoveInvalidHeldPieces();
            }
            refreshAt = 0;
        }
        public void DropDrag(Vector2 position)
        {
            RemoveInvalidHeldPieces();
            if (CanDropToGround && !RectTransformUtility.RectangleContainsScreenPoint(window, position, CanvasCamera))
                Feedback(panel.DropToGround(dragSource.Index, heldPieces.Count));
            else if (dragSource != null)
                foreach (var slot in slots)
                    if (slot.root.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(slot.root, position, CanvasCamera))
                    {
                        Feedback(panel.MoveToSlot(dragSource.InStorage, slot.input.InStorage, slot.input.Index, heldPieces));
                        break;
                    }
            EndDrag();
        }
        public void EndDrag()
        {
            dragSource = null;
            heldPieces.Clear();
            if (dragPreview != null) dragPreview.gameObject.SetActive(false);
        }
        private static RectTransform Box(string name, Transform parent, Vector2 position, Vector2 size, Color color) =>
            UIFactory.Box(name, parent, position, size, color);

        private void SetContentColors(SlotView slot, bool selected)
        {
            slot.icon.color = selected ? frameColor : Color.white;
            Color text = selected ? frameColor : UIFactory.TextColor;
            slot.count.color = text;
            slot.weight.color = text;
        }

        private Text Label(string name, Transform parent, Vector2 position, Vector2 size, string text, int fontSize)
        {
            Text label = UIFactory.Label(parent, font, text, position, size, fontSize);
            label.name = name;
            return label;
        }
        private Button Action(Transform parent, string text, Vector2 position, UnityEngine.Events.UnityAction callback)
        {
            var root = Box(text, parent, position, new Vector2(180, 34), frameColor);
            var button = root.gameObject.AddComponent<Button>();
            button.targetGraphic = root.GetComponent<Image>();
            Label("Label", root, Vector2.zero, new Vector2(175, 32), text, 16);
            button.onClick.AddListener(callback);
            return button;
        }
        private Button IconAction(Transform parent, string name, Vector2 position, string resource, UnityEngine.Events.UnityAction callback, bool large = false)
        {
            var root = Box(name, parent, position, large ? new Vector2(48, 44) : new Vector2(36, 32), frameColor);
            var button = root.gameObject.AddComponent<Button>();
            button.targetGraphic = root.GetComponent<Image>();
            var image = Box("Icon", root, Vector2.zero, large ? new Vector2(36, 36) : new Vector2(28, 28), Color.white).GetComponent<Image>();
            image.sprite = Resources.Load<Sprite>("UI/" + resource);
            image.preserveAspect = true;
            image.raycastTarget = false;
            button.onClick.AddListener(callback);
            return button;
        }
        private void AddTooltip(Button button, Func<string> text) => button.gameObject.AddComponent<InventoryHoverTip>().Initialize(this, text);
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
            HideTooltip();
            wasOpen = false;
        }
        private void OnDestroy() { if (overlay != null) Destroy(overlay.gameObject); }
    }
}
