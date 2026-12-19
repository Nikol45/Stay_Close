// spravuje ukladanie a načítanie hry

using System;
using System.IO;
using System.Collections.Generic;
using StayClose.Game.Data;
using StayClose.Game.Den;
using StayClose.Game.UI;
using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Inventory;
using StayClose.Game.Player;
using StayClose.Game.Presentation;
using StayClose.Game.World;
using StayClose.Game.Cub;
using StayClose.Game.Animals;
using StayClose.Game.Hunter;
using StayClose.Game.Story;
using StayClose.Game.Interaction;

namespace StayClose.Game.Save
{
    [DisallowMultipleComponent, DefaultExecutionOrder(100)]
    [RequireComponent(typeof(GameClock), typeof(WeekProgression))]
    public class SaveManager : MonoBehaviour
    {
        private const string CheckpointFileName = "checkpoint.json";
        [SerializeField] private GameConfig gameConfig;
        private FoodDecay decay;
        private WorldController world;
        private DenController den;
        private InventoryPanel panel;
        private const string RecoveryFileName = "before-load.json";
        private static string RecoveryPath => Path.Combine(Application.persistentDataPath, RecoveryFileName);

        [Tooltip("Pri spusteni sceny pokracuje z posledneho ulozeneho checkpointu.")]
        [SerializeField] private bool loadCheckpointOnStart = false;

        private GameClock clock;
        private WeekProgression weekProgression;
        private PlayerStats playerStats;
        private PlayerController playerController;
        private PlayerHunt playerHunt;
        private PlayerScent playerScent;
        private ActorAnimation playerAnimation;
        private CubDistraction cubDistraction;
        private PlayerInventory playerInventory;
        private PlayerUpgrades playerUpgrades;
        private CubController cub;
        private CubCare cubCare;
        private GameController gameController;
        private BridgeSequence bridge;
        private PreySpawner preySpawner;
        private StoryController story;
        private HunterController hunter;
        private Trap[] traps;
        private SaveData latestCheckpoint;
        private bool startingScene;
        private static bool checkpointRequested;
        private static string requestedSave;

        internal event Action CheckpointCreatedOutsideDen;
        internal bool WakesInDen => latestCheckpoint == null || latestCheckpoint.WakesInDen;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStartRequest()
        {
            checkpointRequested = false;
            requestedSave = null;
        }

        internal static void RequestCheckpointLoad() => RequestLoad(CheckpointFileName);

        // the main menu loads the chosen save after the world scene starts
        internal static void RequestLoad(string id)
        {
            checkpointRequested = true;
            requestedSave = id;
        }

        // Saves offered in the main menu: the last checkpoint and the state before the last load.
        public static List<SaveEntry> ReadMenuEntries()
        {
            var entries = new List<SaveEntry>();
            AddMenuEntry(entries, CheckpointPath);
            AddMenuEntry(entries, RecoveryPath);
            return entries;
        }

        public static bool TryReadMenuSave(string id, out SaveData data)
        {
            data = null;
            string path = id == CheckpointFileName ? CheckpointPath : id == RecoveryFileName ? RecoveryPath : null;
            return path != null && TryReadSave(path, out data) && data.playerStats.health > 0f
                && !string.IsNullOrEmpty(data.scenePath) && Application.CanStreamedLevelBeLoaded(data.scenePath);
        }

        private static void AddMenuEntry(List<SaveEntry> entries, string path)
        {
            string id = Path.GetFileName(path);
            if (!TryReadMenuSave(id, out SaveData data)) return;
            SaveKind kind = id == RecoveryFileName ? SaveKind.Recovery : CheckpointKind(data);
            long ticks = data.savedAtUtcTicks;
            if (ticks == 0)
            {
                try { ticks = File.GetLastWriteTimeUtc(path).Ticks; }
                catch (Exception) { return; }
            }
            entries.Add(new SaveEntry(id, kind, data.progress.currentWeek, data.clock.timeOfDay, ticks));
        }

        private const string CompletedCheckpointKey = "StayClose.CompletedCheckpoint";

        // After the ending the last checkpoint can still be loaded from the list, but Continue no longer offers it.
        // A new checkpoint has a different time, so Continue returns with the next game.
        internal static void MarkCheckpointCompleted()
        {
            if (!TryReadCheckpoint(out SaveData data)) return;
            PlayerPrefs.SetString(CompletedCheckpointKey, data.savedAtUtcTicks.ToString());
            PlayerPrefs.Save();
        }

        internal static bool IsCheckpointCompleted(SaveData data) =>
            data != null && PlayerPrefs.GetString(CompletedCheckpointKey, string.Empty) == data.savedAtUtcTicks.ToString();

        public static bool TryReadCheckpoint(out SaveData data) =>
            TryReadSave(CheckpointPath, out data) && data.playerStats.health > 0f
            && !string.IsNullOrEmpty(data.scenePath);

        private bool HasFailed => gameController != null && gameController.HasFailed;
        private bool HasPreySpawner => preySpawner != null && preySpawner.isActiveAndEnabled;
        private bool HasStory => story != null && story.isActiveAndEnabled;
        private bool HasHunter => hunter != null;
        private bool CanSaveProgress => !HasFailed && playerStats != null && playerStats.IsAlive() && playerStats.GetHealth() > 0f
            && (cub == null || cub.GetStats().IsAlive());

        private static string CheckpointPath => Path.Combine(Application.persistentDataPath, CheckpointFileName);
        private static string BeforeRavinePath => Path.Combine(Application.persistentDataPath, "before-ravine.json");

        private void Awake()
        {
            clock = GetComponent<GameClock>();
            weekProgression = GetComponent<WeekProgression>();
            decay = GetComponent<FoodDecay>();
            world = GetComponent<WorldController>();
        }

        private void Start()
        {
            if (!SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out playerStats))
            {
                enabled = false;
                return;
            }

            playerController = playerStats.GetComponent<PlayerController>();
            playerHunt = playerStats.GetComponent<PlayerHunt>();
            playerScent = playerStats.GetComponent<PlayerScent>();
            playerAnimation = playerStats.GetComponent<ActorAnimation>();
            playerInventory = playerStats.GetComponent<PlayerInventory>();
            playerUpgrades = playerStats.GetComponent<PlayerUpgrades>();

            SceneReferences.TryFindUnique(SceneReferences.DenTag, this, out den, false);
            SceneReferences.TryFindUnique(SceneReferences.InventoryPanelTag, this, out panel, false);
            SceneReferences.TryFindUnique(SceneReferences.CubTag, this, out cub, false);
            if (cub != null)
            {
                cubCare = cub.GetComponent<CubCare>();
                cubDistraction = cub.GetComponent<CubDistraction>();
            }
            SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out gameController, false);
            bridge = FindFirstObjectByType<BridgeSequence>();
            SceneReferences.TryFindUnique(SceneReferences.PreySpawnerTag, this, out preySpawner, false);
            SceneReferences.TryFindUnique(SceneReferences.StoryControllerTag, this, out story, false);
            hunter = HunterController.Find(this);
            traps = FindObjectsByType<Trap>(FindObjectsSortMode.None);
            if (gameConfig == null && playerInventory != null) gameConfig = playerInventory.Config;
            bool requested = checkpointRequested;
            string requestedId = requestedSave;
            checkpointRequested = false;
            requestedSave = null;
            startingScene = true;
            if (requested && requestedId == RecoveryFileName)
            {
                // the state before the last load, the last checkpoint stays the one to return to
                if (TryReadSave(RecoveryPath, out SaveData recovery) && TryRestoreGame(recovery, false))
                {
                    latestCheckpoint = TryLoadCheckpoint(out SaveData checkpoint) && ValidateState(checkpoint)
                        ? checkpoint : CreateSaveData();
                    startingScene = false;
                    return;
                }
                Debug.LogError("Saved state could not be restored; returning to the menu.", this);
                gameController.ReturnToMenu();
                return;
            }
            if (loadCheckpointOnStart || requested)
            {
                if (TryLoadCheckpoint(out SaveData data) && TryRestoreGame(data, false, wakeAtDen: true))
                {
                    latestCheckpoint = data;
                    startingScene = false;
                    return;
                }
                if (requested)
                {
                    Debug.LogError("Checkpoint could not be restored; returning to the menu without replacing it.", this);
                    gameController.ReturnToMenu();
                    return;
                }
            }

            MoveFamilyToStartPoints();
            // A new game is not saved to disk. Retry after death uses this start state in memory
            // until the first real checkpoint (sleep, hunter cabin, loot, ravine) replaces it.
            latestCheckpoint = CreateSaveData();
            den?.WakeAtStart();
            startingScene = false;
        }

        private void MoveFamilyToStartPoints()
        {
            // The authored den pose is the source of truth for a new game.
            if (den != null) return;
            SpawnPoint playerSpawn = SpawnPoint.Find(SpawnPointType.PlayerStart);
            if (playerSpawn != null)
                TeleportPlayer(playerSpawn.transform.position, playerSpawn.transform.rotation);

            Physics.SyncTransforms();
            RefreshCamera();
        }

        private void TeleportPlayer(Vector3 position, Quaternion rotation)
        {
            if (playerController != null)
                playerController.Teleport(position, rotation);
            else
                playerStats.transform.SetPositionAndRotation(position, rotation);
        }

        private static void RefreshCamera(SavePreviewData preview = null)
        {
            PlayerCamera camera = Camera.main != null ? Camera.main.GetComponent<PlayerCamera>() : null;
            if (camera != null) camera.RefreshAfterRestore(preview);
        }

        public bool TryCreateCheckpoint() => TryCreateCheckpoint(RavineCheckpoint.None, null);

        // The checkpoint is always saved. Loading it never starts in the hunter's chase:
        // during the theft he sleeps, otherwise he only forgets the chase.
        internal void CreateCheckpointOutsideDen(bool hunterAsleep = false)
        {
            if (TryCreateCheckpoint(RavineCheckpoint.None, null, outsideDen: true, hunterAsleep: hunterAsleep))
                CheckpointCreatedOutsideDen?.Invoke();
        }

        internal bool TryCreateRavineCheckpoint(RavineCheckpoint checkpoint, PlayerMovementSaveData pose,
            PlayerStatsSaveData entryPlayerStats, CubStatsSaveData entryCubStats) =>
            TryCreateCheckpoint(checkpoint, pose, entryPlayerStats, entryCubStats);

        // the ravine entrance is saved once on the bank, where the mother stands
        internal bool HasRavineCheckpoint => latestCheckpoint != null && latestCheckpoint.ravineCheckpoint != RavineCheckpoint.None;

        internal bool TryCreateRavineApproachCheckpoint() => TryCreateCheckpoint(RavineCheckpoint.Entrance, null);

        private bool TryCreateCheckpoint(RavineCheckpoint checkpoint, PlayerMovementSaveData pose,
            PlayerStatsSaveData entryPlayerStats = null, CubStatsSaveData entryCubStats = null, bool outsideDen = false,
            bool hunterAsleep = false)
        {
            if (!isActiveAndEnabled || !CanSaveProgress)
                return false;

            SaveData data = CreateSaveData();
            if (outsideDen && HasHunter) data.hunter = hunter.CaptureCheckpointState(hunterAsleep);
            data.ravineCheckpoint = checkpoint;
            data.outsideDen = outsideDen;
            if (outsideDen && data.progress.currentWeek >= HunterLoot.TheftWeek) LiftLowNeeds(data);
            if (!data.WakesInDen && Camera.main is Camera camera
                && camera.TryGetComponent(out PlayerCamera playerCamera))
                data.preview = playerCamera.GetCheckpointView();
            data.ravineEntryPlayerStats = entryPlayerStats;
            data.ravineEntryCubStats = entryCubStats;
            if (pose != null) data.playerMovement = pose;
            if (!WriteSave(CheckpointPath, data))
                return false;

            latestCheckpoint = data;
            return true;
        }

        public bool TryLoadCheckpoint(out SaveData data)
        {
            return TryReadSave(CheckpointPath, out data);
        }

        public SaveEntry GetCheckpointEntry() => TryGetRestartCheckpoint(out SaveData data) ? DescribeCheckpoint(data) : null;

        private static SaveKind CheckpointKind(SaveData data) => data.ravineCheckpoint switch
        {
            RavineCheckpoint.Entrance => SaveKind.RavineEntrance,
            RavineCheckpoint.Midpoint => SaveKind.RavineMidpoint,
            RavineCheckpoint.Takeoff => SaveKind.RavineTakeoff,
            _ => data.outsideDen ? OutsideDenKind(data) : SaveKind.Morning
        };

        private static SaveKind OutsideDenKind(SaveData data)
        {
            List<string> events = data.story?.completedEvents ?? new List<string>();
            if (events.Contains(HunterLoot.StolenEventId)) return SaveKind.LootStolen;
            // the checkpoint shortly before the first portion falls
            if (events.Contains(HunterLoot.FirstPortionEventId) || (data.story?.hunterLootPullProgress ?? 0f) > 0f)
                return SaveKind.LootFirstPortion;
            return data.progress.currentWeek >= HunterLoot.TheftWeek ? SaveKind.LootTheft : SaveKind.HunterCabin;
        }

        internal static SaveEntry DescribeCheckpoint(SaveData data) => data == null ? null : new SaveEntry(CheckpointFileName, CheckpointKind(data),
            data.progress.currentWeek, data.clock.timeOfDay, data.savedAtUtcTicks);

        public bool TryRestoreLatestCheckpoint() => TryRestoreCheckpoint(fromFailure: false);

        public bool TryRestoreFailureCheckpoint() => TryRestoreCheckpoint(fromFailure: true);

        private bool TryGetRestartCheckpoint(out SaveData data)
        {
            data = latestCheckpoint;
            if (ValidateState(data) && data.playerStats.health > 0f) return true;
            return TryLoadCheckpoint(out data) && ValidateState(data) && data.playerStats.health > 0f;
        }

        private bool TryRestoreCheckpoint(bool fromFailure)
        {
            if (!isActiveAndEnabled || HasFailed != fromFailure || !TryGetRestartCheckpoint(out SaveData data))
                return false;

            // The cub failure screen restores the sleeping pose after its unscaled fade.
            if (!TryRestoreGame(data, false, fromFailure, wakeAtDen: !fromFailure)) return false;
            latestCheckpoint = data;
            return true;
        }

        // The theft checkpoints in week 4 quietly give the family a little food and water back.
        // Only the saved copy changes, so nothing jumps on the HUD now; a needed load starts a bit safer.
        private void LiftLowNeeds(SaveData data)
        {
            if (data.playerStats != null)
            {
                data.playerStats.satiety = Lift(data.playerStats.satiety, playerStats.GetMaximumSatiety());
                data.playerStats.hydration = Lift(data.playerStats.hydration, playerStats.GetMaximumHydration());
            }
            if (data.cubStats != null && cub != null)
            {
                data.cubStats.satiety = Lift(data.cubStats.satiety, cub.GetStats().GetMaximumSatiety());
                data.cubStats.hydration = Lift(data.cubStats.hydration, cub.GetStats().GetMaximumHydration());
            }
        }

        // a need below half becomes a random value between 50 and 70 percent, a higher one stays
        private static float Lift(float value, float maximum) =>
            value < maximum * 0.5f ? maximum * UnityEngine.Random.Range(0.5f, 0.7f) : value;

        public SaveData CreateSaveData()
        {
            if (cubCare != null) cubCare.StopNursing();
            if (decay != null) decay.UpdateFreshness();
            SaveData data = new SaveData
            {
                savedAtUtcTicks = DateTime.UtcNow.Ticks,
                scenePath = gameObject.scene.path,
                selectedInventorySlot = playerInventory != null ? playerInventory.SelectedSlot : 0,
                hasDen = den != null,
                storage = den != null ? den.GetStorage().CaptureState() : null,
                cubInventory = cubCare != null ? cubCare.Inventory.CaptureState() : null,
                storageFeedingHintSeen = den != null && den.StorageFeedingHintSeen,
                denUpgrades = den != null && den.Upgrades != null ? den.Upgrades.CaptureState() : new DenUpgradesSaveData(),
                hasPlayerUpgrades = playerUpgrades != null,
                playerUpgrades = playerUpgrades != null ? playerUpgrades.CaptureState() : null,
                hasWorldItems = world != null,
                world = world != null ? world.CaptureState() : null,
                prey = HasPreySpawner ? preySpawner.CaptureState() : null,
                story = HasStory ? story.CaptureState() : null,
                hunter = HasHunter ? hunter.CaptureState() : null,
                traps = CaptureTraps(),
                progress = weekProgression.CaptureState(),
                clock = clock.CaptureState(),
                hasCub = cub != null,
                cubStats = cub != null ? cub.GetStats().CaptureState() : null,
                cubMovement = cub != null ? cub.CaptureState() : null,
                playerStats = playerStats.CaptureState(),
                playerScentCooldown = playerScent != null ? playerScent.CooldownRemaining : 0f,
                cubDistractionCooldown = cubDistraction != null ? cubDistraction.RemainingCooldown : 0f,
                playerMovement = new PlayerMovementSaveData
                {
                    position = playerStats.transform.position,
                    rotation = playerStats.transform.rotation
                },
                hasInventory = playerInventory != null
            };

            if (data.hasInventory)
                data.inventory = playerInventory.CaptureState();

            return data;
        }

        public void RestoreGame(SaveData data)
        {
            if (!TryRestoreGame(data)) Debug.LogWarning("Ulozenie nebolo obnovene: neplatne alebo nekompatibilne data.", this);
        }

        public bool TryRestoreGame(SaveData data) => TryRestoreGame(data, false);

        private bool TryRestoreGame(SaveData data, bool backupBeforeRestore, bool fromFailure = false, bool wakeAtDen = false)
        {
            if ((HasFailed && !fromFailure) || !ValidateState(data)) return false;
            List<WorldItem> prepared = null;
            if (data.hasWorldItems && !world.TryPrepareRestore(data.world, out prepared)) return false;
            // replace the live world with the prepared state only after the backup succeeds
            if (backupBeforeRestore && !WriteSave(RecoveryPath, CreateSaveData()))
            {
                if (prepared != null) WorldController.DiscardPrepared(prepared);
                return false;
            }
            // validate all data and prefabs before changing the live state
            if (panel != null) panel.Close();
            if (den != null) den.CancelSleep(restoreClock: !fromFailure);
            if (decay != null) decay.BeginRestore();
            bool wasRunning = clock.IsRunning();
            clock.SetRunning(false);
            try
            {
                if (bridge != null) bridge.ResetCrossing();
                foreach (HunterBullet bullet in FindObjectsByType<HunterBullet>(FindObjectsSortMode.None))
                {
                    if (bullet.gameObject.scene != gameObject.scene) continue;
                    bullet.gameObject.SetActive(false);
                    Destroy(bullet.gameObject);
                }
                GameHUD hud = FindFirstObjectByType<GameHUD>(FindObjectsInactive.Include);
                if (hud != null) hud.ResetCheckpointFeedback();
                if (cubCare != null) cubCare.StopNursing();
                if (playerHunt != null) playerHunt.CancelHunt();
                if (playerAnimation != null) playerAnimation.CancelAction();
                if (playerController != null) playerController.SetMovementLocked(false);
                if (playerScent != null) playerScent.RestoreCooldown(data.playerScentCooldown);
                if (cubDistraction != null) cubDistraction.RestoreCooldown(data.cubDistractionCooldown);
                weekProgression.RestoreState(data.progress);
                clock.RestoreState(data.clock);
                // restore upgrades before stats because Endurance changes stamina capacity
                if (data.hasPlayerUpgrades) playerUpgrades.RestoreState(data.playerUpgrades);
                TeleportPlayer(data.playerMovement.position, data.playerMovement.rotation);
                if (data.hasInventory)
                {
                    playerInventory.TryRestoreState(data.inventory);
                    playerInventory.SelectSlot(data.selectedInventorySlot);
                }
                if (data.hasDen)
                {
                    den.GetStorage().Clear();
                    if (den.Upgrades != null) den.Upgrades.RestoreState(data.denUpgrades);
                    den.GetStorage().TryRestoreState(data.storage, gameConfig.FindItem);
                    den.StorageFeedingHintSeen = data.storageFeedingHintSeen;
                }
                if (data.hasWorldItems) world.CommitRestore(prepared);
                if (HasPreySpawner) preySpawner.RestoreState(data.prey);
                if (HasStory) story.RestoreState(data.story, data.ravineCheckpoint != RavineCheckpoint.None);
                if (HasHunter) hunter.RestoreState(data.hunter);
                RestoreTraps(data.traps);
                // restore supplies before stats because carried weight affects stamina capacity
                playerStats.RestoreState(data.playerStats);
                if (data.hasCub)
                {
                    cub.GetStats().RestoreState(data.cubStats);
                    cub.RestoreState(data.cubMovement);
                    if (cubCare != null)
                    {
                        cubCare.Inventory.Clear();
                        if (HasCubInventory(data))
                            cubCare.Inventory.TryRestoreState(data.cubInventory, gameConfig.FindItem);
                    }
                }
                Physics.SyncTransforms();
                if (data.ravineCheckpoint == RavineCheckpoint.Entrance)
                {
                    if (data.cubMovement?.followMode == CubFollowSaveMode.Unspecified)
                        PlaceCubBehindMother();
                }
                else if (data.ravineCheckpoint != RavineCheckpoint.None)
                    bridge.ResumeCheckpoint(data.ravineCheckpoint, data.ravineEntryPlayerStats, data.ravineEntryCubStats);
                RefreshCamera(data.WakesInDen ? null : data.preview);
            }
            finally
            {
                if (decay != null) decay.EndRestore();
                clock.SetRunning(wasRunning);
            }
            if (wakeAtDen && data.WakesInDen && den != null)
            {
                den.WakeAtCheckpoint(startingScene);
                RefreshCamera();
            }
            return true;
        }

        // Older entrance saves omitted the cub's following state.
        private void PlaceCubBehindMother()
        {
            if (cub == null || !cub.GetStats().IsAlive()) return;
            Transform mother = playerStats.transform;
            Vector3 back = Vector3.ProjectOnPlane(-mother.forward, Vector3.up).normalized;
            cub.PlaceOnGround(mother.position + back * 1.2f, Quaternion.LookRotation(-back, Vector3.up));
            Physics.SyncTransforms();
            cub.StartFollowing();
        }

        private TrapSaveData CaptureTraps()
        {
            var data = new TrapSaveData();
            foreach (Trap trap in traps)
            {
                if (trap != null && trap.IsSprung)
                    data.sprung.Add(trap.transform.position);
            }
            return data;
        }

        private void RestoreTraps(TrapSaveData data)
        {
            foreach (Trap trap in traps)
            {
                if (trap == null)
                    continue;

                bool sprung = data?.sprung != null
                    && data.sprung.Exists(position => (position - trap.transform.position).sqrMagnitude < 0.01f);
                trap.RestoreSprung(sprung);
            }
        }

        public List<SaveEntry> GetLoadEntries()
        {
            var entries = new List<SaveEntry>();
            AddEntry(entries, CheckpointPath, SaveKind.Morning);
            AddEntry(entries, RecoveryPath, SaveKind.Recovery);
            return entries;
        }

        public bool TryRestoreSelected(string id)
        {
            if (cubCare != null) cubCare.StopNursing();
            if (!isActiveAndEnabled || !CanSaveProgress || (den != null && den.IsSleeping)) return false;
            // accept only an entry from the save list
            SaveEntry selected = GetLoadEntries().Find(entry => entry.Id == id);
            if (selected == null || !TryReadSave(Path.Combine(Application.persistentDataPath, selected.Id), out SaveData data))
                return false;

            bool checkpoint = selected.Id == CheckpointFileName;
            if (!TryRestoreGame(data, true, wakeAtDen: checkpoint)) return false;
            if (checkpoint) latestCheckpoint = data;
            return true;
        }

        private void AddEntry(List<SaveEntry> entries, string path, SaveKind kind)
        {
            if (!TryReadSave(path, out SaveData data) || !ValidateState(data)) return;
            if (kind == SaveKind.Morning) kind = CheckpointKind(data);
            long ticks = data.savedAtUtcTicks;
            if (ticks == 0)
            {
                try { ticks = File.GetLastWriteTimeUtc(path).Ticks; }
                catch (Exception) { return; }
            }
            entries.Add(new SaveEntry(Path.GetFileName(path), kind, data.progress.currentWeek, data.clock.timeOfDay, ticks));
        }

        private bool ValidateState(SaveData data)
        {
            if (!IsValid(data) || data.scenePath != gameObject.scene.path || gameConfig == null) return false;
            if (data.ravineCheckpoint != RavineCheckpoint.None
                && (bridge == null || data.playerStats.health <= 0f || !bridge.TryGetCheckpointPose(data.ravineCheckpoint, out _)))
                return false;
            // avoid inventing full cub needs when loading older data without a cub
            if (data.hasCub != (cub != null)) return false;
            var identities = new HashSet<string>();
            if (data.hasInventory)
            {
                if (playerInventory == null || data.selectedInventorySlot < 0
                    || data.selectedInventorySlot >= playerInventory.GetContainer().GetCapacity()
                    || !ValidateContainer(data.inventory, playerInventory.GetContainer().GetCapacity(), identities)) return false;
            }
            else if (playerInventory != null) return false;
            if (data.hasDen)
            {
                if (den == null || data.denUpgrades == null || (data.denUpgrades.expandedStorage && den.Upgrades == null)
                    || !ValidateContainer(data.storage, data.denUpgrades.expandedStorage ? DenUpgrades.ExpandedCapacity : DenUpgrades.BaseCapacity, identities)) return false;
            }
            else if (den != null) return false;
            if (HasCubInventory(data)
                && (cubCare == null || !ValidateContainer(data.cubInventory, CubCare.InventoryCapacity, identities))) return false;
            if (data.hasPlayerUpgrades)
            {
                if (playerUpgrades == null || data.playerUpgrades?.unlocked == null) return false;
            }
            else if (playerUpgrades != null) return false;
            if (data.hasWorldItems)
            {
                if (world == null || !world.CanRestoreState(data.world)) return false;
                foreach (var item in data.world.items)
                    if (item?.item == null || string.IsNullOrEmpty(item.item.instanceId) || !identities.Add(item.item.instanceId)) return false;
            }
            else if (world != null) return false;
            return true;
        }
        // JsonUtility fills a missing container with an empty one, older saves have capacity 0 there
        private static bool HasCubInventory(SaveData data) => data.cubInventory != null && data.cubInventory.capacity > 0;

        private bool ValidateContainer(ContainerSaveData data, int capacity, HashSet<string> identities)
        {
            if (data?.slots == null || data.capacity != capacity || data.slots.Count != capacity) return false;
            var candidate = new ItemContainer(capacity);
            if (!candidate.TryRestoreState(data, gameConfig.FindItem)) return false;
            foreach (var slot in data.slots)
                foreach (var item in slot.items)
                    if (string.IsNullOrEmpty(item.instanceId) || !identities.Add(item.instanceId)) return false;
            return true;
        }

        // start a new game without the previous checkpoint
        [ContextMenu("Delete Checkpoint")]
        public void DeleteCheckpoint()
        {
            DeleteSavedCheckpoint();
        }

        public static void DeleteSavedCheckpoint()
        {
            if (File.Exists(CheckpointPath))
                File.Delete(CheckpointPath);
            if (File.Exists(BeforeRavinePath))
                File.Delete(BeforeRavinePath);
        }

        private bool WriteSave(string path, SaveData data)
        {
            string tempPath = path + ".tmp";

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(tempPath, JsonUtility.ToJson(data, true));

                // stary checkpoint nahradime az po overeni noveho suboru
                if (!TryReadSave(tempPath, out SaveData verified) || !ValidateState(verified))
                    return false;

                if (File.Exists(path))
                    File.Replace(tempPath, path, null);
                else
                    File.Move(tempPath, path);

                return true;
            }
            catch (Exception exception)
            {
                Debug.LogError("SaveManager: Checkpoint could not be saved. " + exception.Message, this);
                return false;
            }
        }

        private static bool TryReadSave(string path, out SaveData data)
        {
            data = null;

            if (!File.Exists(path))
                return false;

            try
            {
                data = JsonUtility.FromJson<SaveData>(File.ReadAllText(path));
            }
            catch (Exception exception)
            {
                Debug.LogError("SaveManager: Checkpoint could not be read. " + exception.Message);
                return false;
            }

            if (!IsValid(data)) return false;

            // Older saves still identify the main world by its previous scene path.
            if (data.scenePath == "Assets/_StayClose/Scenes/SharedWorld.unity")
                data.scenePath = "Assets/_StayClose/Scenes/MainWorld.unity";
            return true;
        }

        private static bool IsValid(SaveData data)
        {
            return data != null && data.version == SaveData.CurrentVersion
                && data.progress != null && data.clock != null
                && data.playerStats != null && data.playerMovement != null
                && data.savedAtUtcTicks >= 0 && data.savedAtUtcTicks < DateTime.MaxValue.Ticks
                && data.progress.currentWeek >= 1
                && WorldController.Finite(data.clock.elapsedTime) && data.clock.elapsedTime >= 0f
                && WorldController.Finite(data.clock.timeOfDay)
                && WorldController.Finite(data.playerMovement.position) && WorldController.Finite(data.playerMovement.rotation)
                && WorldController.Finite(data.playerStats.health) && WorldController.Finite(data.playerStats.satiety)
                && WorldController.Finite(data.playerStats.hydration) && WorldController.Finite(data.playerStats.stamina)
                && WorldController.Finite(data.playerStats.dailyEnergy)
                && WorldController.Finite(data.playerScentCooldown) && data.playerScentCooldown >= 0f
                && WorldController.Finite(data.cubDistractionCooldown) && data.cubDistractionCooldown >= 0f
                && (data.story?.storm == null || (WorldController.Finite(data.story.storm.eveningTime)
                    && data.story.storm.eveningTime >= 0f && WorldController.Finite(data.story.storm.stormTime)
                    && data.story.storm.stormTime >= 0f))
                && (data.hunter == null || IsValidHunter(data.hunter))
                && (!data.hasCub || IsValidCub(data))
                && (data.ravineCheckpoint == RavineCheckpoint.None || data.preview == null || (WorldController.Finite(data.preview.position)
                    && WorldController.Finite(data.preview.rotation) && WorldController.Finite(data.preview.fieldOfView)
                    && data.preview.fieldOfView >= 1f && data.preview.fieldOfView < 180f));
        }

        private static bool IsValidHunter(HunterSaveData data) =>
            WorldController.Finite(data.position) && WorldController.Finite(data.rotation)
            && WorldController.Finite(data.lastKnownPosition) && WorldController.Finite(data.lootCheckPosition)
            && WorldController.Finite(data.restTime) && WorldController.Finite(data.restPhaseLength)
            && WorldController.Finite(data.guardTime) && WorldController.Finite(data.age)
            && WorldController.Finite(data.inspectionTime) && WorldController.Finite(data.suspicion);

        private static bool IsValidCub(SaveData data)
        {
            return data.cubStats != null && data.cubMovement != null
                && WorldController.Finite(data.cubStats.health) && data.cubStats.health > 0f
                && WorldController.Finite(data.cubStats.satiety) && data.cubStats.satiety >= 0f
                && WorldController.Finite(data.cubStats.hydration) && data.cubStats.hydration >= 0f
                && Enum.IsDefined(typeof(CubStage), data.cubMovement.stage)
                && Enum.IsDefined(typeof(CubFollowSaveMode), data.cubMovement.followMode)
                && WorldController.Finite(data.cubMovement.position) && WorldController.Finite(data.cubMovement.rotation);
        }
    }
}
