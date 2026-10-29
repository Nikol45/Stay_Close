// spravuje ukladanie a načítanie hry

using System;
using System.IO;
using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Inventory;
using StayClose.Game.Player;
using StayClose.Game.World;

namespace StayClose.Game.Save
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(GameClock), typeof(DayProgression))]
    public class SaveManager : MonoBehaviour
    {
        private const string CheckpointFileName = "checkpoint.json";

        [Tooltip("Pri spusteni sceny pokracuje z posledneho ulozeneho checkpointu.")]
        [SerializeField] private bool loadCheckpointOnStart = true;

        private GameClock clock;
        private DayProgression dayProgression;
        private PlayerStats playerStats;
        private PlayerController playerController;
        private PlayerInventory playerInventory;
        private SaveData latestCheckpoint;

        private static string CheckpointPath => Path.Combine(Application.persistentDataPath, CheckpointFileName);

        private void Awake()
        {
            clock = GetComponent<GameClock>();
            dayProgression = GetComponent<DayProgression>();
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

            if (loadCheckpointOnStart && TryLoadCheckpoint(out SaveData data))
            {
                RestoreGame(data);
                latestCheckpoint = data;
            }
            else
            {
                // bez ulozenia sa smrt vracia na zaciatok prveho dna
                latestCheckpoint = CreateSaveData();
            }
        }

        public bool TryCreateCheckpoint()
        {
            if (!isActiveAndEnabled)
                return false;

            SaveData data = CreateSaveData();
            if (!WriteSave(CheckpointPath, data))
                return false;

            latestCheckpoint = data;
            return true;
        }

        public bool TryLoadCheckpoint(out SaveData data)
        {
            return TryReadSave(CheckpointPath, out data);
        }

        public bool TryRestoreLatestCheckpoint()
        {
            if (!isActiveAndEnabled || latestCheckpoint == null)
                return false;

            RestoreGame(latestCheckpoint);
            return true;
        }

        public SaveData CreateSaveData()
        {
            SaveData data = new SaveData
            {
                progress = dayProgression.CaptureState(),
                clock = clock.CaptureState(),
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
            dayProgression.RestoreState(data.progress);
            clock.RestoreState(data.clock);
            playerStats.RestoreState(data.playerStats);

            if (playerController != null)
                playerController.Teleport(data.playerMovement.position, data.playerMovement.rotation);
            else
                playerStats.transform.SetPositionAndRotation(data.playerMovement.position, data.playerMovement.rotation);

            if (data.hasInventory && playerInventory != null)
                playerInventory.RestoreState(data.inventory);
        }

        // nova hra zacina bez stareho checkpointu
        [ContextMenu("Delete Checkpoint")]
        public void DeleteCheckpoint()
        {
            DeleteSavedCheckpoint();
        }

        public static void DeleteSavedCheckpoint()
        {
            if (File.Exists(CheckpointPath))
                File.Delete(CheckpointPath);
        }

        private bool WriteSave(string path, SaveData data)
        {
            string tempPath = path + ".tmp";

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(tempPath, JsonUtility.ToJson(data, true));

                // stary checkpoint nahradime az po overeni noveho suboru
                if (!TryReadSave(tempPath, out _))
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

        private bool TryReadSave(string path, out SaveData data)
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
                Debug.LogError("SaveManager: Checkpoint could not be read. " + exception.Message, this);
                return false;
            }

            return IsValid(data);
        }

        private static bool IsValid(SaveData data)
        {
            return data != null && data.version == SaveData.CurrentVersion
                && data.progress != null && data.clock != null
                && data.playerStats != null && data.playerMovement != null;
        }
    }
}
