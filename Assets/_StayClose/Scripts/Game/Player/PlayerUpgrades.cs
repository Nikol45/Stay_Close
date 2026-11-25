// spravuje body a vylepšenia hráča

using System;
using System.Collections.Generic;
using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Data;
using StayClose.Game.Save;
using StayClose.Game.World;

namespace StayClose.Game.Player
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerController), typeof(PlayerHunt), typeof(PlayerStats))]
    public class PlayerUpgrades : MonoBehaviour
    {
        [Tooltip("Vylepsenia matky, ktore sa daju odomknut za body.")]
        [SerializeField] private UpgradeData[] upgrades = new UpgradeData[0];
        [Tooltip("Dni podla GDD, na zaciatku ktorych matka ziska bod. Bod z nehratelneho dna sa prideli v najblizsom dalsom hratelnom dni.")]
        [SerializeField] private int[] pointDays = { 4, 7 };

        [Header("Tichy krok")]
        [Tooltip("Nasobok vzdialenosti, z ktorej korist matku zacuje.")]
        [SerializeField, Range(0.1f, 1f)] private float quietStepNoiseMultiplier = 0.6f;

        [Header("Dlhsi skok")]
        [SerializeField, Min(1f)] private float longerLeapRangeMultiplier = 1.25f;

        [Header("Vytrvalost")]
        [SerializeField, Min(1f)] private float enduranceStaminaMultiplier = 1.15f;
        [SerializeField, Min(1f)] private float enduranceRecoveryMultiplier = 1.25f;

        private readonly HashSet<PlayerUpgradeType> unlocked = new HashSet<PlayerUpgradeType>();
        private int availablePoints;
        private int lastRewardedDay;
        private PlayerController controller;
        private PlayerHunt hunt;
        private PlayerStats stats;
        private DayProgression dayProgression;

        internal int UnlockVersion { get; private set; }
        public IReadOnlyList<UpgradeData> Upgrades => upgrades;

        private void Awake()
        {
            controller = GetComponent<PlayerController>();
            hunt = GetComponent<PlayerHunt>();
            stats = GetComponent<PlayerStats>();
        }

        private void Start()
        {
            if (SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out dayProgression))
                dayProgression.DayStarted += GrantPointsForDay;

            ApplyEffects();
        }

        private void OnDestroy()
        {
            if (dayProgression != null)
                dayProgression.DayStarted -= GrantPointsForDay;
        }

        // prideli body za vsetky dni, ktore uz nastali a este neboli odmenene
        private void GrantPointsForDay(int day)
        {
            foreach (int pointDay in pointDays)
            {
                if (pointDay > lastRewardedDay && pointDay <= day)
                    availablePoints++;
            }

            lastRewardedDay = Mathf.Max(lastRewardedDay, day);
        }

        public bool CanUnlock(UpgradeData upgrade)
        {
            return upgrade != null && upgrade.IsPlayerUpgrade && Array.IndexOf(upgrades, upgrade) >= 0
                && !IsUnlocked(upgrade.PlayerUpgrade) && availablePoints >= upgrade.PointCost;
        }

        public bool TryUnlock(UpgradeData upgrade)
        {
            if (!CanUnlock(upgrade))
                return false;

            availablePoints -= upgrade.PointCost;
            unlocked.Add(upgrade.PlayerUpgrade);
            UnlockVersion++;
            ApplyEffects();
            return true;
        }

        public bool IsUnlocked(PlayerUpgradeType upgrade) => unlocked.Contains(upgrade);

        public int GetAvailablePoints() => availablePoints;

        public int TotalUpgradeCount => pointDays.Length;

        public int RemainingUpgradeCount => Mathf.Max(0, pointDays.Length - unlocked.Count);

        public PlayerUpgradesSaveData CaptureState() => new PlayerUpgradesSaveData
        {
            availablePoints = availablePoints,
            lastRewardedDay = lastRewardedDay,
            unlocked = new List<PlayerUpgradeType>(unlocked)
        };

        public void RestoreState(PlayerUpgradesSaveData data)
        {
            availablePoints = Mathf.Max(0, data.availablePoints);
            lastRewardedDay = Mathf.Max(0, data.lastRewardedDay);
            unlocked.Clear();
            unlocked.UnionWith(data.unlocked);
            UnlockVersion++;
            ApplyEffects();
        }

        private void ApplyEffects()
        {
            controller.SetNoiseMultiplier(IsUnlocked(PlayerUpgradeType.QuietStep) ? quietStepNoiseMultiplier : 1f);
            hunt.SetPounceRangeMultiplier(IsUnlocked(PlayerUpgradeType.LongerLeap) ? longerLeapRangeMultiplier : 1f);

            bool endurance = IsUnlocked(PlayerUpgradeType.Endurance);
            stats.SetStaminaMultipliers(endurance ? enduranceStaminaMultiplier : 1f, endurance ? enduranceRecoveryMultiplier : 1f);
        }
    }
}
