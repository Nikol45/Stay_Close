// spravuje výskyt a obnovu koristi v oblastiach

using System.Collections.Generic;
using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Data;
using StayClose.Game.Save;
using StayClose.Game.Story;
using StayClose.Game.World;

namespace StayClose.Game.Animals
{
    [DisallowMultipleComponent]
    public class PreySpawner : MonoBehaviour
    {
        [SerializeField, Min(1)] private int preyDisappearsInWeek = 4;
        [Tooltip("Distance range of an extra animal from its spawn point, used when a week needs more animals than there are points.")]
        [SerializeField] private Vector2 extraPreyDistance = new Vector2(1.5f, 3f);
        private const string ExtraSuffix = "_Extra";

        private readonly Dictionary<string, PreyController> spawnedPrey = new Dictionary<string, PreyController>();
        private readonly HashSet<string> capturedSpawnIds = new HashSet<string>();
        private WeekProgression weekProgression;
        private StoryController story;
        // the current prey was spawned without the other animals because the first hunt was not done yet
        private bool spawnedOnlyFrogs;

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
            if (!SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out weekProgression))
                enabled = false;
        }

        private void Start()
        {
            weekProgression.WeekStarted += HandleWeekStarted;
            if (SceneReferences.TryFindUnique(SceneReferences.StoryControllerTag, this, out story, false))
                story.ProgressChanged += HandleProgressChanged;
            SpawnPreyForWeek(weekProgression.GetCurrentWeek());
        }

        private void OnDestroy()
        {
            if (weekProgression != null)
                weekProgression.WeekStarted -= HandleWeekStarted;
            if (story != null)
                story.ProgressChanged -= HandleProgressChanged;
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

            SpawnPreyForWeek(weekProgression.GetCurrentWeek());
        }

        private void HandleWeekStarted(int week)
        {
            capturedSpawnIds.Clear();
            SpawnPreyForWeek(week);
        }

        private bool OnlyFrogs => story != null && story.OnlyFrogsSpawn;

        private void SpawnPreyForWeek(int week)
        {
            RemoveSpawnedPrey();
            spawnedOnlyFrogs = OnlyFrogs;
            SpawnMissingPrey(week);
        }

        // adds the prey that should live this week and is not in the world yet, the rest stays where it is
        private void SpawnMissingPrey(int week)
        {
            if (week >= preyDisappearsInWeek)
                return;

            // the same points get the same animals every time, so saved catches stay valid
            var kinds = new Dictionary<PreyData, List<PreySpawnPoint>>();
            var withoutData = new List<PreySpawnPoint>();
            foreach (PreySpawnPoint point in FindSpawnPoints())
            {
                if (spawnedOnlyFrogs && !IsFrog(point))
                    continue;
                PreyData data = point.PreyPrefab != null ? point.PreyPrefab.Data : null;
                if (data == null) { withoutData.Add(point); continue; }
                if (!kinds.TryGetValue(data, out List<PreySpawnPoint> list)) kinds[data] = list = new List<PreySpawnPoint>();
                list.Add(point);
            }

            foreach (KeyValuePair<PreyData, List<PreySpawnPoint>> kind in kinds)
            {
                int count = kind.Key.GetSpawnCount(week);
                if (count >= 0) SpawnCount(kind.Value, week, count);
                else withoutData.AddRange(kind.Value);
            }
            foreach (PreySpawnPoint point in withoutData)
                if (point.IsActiveInWeek(week))
                    TrySpawn(point, point.SpawnId, point.transform.position);
        }

        // Spawns the set number of one kind of animal. Points active in this week are used first, the longer
        // living ones before the others. When the week needs more animals than there are points,
        // the points get more animals nearby.
        private void SpawnCount(List<PreySpawnPoint> points, int week, int count)
        {
            points.Sort((a, b) =>
            {
                int active = b.IsActiveInWeek(week).CompareTo(a.IsActiveInWeek(week));
                if (active != 0) return active;
                int last = b.LastWeek.CompareTo(a.LastWeek);
                return last != 0 ? last : string.CompareOrdinal(a.SpawnId, b.SpawnId);
            });

            for (int i = 0; i < count && points.Count > 0; i++)
            {
                PreySpawnPoint point = points[i % points.Count];
                int round = i / points.Count;
                if (round == 0)
                    TrySpawn(point, point.SpawnId, point.transform.position);
                else
                    TrySpawn(point, point.SpawnId + ExtraSuffix + (round > 1 ? round.ToString() : ""), ExtraPosition(point, round));
            }
        }

        private void TrySpawn(PreySpawnPoint point, string id, Vector3 wanted)
        {
            if (!capturedSpawnIds.Contains(id) && !spawnedPrey.ContainsKey(id))
                Spawn(point, id, wanted);
        }

        // a fixed spot near the spawn point, different for each point
        private Vector3 ExtraPosition(PreySpawnPoint point, int round)
        {
            int seed = 16 + round;
            foreach (char letter in point.SpawnId) seed = seed * 31 + letter;
            var random = new System.Random(seed);
            float angle = (float)random.NextDouble() * Mathf.PI * 2f;
            float distance = Mathf.Lerp(extraPreyDistance.x, extraPreyDistance.y, (float)random.NextDouble());
            return point.transform.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * distance;
        }

        private static bool IsFrog(PreySpawnPoint point) =>
            point.PreyPrefab != null && point.PreyPrefab.GetComponent<FrogController>() != null;

        private void HandleProgressChanged()
        {
            if (spawnedOnlyFrogs == OnlyFrogs) return;
            if (spawnedOnlyFrogs)
            {
                // the first hunt is done: the other animals appear, the frogs stay where they are
                RememberCapturedPrey();
                spawnedOnlyFrogs = false;
                SpawnMissingPrey(weekProgression.GetCurrentWeek());
            }
            else
            {
                // a loaded checkpoint from before the first hunt
                SpawnPreyForWeek(weekProgression.GetCurrentWeek());
            }
        }

        private void Spawn(PreySpawnPoint point, string id, Vector3 wanted)
        {
            if (point.PreyPrefab == null)
            {
                Debug.LogWarning("PreySpawner: Spawn point '" + point.SpawnId + "' has no prey prefab.", point);
                return;
            }

            if (!SpawnPoint.TryFindNavMeshPosition(wanted, out Vector3 position))
            {
                Debug.LogWarning("PreySpawner: Spawn point '" + id + "' is too far from the NavMesh.", point);
                return;
            }

            PreyController prey = Instantiate(point.PreyPrefab, position, point.transform.rotation, transform);
            prey.name = id;
            spawnedPrey.Add(id, prey);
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
