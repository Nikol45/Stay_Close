using UnityEngine;
using StayClose.Game.Interaction;
using StayClose.Game.Core;
using StayClose.Game.Data;
using StayClose.Game.Player;
using StayClose.Game.World;
using StayClose.Game.Presentation;
using StayClose.Game.Save;
using System.Collections;
using System.Collections.Generic;
using StayClose.Game.Inventory;
using StayClose.Game.UI;
using StayClose.Game.Cub;
using StayClose.Game.Story;

namespace StayClose.Game.Den
{
    [DisallowMultipleComponent]
    public class DenController : Interactable
    {
        // reference to the BoxCollider that defines the sleep zone within the den
        [SerializeField] private BoxCollider sleepZone;
        [SerializeField] private BoxCollider entranceTarget;
        [SerializeField, Min(0.1f)] private float sleepStatsDuration = 2.5f;
        [Tooltip("Freshness share that food left over in a cooled storage loses overnight, 0.9 becomes 0.4.")]
        [SerializeField, Range(0f, 1f)] private float cooledNightFreshnessLoss = 0.5f;
        [Tooltip("Seconds the mother waits for the cub to walk to its place before she lies down anyway.")]
        [SerializeField] private Transform checkpointWakePose;
        [SerializeField, Min(0.1f)] private float wakeCameraDuration = 1.6f;
        internal Transform CheckpointWakePose => checkpointWakePose;
        internal Vector3 EntrancePosition => entranceTarget != null ? entranceTarget.bounds.center : transform.position;
        private ItemContainer storage;
        private FoodDecay decay;
        private PlayerInventory inventory;
        private DenPanel denPanel;
        private WeekTransitionScreen weekTransition;
        private StormJourney stormJourney;
        private GameHUD stormFadeHud;
        private GameHUD hud;
        private StoryController story;
        private DenUpgrades upgrades;
        private float appliedDecayRate = -1f;
        public DenUpgrades Upgrades => upgrades != null ? upgrades : (upgrades = GetComponent<DenUpgrades>());
        private float SleepHealthMultiplier => Upgrades != null ? Upgrades.RestRecoveryMultiplier : 1f;
        private bool HasCooledStorage => Upgrades != null && Upgrades.IsBuilt(DenUpgradeType.CooledStorage);
        private float StorageDecayRate => Upgrades != null ? Upgrades.DecayRate : 1f;
        internal bool StorageFeedingHintSeen { get; set; }
        internal bool CanShelter => stormJourney != null && stormJourney.CanShelter;

        public ItemContainer GetStorage()
        {
            if (storage == null) storage = new ItemContainer(Upgrades != null ? Upgrades.Capacity : DenUpgrades.BaseCapacity);
            return storage;
        }
        public void UpdateFreshness() { if (decay != null) decay.UpdateFreshness(); }
        public void SetStorageDecayRate(float rate)
        {
            if (decay == null || rate == appliedDecayRate) return;
            decay.SetContainerDecayRate(GetStorage(), rate);
            appliedDecayRate = rate;
        }
        public bool CanSaveManually() => isActiveAndEnabled && !HasFailed && !isSleeping && inventory != null
            && playerStats != null && playerStats.IsAlive()
            && (playerController == null || (!playerController.IsMovementLocked && !playerController.IsPouncing()))
            && (playerAnimation == null || !playerAnimation.IsBusy)
            && IsPlayerInside();

        // Shift and a click moves one piece or the whole stack between the mouth and the storage.
        internal bool TryQuickMove(PlayerInventory caller, bool fromStorage, int slot, int quantity)
        {
            if (caller != inventory || !CanOpenMenu()) return false;
            UpdateFreshness();
            ItemContainer source = fromStorage ? GetStorage() : inventory.GetContainer();
            ItemContainer target = fromStorage ? inventory.GetContainer() : GetStorage();
            if (!source.TryTransferFitting(target, slot, quantity, out ItemInstance moved)) return false;
            if (!fromStorage && moved.IsFood()) ServeStoredFood();
            return true;
        }

        internal bool TryMoveSupply(PlayerInventory caller, bool fromStorage, bool toStorage, int targetSlot,
            IReadOnlyList<ItemInstance> pieces)
        {
            if (caller != inventory || !CanOpenMenu()) return false;
            UpdateFreshness();
            ItemContainer source = fromStorage ? GetStorage() : inventory.GetContainer();
            ItemContainer target = toStorage ? GetStorage() : inventory.GetContainer();
            if (!source.TryTransferItemsToSlot(target, targetSlot, pieces)) return false;
            if (toStorage && !fromStorage && pieces[0].IsFood()) ServeStoredFood();
            return true;
        }

        private void ServeStoredFood()
        {
            if (cub == null || !cub.TryGetComponent(out CubCare care) || !care.CanEatSolidFood)
                return;
            if (story != null && story.CurrentObjective?.Goal == TaskGoal.FeedCub)
            {
                care.ServeFood();
                return;
            }
            if (StorageFeedingHintSeen)
                return;
            StorageFeedingHintSeen = true;
            const string message = "Mláďa sa môže najesť zo zásob.";
            if (denPanel == null || !denPanel.ShowSuppliesMessage(message)) hud?.ShowSubtitle(message);
        }

        private void OnDestroy() { if (decay != null) decay.UnregisterContainer(storage); }

        private PlayerStats playerStats;
        private CubStats cubStats;
        private GameClock clock;
        private WeekProgression weekProgression;
        private SaveManager saveManager;
        private BoxCollider playerBody;
        private CubController cub;
        private CubCare cubCare;
        internal ItemContainer CubInventory => cubCare != null ? cubCare.Inventory : null;
        private bool nightActive;

        public event System.Action NightStarted;
        public event System.Action NightEnded;
        internal event System.Action WokeUp;
        private PlayerController playerController;
        private ActorAnimation playerAnimation;
        private GameInput gameInput;
        private GameController gameController;
        private bool isSleeping;
        private bool isWaking;
        private bool clockWasRunning;
        public bool IsSleeping => isSleeping;
        private bool HasFailed => gameController != null && gameController.HasFailed;

        private int lastSleepFrame = -1;

        private void Start()
        {
            if (sleepZone == null)
            {
                Debug.LogError("DenController: Assign the den's Sleep Zone collider.", this);

                enabled = false;
                return;
            }

            if (!sleepZone.isTrigger)
            {
                Debug.LogError("DenController: Enable Is Trigger on Sleep Zone.", this);

                enabled = false;
                return;
            }

            if (!SceneReferences.TryFindUnique<PlayerStats>(SceneReferences.PlayerTag, this, out playerStats) ||
                !SceneReferences.TryFindUnique<GameClock>(SceneReferences.SystemsTag, this, out clock) ||
                !SceneReferences.TryFindUnique<WeekProgression>(SceneReferences.SystemsTag, this, out weekProgression) ||
                !SceneReferences.TryFindUnique<SaveManager>(SceneReferences.SystemsTag, this, out saveManager))
            {
                enabled = false;
                return;
            }

            // assign the player tag to the player object in the scene
            playerBody = playerStats.GetComponent<BoxCollider>();
            playerController = playerStats.GetComponent<PlayerController>();
            playerAnimation = playerStats.GetComponent<ActorAnimation>();
            SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out gameInput, false);
            SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out gameController, false);
            SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out decay, false);
            SceneReferences.TryFindUnique(SceneReferences.CubTag, this, out cubStats, false);
            if (cubStats != null)
            {
                cub = cubStats.GetComponent<CubController>();
                cubCare = cubStats.GetComponent<CubCare>();
            }
            inventory = playerStats.GetComponent<PlayerInventory>();
            denPanel = GetComponent<DenPanel>();
            weekTransition = gameController != null ? gameController.WeekTransition : null;
            stormJourney = FindFirstObjectByType<StormJourney>();
            hud = FindFirstObjectByType<GameHUD>();
            SceneReferences.TryFindUnique(SceneReferences.StoryControllerTag, this, out story, false);
            SetStorageDecayRate(StorageDecayRate);

            if (playerBody == null || playerBody.isTrigger)
            {
                Debug.LogError("DenController: The object tagged 'Player' needs a non-trigger BoxCollider on the same object.", this);

                enabled = false;
            }
        }

        internal bool IsEntranceTarget(Collider hit) => hit == entranceTarget;

        internal bool IsNearEntrance(Vector3 position, float range) => entranceTarget != null
            && (entranceTarget.ClosestPoint(position) - position).sqrMagnitude <= range * range;

        internal bool IsCubInside()
        {
            if (cub == null || sleepZone == null || !sleepZone.enabled || !sleepZone.gameObject.activeInHierarchy)
                return false;
            Vector3 position = cub.transform.position;
            return (sleepZone.ClosestPoint(position) - position).sqrMagnitude <= 0.000001f;
        }

        internal string GetSleepSuppliesSummary()
        {
            if (CanShelter) return "Spiace líšky prečkajú búrku v brlohu.";
            const string intro = "Na pár dní si oddýchneme v brlohu.";
            var amounts = new Dictionary<string, int>();
            foreach (ItemInstance item in GetStoredFood())
            {
                string name = item.GetDefinition().DisplayName;
                amounts.TryGetValue(name, out int amount);
                amounts[name] = amount + 1;
            }
            string summary = intro;
            if (CountCarriedFood() > 0)
                summary += "\nJedlo v papuliach sa cez noc minie.";
            if (amounts.Count == 0) return summary;

            var portions = new List<string>();
            foreach (var portion in amounts)
                portions.Add($"{portion.Key} ×{portion.Value}");
            return summary + (HasCooledStorage ? "\nV chladenom sklade vydrží do ďalšieho dňa:\n" : "\nZo zásob sa cez noc minie:\n")
                + string.Join(" · ", portions);
        }

        internal string GetSleepProblems()
        {
            if (CanShelter) return GetShelterProblem();

            var problems = new List<string>();
            if (story != null && !story.CanSleep)
            {
                WeekTask task = story.CurrentObjective;
                problems.Add(task?.Goal == TaskGoal.StockDen
                    ? $"Doplň zásoby pred spaním ({CountQuestFood()}/{task.RequiredFood})."
                    : "Nemôžeš ísť spať, kým nemáš všetky denné úlohy splnené.");
            }
            if (story == null && CountStoredFood() == 0)
                problems.Add("Nemôžeš ísť spať, kým nemáš v zásobách žiadne jedlo.");
            if (!playerStats.CanSurviveSleep)
                problems.Add("Nemôžeš ísť spať, matka je príliš hladná alebo smädná.");
            // in the first week the cub drinks only milk, nursing helps with hunger and thirst
            if (cubStats != null && !cubStats.CanSurviveSleep && cub != null && cub.GetStage() == CubStage.Newborn)
                problems.Add("Nemôžeš ísť spať, mláďa je hladné. Najprv ho nakoj.");
            else if (cubStats != null && !cubStats.CanSurviveSleep)
                problems.Add(cubStats.IsTooHungryToSleep && cubStats.IsTooThirstyToSleep
                    ? "Nemôžeš ísť spať, mláďa je hladné aj smädné. Nakŕm ho a doveď ho k vode."
                    : cubStats.IsTooHungryToSleep
                        ? "Nemôžeš ísť spať, mláďa je hladné. Najprv ho nakŕm."
                        : "Nemôžeš ísť spať, mláďa je smädné. Najprv ho doveď k vode.");
            return string.Join("\n", problems);
        }

        // After the theft the family may sleep hungry when there is nothing to eat.
        // Meat the mother carries is eaten first, or given to the cub when it is the cub's portion.
        private string GetShelterProblem()
        {
            bool carriesPortion = inventory != null && inventory.GetContainer().GetItems().Exists(item =>
                StayClose.Game.Hunter.HunterLoot.IsPortion(item.GetDefinition()) && !item.IsSpoiled());
            if (!carriesPortion) return string.Empty;
            bool motherAte = StayClose.Game.Hunter.HunterLoot.MotherAtePortion(story);
            if (!motherAte && playerStats.IsTooHungryToSleep)
                return "Si hladná. Najprv zjedz porciu mäsa, ktorú nesieš.";
            if (motherAte && cubStats != null && cubStats.IsTooHungryToSleep)
                return "Mláďa je hladné. Daj mu porciu mäsa, ktorú nesieš.";
            return string.Empty;
        }

        public override bool CanInteract(PlayerInteraction player)
        {
            return isActiveAndEnabled &&
                denPanel != null && denPanel.IsAvailable &&
                player != null &&
                player.isActiveAndEnabled &&
                player.GetPlayerStats() == playerStats &&
                CanOpenMenu();
        }

        // the den actions are shown as key icons (DenActionHints), not as text
        public override string GetPrompt(PlayerInteraction player) => string.Empty;

        // E at the den is held to sleep, PlayerInteraction handles it
        public override void Interact(PlayerInteraction player) { }

        internal void OpenStorage()
        {
            if (denPanel == null || !CanOpenMenu()) return;
            denPanel.Open();
        }

        // why the family cannot go to sleep now, empty when nothing stands in the way
        internal string GetSleepRefusal()
        {
            if (!CanShelter && weekProgression != null && !weekProgression.CanEndWeek())
                return "Dnes sa už spať nedá.";
            return GetSleepProblems();
        }

        internal void RefuseSleep(string reason) => hud?.ShowRejection(reason);

        internal void WarnIfShelteringWithLowNeeds()
        {
            if (!CanShelter) return;
            bool motherNeedsFoodOrWater = !playerStats.CanSurviveSleep;
            bool cubNeedsFoodOrWater = cubStats != null && !cubStats.CanSurviveSleep;
            if (motherNeedsFoodOrWater && cubNeedsFoodOrWater)
                hud?.ShowSubtitle("Obe ste hladné alebo smädné. Pred odpočinkom sa najedzte a napite, ak môžete.");
            else if (motherNeedsFoodOrWater)
                hud?.ShowSubtitle("Si hladná alebo smädná. Pred odpočinkom sa najedz alebo napi, ak môžeš.");
            else if (cubNeedsFoodOrWater)
                hud?.ShowSubtitle("Mláďa je hladné alebo smädné. Ak môžeš, daj mu pred odpočinkom jesť alebo piť.");
        }

        public bool CanOpenMenu() => isActiveAndEnabled && !isSleeping && Time.timeScale > 0f
            && inventory != null && inventory.CanUseItems() && IsPlayerInside();

        public bool IsPlayerInside()
        {
            if (sleepZone == null || playerBody == null ||
                !sleepZone.enabled || !playerBody.enabled ||
                !sleepZone.gameObject.activeInHierarchy ||
                !playerBody.gameObject.activeInHierarchy)
                return false;

            Bounds bodyBounds = playerBody.bounds;

            Vector3 min = bodyBounds.min;
            Vector3 max = bodyBounds.max;

            // check all 8 corners of the player's bounding box to see if they are inside the sleep zone
            for (int x = 0; x < 2; x++)
                for (int y = 0; y < 2; y++)
                    for (int z = 0; z < 2; z++)
                    {
                        Vector3 corner = new Vector3(
                            x == 0 ? min.x : max.x,
                            y == 0 ? min.y : max.y,
                            z == 0 ? min.z : max.z);

                        Vector3 closestPoint = sleepZone.ClosestPoint(corner);

                        // allow a small tolerance for floating-point inaccuracies when checking if the corner is inside the sleep zone
                        if ((closestPoint - corner).sqrMagnitude > 0.000001f)
                            return false;
                    }

            return true;
        }

        public bool CanSleep(bool fromMenu = false) => IsSleepAvailable(fromMenu);

        public bool IsSleepAvailable(bool fromMenu = false)
        {
            return isActiveAndEnabled && !HasFailed && !isSleeping && Time.timeScale > 0f &&
                (gameInput == null || gameInput.GameplayEnabled || (fromMenu && denPanel != null && denPanel.IsOpen())) &&
                (playerController == null || (!playerController.IsMovementLocked && !playerController.IsPouncing())) &&
                (playerAnimation == null || !playerAnimation.IsBusy) &&
                playerStats != null && playerStats.isActiveAndEnabled && playerStats.IsAlive() &&
                clock != null && clock.IsRunning() &&
                weekProgression != null && weekProgression.isActiveAndEnabled &&
                sleepZone != null && sleepZone.isTrigger &&
                lastSleepFrame != Time.frameCount &&
                IsPlayerInside() && (weekProgression.CanEndWeek() || CanShelter);
        }

        public bool TrySleep()
        {
            if (!CanSleep() || GetSleepProblems().Length > 0)
                return false;

            lastSleepFrame = Time.frameCount;

            isSleeping = true;
            clockWasRunning = clock.IsRunning();
            clock.SetRunning(false);
            gameController?.RefreshInputState();
            StartCoroutine(GoToSleep());

            return true;
        }

        private IEnumerator GoToSleep()
        {
            if (cub != null && !cub.IsSleeping)
            {
                bool wasFollowing = cub.IsFollowing;
                bool? cubArrived = null;
                if (cub.TryRunToBed(arrived => cubArrived = arrived))
                    yield return new WaitUntil(() => !CanContinueSleep() || cubArrived.HasValue);

                if (CanContinueSleep() && cubArrived != true)
                {
                    if (wasFollowing) cub.StartFollowing();
                    RefuseSleep("Mláďa sa nevie dostať na miesto na spanie.");
                    CancelSleep();
                    yield break;
                }
            }
            if (!CanContinueSleep()) { CancelSleep(!HasFailed); yield break; }

            if (playerAnimation != null && playerAnimation.isActiveAndEnabled)
            {
                playerAnimation.Sleep();
                if (!playerAnimation.IsSleeping) { CancelSleep(); yield break; }
            }

            bool sheltering = CanShelter;
            if (sheltering) stormJourney.BeginShelterStorm();
            StartNight();
            if (playerController != null) playerController.SetMovementLocked(true);
            yield return sheltering ? ShelterFromStorm() : SleepRoutine();
        }

        private IEnumerator ShelterFromStorm()
        {
            if (playerAnimation != null && playerAnimation.isActiveAndEnabled)
                yield return new WaitUntil(() => !CanContinueSleep() || !playerAnimation.isActiveAndEnabled || playerAnimation.IsResting);
            if (!CanContinueSleep()) { CancelSleep(!HasFailed); yield break; }

            stormFadeHud = FindFirstObjectByType<GameHUD>();
            if (stormFadeHud != null) yield return stormFadeHud.FadeOut(0.85f);
            yield return new WaitForSeconds(0.75f);
            if (!CanContinueSleep()) { CancelSleep(!HasFailed); yield break; }

            clock.SetTimeOfDay(22f);
            playerStats.RestoreSleepHealth(1f, SleepHealthMultiplier);
            if (cubStats != null) cubStats.RestoreSleepHealth(1f);
            stormJourney.WakeDuringStorm();
            yield return new WaitForSeconds(1.1f);
            if (!CanContinueSleep()) { CancelSleep(!HasFailed); yield break; }

            bool saved = saveManager.TryCreateCheckpoint();
            if (!CanContinueSleep()) { CancelSleep(!HasFailed); yield break; }

            isWaking = true;
            EndNight();
            if (playerAnimation != null && playerAnimation.isActiveAndEnabled)
                playerAnimation.WakeUp();
            if (stormFadeHud != null) yield return stormFadeHud.FadeIn(1f);
            stormFadeHud = null;
            if (playerAnimation != null && playerAnimation.isActiveAndEnabled)
                yield return new WaitUntil(() => !CanContinueSleep() || !playerAnimation.IsBusy);
            FinishWaking();
            stormJourney.StrikeRavineTree();
            if (saved && !HasFailed) hud?.ShowSubtitle("Hra uložená");
        }

        private IEnumerator SleepRoutine()
        {
            if (playerAnimation != null && playerAnimation.isActiveAndEnabled)
                yield return new WaitUntil(() => !CanContinueSleep() || playerAnimation == null || !playerAnimation.isActiveAndEnabled || playerAnimation.IsResting);

            float progress = 0f;
            float restRestore = Mathf.Max(0f, playerStats.GetMaximumRest() - playerStats.GetRest());
            while (progress < 1f)
            {
                if (!CanContinueSleep()) { CancelSleep(!HasFailed); yield break; }
                float next = Mathf.Min(1f, progress + Time.deltaTime / Mathf.Max(0.1f, sleepStatsDuration));
                float portion = next - progress;
                playerStats.ApplySleep(portion, restRestore, SleepHealthMultiplier);
                if (cubStats != null) cubStats.ApplySleep(portion);
                if (!CanContinueSleep()) { CancelSleep(!HasFailed); yield break; }
                progress = next;
                if (progress < 1f) yield return null;
            }

            if (!CanContinueSleep()) { CancelSleep(!HasFailed); yield break; }
            PassNight();
            if (weekTransition != null && weekTransition.TryShow(weekProgression.GetCurrentWeek()))
                yield return new WaitWhile(() => weekTransition.IsOpen);
            // create the checkpoint after choosing an upgrade so the earned point is saved
            bool saved = saveManager.TryCreateCheckpoint();
            if (!CanContinueSleep()) { CancelSleep(!HasFailed); yield break; }
            isWaking = true;
            EndNight();
            if (playerAnimation != null && playerAnimation.isActiveAndEnabled)
            {
                playerAnimation.WakeUp();
                yield return new WaitUntil(() => !CanContinueSleep() || playerAnimation == null || !playerAnimation.isActiveAndEnabled || !playerAnimation.IsBusy);
            }
            FinishWaking();
            if (!HasFailed)
            {
                string week = WeekProgression.WeekLabel(weekProgression.GetCurrentWeek());
                hud?.ShowSubtitle(saved ? week + "\nHra uložená" : week);
            }
        }

        internal void WakeAtStart() => BeginWaking(false, true);
        internal void WakeAtCheckpoint(bool cameraIntro = false) => BeginWaking(true, cameraIntro);

        private void BeginWaking(bool checkpoint, bool cameraIntro)
        {
            if (playerAnimation == null || playerController == null) return;
            CancelSleep();
            playerAnimation.CancelAction();
            playerController.SetMovementLocked(false);
            if (checkpoint && checkpointWakePose != null)
                playerController.Teleport(checkpointWakePose.position, checkpointWakePose.rotation);
            if (!playerAnimation.EnterSleepingPose()) return;
            PutCubToBed();
            isSleeping = true;
            isWaking = true;
            clockWasRunning = clock.IsRunning();
            clock.SetRunning(false);
            gameController?.RefreshInputState();
            if (cameraIntro && Camera.main != null && Camera.main.TryGetComponent(out PlayerCamera camera))
                camera.BeginIntro();
            StartCoroutine(CheckpointWakeRoutine(cameraIntro));
        }

        private void PutCubToBed()
        {
            if (cub == null) return;
            cub.ReturnToHome();
            cub.EnterSleepingPose();
        }

        private IEnumerator CheckpointWakeRoutine(bool cameraIntro)
        {
            if (cameraIntro && Camera.main != null && Camera.main.TryGetComponent(out PlayerCamera camera))
                yield return camera.ApproachSleepingPlayer(wakeCameraDuration);
            else
                yield return null;

            if (!CanContinueSleep()) { CancelSleep(!HasFailed); yield break; }
            playerAnimation.WakeUp();
            if (cub != null) cub.WakeUp();
            yield return new WaitUntil(() => !CanContinueSleep() || !playerAnimation.IsBusy);
            FinishWaking();
            // a checkpoint from the storm night wakes the mother with the falling tree again
            if (stormJourney != null) stormJourney.StrikeRavineTree();
        }

        private void PassNight()
        {
            if (!CanContinueSleep()) return;
            int mealsFromStorage = HasCooledStorage && story != null ? story.RequiredStoredFood - CountCarriedFood() : 0;
            UseUpFood(inventory.GetContainer());
            // what the cub carries is eaten or spoils overnight like the food in the mouth
            if (CubInventory != null) UseUpFood(CubInventory);
            if (!HasCooledStorage)
                UseUpFood(GetStorage());
            else
                EatRequiredStoredFood(mealsFromStorage);

            SetStorageDecayRate(0f);
            clock.AdvanceToMorning();
            UpdateFreshness();
            SetStorageDecayRate(StorageDecayRate);
            // a cooled storage keeps the extra food, each piece loses half of the full freshness overnight
            var spoiled = new List<ItemInstance>();
            foreach (ItemInstance food in GetStoredFood())
            {
                float left = food.GetFreshness01() - cooledNightFreshnessLoss;
                if (left <= 0f) spoiled.Add(food);
                else food.SetFreshness(left);
            }
            if (spoiled.Count > 0) GetStorage().TryRemoveRange(spoiled);
            weekProgression.StartNextWeek();
            // in the last week there is no free prey, the family wakes up fed and lives on the stolen meat
            if (weekProgression.GetCurrentWeek() == WeekProgression.WeekCount)
            {
                playerStats.FillSatiety();
                if (cubStats != null) cubStats.FillSatiety();
            }
        }

        // the family eats the pieces the week required, the ones closest to spoiling first
        private void EatRequiredStoredFood(int required)
        {
            if (required <= 0) return;
            List<ItemInstance> food = GetStoredFood();
            food.Sort((a, b) => a.GetFreshness01().CompareTo(b.GetFreshness01()));
            // a bigger catch covers more meals, so fewer pieces may be eaten
            var eaten = new List<ItemInstance>();
            int meals = 0;
            foreach (ItemInstance piece in food)
            {
                if (meals >= required) break;
                eaten.Add(piece);
                meals += piece.GetDefinition().MealValue;
            }
            if (eaten.Count > 0) GetStorage().TryRemoveRange(eaten);
        }

        private static void UseUpFood(ItemContainer container)
        {
            List<ItemInstance> food = container.GetItems().FindAll(item => item.IsFood());
            if (food.Count > 0)
                container.TryRemoveRange(food);
        }

        private int CountStoredFood() => CountMeals(GetStorage());

        private int CountCarriedFood() => CountMeals(inventory?.GetContainer()) + CountMeals(CubInventory);

        internal int CountQuestFood() => CountStoredFood() + CountCarriedFood();

        private static int CountMeals(ItemContainer container)
        {
            if (container == null) return 0;
            int count = 0;
            for (int slot = 0; slot < container.GetCapacity(); slot++)
                foreach (ItemInstance item in container.GetSlot(slot))
                    if (IsFreshFood(item)) count += item.GetDefinition().MealValue;
            return count;
        }

        // "Zajac sa ráta za 2 jedlá." for the bigger catches that count toward the objective.
        internal string GetMealValueNote()
        {
            List<ItemInstance> foodForQuest = GetStoredFood();
            if (inventory != null) foodForQuest.AddRange(inventory.GetContainer().GetItems().FindAll(IsFreshFood));
            if (CubInventory != null) foodForQuest.AddRange(CubInventory.GetItems().FindAll(IsFreshFood));
            var names = new List<string>();
            int value = 1;
            foreach (ItemInstance item in foodForQuest)
            {
                ItemData food = item.GetDefinition();
                if (food.MealValue <= 1 || names.Exists(name => string.Equals(name, food.DisplayName, System.StringComparison.OrdinalIgnoreCase))) continue;
                names.Add(names.Count == 0 ? food.DisplayName : food.DisplayName.ToLowerInvariant());
                value = food.MealValue;
            }
            if (names.Count == 0) return string.Empty;
            string meals = value >= 5 ? "jedál" : "jedlá";
            return names.Count == 1
                ? $"{names[0]} sa ráta za {value} {meals}."
                : $"{string.Join(" a ", names)} sa rátajú za {value} {meals}.";
        }

        private static bool IsFreshFood(ItemInstance item) => item.IsFood() && !item.IsSpoiled();

        private List<ItemInstance> GetStoredFood() => GetStorage().GetItems().FindAll(IsFreshFood);

        private bool CanContinueSleep() => isSleeping && !HasFailed && playerStats != null && playerStats.IsAlive()
            && (cubStats == null || cubStats.IsAlive());

        private void FinishWaking()
        {
            bool wokeUp = CanContinueSleep();
            FinishSleep();
            if (wokeUp) WokeUp?.Invoke();
        }

        private void FinishSleep(bool restoreClock = true)
        {
            if (isSleeping && restoreClock && !HasFailed && clock != null)
                clock.SetRunning(clockWasRunning);
            if (isSleeping && playerController != null)
                playerController.SetMovementLocked(false);
            EndNight();
            isSleeping = false;
            isWaking = false;
            gameController?.RefreshInputState();
        }

        private void StartNight()
        {
            nightActive = true;
            if (cub != null) cub.Sleep();
            NightStarted?.Invoke();
        }

        private void EndNight()
        {
            if (!nightActive)
                return;

            nightActive = false;
            if (cub != null) cub.WakeUp();
            NightEnded?.Invoke();
        }

        public void CancelSleep(bool restoreClock = true)
        {
            if (!isSleeping) return;
            StopAllCoroutines();
            if (stormFadeHud != null) stormFadeHud.ClearFade();
            stormFadeHud = null;
            if (Camera.main != null && Camera.main.TryGetComponent(out PlayerCamera camera)) camera.CancelIntro();
            if (cub != null)
            {
                cub.CancelPointTrip();
                cub.WakeUp();
            }
            if (playerAnimation != null) playerAnimation.CancelAction();
            FinishSleep(restoreClock);
        }

        internal void FinishWakingForDebugCommand()
        {
            if (!isWaking || !CanContinueSleep()) return;

            CancelSleep();
            WokeUp?.Invoke();
            stormJourney?.StrikeRavineTree();
        }

        private void OnDisable() => CancelSleep();
    }
}
