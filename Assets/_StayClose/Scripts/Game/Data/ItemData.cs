// definuje vlastnosti typu predmetu

using UnityEngine;
using StayClose.Game.Core;

namespace StayClose.Game.Data
{
    [CreateAssetMenu(fileName = "ItemData", menuName = "Stay Close/Data/Item Data")]
    public class ItemData : ScriptableObject
    {
        [SerializeField] private string displayName;
        [SerializeField] private Sprite icon;
        public Sprite Icon => icon;
        [SerializeField] private ItemType type = ItemType.Material;
        [Tooltip("Hmotnost jedneho kusa v kilogramoch.")]
        [SerializeField, Min(0f)] private float weight;
        [SerializeField, Min(1)] private int maxStackSize = 1;
        [Tooltip("Zakladna trvanlivost v hernych sekundach (86400 = den); chladenie skladu patri do miery kazenia kontajnera, nie sem.")]
        [SerializeField, Min(1f)] private float freshnessDuration = 600f;
        [Header("Ucinky jedneho kusa potravy")]
        [SerializeField, Min(0f)] private float satietyRestore;
        [SerializeField, Min(0f)] private float hydrationRestore;
        [SerializeField, Min(0f)] private float staminaRestore;
        [Tooltip("How many meals one piece counts as in the den supplies task.")]
        [SerializeField, Min(1)] private int mealValue = 1;

        // use the asset name as a stable save ID
        public string Id => name;
        public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? name : displayName;
        public ItemType Type => type;
        public float Weight => Mathf.Max(0f, weight);
        public int MaxStackSize => Mathf.Max(1, maxStackSize);
        public float FreshnessDuration => IsEdible ? Mathf.Max(1f, freshnessDuration) : 0f;
        public bool IsEdible => type == ItemType.Food;
        public float SatietyRestore => Mathf.Max(0f, satietyRestore);
        public float HydrationRestore => Mathf.Max(0f, hydrationRestore);
        public float StaminaRestore => Mathf.Max(0f, staminaRestore);
        public int MealValue => Mathf.Max(1, mealValue);
    }
}
