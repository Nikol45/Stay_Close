// definuje serializovateľné údaje uloženého priebehu hry

using System;
using System.Collections.Generic;
using UnityEngine;

namespace StayClose.Game.Save
{
    [Serializable]
    public class SaveData
    {
        public const int CurrentVersion = 1;

        public int version = CurrentVersion;
        public ProgressSaveData progress;
        public ClockSaveData clock;
        public PlayerStatsSaveData playerStats;
        public PlayerMovementSaveData playerMovement;
        // inventar je volitelny, scena ho nemusi obsahovat
        public bool hasInventory;
        public ContainerSaveData inventory;
    }

    [Serializable]
    public class CheckpointInfo
    {
    }

    [Serializable]
    public class ClockSaveData
    {
        public float timeOfDay;
        public float elapsedTime;
    }

    [Serializable]
    public class PlayerStatsSaveData
    {
        public float health;
        public float satiety;
        public float hydration;
        public float stamina;
        public float dailyEnergy;
    }

    [Serializable]
    public class CubStatsSaveData
    {
    }

    [Serializable]
    public class PlayerMovementSaveData
    {
        public Vector3 position;
        public Quaternion rotation;
    }

    [Serializable]
    public class CubMovementSaveData
    {
    }

    [Serializable]
    public class CubDistractionSaveData
    {
    }

    [Serializable]
    public class PlayerUpgradesSaveData
    {
    }

    [Serializable]
    public class DenUpgradesSaveData
    {
    }

    [Serializable]
    public class ItemSaveData
    {
        public string itemId;
        public float remainingFreshness;
    }

    [Serializable]
    public class ContainerSaveData
    {
        public List<ItemSaveData> items = new List<ItemSaveData>();
    }

    [Serializable]
    public class WorldItemSaveData
    {
    }

    [Serializable]
    public class WorldSaveData
    {
    }

    [Serializable]
    public class WorldChangesSaveData
    {
    }

    [Serializable]
    public class PreySaveData
    {
    }

    [Serializable]
    public class PreyGroupSaveData
    {
    }

    [Serializable]
    public class ChickenSaveData
    {
    }

    [Serializable]
    public class ChickenAlarmSaveData
    {
    }

    [Serializable]
    public class HunterSaveData
    {
    }

    [Serializable]
    public class HunterSensesSaveData
    {
    }

    [Serializable]
    public class HunterLootSaveData
    {
    }

    [Serializable]
    public class TrapSaveData
    {
    }

    [Serializable]
    public class HideoutSaveData
    {
    }

    [Serializable]
    public class ProgressSaveData
    {
        public int currentDay;
    }

    [Serializable]
    public class StorySaveData
    {
    }

    [Serializable]
    public class TutorialSaveData
    {
    }

    [Serializable]
    public class SettingsSaveData
    {
    }
}
