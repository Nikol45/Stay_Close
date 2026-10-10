// uchováva spoločné pravidlá a nastavenia hry

using UnityEngine;

namespace StayClose.Game.Data
{
    [CreateAssetMenu(fileName = "GameConfig", menuName = "Stay Close/Data/Game Config")]
    public class GameConfig : ScriptableObject
    {
        [SerializeField, Min(1)] private int inventorySlotCount = 4;

        public int InventorySlotCount => Mathf.Max(1, inventorySlotCount);
    }
}
