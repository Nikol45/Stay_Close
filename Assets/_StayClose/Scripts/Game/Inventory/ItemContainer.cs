// spravuje sloty a stohy predmetov bez zavislosti od rozhrania

using System;
using System.Collections.Generic;
using StayClose.Game.Data;
using StayClose.Game.Save;

namespace StayClose.Game.Inventory
{
    public class ItemContainer
    {
        private List<ItemInstance>[] slots;
        public event Action Changed;

        public ItemContainer(int slotCount)
        {
            if (slotCount < 1) throw new ArgumentOutOfRangeException(nameof(slotCount));
            slots = CreateSlots(slotCount);
        }

        private static List<ItemInstance>[] CreateSlots(int count)
        {
            var result = new List<ItemInstance>[count];
            for (int i = 0; i < count; i++) result[i] = new List<ItemInstance>();
            return result;
        }

        public int GetCapacity() => slots.Length;
        public IReadOnlyList<ItemInstance> GetSlot(int index) =>
            index >= 0 && index < slots.Length ? slots[index].AsReadOnly() : (IReadOnlyList<ItemInstance>)Array.Empty<ItemInstance>();

        public List<ItemInstance> GetItems()
        {
            var items = new List<ItemInstance>();
            foreach (var slot in slots) items.AddRange(slot);
            return items;
        }

        public ItemInstance GetOldestFood(int index)
        {
            ItemInstance oldest = null;
            foreach (var item in GetSlot(index))
                if (item.IsFood() && !item.IsSpoiled() &&
                    (oldest == null || item.GetRemainingFreshness() < oldest.GetRemainingFreshness())) oldest = item;
            return oldest;
        }

        public List<ItemInstance> GetSelection(int index, int quantity)
        {
            var selection = new List<ItemInstance>(GetSlot(index));
            if (quantity < 1 || selection.Count < quantity) return null;
            selection.Sort((a, b) => a.GetRemainingFreshness().CompareTo(b.GetRemainingFreshness()));
            return selection.GetRange(0, quantity);
        }

        public bool Contains(ItemInstance item)
        {
            foreach (var slot in slots) if (slot.Contains(item)) return true;
            return false;
        }

        private static int FindAvailableSlot(List<ItemInstance>[] target, ItemData definition)
        {
            int empty = -1;
            for (int i = 0; i < target.Length; i++)
            {
                if (target[i].Count == 0) { if (empty < 0) empty = i; }
                else if (target[i][0].GetDefinition() == definition && target[i].Count < definition.MaxStackSize) return i;
            }
            return empty;
        }

        public bool CanAdd(ItemData definition) => definition != null && FindAvailableSlot(slots, definition) >= 0;

        public bool CanAdd(IReadOnlyList<ItemInstance> items)
        {
            if (items == null || items.Count == 0) return false;
            var simulated = CreateSlots(slots.Length);
            for (int i = 0; i < slots.Length; i++) simulated[i].AddRange(slots[i]);
            var seen = new HashSet<ItemInstance>(GetItems());
            foreach (var item in items)
            {
                if (item == null || item.IsSpoiled() || !seen.Add(item)) return false;
                int index = FindAvailableSlot(simulated, item.GetDefinition());
                if (index < 0) return false;
                simulated[index].Add(item);
            }
            return true;
        }

        public bool TryAdd(ItemInstance item) => TryAddRange(new[] { item });

        public bool TryAddRange(IReadOnlyList<ItemInstance> items)
        {
            if (!CanAdd(items)) return false;
            foreach (var item in items) AddUnchecked(item);
            NotifyChanged();
            return true;
        }

        private void AddUnchecked(ItemInstance item)
        {
            slots[FindAvailableSlot(slots, item.GetDefinition())].Add(item);
            item.Changed += NotifyChanged;
        }

        private void RemoveUnchecked(ItemInstance item)
        {
            foreach (var slot in slots) if (slot.Remove(item)) break;
            item.Changed -= NotifyChanged;
        }

        public bool TryRemove(ItemInstance item)
        {
            if (item == null || !Contains(item)) return false;
            RemoveUnchecked(item);
            NotifyChanged();
            return true;
        }

        public bool TryRemoveRange(IReadOnlyList<ItemInstance> items)
        {
            if (items == null || items.Count == 0) return false;
            var seen = new HashSet<ItemInstance>();
            foreach (var item in items) if (item == null || !seen.Add(item) || !Contains(item)) return false;
            foreach (var item in items) RemoveUnchecked(item);
            NotifyChanged();
            return true;
        }

        public bool TryTransferTo(ItemContainer target, int index, int quantity)
        {
            if (target == null || target == this) return false;
            var items = GetSelection(index, quantity);
            if (!target.CanAdd(items)) return false;
            // Obe strany su overene. Udalosti vysleme az po dokonceni celeho presunu.
            foreach (var item in items) { RemoveUnchecked(item); target.AddUnchecked(item); }
            NotifyChanged();
            target.NotifyChanged();
            return true;
        }

        public bool TryTransferItemsTo(ItemContainer target, IReadOnlyList<ItemInstance> items)
        {
            if (target == null || target == this || !target.CanAdd(items))
                return false;

            foreach (ItemInstance item in items)
            {
                if (!Contains(item))
                    return false;
            }

            foreach (ItemInstance item in items)
            {
                RemoveUnchecked(item);
                target.AddUnchecked(item);
            }
            NotifyChanged();
            target.NotifyChanged();
            return true;
        }

        public bool TryTransferItemsToSlot(ItemContainer target, int index, IReadOnlyList<ItemInstance> pieces)
        {
            if (target == null || index < 0 || index >= target.slots.Length || pieces == null || pieces.Count == 0) return false;
            var destination = target.slots[index];
            ItemData definition = pieces[0]?.GetDefinition();
            if (definition == null || destination.Count + pieces.Count > definition.MaxStackSize
                || (destination.Count > 0 && destination[0].GetDefinition() != definition)) return false;
            var seen = new HashSet<ItemInstance>();
            foreach (var piece in pieces)
                if (piece == null || piece.IsSpoiled() || piece.GetDefinition() != definition
                    || !seen.Add(piece) || !Contains(piece) || destination.Contains(piece)) return false;
            foreach (var piece in pieces)
            {
                RemoveUnchecked(piece);
                destination.Add(piece);
                piece.Changed += target.NotifyChanged;
            }
            NotifyChanged();
            if (target != this) target.NotifyChanged();
            return true;
        }

        public bool SetCapacity(int count)
        {
            if (count < 1) return false;
            for (int i = count; i < slots.Length; i++) if (slots[i].Count != 0) return false;
            if (count == slots.Length) return true;
            var resized = CreateSlots(count);
            for (int i = 0; i < Math.Min(count, slots.Length); i++) resized[i] = slots[i];
            slots = resized;
            NotifyChanged();
            return true;
        }

        public void Clear()
        {
            foreach (var item in GetItems()) item.Changed -= NotifyChanged;
            foreach (var slot in slots) slot.Clear();
            NotifyChanged();
        }

        public float GetTotalWeight()
        {
            float total = 0f;
            foreach (var slot in slots) foreach (var item in slot) total += item.GetDefinition().Weight;
            return total;
        }

        public ContainerSaveData CaptureState()
        {
            var data = new ContainerSaveData { capacity = slots.Length };
            for (int i = 0; i < slots.Length; i++)
            {
                var slot = new SlotSaveData { index = i };
                foreach (var item in slots[i]) slot.items.Add(item.CaptureState());
                data.slots.Add(slot);
            }
            return data;
        }

        public bool TryRestoreState(ContainerSaveData data, Func<string, ItemData> lookup)
        {
            if (data == null || lookup == null) return false;
            var restored = CreateSlots(slots.Length);
            var identities = new HashSet<string>();
            var usedSlots = new HashSet<int>();
            if (data.slots != null && data.slots.Count > 0)
            {
                if (data.capacity != slots.Length) return false;
                foreach (var slot in data.slots)
                {
                    if (slot == null || slot.index < 0 || slot.index >= slots.Length || !usedSlots.Add(slot.index) || slot.items == null) return false;
                    foreach (var saved in slot.items)
                    {
                        ItemInstance item = RestoreItem(saved, lookup, identities);
                        if (item == null) return false;
                        var target = restored[slot.index];
                        if (target.Count >= item.GetDefinition().MaxStackSize ||
                            (target.Count > 0 && target[0].GetDefinition() != item.GetDefinition())) return false;
                        target.Add(item);
                    }
                }
            }
            else
            {
                // Kompatibilita s verziou 1, ktora neukladala indexy slotov.
                if (data.items == null) return false;
                foreach (var saved in data.items)
                {
                    ItemInstance item = RestoreItem(saved, lookup, identities);
                    if (item == null) return false;
                    int index = FindAvailableSlot(restored, item.GetDefinition());
                    if (index < 0) return false;
                    restored[index].Add(item);
                }
            }
            foreach (var item in GetItems()) item.Changed -= NotifyChanged;
            slots = restored;
            foreach (var item in GetItems()) item.Changed += NotifyChanged;
            NotifyChanged();
            return true;
        }

        private static ItemInstance RestoreItem(ItemSaveData saved, Func<string, ItemData> lookup, HashSet<string> identities)
        {
            if (saved == null || string.IsNullOrEmpty(saved.itemId) || float.IsNaN(saved.remainingFreshness) ||
                float.IsInfinity(saved.remainingFreshness) || saved.remainingFreshness < 0f) return null;
            if (!string.IsNullOrEmpty(saved.instanceId) && !identities.Add(saved.instanceId)) return null;
            ItemData definition = lookup(saved.itemId);
            return definition != null ? ItemInstance.FromSaveData(saved, definition) : null;
        }

        private void NotifyChanged() => Changed?.Invoke();
    }
}
