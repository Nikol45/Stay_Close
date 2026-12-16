// koordinuje príbehové udalosti a sekvencie

using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Cub;
using StayClose.Game.Data;
using StayClose.Game.Den;
using StayClose.Game.Hunter;
using StayClose.Game.Inventory;
using StayClose.Game.Player;
using StayClose.Game.Save;
using StayClose.Game.UI;
using StayClose.Game.World;

namespace StayClose.Game.Story
{
    [DisallowMultipleComponent]
    public class StoryController : MonoBehaviour
    {
        private const string OpeningEventId = "DenOpening";
        private const string FirstHuntEventId = "FirstSuccessfulHunt";

        [SerializeField] private DayData[] days = new DayData[0];
        [SerializeField, Min(0f)] private float sneakCoopRange = 2f;
        [SerializeField, TextArea] private string sleepMessage = "Všetky úlohy sú splnené. Môžeš sa ísť vyspať.";

        [Header("Opening")]
        [SerializeField] private string openingTitle = "Brloh";
        [SerializeField, TextArea] private string[] openingPages = new string[0];

        [Header("Ending")]
        [SerializeField] private string endingEventId = "GorgeCrossing";
        [SerializeField] private string endingTitle = "4. týždeň";
        [SerializeField, TextArea] private string[] endingPages = new string[0];
        [SerializeField] private string creditsTitle = "Bola si dobrou matkou";
        [SerializeField, TextArea] private string[] creditsPages = new string[0];

        private readonly HashSet<string> completedEvents = new HashSet<string>();
        private readonly HashSet<string> completedObjectives = new HashSet<string>();
        private DayProgression dayProgression;
        private DayTransitionScreen storyScreen;
        private GameController gameController;
        private PlayerController playerMovement;
        private PlayerScent playerScent;
        private PlayerInventory playerInventory;
        private HunterLoot hunterLoot;
        private CubController cub;
        private CubCare cubCare;
        private DenUpgrades denUpgrades;
        private Bounds coopArea;
        private bool hasCoop;

        public event Action ProgressChanged;
        public event Action<string> SubtitleRequested;

        public int CurrentDay => dayProgression != null ? dayProgression.GetCurrentDay() : 1;

        public string SleepMessage => sleepMessage;

        public DayTask CurrentObjective
        {
            get
            {
                DayData day = CurrentDayData;
                if (day == null)
                    return null;

                foreach (DayTask task in day.Tasks)
                {
                    if (task != null && !completedObjectives.Contains(task.Id))
                        return task;
                }

                return null;
            }
        }

        public bool CanSleep => CurrentDayData != null && CurrentObjective == null
            && dayProgression != null && dayProgression.CanEndDay();

        private DayData CurrentDayData
        {
            get
            {
                foreach (DayData day in days)
                {
                    if (day != null && day.Day == CurrentDay)
                        return day;
                }

                return null;
            }
        }

        private void Awake()
        {
            SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out dayProgression);
            hunterLoot = FindFirstObjectByType<HunterLoot>();
        }

        private IEnumerator Start()
        {
            SceneReferences.TryFindUnique(SceneReferences.DenTag, this, out storyScreen, false);
            SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out gameController, false);
            FindTaskSources();

            yield return null;
            if (storyScreen != null && storyScreen.TryGetComponent(out DenController den))
                yield return new WaitWhile(() => den.IsSleeping);

            if (TryCompleteEvent(OpeningEventId) && storyScreen != null)
                storyScreen.TryShowStory(openingTitle, openingPages, null);
        }

        private void FindTaskSources()
        {
            if (SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out playerMovement, false))
            {
                playerScent = playerMovement.GetComponent<PlayerScent>();
                playerInventory = playerMovement.GetComponent<PlayerInventory>();
            }

            if (SceneReferences.TryFindUnique(SceneReferences.CubTag, this, out cub, false))
                cubCare = cub.GetComponent<CubCare>();

            SceneReferences.TryFindUnique(SceneReferences.DenTag, this, out denUpgrades, false);

            if (SceneReferences.TryFindUnique(SceneReferences.CoopTag, this, out Transform coop, false))
            {
                foreach (Collider fence in coop.GetComponentsInChildren<Collider>())
                {
                    if (!hasCoop)
                        coopArea = fence.bounds;
                    else
                        coopArea.Encapsulate(fence.bounds);
                    hasCoop = true;
                }
            }

            if (playerInventory != null)
                playerInventory.HuntSucceeded += HandleSuccessfulHunt;
            if (cubCare != null)
            {
                cubCare.Fed += HandleCubFed;
                cubCare.NursedToFull += HandleCubNursed;
            }
        }

        private void OnEnable()
        {
            if (dayProgression != null)
                dayProgression.DayStarted += HandleDayStarted;
        }

        private void OnDisable()
        {
            if (dayProgression != null)
                dayProgression.DayStarted -= HandleDayStarted;
        }

        private void OnDestroy()
        {
            if (playerInventory != null)
                playerInventory.HuntSucceeded -= HandleSuccessfulHunt;
            if (cubCare != null)
            {
                cubCare.Fed -= HandleCubFed;
                cubCare.NursedToFull -= HandleCubNursed;
            }
        }

        private void Update()
        {
            DayTask task = CurrentObjective;
            if (task != null && IsGoalActive(task))
                CompleteObjective(task.Id);
        }

        private bool IsGoalActive(DayTask task)
        {
            if (task.Id == "Day1_FirstTripToPond")
                return IsEventCompleted("FirstPondVisit");
            if (task.Id == HunterLoot.StealObjectiveId)
                return HunterLoot.HasStolenPortion(this);
            if (task.Id == HunterLoot.TerraceObjectiveId)
                return IsEventCompleted(HunterLoot.TerraceLootTaken);

            return task.Goal switch
            {
                TaskGoal.CatchPrey => IsEventCompleted(FirstHuntEventId),
                TaskGoal.CubFollow => cub != null && cub.IsFollowing,
                TaskGoal.Sneak => playerMovement != null && playerMovement.IsCrouching() && IsNearCoop(),
                TaskGoal.Scent => playerScent != null && playerScent.IsScentActive,
                TaskGoal.CollectDenMaterials => denUpgrades != null
                    && (denUpgrades.HasMaterialsFor(task.DenUpgrade) || denUpgrades.IsBuilt(task.DenUpgrade)),
                TaskGoal.BuildDenUpgrade => denUpgrades != null && denUpgrades.IsBuilt(task.DenUpgrade),
                _ => false
            };
        }

        private bool IsNearCoop()
        {
            if (!hasCoop)
                return true;

            Vector3 position = playerMovement.transform.position;
            position.y = coopArea.center.y;
            return coopArea.SqrDistance(position) <= sneakCoopRange * sneakCoopRange;
        }

        private void HandleSuccessfulHunt()
        {
            if (CurrentDay != 1)
                return;

            TryCompleteEvent(FirstHuntEventId);
            CompleteGoal(TaskGoal.CatchPrey);
        }

        private void HandleCubFed() => CompleteGoal(TaskGoal.FeedCub);

        private void HandleCubNursed() => CompleteGoal(TaskGoal.Nurse);

        private void CompleteGoal(TaskGoal goal)
        {
            DayTask task = CurrentObjective;
            if (task != null && task.Goal == goal)
                CompleteObjective(task.Id);
        }

        public bool IsEventCompleted(string eventId) => completedEvents.Contains(eventId);

        public bool TryCompleteEvent(string eventId, string subtitle = null)
        {
            if (string.IsNullOrEmpty(eventId) || !completedEvents.Add(eventId))
                return false;

            if (!string.IsNullOrEmpty(subtitle))
                SubtitleRequested?.Invoke(subtitle);

            ProgressChanged?.Invoke();

            if (eventId == endingEventId && FindFirstObjectByType<BridgeSequence>() == null)
                PlayEnding();

            return true;
        }

        public void CompleteObjective(string objectiveId)
        {
            DayTask current = CurrentObjective;
            if (string.IsNullOrEmpty(objectiveId) || current == null || current.Id != objectiveId)
                return;

            if (!completedObjectives.Add(objectiveId))
                return;

            ProgressChanged?.Invoke();

            if (CanSleep)
                SubtitleRequested?.Invoke(sleepMessage);
        }

        public StorySaveData CaptureState()
        {
            return new StorySaveData
            {
                completedEvents = new List<string>(completedEvents),
                completedObjectives = new List<string>(completedObjectives),
                hunterLootPullProgress = hunterLoot != null ? hunterLoot.PullProgress : 0f
            };
        }

        public void RestoreState(StorySaveData data, bool onRavine = false)
        {
            completedEvents.Clear();
            completedObjectives.Clear();

            if (data != null)
            {
                if (data.completedEvents != null)
                    completedEvents.UnionWith(data.completedEvents);
                if (data.completedObjectives != null)
                    completedObjectives.UnionWith(data.completedObjectives);
            }

            if (onRavine)
                StormJourney.RestoreRavineProgress(completedEvents, completedObjectives);

            if (hunterLoot != null)
                hunterLoot.RestorePullProgress(data?.hunterLootPullProgress ?? 0f);
            ProgressChanged?.Invoke();
        }

        private void HandleDayStarted(int day)
        {
            ProgressChanged?.Invoke();
        }

        private void PlayEnding()
        {
            if (storyScreen == null || !storyScreen.TryShowStory(endingTitle, endingPages, ShowCredits))
                ReturnToMenu();
        }

        private void ShowCredits()
        {
            if (!storyScreen.TryShowStory(creditsTitle, creditsPages, ReturnToMenu))
                ReturnToMenu();
        }

        private void ReturnToMenu()
        {
            if (gameController != null)
                gameController.ReturnToMenu();
        }
    }
}
