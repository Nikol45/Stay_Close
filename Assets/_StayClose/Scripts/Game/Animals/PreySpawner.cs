// spravuje výskyt a obnovu koristi v oblastiach

using System.Collections.Generic;
using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Save;
using StayClose.Game.Story;
using StayClose.Game.World;

namespace StayClose.Game.Animals
{
    [DisallowMultipleComponent]
    public class PreySpawner : MonoBehaviour
    {
        [SerializeField, Min(1)] private int preyDisappearsInWeek = 4;
        [Tooltip("Share of the spawn points that get one more animal nearby in the first week (0.5 = 50 % more prey).")]
        [SerializeField, Range(0f, 1f)] private float firstWeekExtraShare = 0.5f;
        [Tooltip("Distance range of the extra first week animal from its spawn point.")]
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

            List<PreySpawnPoint> points = FindSpawnPoints();
            // the same points get the extra animal every time, so saved catches stay valid
            points.Sort((a, b) => string.CompareOrdinal(a.SpawnId, b.SpawnId));
            float extras = 0f;
            foreach (PreySpawnPoint point in points)
            {
                if (!point.IsActiveInWeek(week))
                    continue;
                bool extra = false;
                if (week == 1)
                {
                    extras += firstWeekExtraShare;
                    extra = extras >= 1f;
                    if (extra) extras -= 1f;
                }
                if (spawnedOnlyFrogs && !IsFrog(point))
                    continue;

                TrySpawn(point, point.SpawnId, point.transform.position);
                if (extra)
                    TrySpawn(point, point.SpawnId + ExtraSuffix, ExtraPosition(point));
            }
        }

        private void TrySpawn(PreySpawnPoint point, string id, Vector3 wanted)
        {
            if (!capturedSpawnIds.Contains(id) && !spawnedPrey.ContainsKey(id))
                Spawn(point, id, wanted);
        }

        // a fixed spot near the spawn point, different for each point
        private Vector3 ExtraPosition(PreySpawnPoint point)
        {
            int seed = 17;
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
