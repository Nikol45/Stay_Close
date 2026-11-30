// spravuje výskyt a obnovu koristi v oblastiach

using System.Collections.Generic;
using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Save;
using StayClose.Game.World;

namespace StayClose.Game.Animals
{
    [DisallowMultipleComponent]
    public class PreySpawner : MonoBehaviour
    {
        [SerializeField, Min(1)] private int preyDisappearsOnDay = 10;

        private readonly Dictionary<string, PreyController> spawnedPrey = new Dictionary<string, PreyController>();
        private readonly HashSet<string> capturedSpawnIds = new HashSet<string>();
        private DayProgression dayProgression;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private readonly List<PreyController> debugPrey = new();

        internal void DebugSpawn(PreyController prefab, Vector3 position, Quaternion rotation)
        {
            debugPrey.RemoveAll(prey => prey == null);
            debugPrey.Add(Instantiate(prefab, position, rotation, transform));
        }
#endif

        private void Awake()
        {
            if (!SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out dayProgression))
                enabled = false;
        }

        private void Start()
        {
            dayProgression.DayStarted += HandleDayStarted;
            SpawnPreyForDay(dayProgression.GetCurrentDay());
        }

        private void OnDestroy()
        {
            if (dayProgression != null)
                dayProgression.DayStarted -= HandleDayStarted;
        }

        public PreySaveData CaptureState()
        {
            RememberCapturedPrey();
            return new PreySaveData { capturedSpawnIds = new List<string>(capturedSpawnIds) };
        }

        public void RestoreState(PreySaveData data)
        {
            capturedSpawnIds.Clear();
            if (data != null && data.capturedSpawnIds != null)
                capturedSpawnIds.UnionWith(data.capturedSpawnIds);

            SpawnPreyForDay(dayProgression.GetCurrentDay());
        }

        private void HandleDayStarted(int day)
        {
            capturedSpawnIds.Clear();
            SpawnPreyForDay(day);
        }

        private void SpawnPreyForDay(int day)
        {
            RemoveSpawnedPrey();

            if (day >= preyDisappearsOnDay)
                return;

            foreach (PreySpawnPoint point in FindSpawnPoints())
            {
                if (point.IsActiveOnDay(day) && !capturedSpawnIds.Contains(point.SpawnId))
                    Spawn(point);
            }
        }

        private void Spawn(PreySpawnPoint point)
        {
            if (point.PreyPrefab == null)
            {
                Debug.LogWarning("PreySpawner: Spawn point '" + point.SpawnId + "' has no prey prefab.", point);
                return;
            }

            if (!SpawnPoint.TryFindNavMeshPosition(point.transform.position, out Vector3 position))
            {
                Debug.LogWarning("PreySpawner: Spawn point '" + point.SpawnId + "' is too far from the NavMesh.", point);
                return;
            }

            PreyController prey = Instantiate(point.PreyPrefab, position, point.transform.rotation, transform);
            prey.name = point.SpawnId;
            spawnedPrey.Add(point.SpawnId, prey);
        }

        private void RememberCapturedPrey()
        {
            foreach (KeyValuePair<string, PreyController> pair in spawnedPrey)
            {
                if (pair.Value == null)
                    capturedSpawnIds.Add(pair.Key);
            }
        }

        private void RemoveSpawnedPrey()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            foreach (PreyController prey in debugPrey)
            {
                if (prey == null) continue;
                prey.gameObject.SetActive(false);
                Destroy(prey.gameObject);
            }
            debugPrey.Clear();
#endif
            foreach (PreyController prey in spawnedPrey.Values)
            {
                if (prey == null)
                    continue;

                prey.gameObject.SetActive(false);
                Destroy(prey.gameObject);
            }

            spawnedPrey.Clear();
        }

        private List<PreySpawnPoint> FindSpawnPoints()
        {
            var points = new List<PreySpawnPoint>();
            var usedIds = new HashSet<string>();

            foreach (GameObject candidate in SceneReferences.FindAllTagged(SceneReferences.PreySpawnPointTag))
            {
                if (!candidate.TryGetComponent(out PreySpawnPoint point))
                    continue;

                if (string.IsNullOrWhiteSpace(point.SpawnId) || !usedIds.Add(point.SpawnId))
                {
                    Debug.LogError("PreySpawner: Prey spawn point '" + candidate.name + "' needs a unique Spawn Id.", candidate);
                    continue;
                }

                points.Add(point);
            }

            return points;
        }
    }
}
