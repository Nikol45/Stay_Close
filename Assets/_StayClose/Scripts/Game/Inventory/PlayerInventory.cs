// spravuje predmety a nesenu hmotnost hraca

using System;
using StayClose.Game.Core;
using StayClose.Game.Interaction;
using StayClose.Game.Data;
using StayClose.Game.Player;
using StayClose.Game.Presentation;
using StayClose.Game.Save;
using StayClose.Game.World;
using UnityEngine;

namespace StayClose.Game.Inventory
{
    [DisallowMultipleComponent]
    public class PlayerInventory : MonoBehaviour
    {
        [SerializeField] private GameConfig gameConfig;
        [SerializeField] private ItemData[] startingItems = Array.Empty<ItemData>();
        [Tooltip("Prirastok nasobku spotreby staminy za 1 kg, pre sprint, skok aj lov.")]
        [SerializeField, Min(0f)] private float staminaCostPerKg = 0.15f;
        [SerializeField, Min(1f)] private float maximumStaminaCostMultiplier = 3f;
        [Tooltip("Makka nosnost. Prebytocny naklad sa da niest, ale znizuje maximum staminy.")]
        [SerializeField, Min(0.01f)] private float carryingCapacityKg = 2f;
        [SerializeField, Min(0)] private int selectedSlot;

        private ItemContainer container;
        private PlayerHunt hunt;
        private float slotScroll;
        private PlayerStats stats;
        private PlayerController movement;
        private ActorAnimation animationState;
        private GameInput input;
        private GameController controller;
        private WorldController world;
        private FoodDecay decay;
        public int SelectedSlot => selectedSlot;
        public event Action SelectionChanged;
        public event Action HuntLootCollected;
        public GameConfig Config => gameConfig;

        private PlayerInteraction interaction;

        private void Awake()
        {
            interaction = GetComponent<PlayerInteraction>();
            hunt = GetComponent<PlayerHunt>();
            stats = GetComponent<PlayerStats>();
            movement = GetComponent<PlayerController>();
            animationState = GetComponent<ActorAnimation>();
            if (GetContainer() == null) Debug.LogError("Inventar nema priradeny GameConfig.", this);
        }

        private void Start()
        {
            SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out decay, false);
            SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out world, false);
            SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out input, false);
            SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out controller, false);
            if (decay != null) decay.RegisterContainer(GetContainer(), 1f);
        }

        private void Update()
        {
            if (!CanUseItems() || GetContainer() == null || input == null || !(input.GameplayEnabled || (controller != null && controller.CanUseInventoryShortcuts))) return;
            for (int i = 0; i < GetContainer().GetCapacity(); i++)
                if (GameInput.WasSlotPressed(i)) SelectSlot(i);
        }

        private void LateUpdate()
        {
            if (GameInput.WasDropPressed() && input != null && (input.GameplayEnabled || (controller != null && controller.CanUseInventoryShortcuts)))
                TryDrop(selectedSlot, 1);

            // give hunting priority even on the frame the button is released
            if (!CanUseItems() || container == null || input == null || !input.GameplayEnabled
                || (hunt != null && hunt.UsesPounceScroll))
            {
                slotScroll = 0f;
                return;
            }
            slotScroll += GameInput.ReadInventoryScroll() * 10f;
            int steps = (int)slotScroll;
            slotScroll -= steps;
            int direction = steps > 0 ? -1 : 1;
            for (int step = 0; step < Mathf.Min(Mathf.Abs(steps), container.GetCapacity()); step++)
                SelectNextSlot(direction);
            if (GameInput.WasEatPressed() && (interaction == null || !interaction.ReservesEatShortcut())) TryEat(selectedSlot);
        }

        private void SelectNextSlot(int direction)
        {
            int capacity = container.GetCapacity();
            int index = (selectedSlot + direction + capacity) % capacity;
            SelectSlot(index);
        }

        private void OnDestroy()
        {
            if (decay != null) decay.UnregisterContainer(container);
        }

        public ItemContainer GetContainer()
        {
            if (container != null || gameConfig == null) return container;
            container = new ItemContainer(gameConfig.InventorySlotCount);
            foreach (ItemData item in startingItems)
                if (item != null && !container.TryAdd(new ItemInstance(item))) Debug.LogWarning("Pociatocny predmet sa nezmestil do inventara.", this);
            return container;
        }

        public void SelectSlot(int index)
        {
            if (GetContainer() == null || index < 0 || index >= container.GetCapacity()) return;
            selectedSlot = index;
            SelectionChanged?.Invoke();
        }

        private bool CanReceiveItems() => isActiveAndEnabled && Time.timeScale > 0f && stats != null && stats.IsAlive();

        public bool CanUseItems() => CanReceiveItems()
            && (movement == null || (!movement.IsMovementLocked && !movement.IsPouncing()))
            && (animationState == null || !animationState.IsBusy);

        public float GetCarriedWeight() => GetContainer()?.GetTotalWeight() ?? 0f;
        public float CarryingCapacityKg => Mathf.Max(0.01f, carryingCapacityKg);
        public float GetStaminaCapacityMultiplier() => Mathf.Min(1f, CarryingCapacityKg / Mathf.Max(CarryingCapacityKg, GetCarriedWeight()));
        public float GetStaminaCostMultiplier() => Mathf.Min(Mathf.Max(1f, maximumStaminaCostMultiplier),
            1f + Mathf.Max(0f, GetCarriedWeight() - CarryingCapacityKg) * Mathf.Max(0f, staminaCostPerKg));

        internal bool TryPickupHuntLoot(ItemInstance item)
        {
            if (!CanReceiveItems()) return false;
            if (decay != null) decay.UpdateFreshness();
            if (GetContainer()?.TryAdd(item) != true) return false;
            HuntLootCollected?.Invoke();
            return true;
        }

        public bool TryPickup(WorldItem worldItem)
        {
            if (!CanUseItems() || GetContainer() == null) return false;
            if (decay != null) decay.UpdateFreshness();
            if (worldItem == null || !worldItem.isActiveAndEnabled) return false;
            ItemInstance item = worldItem.GetItem();
            if (item == null || item.IsSpoiled() || !container.TryAdd(item)) return false;
            worldItem.RemoveFromWorld();
            return true;
        }

        public bool TryEat(int slotIndex)
        {
            if (!CanUseItems() || GetContainer() == null) return false;
            if (decay != null) decay.UpdateFreshness();
            ItemInstance item = container.GetOldestFood(slotIndex);
            if (item == null || !container.TryRemove(item)) return false;
            stats.ApplyFood(item.GetDefinition());
            return true;
        }

        public bool TryDrop(int slotIndex, int quantity)
        {
            if (!CanUseItems() || GetContainer() == null || world == null) return false;
            if (decay != null) decay.UpdateFreshness();
            return world.TryDrop(container, slotIndex, quantity, transform);
        }

        public bool TryMoveToSlot(System.Collections.Generic.IReadOnlyList<ItemInstance> pieces, int index)
        {
            if (!CanUseItems()) return false;
            if (decay != null) decay.UpdateFreshness();
            ItemContainer source = GetContainer();
            return source != null && source.TryTransferItemsToSlot(source, index, pieces);
        }

        public ContainerSaveData CaptureState() => GetContainer().CaptureState();
        public bool TryRestoreState(ContainerSaveData data)
        {
            if (GetContainer() == null || !container.TryRestoreState(data, gameConfig.FindItem))
                return false;

            SelectionChanged?.Invoke();
            return true;
        }
        public void RestoreState(ContainerSaveData data)
        {
            if (!TryRestoreState(data)) Debug.LogError("Inventar sa nepodarilo obnovit; povodny obsah bol zachovany.", this);
        }
    }
}
