using System;
using System.Collections.Generic;
using System.Globalization;
using StayClose.Game.Core;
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
        private enum Page { Home, Supplies, Sleep }

        [SerializeField] private GameObject root;
        [SerializeField] private GameObject home;
        [SerializeField] private GameObject supplies;
        [SerializeField] private GameObject sleep;

        [Header("Zásoby")]
        [SerializeField] private GameObject[] mouthSlotObjects;
        [SerializeField] private GameObject[] storageSlotObjects;
        [SerializeField] private Text mouthWeight;
        [SerializeField] private Text storageWeight;
        [SerializeField] private Text suppliesMessage;
        [SerializeField] private Image dragPreview;
        [SerializeField] private Text dragCount;

        [Serializable]
        private struct UpgradeRow
        {
            public Image icon;
            public Image[] border;
            public Button contribute;
            public Text arrow;
            public Text complete;
            public Image[] materialIcons;
            public Text[] materialCounts;
            public Text[] materialChecks;
        }

        [SerializeField] private UpgradeRow[] upgradeRows;
        [SerializeField] private Text upgradeHint;
        [SerializeField] private Texture2D upgradeCursor;

        [Header("Spánok")]
        [SerializeField] private Button openSleepButton;
        [SerializeField] private Text sleepTitle;
        [SerializeField] private Text sleepEffects;
        [SerializeField] private Text sleepDevIndicator;
        [SerializeField] private Text sleepDevHint;
        [SerializeField] private Button confirmSleepButton;

        private DenController den;
        private PlayerInventory inventory;
        private DenSupplySlot[] mouthSlots;
        private DenSupplySlot[] storageSlots;
        private Page page;
        private DenSupplySlot dragSource;
        private List<ItemInstance> heldItems;
        private int mouthVersion = -1;
        private int storageVersion = -1;
        private readonly List<RaycastResult> hoverHits = new();
        private PointerEventData hoverPointer;
        private bool usingUpgradeCursor;
        private static readonly Color UpgradeReady = new Color(0.47f, 0.81f, 0.53f);
        private static readonly Color UpgradeBorder = new Color(0.59f, 0.69f, 0.62f, 0.38f);
        private float messageUntil;
        private static readonly CultureInfo Slovak = CultureInfo.GetCultureInfo("sk-SK");

        internal bool IsOpen => root != null && root.activeSelf;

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
            root.SetActive(true);
            Show(Page.Home);
        }

        internal void Close()
        {
            ClearDrag();
            ShowUpgradeHover(-1);
            root.SetActive(false);
        }

        public void Back()
        {
            if (!IsOpen) return;
            if (page == Page.Home) den.GetComponent<DenPanel>().Close();
            else Show(Page.Home);
        }

        public void OpenSupplies()
        {
            if (!IsOpen) return;
            Show(Page.Supplies);
            suppliesMessage.text = string.Empty;
        }

        public void OpenSleep()
        {
            if (IsOpen && den.IsSleepAvailable(true)) Show(Page.Sleep);
        }

        public void ConfirmSleep()
        {
            if (!IsOpen || page != Page.Sleep || !den.IsSleepAvailable(true)) return;
            den.GetComponent<DenPanel>().Close();
            den.TrySleep();
        }

        private bool IsSuppliesOpen => IsOpen && page == Page.Supplies;
        private ItemContainer Container(bool storage) => storage ? den.GetStorage() : inventory.GetContainer();

        internal void QuickStore(DenSupplySlot slot)
        {
            if (!IsSuppliesOpen || dragSource != null || slot.InStorage || Container(false).GetSlot(slot.Index).Count == 0) return;
            suppliesMessage.text = string.Empty;
            if (!den.TryTransferToStorage(inventory, slot.Index))
                ShowSuppliesMessage("Do zásob sa už nezmestí.");
            RefreshSupplies();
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
        }

        internal void Drop(DenSupplySlot slot, DenSupplySlot target)
        {
            if (slot != dragSource) return;
            if (IsSuppliesOpen && target != null && target != slot
                && !den.TryMoveSupply(inventory, slot.InStorage, target.InStorage, target.Index, heldItems))
                ShowSuppliesMessage("Predmety sa do tohto slotu nezmestia.");
            ClearDrag();
            if (IsSuppliesOpen) RefreshSupplies();
        }

        private void ClearDrag()
        {
            dragSource = null;
            heldItems = null;
            dragPreview.gameObject.SetActive(false);
        }

        public void Contribute(int index)
        {
            if (!IsSuppliesOpen || den.Upgrades == null || index < 0 || index >= den.Upgrades.Recipes.Count) return;
            den.Upgrades.TryContribute(den.Upgrades.Recipes[index]);
            RefreshSupplies();
        }

        internal void Refresh()
        {
            if (!IsOpen) return;
            if (page == Page.Supplies)
            {
                if (Time.unscaledTime >= messageUntil && suppliesMessage.text.Length > 0) suppliesMessage.text = string.Empty;
                RefreshSupplies();
                RefreshUpgradeHover();
            }
            if (page == Page.Home || page == Page.Sleep)
            {
                string action = den.CanShelter ? "Ukryť sa pred búrkou" : "Spánok";
                SetLabel(openSleepButton, action);
                openSleepButton.interactable = den.IsSleepAvailable(true);
                if (page == Page.Sleep)
                {
                    sleepTitle.text = action;
                    sleepEffects.text = den.GetSleepSuppliesSummary();
                    sleepDevIndicator.gameObject.SetActive(!den.CanShelter);
                    sleepDevHint.gameObject.SetActive(!den.CanShelter && GetHoverTarget() == sleepDevIndicator.transform);
                    SetLabel(confirmSleepButton, action);
                    confirmSleepButton.interactable = openSleepButton.interactable;
                }
            }
        }

        private void Show(Page next)
        {
            page = next;
            home.SetActive(next == Page.Home);
            supplies.SetActive(next == Page.Supplies);
            sleep.SetActive(next == Page.Sleep);
            if (next != Page.Supplies) ClearDrag();
            if (next != Page.Supplies) ShowUpgradeHover(-1);
            Refresh();

            if (EventSystem.current == null) return;
            GameObject visiblePage = next switch
            {
                Page.Supplies => supplies,
                Page.Sleep => sleep,
                _ => home
            };
            foreach (Button button in visiblePage.GetComponentsInChildren<Button>())
            {
                if (!button.IsInteractable()) continue;
                EventSystem.current.SetSelectedGameObject(button.gameObject);
                return;
            }
            EventSystem.current.SetSelectedGameObject(null);
        }

        internal bool ShowSuppliesMessage(string message)
        {
            if (!IsOpen || page != Page.Supplies) return false;
            suppliesMessage.text = message;
            messageUntil = Time.unscaledTime + 3f;
            return true;
        }

        private void RefreshSupplies()
        {
            ItemContainer mouth = inventory.GetContainer();
            ItemContainer storage = den.GetStorage();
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

            if (mouthVersion == mouth.ContentsVersion && storageVersion == storage.ContentsVersion) return;
            mouthVersion = mouth.ContentsVersion;
            storageVersion = storage.ContentsVersion;
            RefreshUpgrades();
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
                DenUpgradeType.CooledStorage => "Jedlo v zásobách sa kazí štyrikrát pomalšie.",
                _ => recipe.Description
            };
            bool showCursor = recipe != null && upgradeCursor != null;
            if (usingUpgradeCursor == showCursor) return;
            usingUpgradeCursor = showCursor;
            Cursor.SetCursor(showCursor ? upgradeCursor : null, showCursor ? new Vector2(9, 3) : Vector2.zero, CursorMode.Auto);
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

        private static void SetLabel(Button button, string text)
        {
            Text label = button.GetComponentInChildren<Text>(true);
            if (label.text != text) label.text = text;
        }
    }
}
