// zobrazuje male sloty inventara a odovzdava akcie hernej logike

using StayClose.Game.Core;
using StayClose.Game.Inventory;
using StayClose.Game.Den;
using UnityEngine;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    public class InventoryPanel : MonoBehaviour
    {
        [Header("Prepojenia")]
        [SerializeField] private RectTransform inventoryRoot;
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private Text totalWeightText;
        [SerializeField] private InventorySlot[] slots;
        [Header("Rozmery a odsadenia")]
        [SerializeField] private Vector2 slotSize = new Vector2(80f, 80f);
        [SerializeField, Min(0f)] private float slotSpacing = 6f;
        [SerializeField] private Vector2 positionOffset = new Vector2(0f, 24f);
        [SerializeField, Min(0.5f)] private float frameWidth = 1f;
        [SerializeField, Min(0f)] private float textInset = 7f;
        [SerializeField, Min(1f)] private float topTextHeight = 18f;
        [SerializeField, Min(1)] private int slotFontSize = 14;
        [SerializeField, Min(1)] private int weightFontSize = 16;
        [SerializeField, Min(0f)] private float weightGap = 6f;
        [SerializeField] private Vector2 freshnessSize = new Vector2(6f, 46f);
        [SerializeField, Min(0f)] private float freshnessGap = 2f;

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
        private DenController currentDen;
        public StayClose.Game.Cub.CubCare Care { get; private set; }
        private InventoryWindow window;
        private ItemContainer storage;
        private readonly ItemContainer cubMealSlot = new ItemContainer(1);
        private bool selectedStorage;
        private int storageSelection;
        private bool open;
        private bool canInteract;
        private bool hudVisible = true;
        public bool IsHUDVisible => hudVisible;
        private bool layoutNeeded;
        private bool refreshNeeded;
        private string actionMessage;
        private float messageUntil;

        public Font UIFont => totalWeightText != null ? totalWeightText.font : null;
        public PlayerInventory PlayerInventory => inventory;
        public ItemContainer Mouth => container;
        public ItemContainer Storage => Care != null ? cubMealSlot : storage;
        public DenController CurrentDen => currentDen;
        public RectTransform DenArea => window.DenArea;
        public RectTransform DenFooter => window.DenFooter;
        public bool SelectedStorage => selectedStorage;
        public int SelectedIndex => selectedStorage ? storageSelection : inventory.SelectedSlot;
        public bool CanInteract => canInteract && open && inventory != null && inventory.CanUseItems()
            && (currentDen == null || currentDen.CanOpenMenu()) && (Care == null || Care.IsInReach());
        public string Message => Time.unscaledTime < messageUntil ? actionMessage : string.Empty;
        public Vector2 SlotSize => slotSize;
        public float FrameWidth => frameWidth;
        public float TextInset => textInset;
        public float TopTextHeight => topTextHeight;
        public int SlotFontSize => slotFontSize;
        public Vector2 FreshnessSize => freshnessSize;
        public float FreshnessGap => freshnessGap;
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
            window = gameObject.AddComponent<InventoryWindow>();
            window.Initialize(this, inventoryRoot.parent, totalWeightText.font);
        }
        private void OnEnable()
        {
            if (inventory != null) inventory.SelectionChanged += OnMouthSelected;
            container = inventory != null ? inventory.GetContainer() : null;
            if (container != null) container.Changed += RequestRefresh;
            layoutNeeded = true;
            RequestRefresh();
            SetInteractionEnabled(false);
        }
        private void OnDisable()
        {
            if (inventory != null) inventory.SelectionChanged -= OnMouthSelected;
            if (container != null) container.Changed -= RequestRefresh;
            open = false;
            ClearStorage();
            SetInteractionEnabled(false);
            if (gameController != null) gameController.RefreshInputState();
        }
        private void LateUpdate()
        {
            // pausing stops time and keeps the open window underneath the pause menu
            if (open && !gameController.IsPaused && !gameController.IsDebugConsoleOpen
                && (inventory == null || !inventory.CanUseItems()
                || (currentDen != null && !currentDen.CanOpenMenu()) || (Care != null && !Care.IsInReach()))) Close();
            if (layoutNeeded) ApplyLayout();
            if (refreshNeeded) Refresh();
        }
        public void Open()
        {
            if (gameController != null && gameController.IsTraversalActive) return;
            if (open || !isActiveAndEnabled || inventory == null || gameController == null
                || !gameController.isActiveAndEnabled || gameController.IsPaused || !inventory.CanUseItems()) return;
            open = true;
            actionMessage = string.Empty;
            gameController.RefreshInputState();
        }
        public void Close()
        {
            if (!open) return;
            open = false;
            Care = null;
            ClearStorage();
            SetInteractionEnabled(false);
            if (gameController != null) gameController.RefreshInputState();
        }
        public bool IsOpen() => open && isActiveAndEnabled;
        public void SetInteractionEnabled(bool value)
        {
            canInteract = value;
            // only the expanded window accepts mouse input
            if (canvasGroup != null)
            {
                canvasGroup.interactable = false;
                canvasGroup.blocksRaycasts = false;
            }
            RequestRefresh();
        }
        public void SetVisible(bool value)
        {
            hudVisible = value;
            RequestRefresh();
        }
        public void ShowMessage(string message)
        {
            actionMessage = message;
            messageUntil = Time.unscaledTime + 3f;
        }
        public void OpenStorage(DenController den)
        {
            if (den == null || !den.CanOpenMenu()) return;
            Open();
            if (!open) return;
            ClearStorage();
            currentDen = den;
            storage = den.GetStorage();
            storage.Changed += RequestRefresh;
            SetInteractionEnabled(true);
        }
        public void OpenCare(StayClose.Game.Cub.CubCare care)
        {
            if (care == null || !care.IsInReach()) return;
            Close();
            Open();
            if (!open) return;
            Care = care;
            SetInteractionEnabled(true);
        }
        public void FeedSelected()
        {
            if (!CanInteract || Care == null) return;
            bool success = Care.TryFeed(selectedStorage ? storage : container, SelectedIndex);
            ShowMessage(success ? string.Empty : Care.Message);
        }
        public void NurseCub()
        {
            if (!CanInteract || Care == null) return;
            var care = Care;
            if (!care.TryNurse()) ShowMessage(care.Message);
        }
        private void ClearStorage()
        {
            if (storage != null) storage.Changed -= RequestRefresh;
            currentDen = null;
            storage = null;
            selectedStorage = false;
        }
        private void OnMouthSelected() { selectedStorage = false; RequestRefresh(); }
        public void Select(int index, bool inStorage)
        {
            if (!CanInteract) return;
            if (inStorage) { selectedStorage = true; storageSelection = index; }
            else inventory.SelectSlot(index);
            RequestRefresh();
        }
        public bool IsSelected(int index, bool inStorage) => inStorage
            ? selectedStorage && storageSelection == index : !selectedStorage && inventory != null && inventory.SelectedSlot == index;
        public bool TransferQuantity(int index, bool fromStorage, int quantity)
        {
            if (!CanInteract || currentDen == null) return false;
            bool success = currentDen.TryTransfer(inventory, !fromStorage, index, quantity);
            ShowMessage(success ? string.Empty : "Predmety sa nezmestia alebo sklad nie je dostupný.");
            return success;
        }
        public bool TransferAll(bool toStorage)
        {
            if (!CanInteract || currentDen == null) return false;
            bool success = currentDen.TryTransferAll(inventory, toStorage);
            ShowMessage(success ? string.Empty : "Nedostatok miesta alebo žiadne predmety na presun.");
            return success;
        }
        public bool TryEat(int index, bool fromStorage = false)
        {
            return CanInteract && (fromStorage ? currentDen != null && currentDen.TryEatFromStorage(index) : inventory.TryEat(index));
        }
        public bool MoveToSlot(bool fromStorage, bool toStorage, int index, System.Collections.Generic.IReadOnlyList<ItemInstance> pieces)
        {
            if (!CanInteract) return false;
            if (Care != null && toStorage)
            {
                if (fromStorage || index != 0 || pieces == null || pieces.Count == 0) return false;
                bool fed = false;
                foreach (var item in pieces)
                {
                    if (!Care.TryFeedItem(container, item)) break;
                    fed = true;
                }
                ShowMessage(fed ? string.Empty : Care.Message);
                return fed;
            }
            bool success = currentDen != null ? currentDen.TryMoveToSlot(inventory, fromStorage, toStorage, pieces, index)
                : !fromStorage && !toStorage && inventory.TryMoveToSlot(pieces, index);
            ShowMessage(success ? string.Empty : "Predmety sa do tohto slotu nezmestia.");
            return success;
        }
        public bool DropToGround(int index, int quantity)
        {
            if (!CanInteract) return false;
            bool success = inventory.TryDrop(index, quantity);
            ShowMessage(success ? string.Empty : "Predmet sa tu nedá položiť na zem.");
            return success;
        }
        public void Refresh()
        {
            refreshNeeded = false;
            if (canvasGroup != null) canvasGroup.alpha = hudVisible && !open ? 1f : 0f;
            if (totalWeightText != null) totalWeightText.text = inventory != null ? inventory.GetCarriedWeight().ToString("0.##") + " kg" : string.Empty;
            if (slots == null) return;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] == null) continue;
                var contents = container != null ? container.GetSlot(i) : System.Array.Empty<ItemInstance>();
                ItemInstance item = container != null ? container.GetOldestFood(i) : null;
                if (item == null && contents.Count > 0) item = contents[0];
                slots[i].Refresh(item, contents.Count);
            }
        }

        public void ApplyLayout()
        {
            layoutNeeded = false;
            if (inventoryRoot == null || slots == null)
                return;

            float width = slots.Length * slotSize.x + Mathf.Max(0, slots.Length - 1) * slotSpacing;
            inventoryRoot.anchorMin = new Vector2(0.5f, 0f);
            inventoryRoot.anchorMax = inventoryRoot.anchorMin;
            inventoryRoot.pivot = new Vector2(0.5f, 0f);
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
