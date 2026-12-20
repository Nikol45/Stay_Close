using System.Collections.Generic;
using StayClose.Game.Core;
using StayClose.Game.Cub;
using StayClose.Game.Data;
using StayClose.Game.Den;
using StayClose.Game.Hunter;
using StayClose.Game.Player;
using StayClose.Game.Story;
using StayClose.Game.World;
using UnityEngine;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    public class CompassBar : MonoBehaviour
    {
        private const float Width = 460f;
        private const float VisibleAngle = 180f;
        private const float MarkerSize = 20f;
        private const float EdgeMargin = 16f;

        private static readonly (string Name, float Angle)[] Directions = { ("S", 0f), ("V", 90f), ("J", 180f), ("Z", 270f) };
        private static readonly Color GoalColor = new Color(1f, 0.74f, 0.31f);

        private const string DenName = "Brloh";
        private const string CubName = "Mláďa";
        private const string PondName = "Jazierko";
        private const string FallenTreeName = "Padnutý strom";
        private static readonly Dictionary<string, string> TriggerNames = new Dictionary<string, string>
        {
            { "Week1_FirstTripToPond", PondName },
            { "Week2_CubToPond", PondName },
            { StoryController.CabinTask, "Chatka" },
            { StormJourney.FindGorge, FallenTreeName }
        };

        private static Sprite diamondSprite;

        private readonly Dictionary<string, Vector3> triggerGoals = new Dictionary<string, Vector3>();
        private Text[] directionLabels;
        private RectTransform denMarker;
        private RectTransform goalMarker;
        // while collecting upgrade materials there can be two areas to go to at once
        private RectTransform areaMarker;
        private readonly Dictionary<string, Vector3> materialAreas = new Dictionary<string, Vector3>();
        private readonly List<(Vector3 Position, string Name)> openAreas = new List<(Vector3, string)>();
        private readonly List<Vector3> meadowSpawns = new();
        private const float MeadowArrivalRadius = 6f;
        private GameHUD hud;
        private StoryController story;
        private Transform mother;
        private Transform coop;
        private DenController den;
        private CubController cub;
        private WorldController world;
        private HunterLoot loot;
        private BridgeSequence bridge;
        private string lastTaskId;
        private float pulseTime;

        internal static void Create(Transform parent, Font font, GameHUD hud, PlayerStats mother, StoryController story)
        {
            if (diamondSprite == null) diamondSprite = CreateDiamondSprite();
            RectTransform bar = UIFactory.Box("Compass", parent, new Vector2(0f, -40f), new Vector2(Width, 26f), new Color(0f, 0f, 0f, 0.4f), false);
            bar.anchorMin = bar.anchorMax = new Vector2(0.5f, 1f);
            var compass = bar.gameObject.AddComponent<CompassBar>();
            compass.hud = hud;
            compass.story = story;
            compass.mother = mother.transform;
            compass.directionLabels = System.Array.ConvertAll(Directions,
                direction => UIFactory.Label(bar, font, direction.Name, Vector2.zero, new Vector2(24f, 24f), 15));
            compass.denMarker = CreateMarker(bar, font, DenName, Color.white, -24f);
            compass.goalMarker = CreateMarker(bar, font, "Goal", GoalColor, 23f);
            compass.areaMarker = CreateMarker(bar, font, "Area", GoalColor, 23f);
        }

        private static RectTransform CreateMarker(RectTransform bar, Font font, string name, Color color, float labelHeight)
        {
            RectTransform marker = UIFactory.Box(name, bar, Vector2.zero, Vector2.zero, Color.clear, false);
            RectTransform diamond = UIFactory.Box("Diamond", marker, Vector2.zero, Vector2.one * MarkerSize, color, false);
            diamond.GetComponent<Image>().sprite = diamondSprite;
            UIFactory.Label(marker, font, name, new Vector2(0f, labelHeight), new Vector2(130f, 20f), 13).color = color;
            marker.gameObject.SetActive(false);
            return marker;
        }

        private static Sprite CreateDiamondSprite()
        {
            const int size = 64;
            const float radius = 30f;
            const float borderWidth = 7f;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = Mathf.Abs(x - 31.5f) + Mathf.Abs(y - 31.5f);
                    float brightness = Mathf.Clamp01((radius - borderWidth - distance) * 0.5f + 0.5f);
                    texture.SetPixel(x, y, new Color(brightness, brightness, brightness, Mathf.Clamp01((radius - distance) * 0.5f + 0.5f)));
                }
            }
            texture.Apply(true, true);
            return Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * 0.5f);
        }

        private void Start()
        {
            SceneReferences.TryFindUnique(SceneReferences.DenTag, this, out den, false);
            SceneReferences.TryFindUnique(SceneReferences.CubTag, this, out cub, false);
            SceneReferences.TryFindUnique(SceneReferences.CoopTag, this, out coop, false);
            SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out world, false);
            loot = FindFirstObjectByType<HunterLoot>();
            bridge = FindFirstObjectByType<BridgeSequence>();
            foreach (StoryTrigger trigger in FindObjectsByType<StoryTrigger>(FindObjectsSortMode.None))
            {
                if (!string.IsNullOrEmpty(trigger.ObjectiveId))
                    triggerGoals[trigger.ObjectiveId] = trigger.Centre;
            }
            FindMaterialAreas();
        }

        private void LateUpdate()
        {
            Camera view = Camera.main;
            if (view == null || mother == null)
                return;

            float heading = view.transform.eulerAngles.y;
            for (int i = 0; i < Directions.Length; i++)
            {
                float offset = GetOffset(Directions[i].Angle, heading);
                directionLabels[i].enabled = Mathf.Abs(offset) < Width * 0.5f - EdgeMargin;
                directionLabels[i].rectTransform.anchoredPosition = new Vector2(offset, 0f);
            }

            WeekTask task = hud.VisibleObjective;
            if (task?.Id == StoryController.CollectMaterialsTask && story.ShowsMaterialCompass
                && !story.MaterialCompassHintDone && IsInMeadow())
                story.ReportMaterialMeadowReached();

            (Vector3? goal, string goalName) = FindGoal(task);
            Vector3? secondArea = null;
            if (task != null && task.Goal == TaskGoal.CollectDenMaterials && FindOpenAreas(task))
            {
                goal = openAreas.Count > 0 ? openAreas[0].Position : den != null ? den.EntrancePosition : null;
                goalName = openAreas.Count > 0 ? openAreas[0].Name : DenName;
                if (openAreas.Count > 1) secondArea = openAreas[1].Position;
                SetLabel(areaMarker, openAreas.Count > 1 ? openAreas[1].Name : string.Empty);
            }
            SetLabel(goalMarker, goalName);
            PlaceMarker(goalMarker, goal, heading);
            PlaceMarker(areaMarker, secondArea, heading);
            PulseNewGoal(task?.Id);
            bool goalInDen = den != null && goal == den.EntrancePosition;
            PlaceMarker(denMarker, den != null && !goalInDen ? den.EntrancePosition : null, heading);
        }

        // A new task makes its marker beat three times so the player notices where to go.
        private void PulseNewGoal(string taskId)
        {
            if (taskId != lastTaskId)
            {
                pulseTime = taskId != null ? 1.2f : 0f;
                lastTaskId = taskId;
            }
            if (pulseTime <= 0f)
            {
                goalMarker.localScale = Vector3.one;
                return;
            }
            pulseTime -= Time.unscaledDeltaTime;
            float left = Mathf.Clamp01(pulseTime / 1.2f);
            goalMarker.localScale = Vector3.one * (1f + 0.6f * left * Mathf.Abs(Mathf.Sin((1f - left) * Mathf.PI * 3f)));
        }

        private void PlaceMarker(RectTransform marker, Vector3? target, float heading)
        {
            marker.gameObject.SetActive(target.HasValue);
            if (!target.HasValue)
                return;

            Vector3 way = target.Value - mother.position;
            float limit = Width * 0.5f - EdgeMargin;
            float offset = GetOffset(Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, heading);
            marker.anchoredPosition = new Vector2(Mathf.Clamp(offset, -limit, limit), 0f);
        }

        private static void SetLabel(RectTransform marker, string text)
        {
            Text label = marker.GetComponentInChildren<Text>(true);
            if (label != null && label.text != text) label.text = text;
        }

        // Flat stones are also at the ponds, but the marker leads to the middle of the meadow.
        private static readonly Dictionary<string, (string Area, string Name)> MaterialPlaces = new Dictionary<string, (string, string)>
        {
            { "DryGrass", ("DryGrass", "Lúka") },
            { "FlatStone", ("DryGrass", "Lúka") }
        };

        private void FindMaterialAreas()
        {
            var sums = new Dictionary<string, (Vector3 Sum, int Count)>();
            foreach (ResourceSpawnPoint point in FindObjectsByType<ResourceSpawnPoint>(FindObjectsSortMode.None))
            {
                if (point.Item == null) continue;
                if (point.Item.Id == "DryGrass") meadowSpawns.Add(point.transform.position);
                sums.TryGetValue(point.Item.Id, out var sum);
                sums[point.Item.Id] = (sum.Sum + point.transform.position, sum.Count + 1);
            }
            foreach (var sum in sums)
                materialAreas[sum.Key] = sum.Value.Sum / sum.Value.Count;
        }

        private bool IsInMeadow()
        {
            // Count arrival near any grass spawn, even if the grass at that spot is already gone.
            foreach (Vector3 spot in meadowSpawns)
            {
                Vector3 offset = mother.position - spot;
                if (offset.x * offset.x + offset.z * offset.z <= MeadowArrivalRadius * MeadowArrivalRadius)
                    return true;
            }
            return false;
        }

        // the areas of the materials that are still missing, empty when everything is collected
        private bool FindOpenAreas(WeekTask task)
        {
            openAreas.Clear();
            DenUpgrades upgrades = den != null ? den.Upgrades : null;
            if (upgrades == null) return false;
            foreach (UpgradeData recipe in upgrades.Recipes)
            {
                if (recipe == null || recipe.DenUpgrade != task.DenUpgrade) continue;
                foreach (var requirement in DenUpgrades.GetRequiredMaterials(recipe))
                {
                    if (requirement.Key == null) continue;
                    long count = upgrades.CountCollected(recipe.DenUpgrade, requirement.Key);
                    if (count >= requirement.Value || !TryFindArea(requirement.Key, out var found)
                        || openAreas.Exists(area => area.Name == found.Name))
                        continue;
                    openAreas.Add(found);
                }
                return true;
            }
            return false;
        }

        private bool TryFindArea(ItemData material, out (Vector3 Position, string Name) area)
        {
            area = default;
            if (material.Id == "Twig")
            {
                if (world == null || !world.TryFindNearestItem(material, mother.position, out Vector3 twig)) return false;
                area = (twig, "Vetvička");
                return true;
            }
            if (!MaterialPlaces.TryGetValue(material.Id, out var place)
                || !materialAreas.TryGetValue(place.Area, out Vector3 position)) return false;
            area = (position, place.Name);
            return true;
        }

        private static float GetOffset(float angle, float heading) =>
            Mathf.DeltaAngle(heading, angle) / VisibleAngle * Width;

        private (Vector3? Position, string Name) FindGoal(WeekTask task)
        {
            Vector3? home = den != null ? den.EntrancePosition : null;
            if (task == null)
                return (hud.ShowsSleepHint ? home : null, DenName);
            if (task.Id == StoryController.CabinTask && cub != null && !cub.IsFollowing)
                return (cub.transform.position, CubName);
            if (triggerGoals.TryGetValue(task.Id, out Vector3 place) && TriggerNames.TryGetValue(task.Id, out string placeName))
                return (place, placeName);

            return task.Id switch
            {
                HunterLoot.StealObjectiveId => (loot != null ? loot.transform.position : null, "Korisť"),
                StormJourney.ReturnToDen or StormJourney.Shelter => (home, DenName),
                StormJourney.CrossLog => (bridge != null && bridge.TrailEntry != null ? bridge.TrailEntry.position : null, FallenTreeName),
                _ => task.Goal switch
                {
                    TaskGoal.Nurse or TaskGoal.CubFollow => (cub != null ? cub.transform.position : null, CubName),
                    TaskGoal.FeedCub or TaskGoal.BuildDenUpgrade or TaskGoal.StockDen => (home, DenName),
                    TaskGoal.StealChicken => (coop != null ? coop.position : null, "Sliepky"),
                    _ => (null, string.Empty)
                }
            };
        }
    }
}
