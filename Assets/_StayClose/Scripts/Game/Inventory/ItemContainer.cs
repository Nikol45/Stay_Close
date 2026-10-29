// spravuje sloty a stohy predmetov bez zavislosti od rozhrania

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using StayClose.Game.Data;

namespace StayClose.Game.Inventory
{
    public class ItemContainer
    {
        private readonly List<ItemInstance>[] slots;
        private readonly ReadOnlyCollection<ItemInstance>[] slotViews;

        public event Action Changed;

        public ItemContainer(int slotCount)
        {
            if (slotCount < 1)
                throw new ArgumentOutOfRangeException(nameof(slotCount));

            slots = new List<ItemInstance>[slotCount];
            slotViews = new ReadOnlyCollection<ItemInstance>[slotCount];
            for (int i = 0; i < slotCount; i++)
            {
                slots[i] = new List<ItemInstance>();
                slotViews[i] = slots[i].AsReadOnly();
            }
        }

        public int GetCapacity()
        {
            return slots.Length;
        }

        public IReadOnlyList<ItemInstance> GetSlot(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= slots.Length)
                return Array.Empty<ItemInstance>();

            return slotViews[slotIndex];
        }

        public ItemInstance GetOldestFood(int slotIndex)
        {
            IReadOnlyList<ItemInstance> items = GetSlot(slotIndex);
            ItemInstance oldest = null;
            for (int i = 0; i < items.Count; i++)
            {
                ItemInstance item = items[i];
                if (item.IsFood() && (oldest == null || item.GetRemainingFreshness() < oldest.GetRemainingFreshness()))
                    oldest = item;
            }

            return oldest;
        }

        public bool TryAdd(ItemInstance item)
        {
            if (item == null)
                return false;

            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i].Contains(item))
                    return false;
            }

            int slotIndex = FindAvailableSlot(item.GetDefinition());
            if (slotIndex < 0)
                return false;

            slots[slotIndex].Add(item);
            item.Changed += NotifyChanged;
            NotifyChanged();
            return true;
        }

        public bool TryRemove(ItemInstance item)
        {
            if (item == null)
                return false;

            for (int i = 0; i < slots.Length; i++)
            {
                if (!slots[i].Remove(item))
                    continue;

                item.Changed -= NotifyChanged;
                NotifyChanged();
                return true;
            }

            return false;
        }

        public void Clear()
        {
            for (int i = 0; i < slots.Length; i++)
            {
                foreach (ItemInstance item in slots[i])
                    item.Changed -= NotifyChanged;

                slots[i].Clear();
            }

            NotifyChanged();
        }

        public float GetTotalWeight()
        {
            float weight = 0f;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i].Count > 0)
                    weight += slots[i][0].GetDefinition().Weight * slots[i].Count;
            }

            return weight;
        }

        private int FindAvailableSlot(ItemData definition)
        {
            int emptySlot = -1;
            for (int i = 0; i < slots.Length; i++)
            {
                List<ItemInstance> items = slots[i];
                if (items.Count == 0)
                {
                    if (emptySlot < 0)
                        emptySlot = i;
                }
                else if (items[0].GetDefinition() == definition && items.Count < definition.MaxStackSize)
                {
                    return i;
                }
            }

            return emptySlot;
        }

        private void NotifyChanged()
        {
            Changed?.Invoke();
        }
    }
}
