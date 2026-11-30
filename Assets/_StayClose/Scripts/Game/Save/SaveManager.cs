// spravuje ukladanie a načítanie hry

using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using StayClose.Game.Data;
using StayClose.Game.Den;
using StayClose.Game.UI;
using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Inventory;
using StayClose.Game.Player;
using StayClose.Game.World;
using StayClose.Game.Cub;
using StayClose.Game.Animals;
using StayClose.Game.Hunter;
using StayClose.Game.Story;

namespace StayClose.Game.Save
{
    [DisallowMultipleComponent, DefaultExecutionOrder(100)]
    [RequireComponent(typeof(GameClock), typeof(DayProgression))]
    public class SaveManager : MonoBehaviour
    {
        private const string CheckpointFileName = "checkpoint.json";
        [SerializeField] private GameConfig gameConfig;
        private FoodDecay decay;
        private WorldController world;
        private DenController den;
        private InventoryPanel panel;
        private const int ManualHistoryCount = 3;
        private const string RecoveryFileName = "before-load.json";
        private static string RecoveryPath => Path.Combine(Application.persistentDataPath, RecoveryFileName);

        [Tooltip("Pri spusteni sceny pokracuje z posledneho ulozeneho checkpointu.")]
        [SerializeField] private bool loadCheckpointOnStart = false;

        private GameClock clock;
        private DayProgression dayProgression;
        private PlayerStats playerStats;
        private PlayerController playerController;
        private PlayerInventory playerInventory;
        private PlayerUpgrades playerUpgrades;
        private CubController cub;
        private CubCare cubCare;
        private GameController gameController;
        private BridgeSequence bridge;
        private PreySpawner preySpawner;
        private StoryController story;
        private HunterController hunter;
        private SaveData latestCheckpoint;
        private bool startingScene;
        private Coroutine previewCapture;
        internal bool IsCapturingPreview => previewCapture != null;
        private static bool checkpointRequested;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStartRequest() => checkpointRequested = false;

        internal static void RequestCheckpointLoad() => checkpointRequested = true;

        public static bool TryReadCheckpoint(out SaveData data) =>
            TryReadSave(CheckpointPath, out data) && data.playerStats.health > 0f
            && !string.IsNullOrEmpty(data.scenePath);

        private bool HasFailed => gameController != null && gameController.HasFailed;
        private bool HasPreySpawner => preySpawner != null && preySpawner.isActiveAndEnabled;
        private bool HasStory => story != null && story.isActiveAndEnabled;
        private bool HasHunter => hunter != null;
        private bool CanSaveProgress => !HasFailed && (cub == null || cub.GetStats().IsAlive());

        private static string CheckpointPath => Path.Combine(Application.persistentDataPath, CheckpointFileName);
        private static string BeforeRavinePath => Path.Combine(Application.persistentDataPath, "before-ravine.json");

        private void Awake()
        {
            clock = GetComponent<GameClock>();
            dayProgression = GetComponent<DayProgression>();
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
            playerInventory = playerStats.GetComponent<PlayerInventory>();
            playerUpgrades = playerStats.GetComponent<PlayerUpgrades>();

            SceneReferences.TryFindUnique(SceneReferences.DenTag, this, out den, false);
            SceneReferences.TryFindUnique(SceneReferences.InventoryPanelTag, this, out panel, false);
            SceneReferences.TryFindUnique(SceneReferences.CubTag, this, out cub, false);
            if (cub != null) cubCare = cub.GetComponent<CubCare>();
            SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out gameController, false);
            bridge = FindFirstObjectByType<BridgeSequence>();
            SceneReferences.TryFindUnique(SceneReferences.PreySpawnerTag, this, out preySpawner, false);
            SceneReferences.TryFindUnique(SceneReferences.StoryControllerTag, this, out story, false);
            hunter = HunterController.Find(this);
            if (gameConfig == null && playerInventory != null) gameConfig = playerInventory.Config;
            bool requested = checkpointRequested;
            checkpointRequested = false;
            startingScene = true;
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
            if (!TryCreateCheckpoint())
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

        internal bool TryCreateRavineCheckpoint(RavineCheckpoint checkpoint, PlayerMovementSaveData pose,
            PlayerStatsSaveData entryPlayerStats, CubStatsSaveData entryCubStats) =>
            TryCreateCheckpoint(checkpoint, pose, entryPlayerStats, entryCubStats);

        private bool TryCreateCheckpoint(RavineCheckpoint checkpoint, PlayerMovementSaveData pose,
            PlayerStatsSaveData entryPlayerStats = null, CubStatsSaveData entryCubStats = null)
        {
            if (!isActiveAndEnabled || !CanSaveProgress)
                return false;

            SaveData data = CreateSaveData();
            data.ravineCheckpoint = checkpoint;
            Camera camera = Camera.main;
            if (camera != null && camera.TryGetComponent(out PlayerCamera playerCamera))
                data.preview = playerCamera.GetSavePreview(checkpoint == RavineCheckpoint.None);
            if (checkpoint == RavineCheckpoint.Entrance)
            {
                data.ravineEntryPlayerStats = entryPlayerStats;
                data.ravineEntryCubStats = entryCubStats;
            }
            if (pose != null) data.playerMovement = pose;
            if (checkpoint == RavineCheckpoint.Entrance && latestCheckpoint != null
                && latestCheckpoint.ravineCheckpoint != RavineCheckpoint.Entrance)
            {
                if (!WriteSave(BeforeRavinePath, latestCheckpoint)) return false;
                SavePreview.Copy(CheckpointFileName, Path.GetFileName(BeforeRavinePath));
            }
            if (!WriteSave(CheckpointPath, data))
                return false;

            latestCheckpoint = data;
            if (previewCapture != null) StopCoroutine(previewCapture);
            previewCapture = null;
            SavePreview.Delete(CheckpointFileName);
            if (camera != null && data.preview != null)
                previewCapture = StartCoroutine(CaptureCheckpointPreview(camera, data));
            return true;
        }

        private IEnumerator CaptureCheckpointPreview(Camera camera, SaveData data)
        {
            yield return new WaitForEndOfFrame();
            if (latestCheckpoint == data && camera != null)
            {
                if (SavePreview.Capture(camera, data.preview, CheckpointFileName)
                    && data.ravineCheckpoint == RavineCheckpoint.None)
                    SavePreview.Copy(CheckpointFileName, "menu-den.json");
            }
            previewCapture = null;
        }

        internal void CancelRavineEntranceCheckpoint()
        {
            if (latestCheckpoint == null || latestCheckpoint.ravineCheckpoint != RavineCheckpoint.Entrance) return;
            if (TryReadSave(BeforeRavinePath, out SaveData previous) && ValidateState(previous)
                && previous.ravineCheckpoint != RavineCheckpoint.Entrance)
            {
                if (WriteSave(CheckpointPath, previous))
                {
                    latestCheckpoint = previous;
                    SavePreview.Copy(Path.GetFileName(BeforeRavinePath), CheckpointFileName);
                }
                return;
            }

            try
            {
                DeleteSavedCheckpoint();
                latestCheckpoint = null;
            }
            catch (IOException exception)
            {
                Debug.LogWarning("Vstupný checkpoint sa nepodarilo odstrániť: " + exception.Message, this);
            }
            catch (UnauthorizedAccessException exception)
            {
                Debug.LogWarning("Vstupný checkpoint sa nepodarilo odstrániť: " + exception.Message, this);
            }
        }

        public bool TryLoadCheckpoint(out SaveData data)
        {
            return TryReadSave(CheckpointPath, out data);
        }

        public SaveEntry GetCheckpointEntry() => DescribeCheckpoint(latestCheckpoint);

        public SaveEntry GetFailureCheckpointEntry() => TryGetFailureCheckpoint(out SaveData data) ? DescribeCheckpoint(data) : null;

        private static SaveKind CheckpointKind(SaveData data) => data.ravineCheckpoint switch
        {
            RavineCheckpoint.Entrance => SaveKind.RavineEntrance,
            RavineCheckpoint.Midpoint => SaveKind.RavineMidpoint,
            RavineCheckpoint.Takeoff => SaveKind.RavineTakeoff,
            _ => SaveKind.Morning
        };

        internal static SaveEntry DescribeCheckpoint(SaveData data) => data == null ? null : new SaveEntry(CheckpointFileName, CheckpointKind(data),
            data.progress.currentDay, data.clock.timeOfDay, data.savedAtUtcTicks);

        public bool TryRestoreLatestCheckpoint() =>
            isActiveAndEnabled && !HasFailed && latestCheckpoint != null && TryRestoreGame(latestCheckpoint, false, wakeAtDen: true);

        public bool TryRestoreAfterMotherDeath()
        {
            if (!isActiveAndEnabled || HasFailed || latestCheckpoint == null)
                return false;

            SaveData data = CreateSaveData();
            data.progress = latestCheckpoint.progress;
            data.clock = latestCheckpoint.clock;
            data.playerStats = latestCheckpoint.playerStats;
            data.playerMovement = latestCheckpoint.playerMovement;
            data.cubStats = latestCheckpoint.cubStats;
            data.cubMovement = latestCheckpoint.cubMovement;
            if (data.hasInventory)
                LoseHalfOfItems(data.inventory);

            return TryRestoreGame(data, false, wakeAtDen: true);
        }

        private static void LoseHalfOfItems(ContainerSaveData inventory)
        {
            var carried = new List<(SlotSaveData slot, ItemSaveData item)>();
            foreach (SlotSaveData slot in inventory.slots)
            {
                foreach (ItemSaveData item in slot.items)
                    carried.Add((slot, item));
            }

            int lostCount = carried.Count / 2;
            for (int i = 0; i < lostCount; i++)
            {
                int index = UnityEngine.Random.Range(0, carried.Count);
                carried[index].slot.items.Remove(carried[index].item);
                carried.RemoveAt(index);
            }
        }

        public bool TryGetFailureCheckpoint(out SaveData data)
        {
            return TryLoadCheckpoint(out data) && ValidateState(data) && data.playerStats.health > 0f;
        }

        public bool TryRestoreFailureCheckpoint()
        {
            // the failure path bypasses den access and skips backing up the failed run
            if (!isActiveAndEnabled || !HasFailed || !TryGetFailureCheckpoint(out SaveData data)
                || !TryRestoreGame(data, false, true)) return false;
            latestCheckpoint = data;
            return true;
        }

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
                denUpgrades = den != null && den.Upgrades != null ? den.Upgrades.CaptureState() : new DenUpgradesSaveData(),
                hasPlayerUpgrades = playerUpgrades != null,
                playerUpgrades = playerUpgrades != null ? playerUpgrades.CaptureState() : null,
                hasWorldItems = world != null,
                world = world != null ? world.CaptureState() : null,
                prey = HasPreySpawner ? preySpawner.CaptureState() : null,
                story = HasStory ? story.CaptureState() : null,
                hunter = HasHunter ? hunter.CaptureState() : null,
                progress = dayProgression.CaptureState(),
                clock = clock.CaptureState(),
                hasCub = cub != null,
                cubStats = cub != null ? cub.GetStats().CaptureState() : null,
                cubMovement = cub != null ? cub.CaptureState() : null,
                playerStats = playerStats.CaptureState(),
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
            if (cubCare != null) cubCare.StopNursing();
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
            if (decay != null) decay.BeginRestore();
            bool wasRunning = clock.IsRunning();
            clock.SetRunning(false);
            try
            {
                if (den != null) den.CancelSleep(false);
                if (bridge != null) bridge.ResetCrossing();
                dayProgression.RestoreState(data.progress);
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
                }
                if (data.hasWorldItems) world.CommitRestore(prepared);
                if (HasPreySpawner) preySpawner.RestoreState(data.prey);
                if (HasStory) story.RestoreState(data.story, data.ravineCheckpoint != RavineCheckpoint.None);
                if (HasHunter) hunter.RestoreState(data.hunter);
                // restore supplies before stats because carried weight affects stamina capacity
                playerStats.RestoreState(data.playerStats);
                if (data.hasCub)
                {
                    cub.RestoreState(data.cubMovement);
                    cub.GetStats().RestoreState(data.cubStats);
                }
                Physics.SyncTransforms();
                if (data.ravineCheckpoint != RavineCheckpoint.None)
                    bridge.ResumeCheckpoint(data.ravineCheckpoint, data.ravineEntryPlayerStats, data.ravineEntryCubStats);
                RefreshCamera(data.ravineCheckpoint != RavineCheckpoint.None ? data.preview : null);
            }
            finally
            {
                if (decay != null) decay.EndRestore();
                clock.SetRunning(wasRunning);
            }
            if (wakeAtDen && data.ravineCheckpoint == RavineCheckpoint.None && den != null)
            {
                den.WakeAtCheckpoint(startingScene);
                RefreshCamera();
            }
            return true;
        }

        public bool TrySaveManual()
        {
            if (cubCare != null) cubCare.StopNursing();
            if (!isActiveAndEnabled || !CanSaveProgress || den == null || !den.CanSaveManually()) return false;
            var previous = GetManualHistory();
            SaveData data = CreateSaveData();
            if (previous.Count > 0) data.savedAtUtcTicks = Math.Max(data.savedAtUtcTicks, previous[0].SavedAtUtcTicks + 1);
            string path = Path.Combine(Application.persistentDataPath, "manual-" + Guid.NewGuid().ToString("N") + ".json");
            if (!WriteSave(path, data)) return false;
            // prune history only after the new save is written and verified
            for (int i = ManualHistoryCount - 1; i < previous.Count; i++)
            {
                try { File.Delete(Path.Combine(Application.persistentDataPath, previous[i].Id)); }
                catch (Exception exception) { Debug.LogWarning("Stare ulozenie sa nepodarilo odstranit: " + exception.Message, this); }
            }
            return true;
        }

        public List<SaveEntry> GetLoadEntries()
        {
            var history = GetManualHistory();
            if (history.Count > ManualHistoryCount) history.RemoveRange(ManualHistoryCount, history.Count - ManualHistoryCount);
            AddEntry(history, CheckpointPath, SaveKind.Morning);
            AddEntry(history, RecoveryPath, SaveKind.Recovery);
            return history;
        }

        public bool TryRestoreSelected(string id)
        {
            if (cubCare != null) cubCare.StopNursing();
            if (!isActiveAndEnabled || HasFailed || den == null || !den.CanSaveManually()) return false;
            // accept only an entry from the save list
            SaveEntry selected = GetLoadEntries().Find(entry => entry.Id == id);
            if (selected == null || !TryReadSave(Path.Combine(Application.persistentDataPath, selected.Id), out SaveData data))
                return false;

            bool checkpoint = selected.Id == CheckpointFileName;
            if (!TryRestoreGame(data, true, wakeAtDen: checkpoint)) return false;
            if (checkpoint) latestCheckpoint = data;
            return true;
        }

        private List<SaveEntry> GetManualHistory()
        {
            var history = new List<SaveEntry>();
            try
            {
                if (Directory.Exists(Application.persistentDataPath))
                    foreach (string path in Directory.GetFiles(Application.persistentDataPath, "manual-*.json"))
                        AddEntry(history, path, SaveKind.Manual);
                // keep the legacy manual.json as a valid save entry
                AddEntry(history, Path.Combine(Application.persistentDataPath, "manual.json"), SaveKind.Manual);
            }
            catch (Exception exception) { Debug.LogWarning("Zoznam ulozeni nie je dostupny: " + exception.Message, this); }
            history.Sort((first, second) =>
            {
                int order = second.SavedAtUtcTicks.CompareTo(first.SavedAtUtcTicks);
                return order != 0 ? order : string.CompareOrdinal(first.Id, second.Id);
            });
            return history;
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
            entries.Add(new SaveEntry(Path.GetFileName(path), kind, data.progress.currentDay, data.clock.timeOfDay, ticks));
        }

        private bool ValidateState(SaveData data)
        {
            if (!IsValid(data) || data.scenePath != gameObject.scene.path || gameConfig == null) return false;
            if (data.ravineCheckpoint != RavineCheckpoint.None
                && (bridge == null || data.playerStats.health <= 0f || !bridge.TryGetCheckpointPose(data.ravineCheckpoint, out _)))
                return false;
            // avoid inventing full cub needs when loading older data without a cub
            if (data.hasCub != (cub != null) || (data.version < 3 && cub != null)) return false;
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
            SavePreview.Delete(CheckpointFileName);
            SavePreview.Delete(Path.GetFileName(BeforeRavinePath));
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

            return IsValid(data);
        }

        private static bool IsValid(SaveData data)
        {
            return data != null && (data.version == 2 || data.version == SaveData.CurrentVersion)
                && data.progress != null && data.clock != null
                && data.playerStats != null && data.playerMovement != null
                && data.savedAtUtcTicks >= 0 && data.savedAtUtcTicks < DateTime.MaxValue.Ticks
                && data.progress.currentDay >= 1
                && WorldController.Finite(data.clock.elapsedTime) && data.clock.elapsedTime >= 0f
                && WorldController.Finite(data.clock.timeOfDay)
                && WorldController.Finite(data.playerMovement.position) && WorldController.Finite(data.playerMovement.rotation)
                && WorldController.Finite(data.playerStats.health) && WorldController.Finite(data.playerStats.satiety)
                && WorldController.Finite(data.playerStats.hydration) && WorldController.Finite(data.playerStats.stamina)
                && WorldController.Finite(data.playerStats.dailyEnergy)
                && (!data.hasCub || (data.version >= 3 && IsValidCub(data)))
                && (data.preview == null || (WorldController.Finite(data.preview.position)
                    && WorldController.Finite(data.preview.rotation) && WorldController.Finite(data.preview.fieldOfView)
                    && data.preview.fieldOfView >= 1f && data.preview.fieldOfView < 180f));
        }

        private static bool IsValidCub(SaveData data)
        {
            return data.cubStats != null && data.cubMovement != null
                && WorldController.Finite(data.cubStats.health) && data.cubStats.health > 0f
                && WorldController.Finite(data.cubStats.satiety) && data.cubStats.satiety >= 0f
                && WorldController.Finite(data.cubStats.hydration) && data.cubStats.hydration >= 0f
                && Enum.IsDefined(typeof(CubStage), data.cubMovement.stage)
                && WorldController.Finite(data.cubMovement.position) && WorldController.Finite(data.cubMovement.rotation);
        }
    }
}
