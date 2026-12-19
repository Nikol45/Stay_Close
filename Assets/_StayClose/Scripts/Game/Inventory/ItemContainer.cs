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
        private IReadOnlyList<ItemInstance>[] slotViews;
        private float? totalWeight;
        public event Action Changed;
        internal int ContentsVersion { get; private set; }

        public ItemContainer(int slotCount)
        {
            if (slotCount < 1) throw new ArgumentOutOfRangeException(nameof(slotCount));
            slots = CreateSlots(slotCount);
            RefreshSlotViews();
        }

        private static List<ItemInstance>[] CreateSlots(int count)
        {
            var result = new List<ItemInstance>[count];
            for (int i = 0; i < count; i++) result[i] = new();
            return result;
        }

        private void RefreshSlotViews() =>
            slotViews = Array.ConvertAll(slots, slot => (IReadOnlyList<ItemInstance>)slot.AsReadOnly());

        public int GetCapacity() => slots.Length;
        public IReadOnlyList<ItemInstance> GetSlot(int index) =>
            index >= 0 && index < slots.Length ? slotViews[index] : Array.Empty<ItemInstance>();

        public List<ItemInstance> GetItems()
        {
            var items = new List<ItemInstance>();
            CopyItemsTo(items);
            return items;
        }

        internal void CopyItemsTo(List<ItemInstance> items)
        {
            items.Clear();
            foreach (var slot in slots) items.AddRange(slot);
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
            var slot = GetSlot(index);
            if (quantity < 1 || quantity > slot.Count) return null;

            var selection = new List<ItemInstance>(slot);
            selection.Sort((first, second) => first.GetRemainingFreshness().CompareTo(second.GetRemainingFreshness()));
            selection.RemoveRange(quantity, selection.Count - quantity);
            return selection;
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
                var slot = target[i];
                if (slot.Count > 0 && slot[0].GetDefinition() == definition && slot.Count < definition.MaxStackSize)
                    return i;
                if (slot.Count == 0 && empty < 0)
                    empty = i;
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

        public bool TryAdd(ItemInstance item)
        {
            if (item == null || item.IsSpoiled() || Contains(item)) return false;
            int index = FindAvailableSlot(slots, item.GetDefinition());
            if (index < 0) return false;

            AddToSlot(slots[index], item);
            NotifyContentsChanged();
            return true;
        }

        public bool TryAddRange(IReadOnlyList<ItemInstance> items)
        {
            if (!CanAdd(items)) return false;
            foreach (var item in items) AddUnchecked(item);
            NotifyContentsChanged();
            return true;
        }

        private void AddUnchecked(ItemInstance item) =>
            AddToSlot(slots[FindAvailableSlot(slots, item.GetDefinition())], item);

        private void AddToSlot(List<ItemInstance> slot, ItemInstance item)
        {
            slot.Add(item);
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
            NotifyContentsChanged();
            return true;
        }

        public bool TryRemoveRange(IReadOnlyList<ItemInstance> items) =>
            items != null && items.Count > 0 && TryRemoveTogether(items, null, Array.Empty<ItemInstance>());

        internal bool TryRemoveTogether(IReadOnlyList<ItemInstance> items, ItemContainer other, IReadOnlyList<ItemInstance> otherItems)
        {
            if (!CanRemoveRange(items)) return false;
            bool usesOtherContainer = otherItems.Count > 0;
            if (usesOtherContainer && (other == null || other == this || !other.CanRemoveRange(otherItems)))
                return false;

            foreach (var item in items) RemoveUnchecked(item);
            foreach (var item in otherItems) other.RemoveUnchecked(item);
            if (usesOtherContainer) other.totalWeight = null;
            if (items.Count > 0) NotifyContentsChanged();
            if (usesOtherContainer) other.NotifyContentsChanged();
            return true;
        }

        private bool CanRemoveRange(IReadOnlyList<ItemInstance> items)
        {
            var seen = new HashSet<ItemInstance>();
            foreach (var item in items) if (item == null || !seen.Add(item) || !Contains(item)) return false;
            return true;
        }

        // Moves up to quantity pieces of one slot, the oldest first, as many as fit into the target.
        public bool TryTransferFitting(ItemContainer target, int index, int quantity, out ItemInstance moved)
        {
            moved = null;
            if (target == null || target == this || index < 0 || index >= slots.Length) return false;
            var pieces = GetSelection(index, Math.Min(quantity, slots[index].Count));
            if (pieces == null) return false;
            while (pieces.Count > 0 && !target.CanAdd(pieces))
                pieces.RemoveAt(pieces.Count - 1);
            if (pieces.Count == 0 || !TryTransferItemsTo(target, pieces)) return false;
            moved = pieces[0];
            return true;
        }

        public bool TryTransferTo(ItemContainer target, int index, int quantity) =>
            target != null && target != this && TryTransferItemsTo(target, GetSelection(index, quantity));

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
            totalWeight = target.totalWeight = null;
            NotifyContentsChanged();
            target.NotifyContentsChanged();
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
                target.AddToSlot(destination, piece);
            }
            totalWeight = target.totalWeight = null;
            NotifyContentsChanged();
            if (target != this) target.NotifyContentsChanged();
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
            RefreshSlotViews();
            NotifyContentsChanged();
            return true;
        }

        public void Clear()
        {
            foreach (var slot in slots)
            {
                foreach (var item in slot) item.Changed -= NotifyChanged;
                slot.Clear();
            }
            NotifyContentsChanged();
        }

        public float GetTotalWeight()
        {
            if (totalWeight.HasValue) return totalWeight.Value;
            float total = 0f;
            foreach (var slot in slots) foreach (var item in slot) total += item.GetDefinition().Weight;
            totalWeight = total;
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
                // kompatibilita s verziou 1, ktora neukladala indexy slotov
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
            RefreshSlotViews();
            foreach (var item in GetItems()) item.Changed += NotifyChanged;
            NotifyContentsChanged();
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

        private void NotifyContentsChanged()
        {
            totalWeight = null;
            ContentsVersion++;
            NotifyChanged();
        }

        private void NotifyChanged() => Changed?.Invoke();
    }
}
