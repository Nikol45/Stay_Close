// zobrazuje male sloty inventara a odovzdava akcie hernej logike

using StayClose.Game.Core;
using StayClose.Game.Inventory;
using System.Collections.Generic;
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
        private InventoryWindow window;
        private bool open;
        private bool canInteract;
        private bool hudVisible = true;
        public bool IsHUDVisible => hudVisible;
        private bool layoutNeeded;
        private bool refreshNeeded;
        private string actionMessage;
        private float messageUntil;
        // 0 is the small resting bar, 1 the full size shown after a scroll or a pickup
        private const float CollapsedScale = 0.5f;
        private const float CollapsedDrop = 16f;
        private const float BarResizeSpeed = 5f;
        private float barSize;

        public Font UIFont => totalWeightText != null ? totalWeightText.font : null;
        public PlayerInventory PlayerInventory => inventory;
        public ItemContainer Mouth => container;
        public bool CanInteract => canInteract && open && inventory != null && inventory.CanUseItems();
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
            if (inventory != null) inventory.SelectionChanged += RequestRefresh;
            container = inventory != null ? inventory.GetContainer() : null;
            if (container != null) container.Changed += RequestRefresh;
            layoutNeeded = true;
            RequestRefresh();
            SetInteractionEnabled(false);
        }
        private void OnDisable()
        {
            if (inventory != null) inventory.SelectionChanged -= RequestRefresh;
            if (container != null) container.Changed -= RequestRefresh;
            open = false;
            SetInteractionEnabled(false);
            if (gameController != null) gameController.RefreshInputState();
        }
        private void LateUpdate()
        {
            // pausing stops time and keeps the open window underneath the pause menu
            if (open && !gameController.IsPaused && !gameController.IsDebugConsoleOpen
                && (inventory == null || !inventory.CanUseItems())) Close();
            if (layoutNeeded) ApplyLayout();
            if (refreshNeeded) Refresh();
            UpdateBarSize();
        }

        private void UpdateBarSize()
        {
            if (inventoryRoot == null) return;
            float target = inventory != null && inventory.IsBarExpanded ? 1f : 0f;
            barSize = Mathf.MoveTowards(barSize, target, Time.unscaledDeltaTime * BarResizeSpeed);
            float eased = Mathf.SmoothStep(0f, 1f, barSize);
            inventoryRoot.localScale = Vector3.one * Mathf.Lerp(CollapsedScale, 1f, eased);
            inventoryRoot.anchoredPosition = positionOffset + Vector2.down * Mathf.Lerp(CollapsedDrop, 0f, eased);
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
        public void Select(int index)
        {
            if (CanInteract) inventory.SelectSlot(index);
        }

        public bool IsSelected(int index) => inventory != null && inventory.SelectedSlot == index;

        public bool TryEat(int index)
        {
            if (!CanInteract) return false;
            bool eaten = inventory.TryEat(index);
            if (!eaten && inventory.IsTooFullToEat) ShowMessage("Nie si hladná.");
            return eaten;
        }

        public bool MoveToSlot(int index, IReadOnlyList<ItemInstance> pieces)
        {
            if (!CanInteract) return false;
            bool success = inventory.TryMoveToSlot(pieces, index);
            ShowMessage(success ? string.Empty : "Predmety sa do tohto slotu nezmestia.");
            return success;
        }

        // dragging onto the bin throws the pieces away for good
        public bool Discard(IReadOnlyList<ItemInstance> pieces)
        {
            if (!CanInteract || container == null) return false;
            bool success = container.TryRemoveRange(pieces);
            ShowMessage(success ? string.Empty : "Predmety sa nedajú vyhodiť.");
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
            // the small bar stays hidden while the fox carries nothing
            bool carriesSomething = container != null && container.GetItems().Count > 0;
            if (canvasGroup != null) canvasGroup.alpha = hudVisible && !open && carriesSomething ? 1f : 0f;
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
