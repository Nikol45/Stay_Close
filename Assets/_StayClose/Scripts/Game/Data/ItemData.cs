// definuje vlastnosti typu predmetu

using UnityEngine;
using StayClose.Game.Core;

namespace StayClose.Game.Data
{
    [CreateAssetMenu(fileName = "ItemData", menuName = "Stay Close/Data/Item Data")]
    public class ItemData : ScriptableObject
    {
        [SerializeField] private ItemType type = ItemType.Material;
        [SerializeField, Min(0f)] private float weight;
        [SerializeField, Min(1)] private int maxStackSize = 1;
        [SerializeField, Min(1f)] private float freshnessDuration = 600f;

        // nazov assetu sluzi ako stabilne ID pre ulozenie
        public string Id => name;
        public ItemType Type => type;
        public float Weight => Mathf.Max(0f, weight);
        public int MaxStackSize => Mathf.Max(1, maxStackSize);
        public float FreshnessDuration => IsEdible ? Mathf.Max(1f, freshnessDuration) : 0f;
        public bool IsEdible => type == ItemType.Food;
    }
}
