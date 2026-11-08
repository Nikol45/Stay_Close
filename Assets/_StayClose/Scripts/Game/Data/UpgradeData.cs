// definuje typ, názov a cenu vylepšenia; silu účinku nastavuje komponent, ktorý ho uplatní

using System;
using System.Collections.Generic;
using UnityEngine;
using StayClose.Game.Core;

namespace StayClose.Game.Data
{
    [CreateAssetMenu(fileName = "UpgradeData", menuName = "Stay Close/Data/Upgrade Data")]
    public class UpgradeData : ScriptableObject
    {
        [SerializeField] private string displayName;
        [SerializeField, TextArea] private string description;

        [Header("Vylepsenie brloha (stavia sa z materialov)")]
        [SerializeField] private DenUpgradeType denUpgrade;
        [SerializeField] private ItemCost[] materials = new ItemCost[0];

        [Header("Vylepsenie matky (stoji body)")]
        [SerializeField] private PlayerUpgradeType playerUpgrade;
        [SerializeField, Min(1)] private int pointCost = 1;
        [Tooltip("Ikona v HUD vedla zdravia, ked je vylepsenie odomknute.")]
        [SerializeField] private Sprite icon;

        public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? name : displayName;
        public string Description => description;
        public DenUpgradeType DenUpgrade => denUpgrade;
        public PlayerUpgradeType PlayerUpgrade => playerUpgrade;
        public bool IsDenUpgrade => denUpgrade != DenUpgradeType.None;
        public bool IsPlayerUpgrade => playerUpgrade != PlayerUpgradeType.None;
        public IReadOnlyList<ItemCost> Materials => materials;
        public int PointCost => Mathf.Max(1, pointCost);
        public Sprite Icon => icon;

        private void OnValidate()
        {
            if (IsDenUpgrade == IsPlayerUpgrade)
                Debug.LogWarning($"{name}: Vyber presne jeden typ vylepsenia, brloha alebo matky.", this);
        }
    }

    [Serializable]
    public class ItemCost
    {
        [SerializeField] private ItemData item;
        [SerializeField, Min(1)] private int amount = 1;

        public ItemData Item => item;
        public int Amount => Mathf.Max(1, amount);
    }
}
