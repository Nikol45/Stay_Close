// uchováva spoločné pravidlá a nastavenia hry

using UnityEngine;

namespace StayClose.Game.Data
{
    [CreateAssetMenu(fileName = "GameConfig", menuName = "Stay Close/Data/Game Config")]
    public class GameConfig : ScriptableObject
    {
        [SerializeField, Min(1)] private int inventorySlotCount = 4;
        [Tooltip("Vsetky predmety, ktore sa daju ulozit a znovu nacitat.")]
        [SerializeField] private ItemData[] items = new ItemData[0];

        public int InventorySlotCount => Mathf.Max(1, inventorySlotCount);

        public ItemData FindItem(string id)
        {
            foreach (ItemData item in items)
            {
                if (item != null && item.Id == id)
                    return item;
            }

            return null;
        }
    }
}
