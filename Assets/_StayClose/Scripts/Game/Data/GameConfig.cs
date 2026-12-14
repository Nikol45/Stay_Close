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

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal System.Collections.Generic.IEnumerable<ItemData> RegisteredItems => items;
        [SerializeField] private GameObject[] debugPreyPrefabs = new GameObject[0];
        internal System.Collections.Generic.IEnumerable<GameObject> DebugPreyPrefabs => debugPreyPrefabs;
#endif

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
                if (asset != null && asset.TryGetComponent(out WorldItem prefab) && prefab.Definition != null && prefab.Definition.Id == id)
                    return prefab;
            }
            return null;
        }
    }
}
