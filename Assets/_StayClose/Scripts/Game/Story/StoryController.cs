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
        internal const string FirstHuntTask = "Week1_CatchPrey";
        internal const string CabinTask = "Week3_FindCabin";
        internal const string CabinCallStep = "CabinGuideCubCalled";
        internal const string SneakTask = "Week3_Sneak";
        internal const string DistractionStep = "Week3_DistractedHunter";
        internal const string TheftArrivalStep = "Week4_ArrivedAtCabin";
        private const float TheftArrivalDistance = 30f;
        internal const string HuntAimStep = "GuideHuntAim";
        internal const string HuntWheelStep = "GuideHuntWheel";
        internal const string HuntReleaseStep = "GuideHuntManualRelease";
        internal const string HuntHideStep = "GuideHuntHideInGrass";
        internal const string FeedCubTask = "Week2_FeedCub";
        internal const string FeedCubHuntStep = "Week2_FeedCub_Hunted";
        internal const string CollectMaterialsTask = "Week2_CollectMaterials";
        private const string MaterialScentDone = "Week2_MaterialScentDone";
        private const string MaterialCompassShown = "Week2_MaterialCompassShown";
        private const string MaterialMeadowFound = "Week2_MaterialMeadowFound";
        private const float MaterialScentPickupWindow = 5f;
        private const float MaterialCompassDelay = 60f;
        internal const string UpgradeDenTask = "Week2_UpgradeDen";
        private const string CubCarryTipShown = "DenCubCarryTipShown";
        private const string CubCarryTipCompleted = "DenCubCarryTipCompleted";
        private const float CubCarryTipDelay = 10f;
        private const string CubDrankEventId = "CubFirstPondVisit";
        // a minute after the hunt steps without a catch, a scent reminder appears once for a few seconds
        private const float ScentHintDelay = 60f;
        private const float ScentHintDuration = 5f;
        private const float ScentHintUsedDuration = 1.2f;
        private float scentHintAt = float.PositiveInfinity;
        private float scentHintUntil = float.NegativeInfinity;
        private bool scentHintShown;
        internal bool ShowsScentHint => Time.time < scentHintUntil && CurrentObjective?.Id == FirstHuntTask;
        internal bool ScentHintUsed { get; private set; }
        internal float ObjectiveRevealTime => objectiveRevealAt;

        private const string FirstHuntEventId = "FirstSuccessfulHunt";
        private const string ChickenStolenEventId = "ChickenStolen";
        private const int ChickenTheftWeek = 3;
        private const string EarlyChickenTheftPrefix = "ChickenStolenInWeek";
        private const float WakeObjectiveDelay = 1.5f;
        private const float OpeningObjectiveDelay = 1f;

        [SerializeField] private WeekData[] weeks = new WeekData[0];
        [SerializeField, TextArea] private string sleepMessage = "Všetky úlohy sú splnené. Môžeš sa ísť vyspať.";

        [Header("Opening")]
        [SerializeField, TextArea] private string[] openingPages = new string[0];

        [Header("Ending")]
        [SerializeField] private string endingEventId = "GorgeCrossing";
        [SerializeField] private string endingTitle = "4. týždeň";
        [SerializeField, TextArea] private string[] endingPages = new string[0];
        [SerializeField] private string creditsTitle = "Bola si dobrou matkou.";
        [SerializeField, TextArea] private string[] creditsPages = new string[0];

        private readonly HashSet<string> completedEvents = new HashSet<string>();
        private readonly HashSet<string> completedObjectives = new HashSet<string>();
        private WeekProgression weekProgression;
        private DenController den;
        private WeekTransitionScreen storyScreen;
        private GameController gameController;
        private PlayerController playerMovement;
        private PlayerScent playerScent;
        private PlayerInventory playerInventory;
        private HunterLoot hunterLoot;
        private StormJourney storm;
        private CubController cub;
        private CubCare cubCare;
        private DenUpgrades denUpgrades;
        private SaveManager saveManager;
        private WeekTask pendingStockTask;
        private readonly WeekTask coopEscapeObjective = new("CoopEscape", "Prejdi cez bráničku, keď si sa tam bugol.");
        private bool coopEscapeActive;
        private float timeOverloadedDuringDenQuest;
        private float timeWithoutQuestGrass;
        private float materialScentAt = float.NegativeInfinity;
        internal WeekTask HudObjective => coopEscapeActive ? coopEscapeObjective : CurrentObjective;
        internal bool MaterialScentHintDone => completedEvents.Contains(MaterialScentDone);
        internal bool ShowsMaterialCompass => completedEvents.Contains(MaterialCompassShown);
        internal bool MaterialCompassHintDone => completedEvents.Contains(MaterialMeadowFound);
        internal bool ShowsCubCarryTip => completedEvents.Contains(CubCarryTipShown)
            && !completedEvents.Contains(CubCarryTipCompleted) && IsDenUpgradeTask(CurrentObjective);
        private static bool IsDenUpgradeTask(WeekTask task)
            => task?.Goal is TaskGoal.CollectDenMaterials or TaskGoal.BuildDenUpgrade;

        public event Action ProgressChanged;
        public event Action<string> ObjectiveCompleted;
        public event Action<string> SubtitleRequested;
        private float objectiveRevealAt = float.PositiveInfinity;
        private bool openingCoversWake;
        internal bool HidesObjective => (den != null && den.IsSleeping && !openingCoversWake)
            || (!coopEscapeActive && Time.time < objectiveRevealAt);

        public int CurrentWeek => weekProgression != null ? weekProgression.GetCurrentWeek() : 1;

        public string SleepMessage => sleepMessage;
        internal int QuestFoodCount => den != null ? den.CountQuestFood() : 0;
        internal string MealValueNote => den != null ? den.GetMealValueNote() : string.Empty;

        // meals the current week asks to have ready before sleeping
        internal int RequiredStoredFood
        {
            get
            {
                WeekData week = CurrentWeekData;
                if (week == null) return 0;
                foreach (WeekTask task in week.Tasks)
                    if (task != null && task.Goal == TaskGoal.StockDen) return task.RequiredFood;
                return 0;
            }
        }

        public WeekTask CurrentObjective
        {
            get
            {
                WeekData week = CurrentWeekData;
                if (week == null)
                    return null;

                foreach (WeekTask task in week.Tasks)
                {
                    if (task == null) continue;
                    bool complete = task.Goal == TaskGoal.StockDen
                        ? den == null || QuestFoodCount >= task.RequiredFood
                        : completedObjectives.Contains(task.Id);
                    if (!complete) return task;
                }

                return null;
            }
        }

        public bool CanSleep => CurrentWeekData != null && CurrentObjective == null
            && weekProgression != null && weekProgression.CanEndWeek();

        private WeekData CurrentWeekData
        {
            get
            {
                foreach (WeekData week in weeks)
                {
                    if (week != null && week.Week == CurrentWeek)
                        return week;
                }

                return null;
            }
        }

        private void Awake()
        {
            SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out weekProgression);
            SceneReferences.TryFindUnique(SceneReferences.DenTag, this, out den, false);
            hunterLoot = FindFirstObjectByType<HunterLoot>();
            storm = FindFirstObjectByType<StormJourney>();
        }

        private IEnumerator Start()
        {
            SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out gameController, false);
            if (gameController != null) storyScreen = gameController.WeekTransition;
            FindTaskSources();

            // the opening text appears right away, while the fox is still waking up
            yield return null;

            if (TryCompleteEvent(OpeningEventId) && storyScreen != null
                && storyScreen.TryShowOpening(openingPages, ScheduleObjectiveAfterOpening))
            {
                openingCoversWake = den != null && den.IsSleeping;
                objectiveRevealAt = float.PositiveInfinity;
            }
            else if (float.IsPositiveInfinity(objectiveRevealAt) && (den == null || !den.IsSleeping))
            {
                ScheduleObjectiveAfterWake();
            }
        }

        private void ScheduleObjectiveAfterOpening() => objectiveRevealAt = Time.time + OpeningObjectiveDelay;

        private void ScheduleObjectiveAfterWake()
        {
            if (openingCoversWake)
            {
                openingCoversWake = false;
                return;
            }

            objectiveRevealAt = Time.time + WakeObjectiveDelay;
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
            SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out saveManager, false);

            if (playerInventory != null)
                playerInventory.HuntSucceeded += HandleSuccessfulHunt;
            if (cubCare != null)
            {
                cubCare.Fed += HandleCubFed;
                cubCare.Drank += HandleCubDrank;
                cubCare.NursedToFull += HandleCubNursed;
            }
            if (denUpgrades != null)
                denUpgrades.Built += HandleDenUpgradeBuilt;
        }

        private void OnEnable()
        {
            if (weekProgression != null)
                weekProgression.WeekStarted += HandleWeekStarted;
            if (den != null) den.WokeUp += ScheduleObjectiveAfterWake;
        }

        private void OnDisable()
        {
            if (weekProgression != null)
                weekProgression.WeekStarted -= HandleWeekStarted;
            if (den != null) den.WokeUp -= ScheduleObjectiveAfterWake;
        }

        private void OnDestroy()
        {
            if (playerInventory != null)
                playerInventory.HuntSucceeded -= HandleSuccessfulHunt;
            if (cubCare != null)
            {
                cubCare.Fed -= HandleCubFed;
                cubCare.Drank -= HandleCubDrank;
                cubCare.NursedToFull -= HandleCubNursed;
            }
            if (denUpgrades != null)
                denUpgrades.Built -= HandleDenUpgradeBuilt;
        }

        private void Update()
        {
            WeekTask task = CurrentObjective;
            UpdateStockObjective(task);
            UpdateCubCarryTip(task);
            UpdateMaterialCompassHint(task);
            if (task?.Id == CabinTask && CubIsFollowing)
                completedEvents.Add(CabinCallStep);
            if (task?.Id == HunterLoot.StealObjectiveId && IsNearHunterLoot)
                completedEvents.Add(TheftArrivalStep);
            // Existing food in either mouth or the den counts as the catch for the cub.
            if (task?.Id == FeedCubTask && (QuestFoodCount > 0 || (den == null && playerInventory != null
                && playerInventory.GetContainer().GetItems().Exists(item => item.IsFood() && !item.IsSpoiled()))))
                TryCompleteEvent(FeedCubHuntStep);
            // hiding in tall grass counts as soon as the fox crouches there, not only after the catch
            if (playerMovement != null && playerMovement.IsHiddenInGrass())
                RecordHuntStep(HuntHideStep);
            UpdateScentHint(task);
            if (task != null && IsGoalActive(task))
                CompleteObjective(task.Id);
        }

        private bool IsNearHunterLoot => hunterLoot != null && playerMovement != null
            && Vector3.Distance(hunterLoot.transform.position, playerMovement.transform.position) < TheftArrivalDistance;

        private void UpdateMaterialCompassHint(WeekTask task)
        {
            if (task?.Id != CollectMaterialsTask || HidesObjective || ShowsMaterialCompass || MaterialCompassHintDone)
                return;

            timeWithoutQuestGrass += Time.deltaTime;
            if (timeWithoutQuestGrass <= MaterialCompassDelay) return;

            ItemData grass = playerInventory?.Config?.FindItem("DryGrass");
            if (grass != null && denUpgrades != null && denUpgrades.CountCollected(task.DenUpgrade, grass) > 0)
                completedEvents.Add(MaterialMeadowFound);
            else
                completedEvents.Add(MaterialCompassShown);
        }

        internal void ReportMaterialScentUsed()
        {
            if (CurrentObjective?.Id == CollectMaterialsTask && !HidesObjective)
                materialScentAt = Time.time;
        }

        internal void ReportQuestPickup(ItemData item)
        {
            if (item == null || item.Type != ItemType.Material || CurrentObjective?.Id != CollectMaterialsTask) return;

            if (Time.time - materialScentAt <= MaterialScentPickupWindow)
                completedEvents.Add(MaterialScentDone);
            if (item.Id == "DryGrass")
                completedEvents.Add(MaterialMeadowFound);
        }

        internal void ReportMaterialMeadowReached()
        {
            if (CurrentObjective?.Id == CollectMaterialsTask && ShowsMaterialCompass)
                completedEvents.Add(MaterialMeadowFound);
        }

        private void UpdateCubCarryTip(WeekTask task)
        {
            if (completedEvents.Contains(CubCarryTipShown)) return;
            if (HidesObjective || task?.Goal is not (TaskGoal.CollectDenMaterials or TaskGoal.BuildDenUpgrade)
                || playerInventory == null || !playerInventory.IsOverloaded
                || cubCare == null || cub == null || cub.CanNurse || !cub.GetStats().IsAlive())
            {
                timeOverloadedDuringDenQuest = 0f;
                return;
            }

            timeOverloadedDuringDenQuest += Time.deltaTime;
            if (timeOverloadedDuringDenQuest >= CubCarryTipDelay)
                TryCompleteEvent(CubCarryTipShown);
        }

        internal void ReportItemGivenToCub()
        {
            if (ShowsCubCarryTip)
                TryCompleteEvent(CubCarryTipCompleted, "Presunula si predmet do papule mláďaťa.");
            // the player already knows it, so the tip never appears later
            else if (!completedEvents.Contains(CubCarryTipShown))
                TryCompleteEvent(CubCarryTipCompleted);
        }

        private void UpdateScentHint(WeekTask task)
        {
            if (scentHintShown)
            {
                // sniffing while the reminder is visible ticks it off, then it leaves a little sooner
                if (!ScentHintUsed && ShowsScentHint && playerScent != null && playerScent.IsScentActive)
                {
                    ScentHintUsed = true;
                    scentHintUntil = Time.time + ScentHintUsedDuration;
                }
                return;
            }
            if (task?.Id != FirstHuntTask || !completedEvents.Contains(HuntReleaseStep) || HidesObjective)
                return;
            if (float.IsPositiveInfinity(scentHintAt))
                scentHintAt = Time.time + ScentHintDelay;
            if (Time.time < scentHintAt)
                return;

            scentHintShown = true;
            scentHintUntil = Time.time + ScentHintDuration;
        }

        private void UpdateStockObjective(WeekTask current)
        {
            WeekTask stockTask = current?.Goal == TaskGoal.StockDen ? current : null;
            if (stockTask == pendingStockTask) return;

            WeekTask previousStockTask = pendingStockTask;
            pendingStockTask = stockTask;
            bool filled = previousStockTask != null && current == null;
            if (filled) ObjectiveCompleted?.Invoke(previousStockTask.Title);
            ProgressChanged?.Invoke();
            if (filled && CanSleep) SubtitleRequested?.Invoke(sleepMessage);
        }

        private bool IsGoalActive(WeekTask task)
        {
            if (task.Id == "Week1_FirstTripToPond")
                return IsEventCompleted("FirstPondVisit");
            if (task.Id == HunterLoot.StealObjectiveId)
                return HunterLoot.IsFullyStolen(this);

            return task.Goal switch
            {
                TaskGoal.CatchPrey => IsEventCompleted(FirstHuntEventId),
                TaskGoal.CubFollow => cub != null && cub.IsFollowing,
                TaskGoal.StealChicken => IsEventCompleted(ChickenStolenEventId),
                TaskGoal.Scent => playerScent != null && playerScent.IsScentActive,
                TaskGoal.CollectDenMaterials => denUpgrades != null
                    && (denUpgrades.HasMaterialsFor(task.DenUpgrade) || denUpgrades.IsBuilt(task.DenUpgrade)),
                // Count upgrades that were already built, including ones from an older checkpoint.
                TaskGoal.BuildDenUpgrade => upgradeFinish == null && denUpgrades != null && denUpgrades.HasAnyBuilt,
                _ => false
            };
        }

        private void HandleSuccessfulHunt()
        {
            if (CurrentObjective?.Id == FeedCubTask)
                TryCompleteEvent(FeedCubHuntStep);
            if (CurrentWeek != 1)
                return;

            TryCompleteEvent(FirstHuntEventId);
            CompleteGoal(TaskGoal.CatchPrey);
        }

        internal void ReportChickenTheft()
        {
            if (CurrentWeek == ChickenTheftWeek)
                TryCompleteEvent(ChickenStolenEventId);
            // a chicken taken in the first or second week makes the hunter cover the yard with a net the next week
            else if (CurrentWeek < ChickenTheftWeek)
                TryCompleteEvent(EarlyChickenTheftPrefix + CurrentWeek);
        }

        // True when a chicken was stolen in an earlier week and the fox survived until the save kept it.
        internal bool ChickenStolenInEarlierWeek()
        {
            foreach (string eventId in completedEvents)
            {
                if (eventId.StartsWith(EarlyChickenTheftPrefix)
                    && int.TryParse(eventId.Substring(EarlyChickenTheftPrefix.Length), out int week)
                    && week < CurrentWeek)
                    return true;
            }
            return false;
        }

        private void HandleCubFed() => CompleteGoal(TaskGoal.FeedCub);

        private void HandleCubDrank()
        {
            if (CurrentObjective?.Goal != TaskGoal.CubDrink) return;
            TryCompleteEvent(CubDrankEventId);
            CompleteGoal(TaskGoal.CubDrink);
        }

        // Show the checked step and any alternate upgrade message before completing the task.
        private const float UpgradeStepShowTime = 1.2f;
        private const float UpgradeRemarkShowTime = 4f;
        internal bool UpgradeStepDone { get; private set; }
        internal string UpgradeRemark { get; private set; }
        private Coroutine upgradeFinish;

        private void HandleDenUpgradeBuilt(UpgradeData recipe)
        {
            WeekTask task = CurrentObjective;
            if (task == null || task.Goal != TaskGoal.BuildDenUpgrade || recipe == null || upgradeFinish != null) return;
            string remark = null;
            if (recipe.DenUpgrade != task.DenUpgrade)
            {
                string wanted = FindUpgradeName(task.DenUpgrade) ?? "To pravé vylepšenie";
                remark = recipe.DenUpgrade switch
                {
                    DenUpgradeType.SoftBed => $"{wanted} to síce nie je a jedlo sa nám bude kaziť ako doteraz, ale aspoň sa nám bude mäkšie spať.",
                    DenUpgradeType.LargerStorage => $"{wanted} to síce nie je a jedlo nám dlhšie nevydrží, ale aspoň sa nám do zásob zmestí viac.",
                    DenUpgradeType.CooledStorage => $"{wanted} to síce nie je, ale aspoň nám jedlo dlhšie vydrží čerstvé.",
                    _ => $"{wanted} to síce nie je, ale aj {recipe.DisplayName} sa zíde."
                };
            }
            upgradeFinish = StartCoroutine(FinishUpgradeTask(task, remark));
        }

        private IEnumerator FinishUpgradeTask(WeekTask task, string remark)
        {
            UpgradeStepDone = true;
            yield return new WaitForSecondsRealtime(UpgradeStepShowTime);
            if (remark != null && CurrentObjective == task)
            {
                UpgradeRemark = remark;
                yield return new WaitForSecondsRealtime(UpgradeRemarkShowTime);
                UpgradeRemark = null;
            }
            if (CurrentObjective == task) FinishObjective(task, task.Id);
            UpgradeStepDone = false;
            upgradeFinish = null;
        }

        internal string FindUpgradeName(DenUpgradeType upgrade)
        {
            if (denUpgrades == null) return null;
            foreach (UpgradeData recipe in denUpgrades.Recipes)
                if (recipe != null && recipe.DenUpgrade == upgrade)
                    return recipe.DisplayName;
            return null;
        }

        private void HandleCubNursed() => CompleteGoal(TaskGoal.Nurse);

        private void CompleteGoal(TaskGoal goal)
        {
            WeekTask task = CurrentObjective;
            if (task != null && task.Goal == goal)
                FinishObjective(task, task.Id);
        }

        internal DenUpgrades QuestDenUpgrades => denUpgrades;
        internal bool CubIsFollowing => cub != null && cub.IsFollowing;
        internal bool CubCameAlong => CubIsFollowing && playerMovement != null
            && Vector3.Distance(cub.transform.position, playerMovement.transform.position) < 30f;
        internal string CubCallRangeHint => cub != null ? cub.CallRangeHint : null;

        internal bool IsFirstHuntActive => !HidesObjective && CurrentObjective?.Id == FirstHuntTask;
        // the hunt steps only count during the first hunt, after a catch the grass step is not offered again
        internal bool RecordHuntStep(string step)
        {
            if (!IsFirstHuntActive || !completedEvents.Add(step)) return false;
            ProgressChanged?.Invoke();
            return true;
        }

        public bool IsEventCompleted(string eventId) => completedEvents.Contains(eventId);

        // in the first week only frogs live until every hunt step except the catch is done, or the hunt task itself
        internal bool OnlyFrogsSpawn => CurrentWeek == 1 && !completedObjectives.Contains(FirstHuntTask) && !HuntStepsDone;

        private bool HuntStepsDone => completedEvents.Contains(HuntAimStep) && completedEvents.Contains(HuntWheelStep)
            && completedEvents.Contains(HuntReleaseStep)
            && completedEvents.Contains(HuntHideStep);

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

        internal void SetCoopEscapeObjective(bool active, bool completed = false)
        {
            if (coopEscapeActive == active) return;
            if (completed) ObjectiveCompleted?.Invoke(coopEscapeObjective.Title);
            coopEscapeActive = active;
            ProgressChanged?.Invoke();
        }

        // tasks waiting for the cub to drink ignore triggers and finish only through HandleCubDrank
        public void CompleteObjective(string objectiveId)
        {
            WeekTask current = CurrentObjective;
            if (current == null || current.Goal == TaskGoal.CubDrink) return;
            FinishObjective(current, objectiveId);
        }

        private void FinishObjective(WeekTask current, string objectiveId)
        {
            if (string.IsNullOrEmpty(objectiveId) || current == null || current.Id != objectiveId || current.Goal == TaskGoal.StockDen)
                return;

            if (!completedObjectives.Add(objectiveId))
                return;

            // Show the original check mark even when the next task is the live storage goal.
            WeekTask next = CurrentObjective;
            pendingStockTask = next?.Goal == TaskGoal.StockDen ? next : null;
            ObjectiveCompleted?.Invoke(current.Title);
            ProgressChanged?.Invoke();

            if (current.SavesProgress && saveManager != null)
                saveManager.CreateCheckpointOutsideDen();
            if (CanSleep)
                SubtitleRequested?.Invoke(sleepMessage);
        }

        public StorySaveData CaptureState()
        {
            return new StorySaveData
            {
                completedEvents = new List<string>(completedEvents),
                completedObjectives = new List<string>(completedObjectives),
                hunterLootPullProgress = hunterLoot != null ? hunterLoot.PullProgress : 0f,
                hunterLootHunted = hunterLoot != null && hunterLoot.HuntedDuringTheft,
                storm = storm != null ? storm.CaptureState() : null
            };
        }

        public void RestoreState(StorySaveData data, bool onRavine = false)
        {
            coopEscapeActive = false;
            timeOverloadedDuringDenQuest = 0f;
            timeWithoutQuestGrass = 0f;
            materialScentAt = float.NegativeInfinity;
            if (upgradeFinish != null) StopCoroutine(upgradeFinish);
            upgradeFinish = null;
            UpgradeStepDone = false;
            UpgradeRemark = null;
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
            completedEvents.Add(OpeningEventId);
            openingCoversWake = false;
            objectiveRevealAt = Time.time;

            if (hunterLoot != null)
                hunterLoot.RestoreTheftState(data?.hunterLootPullProgress ?? 0f, data != null && data.hunterLootHunted);
            if (storm != null) storm.RestoreState(data?.storm);
            WeekTask current = CurrentObjective;
            pendingStockTask = current?.Goal == TaskGoal.StockDen ? current : null;
            ProgressChanged?.Invoke();
        }

        private void HandleWeekStarted(int week)
        {
            pendingStockTask = null;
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
