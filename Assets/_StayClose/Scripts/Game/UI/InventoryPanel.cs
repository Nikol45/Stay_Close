// zobrazuje male sloty inventara a odovzdava akcie hernej logike

using System.Collections.Generic;
using StayClose.Game.Core;
using StayClose.Game.Inventory;
using UnityEngine;
using UnityEngine.UI;
using StayClose.Game.Den;

namespace StayClose.Game.UI
{
    public class InventoryPanel : MonoBehaviour
    {
        [Header("Prepojenia")]
        [SerializeField] private RectTransform inventoryRoot;
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private Text totalWeightText;
        [SerializeField] private InventorySlot[] slots;
        [SerializeField] private GameObject actionsRoot;
        [SerializeField] private GameObject storageRoot;
        [SerializeField] private InventorySlot[] storageSlots;
        [SerializeField] private Text storageWeightText;
        [SerializeField] private Text actionHint;
        [SerializeField] private Button eatSelectedButton;
        [SerializeField] private Button dropSelectedButton;
        [SerializeField] private Button transferOneButton;
        [SerializeField] private Button transferStackButton;
        private DenController currentDen;
        private ItemContainer storage;
        private bool selectedStorage;
        private int storageSelection;
        public DenController CurrentDen => currentDen;

        [Header("Rozmery a odsadenia")]
        [SerializeField] private Vector2 slotSize = new Vector2(80f, 80f);
        [SerializeField, Min(0f)] private float slotSpacing = 6f;
        [SerializeField] private Vector2 positionOffset = Vector2.zero;
        [SerializeField, Min(0.5f)] private float frameWidth = 1f;
        [SerializeField, Min(0f)] private float textInset = 7f;
        [SerializeField, Min(1f)] private float topTextHeight = 18f;
        [SerializeField, Min(1)] private int slotFontSize = 14;
        [SerializeField, Min(1)] private int weightFontSize = 16;
        [SerializeField, Min(0f)] private float weightGap = 6f;
        [SerializeField] private Vector2 freshnessSize = new Vector2(6f, 46f);
        [SerializeField, Min(0f)] private float freshnessGap = 2f;
        [SerializeField] private Vector2 dropButtonSize = new Vector2(20f, 20f);
        [SerializeField, Min(0f)] private float dropButtonInset = 4f;

        [Header("Farby")]
        [SerializeField] private Color backgroundColor = new Color(0.08f, 0.07f, 0.06f, 0.75f);
        [SerializeField] private Color frameColor = new Color(0.75f, 0.7f, 0.6f, 0.55f);
        [SerializeField] private Color hoverFrameColor = new Color(0.95f, 0.88f, 0.72f, 0.85f);
        [SerializeField] private Color textColor = new Color(0.92f, 0.88f, 0.78f, 1f);
        [SerializeField] private Color freshnessBackgroundColor = new Color(1f, 1f, 1f, 0.08f);
        [SerializeField] private Color freshnessColor = new Color(0.38f, 0.65f, 0.35f, 1f);

        private PlayerInventory inventory;
        private GameController gameController;
        private ItemContainer container;
        private bool open;
        private bool canInteract;
        private bool hudVisible = true;
        private string actionMessage;
        private float messageUntil;
        private bool refreshNeeded;
        private bool layoutNeeded;
        private float displayedWeight = float.NaN;

        public Vector2 SlotSize => slotSize;
        public float FrameWidth => frameWidth;
        public float TextInset => textInset;
        public float TopTextHeight => topTextHeight;
        public int SlotFontSize => slotFontSize;
        public Vector2 FreshnessSize => freshnessSize;
        public float FreshnessGap => freshnessGap;
        public Vector2 DropButtonSize => dropButtonSize;
        public float DropButtonInset => dropButtonInset;
        public Color BackgroundColor => backgroundColor;
        public Color FrameColor => frameColor;
        public Color HoverFrameColor => hoverFrameColor;
        public Color TextColor => textColor;
        public Color FreshnessBackgroundColor => freshnessBackgroundColor;
        public Color FreshnessColor => freshnessColor;

        private void Awake()
        {
            SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out inventory);
            SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out gameController);
        }

        private void OnEnable()
        {
            if (inventory != null) inventory.SelectionChanged += OnMouthSelected;
            container = inventory != null ? inventory.GetContainer() : null;
            if (container != null)
                container.Changed += RequestRefresh;

            layoutNeeded = true;
            RequestRefresh();
            SetVisible(hudVisible);
            SetInteractionEnabled(false);
        }

        private void OnDisable()
        {
            if (inventory != null) inventory.SelectionChanged -= OnMouthSelected;
            if (container != null)
                container.Changed -= RequestRefresh;

            open = false;
            ClearStorage();
            SetInteractionEnabled(false);
            if (gameController != null)
                gameController.RefreshInputState();
        }

        private void LateUpdate()
        {
            if (open && (inventory == null || !inventory.CanUseItems())) Close();
            if (currentDen != null && !currentDen.CanAccessStorage()) Close();
            if (layoutNeeded)
                ApplyLayout();
            if (refreshNeeded)
                Refresh();
        }

        public void Open()
        {
            if (open || !isActiveAndEnabled || inventory == null || gameController == null
                || !gameController.isActiveAndEnabled || gameController.IsPaused || !inventory.CanUseItems())
                return;

            open = true;
            gameController.RefreshInputState();
        }

        public void Close()
        {
            if (!open)
                return;

            open = false;
            ClearStorage();
            SetInteractionEnabled(false);
            if (gameController != null)
                gameController.RefreshInputState();
        }

        public bool IsOpen()
        {
            return open && isActiveAndEnabled;
        }

        public void SetInteractionEnabled(bool enabled)
        {
            canInteract = enabled;
            if (canvasGroup != null)
            {
                canvasGroup.interactable = enabled && hudVisible;
                canvasGroup.blocksRaycasts = enabled && hudVisible;
            }

            if (actionsRoot != null) actionsRoot.SetActive(enabled);
            if (storageRoot != null) storageRoot.SetActive(enabled && currentDen != null);
            RequestRefresh();
        }

        public void SetVisible(bool visible)
        {
            hudVisible = visible;
            if (canvasGroup == null) return;
            canvasGroup.alpha = visible ? 1f : 0f;
            canvasGroup.interactable = canInteract && visible;
            canvasGroup.blocksRaycasts = canInteract && visible;
        }
        public void ShowMessage(string message)
        {
            actionMessage = message;
            messageUntil = Time.unscaledTime + 3f;
            RequestRefresh();
        }

        public void OpenStorage(DenController den)
        {
            if (den == null || !den.CanAccessStorage()) return;
            Open();
            if (!open) return;
            ClearStorage();
            currentDen = den;
            storage = den.GetStorage();
            storage.Changed += RequestRefresh;
            SetInteractionEnabled(true);
        }
        private void ClearStorage()
        {
            if (storage != null) storage.Changed -= RequestRefresh;
            storage = null;
            currentDen = null;
            selectedStorage = false;
        }
        private void OnMouthSelected()
        {
            selectedStorage = false;
            RequestRefresh();
        }
        public void Select(int index, bool inStorage)
        {
            if (!canInteract) return;
            selectedStorage = inStorage;
            if (inStorage) storageSelection = index;
            else inventory.SelectSlot(index);
            RequestRefresh();
        }
        public bool IsSelected(int index, bool inStorage) => inStorage
            ? selectedStorage && storageSelection == index : !selectedStorage && inventory != null && inventory.SelectedSlot == index;
        public bool Eat(int index, bool inStorage) => canInteract && (inStorage
            ? currentDen != null && currentDen.TryEatFromStorage(index) : inventory != null && inventory.TryEat(index));
        public void EatSelected() => Eat(selectedStorage ? storageSelection : inventory.SelectedSlot, selectedStorage);
        public void DropSelected() { if (!selectedStorage && inventory != null) TryDrop(inventory.SelectedSlot); }
        public void TransferOne() => TransferSelected(false);
        public void TransferStack() => TransferSelected(true);
        private void TransferSelected(bool wholeStack)
        {
            if (!canInteract || currentDen == null || inventory == null) return;
            int slot = selectedStorage ? storageSelection : inventory.SelectedSlot;
            ItemContainer source = selectedStorage ? storage : container;
            int quantity = wholeStack ? source.GetSlot(slot).Count : 1;
            if (!currentDen.TryTransfer(inventory, !selectedStorage, slot, quantity))
                ShowMessage("Presun odmietnuty: nedostatok miesta alebo pristupu.");
        }
        public void SlotArrow(int index, bool inStorage)
        {
            Select(index, inStorage);
            if (currentDen != null) TransferOne();
            else if (!inStorage) TryDrop(index);
        }

        public bool TryEat(int slotIndex)
        {
            return canInteract && inventory != null && inventory.TryEat(slotIndex);
        }

        public bool TryDrop(int slotIndex)
        {
            if (!canInteract || inventory == null) return false;
            bool success = inventory.TryDrop(slotIndex, 1);
            if (!success) ShowMessage("Predmet sa neda polozit: prazdny slot alebo chybajuce volne miesto.");
            return success;
        }

        public void Refresh()
        {
            refreshNeeded = false;
            ItemContainer items = inventory != null ? inventory.GetContainer() : null;
            if (totalWeightText != null)
            {
                float weight = inventory != null ? inventory.GetCarriedWeight() : 0f;
                if (weight != displayedWeight)
                {
                    totalWeightText.text = weight.ToString("0.##") + " kg";
                    displayedWeight = weight;
                }
            }

            if (slots == null)
                return;

            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] == null)
                    continue;

                ItemInstance item = null;
                int quantity = 0;
                if (items != null)
                {
                    IReadOnlyList<ItemInstance> slotItems = items.GetSlot(i);
                    quantity = slotItems.Count;
                    if (quantity > 0)
                        item = items.GetOldestFood(i) ?? slotItems[0];
                }

                slots[i].Refresh(item, quantity, canInteract);
            }
            ItemContainer selectedContainer = selectedStorage ? storage : container;
            int selectedIndex = selectedStorage ? storageSelection : (inventory != null ? inventory.SelectedSlot : 0);
            bool occupied = selectedContainer != null && selectedContainer.GetSlot(selectedIndex).Count > 0;
            if (eatSelectedButton != null) eatSelectedButton.interactable = canInteract && occupied && selectedContainer.GetOldestFood(selectedIndex) != null;
            if (dropSelectedButton != null) dropSelectedButton.interactable = canInteract && occupied && !selectedStorage;
            if (transferOneButton != null) transferOneButton.interactable = canInteract && occupied && currentDen != null;
            if (transferStackButton != null) transferStackButton.interactable = canInteract && occupied && currentDen != null;
            if (actionHint != null) actionHint.text = Time.unscaledTime < messageUntil ? actionMessage
                : "1–4: slot papule | klik: vyber | Q: poloz z papule | pravy klik: zjedz | sipka v sklade: presun";
            if (storageRoot != null) storageRoot.SetActive(canInteract && currentDen != null);
            if (storageWeightText != null && storage != null)
                storageWeightText.text = "Sklad - " + storage.GetTotalWeight().ToString("0.##") + " kg";
            if (storageSlots != null)
                for (int i = 0; i < storageSlots.Length; i++)
                {
                    if (storageSlots[i] == null) continue;
                    bool active = storage != null && i < storage.GetCapacity();
                    storageSlots[i].gameObject.SetActive(active);
                    if (!active) continue;
                    ((RectTransform)storageSlots[i].transform).anchoredPosition = new Vector2(
                        (i - (storage.GetCapacity() - 1) * 0.5f) * (slotSize.x + slotSpacing), 0f);
                    var contents = storage.GetSlot(i);
                    storageSlots[i].Refresh(storage.GetOldestFood(i) ?? (contents.Count > 0 ? contents[0] : null), contents.Count, canInteract);
                }
        }

        public void ApplyLayout()
        {
            layoutNeeded = false;
            if (inventoryRoot == null || slots == null)
                return;

            float width = slots.Length * slotSize.x + Mathf.Max(0, slots.Length - 1) * slotSpacing;
            inventoryRoot.anchorMin = new Vector2(0.5f, 0.5f);
            inventoryRoot.anchorMax = inventoryRoot.anchorMin;
            inventoryRoot.pivot = new Vector2(0.5f, 0.5f);
            inventoryRoot.anchoredPosition = positionOffset;
            inventoryRoot.sizeDelta = new Vector2(width, slotSize.y);

            if (totalWeightText != null)
            {
                RectTransform weightRect = totalWeightText.rectTransform;
                weightRect.anchorMin = new Vector2(0.5f, 1f);
                weightRect.anchorMax = weightRect.anchorMin;
                weightRect.pivot = new Vector2(0.5f, 0f);
                weightRect.anchoredPosition = new Vector2(0f, weightGap);
                weightRect.sizeDelta = new Vector2(width, 24f);
                totalWeightText.fontSize = weightFontSize;
                totalWeightText.color = textColor;
            }

            if (storageSlots != null)
                for (int i = 0; i < storageSlots.Length; i++)
                    if (storageSlots[i] != null) storageSlots[i].ApplyLayout(this,
                        (i - (storageSlots.Length - 1) * 0.5f) * (slotSize.x + slotSpacing));

            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] == null)
                    continue;

                float x = (i - (slots.Length - 1) * 0.5f) * (slotSize.x + slotSpacing);
                slots[i].ApplyLayout(this, x);
            }
        }

        public void RequestRefresh()
        {
            refreshNeeded = true;
        }

        private void OnValidate()
        {
            slotSize.x = Mathf.Max(24f, slotSize.x);
            slotSize.y = Mathf.Max(24f, slotSize.y);
            layoutNeeded = true;
            RequestRefresh();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.delayCall -= ApplyEditorLayout;
            UnityEditor.EditorApplication.delayCall += ApplyEditorLayout;
#endif
        }

#if UNITY_EDITOR
        private void ApplyEditorLayout()
        {
            if (this != null && !Application.isPlaying)
                ApplyLayout();
        }
#endif
    }
}
