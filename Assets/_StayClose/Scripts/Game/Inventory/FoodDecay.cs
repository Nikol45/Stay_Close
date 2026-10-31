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
        private readonly Dictionary<ItemContainer, float> containers = new Dictionary<ItemContainer, float>();
        private readonly HashSet<WorldItem> worldItems = new HashSet<WorldItem>();
        private readonly HashSet<ItemInstance> updatedItems = new HashSet<ItemInstance>();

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
            if (item != null) worldItems.Add(item);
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
            updating = true;
            updatedItems.Clear();
            try
            {
                foreach (var entry in new List<KeyValuePair<ItemContainer, float>>(containers))
                {
                    foreach (var item in entry.Key.GetItems())
                    {
                        if (updatedItems.Add(item)) item.AdvanceFreshness(elapsed, entry.Value);
                        if (item.IsSpoiled()) entry.Key.TryRemove(item);
                    }
                }
                foreach (var worldItem in new List<WorldItem>(worldItems))
                {
                    if (worldItem == null) { worldItems.Remove(worldItem); continue; }
                    ItemInstance item = worldItem.GetItem();
                    if (item == null) continue;
                    if (updatedItems.Add(item)) item.AdvanceFreshness(elapsed, 1f);
                    if (item.IsSpoiled()) worldItem.RemoveFromWorld();
                }
            }
            finally { updating = false; }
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
            UpdateFreshness();
        }

        public void ResetTimeTracking() => lastElapsedTime = clock != null ? clock.GetElapsedTime() : 0f;
    }
}
