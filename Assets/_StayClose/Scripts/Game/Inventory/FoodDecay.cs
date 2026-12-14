// aktualizuje čerstvosť a kazenie potravy

using System.Collections.Generic;
using StayClose.Game.Core;
using UnityEngine;

namespace StayClose.Game.Inventory
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(GameClock))]
    [DefaultExecutionOrder(-90)]
    public class FoodDecay : MonoBehaviour
    {
        private GameClock clock;
        private float lastElapsedTime;
        private bool updating;
        private bool restoring;
        private readonly Dictionary<ItemContainer, float> containers = new();
        private readonly HashSet<WorldItem> worldItems = new();
        private readonly HashSet<ItemInstance> updatedItems = new();
        private readonly List<KeyValuePair<ItemContainer, float>> containerSnapshot = new();
        private readonly List<WorldItem> worldSnapshot = new();
        private readonly List<ItemInstance> itemSnapshot = new();
        private bool needsCleanup;

        private void Awake()
        {
            clock = GetComponent<GameClock>();
            ResetTimeTracking();
        }

        private void Update() => UpdateFreshness();

        public void RegisterContainer(ItemContainer container, float decayRate)
        {
            if (container == null) return;
            UpdateFreshness();
            needsCleanup |= !containers.ContainsKey(container);
            containers[container] = Mathf.Max(0f, decayRate);
        }

        public void UnregisterContainer(ItemContainer container)
        {
            if (container == null) return;
            UpdateFreshness();
            containers.Remove(container);
        }

        public void SetContainerDecayRate(ItemContainer container, float decayRate) => RegisterContainer(container, decayRate);

        public void RegisterWorldItem(WorldItem item)
        {
            UpdateFreshness();
            if (item != null)
                needsCleanup |= worldItems.Add(item);
        }

        public void UnregisterWorldItem(WorldItem item)
        {
            UpdateFreshness();
            worldItems.Remove(item);
        }

        public void UpdateFreshness()
        {
            if (clock == null || updating || restoring) return;
            float now = clock.GetElapsedTime();
            float elapsed = Mathf.Max(0f, now - lastElapsedTime);
            lastElapsedTime = now;
            if (elapsed <= 0f && !needsCleanup) return;
            needsCleanup = false;
            updating = true;
            updatedItems.Clear();
            try
            {
                // keep a snapshot because spoiling items can change the registered collections
                containerSnapshot.AddRange(containers);
                foreach (var entry in containerSnapshot)
                {
                    entry.Key.CopyItemsTo(itemSnapshot);
                    foreach (var item in itemSnapshot)
                    {
                        if (updatedItems.Add(item)) item.AdvanceFreshness(elapsed, entry.Value);
                        if (item.IsSpoiled()) entry.Key.TryRemove(item);
                    }
                }
                worldSnapshot.AddRange(worldItems);
                foreach (var worldItem in worldSnapshot)
                {
                    if (worldItem == null) { worldItems.Remove(worldItem); continue; }
                    ItemInstance item = worldItem.GetItem();
                    if (item == null) continue;
                    if (updatedItems.Add(item)) item.AdvanceFreshness(elapsed, 1f);
                    if (item.IsSpoiled()) worldItem.RemoveFromWorld();
                }
            }
            finally
            {
                containerSnapshot.Clear();
                itemSnapshot.Clear();
                worldSnapshot.Clear();
                updatedItems.Clear();
                updating = false;
            }
        }

        public void BeginRestore()
        {
            UpdateFreshness();
            restoring = true;
        }

        public void EndRestore()
        {
            ResetTimeTracking();
            restoring = false;
            needsCleanup = true;
            UpdateFreshness();
        }

        public void ResetTimeTracking() => lastElapsedTime = clock != null ? clock.GetElapsedTime() : 0f;
    }
}
