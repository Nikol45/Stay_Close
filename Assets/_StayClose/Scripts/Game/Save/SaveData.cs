// definuje serializovateľné údaje uloženého priebehu hry

using System;
using System.Collections.Generic;
using UnityEngine;
using StayClose.Game.Core;

namespace StayClose.Game.Save
{
    [Serializable]
    public class SaveData
    {
        // 3 pridala mlada, 4 vylepsenia matky
        public const int CurrentVersion = 5;

        public int version = CurrentVersion;
        public long savedAtUtcTicks;
        public SavePreviewData preview;
        public ProgressSaveData progress;
        public ClockSaveData clock;
        public PlayerStatsSaveData playerStats;
        public PlayerMovementSaveData playerMovement;
        public float playerScentCooldown;
        public float cubDistractionCooldown;
        public RavineCheckpoint ravineCheckpoint;
        public bool outsideDen;
        public PlayerStatsSaveData ravineEntryPlayerStats;
        public CubStatsSaveData ravineEntryCubStats;
        public bool hasCub;
        public CubStatsSaveData cubStats;
        public CubMovementSaveData cubMovement;
        // older saves have none (capacity 0), the cub then starts with an empty inventory
        public ContainerSaveData cubInventory;
        // a scene can omit the inventory
        public bool hasInventory;
        public ContainerSaveData inventory;
        public string scenePath;
        public int selectedInventorySlot;
        public bool hasDen;
        public ContainerSaveData storage;
        public bool storageFeedingHintSeen;
        public DenUpgradesSaveData denUpgrades;
        public bool hasPlayerUpgrades;
        public PlayerUpgradesSaveData playerUpgrades;
        public bool hasWorldItems;
        public WorldSaveData world;
        public PreySaveData prey;
        public StorySaveData story;
        public HunterSaveData hunter;
        public TrapSaveData traps;

        internal bool WakesInDen => !outsideDen && ravineCheckpoint == RavineCheckpoint.None;
    }

    [Serializable]
    public class SavePreviewData
    {
        public Vector3 position;
        public Quaternion rotation;
        public float fieldOfView;
    }

    public enum RavineCheckpoint { None, Entrance, Midpoint, Takeoff }
    public enum SaveKind { Manual, Morning, Recovery, RavineEntrance, RavineMidpoint, RavineTakeoff, HunterCabin, LootTheft, LootFirstPortion, LootStolen }

    // save summaries are used in the list while SaveData holds the full game state
    public sealed class SaveEntry
    {
        public string Id { get; }
        public SaveKind Kind { get; }
        public int Week { get; }
        public float GameHour { get; }
        public long SavedAtUtcTicks { get; }
        public SaveEntry(string id, SaveKind kind, int week, float hour, long ticks)
        { Id = id; Kind = kind; Week = week; GameHour = hour; SavedAtUtcTicks = ticks; }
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
        public bool isExhausted;
    }

    [Serializable]
    public class CubStatsSaveData
    {
        public float health;
        public float satiety;
        public float hydration;
    }

    [Serializable]
    public class PlayerMovementSaveData
    {
        public Vector3 position;
        public Quaternion rotation;
    }

    public enum CubFollowSaveMode { Unspecified, Waiting, Following }

    [Serializable]
    public class CubMovementSaveData
    {
        public CubStage stage;
        public CubFollowSaveMode followMode;
        public Vector3 position;
        public Quaternion rotation;
    }

    [Serializable]
    public class CubDistractionSaveData
    {
    }

    [Serializable]
    public class PlayerUpgradesSaveData
    {
        public int availablePoints;
        public int lastRewardedWeek;
        public List<PlayerUpgradeType> unlocked = new List<PlayerUpgradeType>();
    }

    [Serializable]
    public class DenUpgradesSaveData
    {
        public bool softBed;
        public bool expandedStorage;
        public bool cooledStorage;
        public List<DenContributionSaveData> contributions;
    }

    [Serializable]
    public class DenContributionSaveData
    {
        public DenUpgradeType upgrade;
        public string materialId;
        public int amount;
    }

    [Serializable]
    public class ItemSaveData
    {
        public string instanceId;
        public string itemId;
        public float remainingFreshness;
    }

    [Serializable]
    public class ContainerSaveData
    {
        public int capacity;
        public List<SlotSaveData> slots = new List<SlotSaveData>();
        // version 1 saves stored a flat list without slots
        public List<ItemSaveData> items = new List<ItemSaveData>();
    }

    [Serializable]
    public class SlotSaveData
    {
        public int index;
        public List<ItemSaveData> items = new List<ItemSaveData>();
    }

    [Serializable]
    public class WorldItemSaveData
    {
        public string objectId;
        public ItemSaveData item;
        public Vector3 position;
        public Quaternion rotation;
        public Vector3 scale;
    }

    [Serializable]
    public class WorldSaveData
    {
        public List<WorldItemSaveData> items = new List<WorldItemSaveData>();
    }

    [Serializable]
    public class WorldChangesSaveData
    {
    }

    [Serializable]
    public class PreySaveData
    {
        public List<string> capturedSpawnIds = new List<string>();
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
        public string state;
        public Vector3 position;
        public Quaternion rotation;
        public Vector3 lastKnownPosition;
        public int patrolIndex;
        public float restTime;
        public float restPhaseLength;
        public float guardTime;
        public float age;
        public float inspectionTime;
        public float suspicion;
        public bool searchingForPlayer;
        public int pendingThefts;
        public bool lootStolen;
        public bool lootCheckPending;
        public Vector3 lootCheckPosition;
        public List<int> missingChickens = new List<int>();
        public int chickenSlots;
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
        public List<Vector3> sprung = new List<Vector3>();
    }

    [Serializable]
    public class HideoutSaveData
    {
    }

    [Serializable]
    public class ProgressSaveData
    {
        public int currentWeek;
    }

    [Serializable]
    public class StorySaveData
    {
        public List<string> completedEvents = new List<string>();
        public List<string> completedObjectives = new List<string>();
        public float hunterLootPullProgress;
        // the hunter chased the fox while she was stealing the first portion
        public bool hunterLootHunted;
        public StormSaveData storm;
    }

    [Serializable]
    public class StormSaveData
    {
        public float eveningTime;
        public float stormTime;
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
