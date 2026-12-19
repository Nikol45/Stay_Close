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
        [Tooltip("Share of the weekly count of each kind, except chickens, that is restored at 0:00.")]
        [SerializeField, Range(0f, 1f)] private float midnightRespawnShare = 0.5f;
        [Tooltip("Missing animals return at midnight only at spawn spots farther than this from the fox.")]
        [SerializeField, Min(0f)] private float midnightRespawnMinDistance = 10f;
        private const string ExtraSuffix = "_Extra";

        private GameClock clock;
        private Transform player;
        private int lastMidnight;
        private float checkedRestoredAt = float.NaN;

        private readonly Dictionary<string, PreyController> spawnedPrey = new Dictionary<string, PreyController>();
        private readonly HashSet<string> capturedSpawnIds = new HashSet<string>();
        private WeekProgression weekProgression;
        private StoryController story;
        // the current prey was spawned without the other animals because the first hunt was not done yet
        private bool spawnedOnlyFrogs;

        private readonly List<PreyController> debugPrey = new();

        internal void DebugSpawn(PreyController prefab, Vector3 position, Quaternion rotation)
        {
            debugPrey.RemoveAll(prey => prey == null);
            debugPrey.Add(Instantiate(prefab, position, rotation, transform));
        }

        private void Awake()
        {
            if (!SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out weekProgression))
                enabled = false;
            SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out clock, false);
            SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out player, false);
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

        // one animal the week should have: its point, its saved id and where it appears
        private readonly struct PlannedPrey
        {
            public readonly PreySpawnPoint Point;
            public readonly string Id;
            public readonly Vector3 Position;

            public PlannedPrey(PreySpawnPoint point, string id, Vector3 position)
            {
                Point = point;
                Id = id;
                Position = position;
            }
        }

        // adds the prey that should live this week and is not in the world yet, the rest stays where it is
        private void SpawnMissingPrey(int week)
        {
            foreach (List<PlannedPrey> kind in PlanWeek(week))
                foreach (PlannedPrey prey in kind)
                    TrySpawn(prey.Point, prey.Id, prey.Position);
        }

        // Groups the animals of the week by kind. The same points get the same animals every time,
        // so saved catches stay valid.
        private List<List<PlannedPrey>> PlanWeek(int week)
        {
            var plan = new List<List<PlannedPrey>>();
            if (week >= preyDisappearsInWeek)
                return plan;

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
                if (count >= 0) plan.Add(PlanCount(kind.Value, week, count));
                else withoutData.AddRange(kind.Value);
            }

            var single = new List<PlannedPrey>();
            foreach (PreySpawnPoint point in withoutData)
                if (point.IsActiveInWeek(week))
                    single.Add(new PlannedPrey(point, point.SpawnId, point.transform.position));
            if (single.Count > 0) plan.Add(single);
            return plan;
        }

        // Plans the set number of one kind of animal. Points active in this week are used first, the longer
        // living ones before the others. When the week needs more animals than there are points,
        // the points get more animals nearby.
        private List<PlannedPrey> PlanCount(List<PreySpawnPoint> points, int week, int count)
        {
            points.Sort((a, b) =>
            {
                int active = b.IsActiveInWeek(week).CompareTo(a.IsActiveInWeek(week));
                if (active != 0) return active;
                int last = b.LastWeek.CompareTo(a.LastWeek);
                return last != 0 ? last : string.CompareOrdinal(a.SpawnId, b.SpawnId);
            });

            var planned = new List<PlannedPrey>();
            for (int i = 0; i < count && points.Count > 0; i++)
            {
                PreySpawnPoint point = points[i % points.Count];
                int round = i / points.Count;
                if (round == 0)
                    planned.Add(new PlannedPrey(point, point.SpawnId, point.transform.position));
                else
                    planned.Add(new PlannedPrey(point, point.SpawnId + ExtraSuffix + (round > 1 ? round.ToString() : ""),
                        ExtraPosition(point, round)));
            }
            return planned;
        }

        // At 0:00 every kind except chickens comes back to half of its weekly count. Living animals stay,
        // only the missing ones appear, and never close to the fox.
        private void RespawnAtMidnight()
        {
            RememberCapturedPrey();
            if (player == null) SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out player, false);
            Vector3? fox = player != null ? player.position : (Vector3?)null;
            foreach (List<PlannedPrey> plannedKind in PlanWeek(weekProgression.GetCurrentWeek()))
            {
                List<PlannedPrey> kind = plannedKind.FindAll(prey => !IsChicken(prey.Point));
                if (kind.Count == 0) continue;
                int wanted = Mathf.CeilToInt(kind.Count * midnightRespawnShare);
                int alive = kind.FindAll(prey => spawnedPrey.TryGetValue(prey.Id, out PreyController living) && living != null).Count;
                foreach (PlannedPrey prey in kind)
                {
                    if (alive >= wanted) break;
                    if (!capturedSpawnIds.Contains(prey.Id)) continue;
                    if (fox.HasValue && Vector3.Distance(fox.Value, prey.Position) <= midnightRespawnMinDistance) continue;
                    capturedSpawnIds.Remove(prey.Id);
                    spawnedPrey.Remove(prey.Id);
                    Spawn(prey.Point, prey.Id, prey.Position);
                    if (spawnedPrey.ContainsKey(prey.Id)) alive++;
                }
            }
        }

        private void Update()
        {
            // the count grows by one every 0:00, also when the night is slept through
            if (clock == null) return;
            int midnight = clock.MidnightsPassed;
            if (clock.RestoredAt != checkedRestoredAt)
            {
                checkedRestoredAt = clock.RestoredAt;
                lastMidnight = midnight;
                return;
            }
            if (midnight > lastMidnight)
            {
                lastMidnight = midnight;
                RespawnAtMidnight();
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

        private static bool IsChicken(PreySpawnPoint point) =>
            point.PreyPrefab != null && point.PreyPrefab.GetComponent<ChickenController>() != null;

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
            foreach (PreyController prey in debugPrey)
            {
                if (prey == null) continue;
                prey.gameObject.SetActive(false);
                Destroy(prey.gameObject);
            }
            debugPrey.Clear();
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
