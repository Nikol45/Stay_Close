// spravuje predmety a nesenu hmotnost hraca

using System;
using StayClose.Game.Data;
using StayClose.Game.Save;
using UnityEngine;

namespace StayClose.Game.Inventory
{
    public class PlayerInventory : MonoBehaviour
    {
        [SerializeField] private GameConfig gameConfig;
        [SerializeField] private ItemData[] startingItems = Array.Empty<ItemData>();

        private ItemContainer container;

        private void Awake()
        {
            if (GetContainer() == null)
                Debug.LogError("Inventar nema priradeny GameConfig.", this);
        }

        public ItemContainer GetContainer()
        {
            if (container != null || gameConfig == null)
                return container;

            container = new ItemContainer(gameConfig.InventorySlotCount);
            for (int i = 0; i < startingItems.Length; i++)
            {
                if (startingItems[i] == null)
                    continue;

                if (!container.TryAdd(new ItemInstance(startingItems[i])))
                    Debug.LogWarning("Pociatocny predmet sa nezmestil do inventara.", this);
            }

            return container;
        }

        public float GetCarriedWeight()
        {
            ItemContainer items = GetContainer();
            return items != null ? items.GetTotalWeight() : 0f;
        }

        public ContainerSaveData CaptureState()
        {
            ContainerSaveData data = new ContainerSaveData();
            ItemContainer items = GetContainer();
            if (items == null)
                return data;

            for (int slot = 0; slot < items.GetCapacity(); slot++)
            {
                foreach (ItemInstance item in items.GetSlot(slot))
                    data.items.Add(item.CaptureState());
            }

            return data;
        }

        public void RestoreState(ContainerSaveData data)
        {
            ItemContainer items = GetContainer();
            if (items == null)
                return;

            items.Clear();
            foreach (ItemSaveData itemData in data.items)
            {
                ItemData definition = gameConfig.FindItem(itemData.itemId);
                if (definition == null)
                {
                    Debug.LogWarning("Predmet " + itemData.itemId + " chyba v zozname predmetov GameConfig.", this);
                    continue;
                }

                if (!items.TryAdd(ItemInstance.FromSaveData(itemData, definition)))
                    Debug.LogWarning("Ulozeny predmet sa nezmestil do inventara.", this);
            }
        }

        public bool TryEat(int slotIndex)
        {
            // jedenie bude doplnene spolu s aplikovanim ucinkov cez PlayerStats
            return false;
        }

        public bool TryDrop(int slotIndex, int quantity)
        {
            // polozenie bude doplnene spolu s vytvorenim predmetu cez WorldController
            return false;
        }
    }
}
