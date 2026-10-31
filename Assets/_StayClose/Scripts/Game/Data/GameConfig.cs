// uchováva spoločné pravidlá a nastavenia hry

using UnityEngine;
using StayClose.Game.Inventory;

namespace StayClose.Game.Data
{
    [CreateAssetMenu(fileName = "GameConfig", menuName = "Stay Close/Data/Game Config")]
    public class GameConfig : ScriptableObject
    {
        [SerializeField, Min(1)] private int inventorySlotCount = 4;
        [Tooltip("Vsetky predmety, ktore sa daju ulozit a znovu nacitat.")]
        [SerializeField] private ItemData[] items = new ItemData[0];
        [Tooltip("Loot prefaby pre pokladanie a obnovu predmetov zo save.")]
        [SerializeField] private GameObject[] itemPrefabs = new GameObject[0];

        public int InventorySlotCount => Mathf.Max(1, inventorySlotCount);

        // Horny hmotnostny strop vyplyva zo slotov a stohov, nie z dalsieho limitu.
        public float MaximumInventoryWeight
        {
            get
            {
                float heaviestStack = 0f;
                foreach (ItemData item in items)
                    if (item != null) heaviestStack = Mathf.Max(heaviestStack, item.Weight * item.MaxStackSize);
                return heaviestStack * InventorySlotCount;
            }
        }

        public ItemData FindItem(string id)
        {
            foreach (ItemData item in items)
            {
                if (item != null && item.Id == id)
                    return item;
            }

            return null;
        }

        public WorldItem FindItemPrefab(string id)
        {
            foreach (GameObject asset in itemPrefabs)
            {
                WorldItem prefab = asset != null ? asset.GetComponent<WorldItem>() : null;
                if (prefab != null && prefab.Definition != null && prefab.Definition.Id == id) return prefab;
            }
            return null;
        }
    }
}
