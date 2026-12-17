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
        [Tooltip("Share of the next day that food lasts after a night in a cooled storage.")]
        [SerializeField, Range(0f, 1f)] private float cooledFoodDuration = 1f / 3f;
        [SerializeField] private Transform checkpointWakePose;
        [SerializeField, Min(0.1f)] private float wakeCameraDuration = 1.6f;
        internal Transform CheckpointWakePose => checkpointWakePose;
        internal Vector3 EntrancePosition => entranceTarget != null ? entranceTarget.bounds.center : transform.position;
        private ItemContainer storage;
        private FoodDecay decay;
        private PlayerInventory inventory;
        private DenPanel denPanel;
        private DayTransitionScreen dayTransition;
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

        internal bool TryTransferToStorage(PlayerInventory caller, int slot)
        {
            if (caller != inventory || !CanOpenMenu()) return false;
            UpdateFreshness();
            ItemContainer source = inventory.GetContainer();
            var pieces = source.GetSelection(slot, source.GetSlot(slot).Count);
            if (pieces == null) return false;
            ItemContainer target = GetStorage();
            while (pieces.Count > 0 && !target.CanAdd(pieces))
                pieces.RemoveAt(pieces.Count - 1);
            if (pieces.Count == 0 || !source.TryTransferItemsTo(target, pieces)) return false;
            if (pieces[0].IsFood()) ServeStoredFood();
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
        private DayProgression dayProgression;
        private SaveManager saveManager;
        private BoxCollider playerBody;
        private CubController cub;
        private bool nightActive;

        public event System.Action NightStarted;
        public event System.Action NightEnded;
        private PlayerController playerController;
        private ActorAnimation playerAnimation;
        private GameInput gameInput;
        private GameController gameController;
        private bool isSleeping;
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
                !SceneReferences.TryFindUnique<DayProgression>(SceneReferences.SystemsTag, this, out dayProgression) ||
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
            }
            inventory = playerStats.GetComponent<PlayerInventory>();
            denPanel = GetComponent<DenPanel>();
            dayTransition = GetComponent<DayTransitionScreen>();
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
            if (inventory != null && inventory.GetContainer().GetItems().Exists(item => item.IsFood()))
                summary += "\nJedlo v papuli sa cez noc minie.";
            if (amounts.Count == 0) return summary;

            var portions = new List<string>();
            foreach (var portion in amounts)
                portions.Add($"{portion.Key} ×{portion.Value}");
            return summary + (HasCooledStorage ? "\nV chladenom sklade vydrží do ďalšieho dňa:\n" : "\nZo zásob sa cez noc minie:\n")
                + string.Join(" · ", portions);
        }

        internal string GetSleepProblems()
        {
            if (CanShelter) return string.Empty;

            var problems = new List<string>();
            if (story != null && !story.CanSleep)
                problems.Add("Nemôžeš ísť spať, kým nemáš všetky denné úlohy splnené.");
            if (GetStoredFood().Count == 0)
                problems.Add("Nemôžeš ísť spať, kým nemáš v zásobách žiadne jedlo.");
            if (!playerStats.CanSurviveSleep)
                problems.Add("Nemôžeš ísť spať, matka je príliš hladná alebo smädná.");
            if (cubStats != null && !cubStats.CanSurviveSleep)
                problems.Add("Nemôžeš ísť spať, mláďa je príliš hladné alebo smädné.");
            return string.Join("\n", problems);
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

        public override string GetPrompt(PlayerInteraction player)
        {
            return CanInteract(player) ? "E - Otvoriť brloh" : string.Empty;
        }

        public override void Interact(PlayerInteraction player)
        {
            if (!CanInteract(player)) return;
            if (denPanel != null) denPanel.Open();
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
                dayProgression != null && dayProgression.isActiveAndEnabled &&
                sleepZone != null && sleepZone.isTrigger &&
                lastSleepFrame != Time.frameCount &&
                IsPlayerInside() && (dayProgression.CanEndDay() || CanShelter);
        }

        public bool TrySleep()
        {
            if (!CanSleep() || GetSleepProblems().Length > 0)
                return false;

            lastSleepFrame = Time.frameCount;

            if (playerAnimation != null && playerAnimation.isActiveAndEnabled)
            {
                playerAnimation.Sleep();
                if (!playerAnimation.IsSleeping) return false;
            }

            isSleeping = true;
            bool sheltering = CanShelter;
            if (sheltering) stormJourney.BeginShelterStorm();
            StartNight();
            clockWasRunning = clock.IsRunning();
            clock.SetRunning(false);
            if (playerController != null) playerController.SetMovementLocked(true);
            gameController?.RefreshInputState();
            StartCoroutine(sheltering ? ShelterFromStorm() : SleepRoutine());

            return true;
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
            PutCubToBed();
            stormJourney.WakeDuringStorm();
            yield return new WaitForSeconds(1.1f);
            if (!CanContinueSleep()) { CancelSleep(!HasFailed); yield break; }

            bool saved = saveManager.TryCreateCheckpoint();
            if (!CanContinueSleep()) { CancelSleep(!HasFailed); yield break; }

            EndNight();
            if (playerAnimation != null && playerAnimation.isActiveAndEnabled)
                playerAnimation.WakeUp();
            if (stormFadeHud != null) yield return stormFadeHud.FadeIn(1f);
            stormFadeHud = null;
            if (playerAnimation != null && playerAnimation.isActiveAndEnabled)
                yield return new WaitUntil(() => !CanContinueSleep() || !playerAnimation.IsBusy);
            FinishSleep();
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
            if (dayTransition != null && dayTransition.TryShow(dayProgression.GetCurrentDay()))
                yield return new WaitWhile(() => dayTransition.IsOpen);
            // create the checkpoint after choosing an upgrade so the earned point is saved
            bool saved = saveManager.TryCreateCheckpoint();
            if (!CanContinueSleep()) { CancelSleep(!HasFailed); yield break; }
            EndNight();
            if (playerAnimation != null && playerAnimation.isActiveAndEnabled)
            {
                playerAnimation.WakeUp();
                yield return new WaitUntil(() => !CanContinueSleep() || playerAnimation == null || !playerAnimation.isActiveAndEnabled || !playerAnimation.IsBusy);
            }
            FinishSleep();
            if (!HasFailed)
            {
                string week = DayProgression.WeekLabel(dayProgression.GetCurrentDay());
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
            FinishSleep();
        }

        private void PassNight()
        {
            if (!CanContinueSleep()) return;
            UseUpFood(inventory.GetContainer());
            if (!HasCooledStorage)
                UseUpFood(GetStorage());

            SetStorageDecayRate(0f);
            clock.AdvanceToMorning();
            UpdateFreshness();
            SetStorageDecayRate(StorageDecayRate);
            foreach (ItemInstance food in GetStoredFood())
                food.SetFreshness(cooledFoodDuration * StorageDecayRate);
            dayProgression.StartNextDay();
        }

        private static void UseUpFood(ItemContainer container)
        {
            List<ItemInstance> food = container.GetItems().FindAll(item => item.IsFood());
            if (food.Count > 0)
                container.TryRemoveRange(food);
        }

        private List<ItemInstance> GetStoredFood() => GetStorage().GetItems().FindAll(item => item.IsFood() && !item.IsSpoiled());

        private bool CanContinueSleep() => isSleeping && !HasFailed && playerStats != null && playerStats.IsAlive()
            && (cubStats == null || cubStats.IsAlive());

        private void FinishSleep(bool restoreClock = true)
        {
            if (isSleeping && restoreClock && !HasFailed && clock != null)
                clock.SetRunning(clockWasRunning);
            if (isSleeping && playerController != null)
                playerController.SetMovementLocked(false);
            EndNight();
            isSleeping = false;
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
            if (cub != null) cub.WakeUp();
            if (playerAnimation != null) playerAnimation.CancelAction();
            FinishSleep(restoreClock);
        }

        private void OnDisable() => CancelSleep();
    }
}
