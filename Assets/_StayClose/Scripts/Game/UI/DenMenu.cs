using System;
using System.Collections.Generic;
using System.Globalization;
using StayClose.Game.Core;
using StayClose.Game.Cub;
using StayClose.Game.Data;
using StayClose.Game.Den;
using StayClose.Game.Inventory;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    public sealed class DenMenu : MonoBehaviour
    {
        // The same storage window can display the older cub's inventory.
        [SerializeField] private GameObject root;
        [SerializeField] private GameObject supplies;

        [Header("Zásoby")]
        [SerializeField, HideInInspector] private GameObject[] mouthSlotObjects;
        [SerializeField, HideInInspector] private GameObject[] storageSlotObjects;
        [SerializeField, HideInInspector] private Text mouthWeight;
        [SerializeField, HideInInspector] private Text storageWeight;
        [SerializeField, HideInInspector] private Text suppliesMessage;
        [SerializeField, HideInInspector] private Image dragPreview;
        [SerializeField, HideInInspector] private RectTransform trash;
        [SerializeField, HideInInspector] private Text dragCount;
        [SerializeField, HideInInspector] private GameObject moveHint;

        [Serializable]
        private struct UpgradeRow
        {
            public Image icon;
            public Image[] border;
            public Button contribute;
            public Text arrow;
            public Image progress;
            public Text complete;
            public Image[] materialIcons;
            public Text[] materialCounts;
            public Text[] materialChecks;
        }

        [SerializeField, HideInInspector] private UpgradeRow[] upgradeRows;
        [SerializeField, HideInInspector] private Text upgradeHint;
        [SerializeField, HideInInspector] private Texture2D upgradeCursor;

        private DenController den;
        private PlayerInventory inventory;
        private DenSupplySlot[] mouthSlots;
        private DenSupplySlot[] storageSlots;
        private DenSupplySlot dragSource;
        private List<ItemInstance> heldItems;
        private int mouthVersion = -1;
        private int storageVersion = -1;
        private int cubVersion = -1;
        private readonly List<RaycastResult> hoverHits = new();
        private PointerEventData hoverPointer;
        private bool usingUpgradeCursor;
        private RectTransform upgradeName;
        private Text upgradeNameText;
        private static readonly Color UpgradeReady = new Color(0.47f, 0.81f, 0.53f);
        private static readonly Color UpgradeBorder = new Color(0.59f, 0.69f, 0.62f, 0.38f);
        private float messageUntil;
        private static readonly CultureInfo Slovak = CultureInfo.GetCultureInfo("sk-SK");
        // without the upgrades column the cub window is narrower, its content moves to the middle
        private const float CubWindowWidth = 640f;
        private const float CubContentShift = 164f;
        private static readonly string[] UpgradeParts =
            { "UpgradesHeading", "SoftBed", "LargerStorage", "CooledStorage", "Divider", "UpgradeHint" };
        private static readonly string[] ShiftedParts = { "Title", "Mouth", "Storage", "Message", "MoveHint" };
        private readonly Dictionary<RectTransform, Vector2> denLayout = new();
        private Vector2 denWindowSize;
        private Text titleText;
        private Text storageHeading;
        private string denTitle;
        private string denStorageHeading;

        internal bool IsOpen => root != null && root.activeSelf;
        internal CubCare Cub { get; private set; }

        internal void Initialize(DenController controller, PlayerInventory playerInventory)
        {
            den = controller;
            inventory = playerInventory;
            mouthSlots = InitializeSlots(mouthSlotObjects, false);
            storageSlots = InitializeSlots(storageSlotObjects, true);
            root.SetActive(false);
        }

        private DenSupplySlot[] InitializeSlots(GameObject[] slotObjects, bool storage)
        {
            var slots = new DenSupplySlot[slotObjects.Length];
            for (int index = 0; index < slots.Length; index++)
            {
                slots[index] = slotObjects[index].GetComponent<DenSupplySlot>();
                slots[index].Initialize(this, index, storage);
            }
            return slots;
        }

        internal void Open()
        {
            if (inventory == null || !den.CanOpenMenu()) return;
            Cub = null;
            ApplyLayout();
            root.SetActive(true);
            supplies.SetActive(true);
            suppliesMessage.text = string.Empty;
            Refresh();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        }

        internal void OpenCub(CubCare cub)
        {
            if (inventory == null || cub == null || !cub.CanOpenInventory()) return;
            Cub = cub;
            ApplyLayout();
            root.SetActive(true);
            supplies.SetActive(true);
            suppliesMessage.text = string.Empty;
            Refresh();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        }

        // hides the upgrades and renames the right side for the cub, the den gets its layout back
        private void ApplyLayout()
        {
            var window = (RectTransform)supplies.transform;
            if (titleText == null)
            {
                denWindowSize = window.sizeDelta;
                foreach (string part in ShiftedParts)
                    if (window.Find(part) is RectTransform rect) denLayout[rect] = rect.anchoredPosition;
                foreach (string part in new[] { "Close", "BackArrow" })
                    if (window.Find(part) is RectTransform rect) denLayout[rect] = rect.anchoredPosition;
                titleText = window.Find("Title")?.GetComponent<Text>();
                storageHeading = window.Find("Storage/Heading")?.GetComponent<Text>();
                denTitle = titleText != null ? titleText.text : string.Empty;
                denStorageHeading = storageHeading != null ? storageHeading.text : string.Empty;
            }

            bool cub = Cub != null;
            mouthVersion = storageVersion = cubVersion = -1;
            moveHint.SetActive(GameSettings.ShowControlHints);
            window.sizeDelta = cub ? new Vector2(CubWindowWidth, denWindowSize.y) : denWindowSize;
            foreach (var pair in denLayout)
            {
                Vector2 position = pair.Value;
                if (cub && (pair.Key.name == "Close" || pair.Key.name == "BackArrow"))
                    position.x = Mathf.Sign(position.x) * (CubWindowWidth * 0.5f - (denWindowSize.x * 0.5f - Mathf.Abs(position.x)));
                else if (cub)
                    position.x += CubContentShift;
                pair.Key.anchoredPosition = position;
            }
            foreach (string part in UpgradeParts)
                window.Find(part)?.gameObject.SetActive(!cub);
            if (titleText != null) titleText.text = cub ? "Mláďa" : denTitle;
            if (storageHeading != null) storageHeading.text = cub ? "Papuľa mláďaťa" : denStorageHeading;
        }

        internal void Close()
        {
            ClearDrag();
            ShowUpgradeHover(-1);
            root.SetActive(false);
        }

        public void CloseDen() => den.GetComponent<DenPanel>().Close();

        public void Back()
        {
            if (IsOpen) CloseDen();
        }

        private bool IsSuppliesOpen => IsOpen;
        private ItemContainer Container(bool storage) =>
            storage ? (Cub != null ? Cub.Inventory : den.GetStorage()) : inventory.GetContainer();

        // one piece or the whole stack goes to the other side
        internal void QuickMove(DenSupplySlot slot, bool wholeStack)
        {
            int count = Container(slot.InStorage).GetSlot(slot.Index).Count;
            if (!IsSuppliesOpen || dragSource != null || count == 0) return;
            suppliesMessage.text = string.Empty;
            int quantity = wholeStack ? count : 1;
            bool moved;
            if (Cub == null) moved = den.TryQuickMove(inventory, slot.InStorage, slot.Index, quantity);
            else
            {
                den.UpdateFreshness();
                moved = Container(slot.InStorage).TryTransferFitting(Container(!slot.InStorage), slot.Index, quantity, out ItemInstance given);
                if (moved && !slot.InStorage) Cub.ReceiveItemFromPlayer(given);
            }
            if (!moved)
                ShowSuppliesMessage(slot.InStorage ? "Do papule sa už nezmestí."
                    : Cub != null ? "Mláďa už viac neunesie." : "Do zásob sa už nezmestí.");
            RefreshSupplies();
        }

        private bool MoveSupply(bool fromStorage, bool toStorage, int targetSlot, IReadOnlyList<ItemInstance> pieces)
        {
            if (Cub == null) return den.TryMoveSupply(inventory, fromStorage, toStorage, targetSlot, pieces);
            den.UpdateFreshness();
            if (!Container(fromStorage).TryTransferItemsToSlot(Container(toStorage), targetSlot, pieces)) return false;
            if (toStorage && !fromStorage) Cub.ReceiveItemFromPlayer(pieces[0]);
            return true;
        }

        internal void BeginDrag(DenSupplySlot slot, Vector2 position)
        {
            if (!IsSuppliesOpen || dragSource != null) return;
            var source = Container(slot.InStorage);
            heldItems = source.GetSelection(slot.Index, source.GetSlot(slot.Index).Count);
            if (heldItems == null) return;
            suppliesMessage.text = string.Empty;
            dragSource = slot;
            dragPreview.sprite = heldItems[0].GetDefinition().Icon;
            dragCount.text = heldItems.Count.ToString();
            dragPreview.gameObject.SetActive(true);
            MoveDrag(slot, position);
        }

        internal void MoveDrag(DenSupplySlot slot, Vector2 position)
        {
            if (dragSource != slot) return;
            var parent = (RectTransform)dragPreview.transform.parent;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, position, null, out Vector2 point);
            dragPreview.rectTransform.anchoredPosition = point;
            UIFactory.SetTrashState(trash, true, IsOverTrash(position));
        }

        private bool IsOverTrash(Vector2 position) =>
            trash != null && trash.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(trash, position, null);

        // dropping the dragged pieces on the bin throws them away
        internal bool TryDiscard(DenSupplySlot slot, Vector2 position)
        {
            if (slot != dragSource || !IsSuppliesOpen || !IsOverTrash(position)) return false;
            den.UpdateFreshness();
            bool removed = Container(slot.InStorage).TryRemoveRange(new List<ItemInstance>(heldItems));
            if (!removed) ShowSuppliesMessage("Predmety sa nedajú vyhodiť.");
            else StayClose.Game.Presentation.InterfaceAudio.PlayInventoryMove();
            ClearDrag();
            RefreshSupplies();
            return true;
        }

        internal bool IsDragging => dragSource != null;

        internal void PlaceOne(DenSupplySlot target)
        {
            if (!IsSuppliesOpen || !IsDragging || target == dragSource) return;
            if (!MoveSupply(dragSource.InStorage, target.InStorage, target.Index, new[] { heldItems[0] }))
            {
                ShowSuppliesMessage("Predmety sa do tohto slotu nezmestia.");
                return;
            }

            heldItems.RemoveAt(0);
            if (heldItems.Count == 0) ClearDrag();
            RefreshSupplies();
        }

        internal void Drop(DenSupplySlot slot, DenSupplySlot target)
        {
            if (slot != dragSource) return;
            if (IsSuppliesOpen && target != null && target != slot
                && !MoveSupply(slot.InStorage, target.InStorage, target.Index, heldItems))
                ShowSuppliesMessage("Predmety sa do tohto slotu nezmestia.");
            ClearDrag();
            if (IsSuppliesOpen) RefreshSupplies();
        }

        private void ClearDrag()
        {
            UIFactory.SetTrashState(trash, false, false);
            dragSource = null;
            heldItems = null;
            dragPreview.gameObject.SetActive(false);
        }

        public void Contribute(int index)
        {
            if (!IsSuppliesOpen || Cub != null || den.Upgrades == null || index < 0 || index >= den.Upgrades.Recipes.Count) return;
            den.Upgrades.TryContribute(den.Upgrades.Recipes[index]);
            RefreshSupplies();
        }

        internal void Refresh()
        {
            if (!IsOpen) return;
            if (Time.unscaledTime >= messageUntil && suppliesMessage.text.Length > 0) suppliesMessage.text = string.Empty;
            RefreshSupplies();
            if (Cub != null) return;
            RefreshUpgradeHover();
            BlinkReadyUpgrades();
        }

        internal bool ShowSuppliesMessage(string message)
        {
            if (!IsOpen) return false;
            suppliesMessage.text = message;
            messageUntil = Time.unscaledTime + 3f;
            return true;
        }

        private void RefreshSupplies()
        {
            ItemContainer mouth = inventory.GetContainer();
            ItemContainer storage = Container(true);
            mouthWeight.text = $"{Weight(mouth.GetTotalWeight())} / {Weight(inventory.CarryingCapacityKg)} kg";
            storageWeight.text = $"{Weight(storage.GetTotalWeight())} kg";
            for (int i = 0; i < mouthSlots.Length; i++) mouthSlots[i].Refresh(mouth);
            for (int i = 0; i < storageSlots.Length; i++) storageSlots[i].Refresh(storage);

            if (dragSource != null)
            {
                ItemContainer source = Container(dragSource.InStorage);
                heldItems.RemoveAll(item => item.IsSpoiled() || !source.Contains(item));
                if (heldItems.Count == 0) ClearDrag();
                else dragCount.text = heldItems.Count.ToString();
            }

            int currentCubVersion = den.CubInventory?.ContentsVersion ?? 0;
            if (mouthVersion == mouth.ContentsVersion && storageVersion == storage.ContentsVersion
                && cubVersion == currentCubVersion) return;
            mouthVersion = mouth.ContentsVersion;
            storageVersion = storage.ContentsVersion;
            cubVersion = currentCubVersion;
            // the cub window has no upgrades, refreshing them would show their rows again
            if (Cub == null) RefreshUpgrades();
        }

        internal static string Weight(float value) => value.ToString("0.##", Slovak);

        private void RefreshUpgradeHover()
        {
            Transform target = dragSource == null ? GetHoverTarget() : null;
            for (int i = 0; target != null && i < upgradeRows.Length; i++)
                if (target.IsChildOf(upgradeRows[i].icon.transform.parent))
                {
                    ShowUpgradeHover(i);
                    return;
                }
            ShowUpgradeHover(-1);
        }

        private Transform GetHoverTarget()
        {
            var events = EventSystem.current;
            if (events == null || !GameInput.TryReadPointerPosition(out Vector2 position)) return null;
            hoverPointer ??= new PointerEventData(events);
            hoverPointer.position = position;
            hoverHits.Clear();
            events.RaycastAll(hoverPointer, hoverHits);
            return hoverHits.Count > 0 ? hoverHits[0].gameObject.transform : null;
        }

        private void ShowUpgradeHover(int index)
        {
            var recipes = den?.Upgrades?.Recipes;
            UpgradeData recipe = recipes != null && index >= 0 && index < recipes.Count ? recipes[index] : null;
            upgradeHint.text = recipe == null ? string.Empty : recipe.DenUpgrade switch
            {
                DenUpgradeType.SoftBed => "Matka si spánkom obnoví dvakrát viac zdravia.",
                DenUpgradeType.LargerStorage => "Rozšíri zásoby zo 4 na 8 slotov.",
                DenUpgradeType.CooledStorage => "Jedlo v zásobách vydrží dvakrát dlhšie a ostane aj po spánku.",
                _ => recipe.Description
            };
            ShowUpgradeName(recipe, index);
            bool showCursor = recipe != null && upgradeCursor != null;
            if (usingUpgradeCursor == showCursor) return;
            usingUpgradeCursor = showCursor;
            Cursor.SetCursor(showCursor ? upgradeCursor : null, showCursor ? new Vector2(9, 3) : Vector2.zero, CursorMode.Auto);
        }

        // a small popover with the upgrade's name above its icon, so the player knows which one the quest wants
        private void ShowUpgradeName(UpgradeData recipe, int index)
        {
            if (recipe == null)
            {
                if (upgradeName != null) upgradeName.gameObject.SetActive(false);
                return;
            }

            if (upgradeName == null)
            {
                upgradeName = UIFactory.Box("UpgradeName", supplies.transform, Vector2.zero, Vector2.zero, UIFactory.WindowColor, false);
                upgradeName.pivot = new Vector2(0.5f, 0f);
                UIFactory.Border(upgradeName, UIFactory.MutedTextColor, 1f);
                upgradeNameText = UIFactory.Label(upgradeName, upgradeHint.font, string.Empty, Vector2.zero, Vector2.zero, 17,
                    TextAnchor.MiddleCenter, FontStyle.Bold);
                upgradeNameText.horizontalOverflow = HorizontalWrapMode.Overflow;
            }

            if (upgradeNameText.text != recipe.DisplayName)
            {
                upgradeNameText.text = recipe.DisplayName;
                var size = new Vector2(Mathf.Ceil(upgradeNameText.preferredWidth) + 20f, 30f);
                upgradeName.sizeDelta = upgradeNameText.rectTransform.sizeDelta = size;
            }
            RectTransform icon = upgradeRows[index].icon.rectTransform;
            upgradeName.position = icon.TransformPoint(new Vector3(icon.rect.center.x, icon.rect.yMax + 6f, 0f));
            upgradeName.SetAsLastSibling();
            upgradeName.gameObject.SetActive(true);
        }

        private void OnDisable()
        {
            if (usingUpgradeCursor) Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
            usingUpgradeCursor = false;
        }

        private void RefreshUpgrades()
        {
            DenUpgrades denUpgrades = den.Upgrades;
            if (denUpgrades == null) return;
            for (int index = 0; index < upgradeRows.Length; index++)
            {
                UpgradeRow row = upgradeRows[index];
                UpgradeData recipe = index < denUpgrades.Recipes.Count ? denUpgrades.Recipes[index] : null;
                row.icon.transform.parent.gameObject.SetActive(recipe != null);
                if (recipe == null) continue;

                bool built = denUpgrades.IsBuilt(recipe.DenUpgrade);
                bool ready = !built && denUpgrades.CanContribute(recipe);
                row.arrow.transform.parent.gameObject.SetActive(ready);
                row.contribute.interactable = ready;
                row.arrow.color = UpgradeReady;
                row.complete.gameObject.SetActive(built);
                foreach (Image edge in row.border) edge.color = built ? UpgradeReady : UpgradeBorder;

                float progress = built ? 1f : GetUpgradeProgress(denUpgrades, recipe);
                row.progress.rectTransform.anchorMax = new Vector2(progress, 1f);

                int materialIndex = 0;
                if (!built)
                    foreach (var requirement in DenUpgrades.GetRequiredMaterials(recipe))
                    {
                        if (requirement.Key == null || materialIndex == row.materialIcons.Length) break;
                        Image icon = row.materialIcons[materialIndex];
                        icon.transform.parent.gameObject.SetActive(true);
                        icon.sprite = requirement.Key.Icon;
                        int contributed = denUpgrades.GetContributed(recipe.DenUpgrade, requirement.Key);
                        bool complete = contributed >= requirement.Value;
                        icon.color = complete ? new Color(0.53f, 0.53f, 0.53f) : Color.white;
                        row.materialChecks[materialIndex].gameObject.SetActive(complete);
                        row.materialCounts[materialIndex].text = $"{contributed}/{requirement.Value}";
                        materialIndex++;
                    }
                for (; materialIndex < row.materialIcons.Length; materialIndex++)
                    row.materialIcons[materialIndex].transform.parent.gameObject.SetActive(false);
            }
        }

        private static float GetUpgradeProgress(DenUpgrades denUpgrades, UpgradeData recipe)
        {
            long contributed = 0;
            long required = 0;
            foreach (var requirement in DenUpgrades.GetRequiredMaterials(recipe))
            {
                contributed += Math.Min(requirement.Value, denUpgrades.GetContributed(recipe.DenUpgrade, requirement.Key));
                required += requirement.Value;
            }
            return required > 0 ? (float)contributed / required : 0f;
        }

        private void BlinkReadyUpgrades()
        {
            DenUpgrades denUpgrades = den.Upgrades;
            if (denUpgrades == null) return;
            for (int i = 0; i < upgradeRows.Length && i < denUpgrades.Recipes.Count; i++)
            {
                bool complete = denUpgrades.HasMaterialsFor(denUpgrades.Recipes[i].DenUpgrade);
                Color color = UpgradeReady;
                if (complete) color.a = Mathf.Lerp(0.1f, 1f, Mathf.PingPong(Time.unscaledTime * 2.5f, 1f));
                upgradeRows[i].arrow.color = color;
            }
        }
    }
}
