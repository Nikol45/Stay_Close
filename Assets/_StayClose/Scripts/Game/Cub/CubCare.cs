using System;
using System.Collections.Generic;
using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Data;
using StayClose.Game.Den;
using StayClose.Game.Inventory;
using StayClose.Game.Interaction;
using StayClose.Game.Player;
using StayClose.Game.Presentation;
using StayClose.Game.Story;
using StayClose.Game.UI;

namespace StayClose.Game.Cub
{
    [DisallowMultipleComponent, RequireComponent(typeof(CubController))]
    public class CubCare : Interactable
    {
        private const float CubNursingLoopStart = 3f + 10f / 24f;
        internal const int InventoryCapacity = 4;

        [SerializeField, Min(0.1f)] private float careDistance = 2f;
        [SerializeField, Range(0f, 1f)] private float storageFeedingThreshold = 0.5f;
        [SerializeField, Range(0f, 1f)] private float independentDrinkingThreshold = 0.5f;
        [SerializeField, Range(0f, 1f)] private float waterSearchThreshold = 0.15f;
        [SerializeField, Min(1f)] private float waterSearchRetryDelay = 10f;
        [Tooltip("Below this share of satiety the older cub goes back to the den on its own when there is food in the storage.")]
        [SerializeField, Range(0f, 1f)] private float foodSearchThreshold = 0.15f;
        [SerializeField, Min(1f)] private float independentDrinkingRange = 30f;
        private CubController cub;
        private CubStats stats;
        private PlayerStats mother;
        private PlayerController movement;
        private PlayerInventory inventory;
        private DenController den;
        private FoodDecay decay;
        private GameClock clock;
        private GameInput input;
        private ActorAnimation motherAnimation;
        private Animator cubAnimator;
        private Rigidbody cubBody;
        private enum NursingPhase { Approaching, LyingDown, Feeding }
        private NursingPhase nursingPhase;
        private readonly Vector3[] approachPoints = new Vector3[3];
        private readonly List<Vector3> reachedApproachPoints = new(3);
        private int approachIndex;
        private int approachCount;
        private bool mirroredNursing;
        private bool mirroredCub;
        private int startedFrame;
        private int stoppedFrame = -1;
        private const float ServedFoodDelay = 3f;
        private bool foodServed;
        private float servedFoodAt;
        private float nextStorageCheck;
        private float nextWaterCheck;
        private float nextFoodSearch;
        private WaterSource[] waterSources;
        private StormJourney storm;
        private StoryController story;
        public bool IsNursing { get; private set; }
        // the older cub carries its own food, it eats from it before the den storage
        internal ItemContainer Inventory { get; } = new ItemContainer(InventoryCapacity);
        public event Action Fed;
        public event Action Drank;
        public event Action NursedToFull;
        public event Action<string> MessageShown;
        // calm news about the cub, shown above the inventory without the refusal shake
        public event Action<string> NoticeShown;
        private const float SecondDrinkCallDelay = 5f;
        private float secondDrinkCallAt;
        private bool quietWaterTrip;
        internal bool IsOnQuietWaterTrip => quietWaterTrip && cub.IsSeekingWater;
        internal bool IsStormUnderway => storm != null && storm.IsUnderway;
        internal bool CanEatSolidFood => cub != null && cub.GetStage() != CubStage.Newborn;
        public float NursingProgress => Mathf.Min(stats.GetSatiety() / stats.GetMaximumSatiety(),
            stats.GetHydration() / stats.GetMaximumHydration());

        private void Awake()
        {
            cub = GetComponent<CubController>();
            stats = GetComponent<CubStats>();
            cubAnimator = GetComponentInChildren<Animator>();
            cubBody = GetComponent<Rigidbody>();
        }
        private void Start()
        {
            SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out mother);
            if (mother != null)
            {
                movement = mother.GetComponent<PlayerController>();
                inventory = mother.GetComponent<PlayerInventory>();
                motherAnimation = mother.GetComponent<ActorAnimation>();
                mother.Drank += DrinkWithMother;
            }
            waterSources = FindObjectsByType<WaterSource>(FindObjectsSortMode.None);
            storm = FindFirstObjectByType<StormJourney>();
            SceneReferences.TryFindUnique(SceneReferences.StoryControllerTag, this, out story, false);
            SceneReferences.TryFindUnique(SceneReferences.DenTag, this, out den, false);
            SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out decay, false);
            if (decay != null) decay.RegisterContainer(Inventory, 1f);
            Inventory.Changed += RememberInventoryFood;
            if (den != null) den.GetStorage().Changed += RememberStorageFood;
            RememberInventoryFood();
            RememberStorageFood();
            SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out clock);
            SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out input, false);
        }
        public bool IsInReach() => mother != null && Vector3.Distance(mother.transform.position, transform.position) <= careDistance;
        private bool CanCare() => isActiveAndEnabled && stats.IsAlive() && mother != null && mother.IsAlive()
            && IsInReach() && Time.timeScale > 0f && clock != null && clock.IsRunning();
        // F nurses the young cub, the older one opens its inventory instead
        public override bool CanInteract(PlayerInteraction player) => player != null && player.GetPlayerStats() == mother
            && CanCare() && !IsNursing && !cub.IsReturningHome && Time.frameCount != stoppedFrame
            && inventory != null && inventory.CanUseItems() && (cub.CanNurse || den != null);
        public override string GetPrompt(PlayerInteraction player) => cub.CanNurse ? "[F] Nakojiť" : "[F] Inventár mláďaťa";
        public override void Interact(PlayerInteraction player)
        {
            if (!CanInteract(player)) return;
            if (cub.CanNurse) TryNurse();
            else if (den.TryGetComponent(out DenPanel panel)) panel.OpenCub(this);
        }

        // the window stays open while the cub is close, alive and awake
        internal bool CanOpenInventory() => isActiveAndEnabled && !cub.CanNurse && !cub.IsSleeping && stats.IsAlive()
            && mother != null && mother.IsAlive() && Time.timeScale > 0f
            && Vector3.Distance(mother.transform.position, transform.position) <= careDistance + 1f;
        internal void ShowMessage(string text) => MessageShown?.Invoke(text);
        private bool Reject(string reason)
        {
            ShowMessage(reason);
            return false;
        }
        public bool TryNurse()
        {
            if (!CanCare() || IsNursing || cub.IsReturningHome || movement == null || inventory == null || !inventory.CanUseItems())
                return Reject("Starostlivosť teraz nie je dostupná.");
            if (!cub.CanNurse) return Reject("Toto mláďa už neprijíma mlieko.");
            if (stats.IsFull) return Reject("Mláďa je sýte aj napité.");
            var settings = cub.CurrentCare;
            if (mother.GetSatiety() <= 0f || mother.GetRest() <= 0f)
                return Reject("Matka nemá dosť sýtosti alebo odpočinku.");
            if (settings.satietyPerGameHour <= 0f || settings.hydrationPerGameHour <= 0f)
                return Reject("Rýchlosť kojenia musí byť kladná.");
            if (!movement.IsGrounded || !cub.HasGround(mother.transform))
                return Reject("Na kojenie treba pevnú zem.");
            if (!cubAnimator || !cubAnimator.isActiveAndEnabled || !motherAnimation
                || !ActorAnimation.HasActionState(cubAnimator, ActorAnimation.NursingCubState))
                return Reject("Starostlivosť teraz nie je dostupná.");
            mirroredNursing = !TryPlanApproach(false);
            if (mirroredNursing && !TryPlanApproach(true))
                return Reject("Mláďa sa nevie dostať k matke.");
            if (!motherAnimation.TryStartNursing(mirroredNursing))
                return Reject("Starostlivosť teraz nie je dostupná.");

            ResetCubMirror();
            reachedApproachPoints.Clear();
            reachedApproachPoints.Add(cubBody.position);
            cub.BeginGuidedMovement();
            nursingPhase = NursingPhase.Approaching;
            cub.SetWalking(true);
            IsNursing = true;
            startedFrame = Time.frameCount;
            return true;
        }

        private bool TryPlanApproach(bool mirrored)
        {
            Transform parent = mother.transform;
            Vector3 current = cubBody.position;
            Vector3 offset = motherAnimation.NursingCubOffset;
            if (mirrored) offset.x = -offset.x;
            Vector3 localCub = parent.InverseTransformPoint(current);
            approachIndex = 0;
            approachCount = 0;
            if (localCub.x * offset.x < 0f)
            {
                float around = localCub.z >= 0f ? 0.85f : -0.85f;
                approachPoints[approachCount++] = new Vector3(localCub.x, 0f, around);
                approachPoints[approachCount++] = new Vector3(offset.x, 0f, around);
            }
            approachPoints[approachCount++] = offset;

            for (int i = 0; i < approachCount; i++)
                if (!cub.CanWalkSegment(ref current, parent.TransformPoint(approachPoints[i]), parent))
                    return false;
            return true;
        }

        private void FixedUpdate()
        {
            if (!IsNursing || !mother || (input != null && !input.GameplayEnabled))
                return;

            Transform parent = mother.transform;
            Vector3 current = cubBody.position;
            bool approaching = nursingPhase == NursingPhase.Approaching;
            Vector3 goal = parent.TransformPoint(approachPoints[approachIndex]);
            Vector3 delta = Vector3.ProjectOnPlane(goal - current, Vector3.up);
            Vector3 faceMother = approachPoints[approachCount - 1].x < 0f ? parent.right : -parent.right;
            bool lastPoint = approachIndex + 1 == approachCount;
            bool atPoint = delta.sqrMagnitude < (lastPoint ? 0.0025f : 0.000001f);
            if (approaching && atPoint && !lastPoint)
            {
                reachedApproachPoints.Add(current);
                approachIndex++;
                return;
            }

            Vector3 facing = approaching && !atPoint ? delta : faceMother;
            if (!cub.TryStepOnGround(goal, Quaternion.LookRotation(facing), parent))
            {
                if (approaching && !mirroredNursing && TryPlanApproach(true))
                {
                    reachedApproachPoints.Add(current);
                    mirroredNursing = true;
                    motherAnimation.SwitchToMirroredNursing();
                    return;
                }
                Reject("Mláďa sa nevie dostať k matke.");
                EndNursing(true);
                return;
            }
            if (!approaching || !atPoint || Quaternion.Angle(cubBody.rotation, Quaternion.LookRotation(faceMother)) > 5f)
                return;

            nursingPhase = NursingPhase.LyingDown;
            cub.SetWalking(false);
            if (mirroredNursing)
            {
                ActorAnimation.SetVisualMirror(cubAnimator, true);
                mirroredCub = true;
            }
            ActorAnimation.BlendToAction(cubAnimator, ActorAnimation.NursingCubState, 0.15f);
        }

        private bool IsCubInNursingLoop(out AnimatorStateInfo state, out float loopStart)
        {
            state = cubAnimator.GetCurrentAnimatorStateInfo(0);
            loopStart = Mathf.Clamp01(CubNursingLoopStart / Mathf.Max(state.length, 0.001f));
            return state.IsName(ActorAnimation.NursingCubState) && !cubAnimator.IsInTransition(0)
                && state.normalizedTime >= loopStart;
        }

        private void LateUpdate()
        {
            if (!IsNursing)
            {
                CallAgainOnWayToWater();
                if (mirroredCub && (!cubAnimator || !cubAnimator.isActiveAndEnabled || (!cubAnimator.IsInTransition(0)
                    && !cubAnimator.GetCurrentAnimatorStateInfo(0).IsName(ActorAnimation.GetUpState))))
                    ResetCubMirror();
                if (foodServed)
                    EatServedFood();
                else
                    TryFeedFromStorage();
                TryGoEatAlone();
                if (cub.HasReachedWater)
                    Drink();
                else
                    TryDrinkAlone();
                return;
            }
            if (!isActiveAndEnabled || !stats.IsAlive() || mother == null || !mother.IsAlive() || !cub.CanNurse
                || !motherAnimation.isActiveAndEnabled || !motherAnimation.IsBusy || !cubAnimator.isActiveAndEnabled)
            { StopNursing(); return; }
            if (!movement.IsGrounded || (nursingPhase == NursingPhase.Feeding && !IsInReach()))
            { EndNursing(true); return; }
            // ignore input and time while paused, otherwise use only the current clock step
            if (Time.timeScale <= 0f || clock == null || !clock.IsRunning() || (input != null && !input.GameplayEnabled)) return;
            if (Time.frameCount == startedFrame) return;
            if (GameInput.WasInteractPressed() || GameInput.ReadMovement().sqrMagnitude > 0.01f)
            { EndNursing(true); return; }
            if (mother.GetSatiety() <= 0f || mother.GetRest() <= 0f)
            { Reject("Matka nemá dosť sýtosti alebo odpočinku."); EndNursing(true); return; }
            if (nursingPhase == NursingPhase.Approaching || !IsCubInNursingLoop(out var cubState, out float loopStart))
                return;

            // repeat the nursing portion while keeping the intro out of the loop
            if (cubState.normalizedTime >= 1f && loopStart < 1f)
                cubAnimator.Play(cubState.fullPathHash, 0,
                    loopStart + Mathf.Repeat(cubState.normalizedTime - 1f, 1f - loopStart));

            if (nursingPhase == NursingPhase.LyingDown)
            {
                if (!motherAnimation.IsLyingForNursing) return;

                motherAnimation.EnterNursingPose();
                nursingPhase = NursingPhase.Feeding;
                AudioController.Instance?.StartNursing(cub.transform);
                return;
            }
            var settings = cub.CurrentCare;
            float hours = clock.GetDeltaTime() / 3600f;
            float food = Mathf.Min(stats.GetMaximumSatiety() - stats.GetSatiety(), Mathf.Max(0f, settings.satietyPerGameHour) * hours);
            float water = Mathf.Min(stats.GetMaximumHydration() - stats.GetHydration(), Mathf.Max(0f, settings.hydrationPerGameHour) * hours);
            // charge only for restored needs, so each contributes half the cost at equal rates
            // when one need is full, the mother pays only for the other
            float points = food + water;
            float foodCost = points * Mathf.Max(0f, settings.motherSatietyPerPoint);
            float energyCost = points * Mathf.Max(0f, settings.motherEnergyPerPoint);
            if (!mother.TrySpendCareResources(foodCost, energyCost))
            { Reject("Matka nemá dosť sýtosti alebo odpočinku."); EndNursing(true); return; }
            stats.ApplyNursing(food, water);
            // nursing ends when both needs are full
            if (stats.IsFull)
            {
                EndNursing(true);
                NursedToFull?.Invoke();
            }
        }
        public void StopNursing()
        {
            EndNursing(false);
            ResetCubMirror();
            if (motherAnimation) motherAnimation.FinishNursing(false);
        }

        private void ResetCubMirror()
        {
            if (!mirroredCub) return;
            if (cubAnimator) ActorAnimation.SetVisualMirror(cubAnimator, false);
            mirroredCub = false;
        }

        private void EndNursing(bool animate)
        {
            if (!IsNursing) return;
            IsNursing = false;
            AudioController.Instance?.StopNursing();
            stoppedFrame = Time.frameCount;
            cub.EndGuidedMovement();
            bool getUp = false;
            if (cubAnimator && cubAnimator.isActiveAndEnabled)
            {
                cub.SetWalking(false);
                getUp = animate && (nursingPhase == NursingPhase.Feeding || IsCubInNursingLoop(out _, out _));
                if (animate)
                    ActorAnimation.BlendToAction(cubAnimator, getUp ? ActorAnimation.GetUpState : ActorAnimation.IdleState, 0.18f);
                else
                    cubAnimator.Play("Base Layer." + ActorAnimation.IdleState, 0, 0f);
            }
            if (motherAnimation) motherAnimation.FinishNursing(animate);
            if (isActiveAndEnabled && mother != null && mother.IsAlive())
                cub.ReturnHome(reachedApproachPoints, mother.transform, getUp);
        }
        private void OnDisable() => StopNursing();

        private void OnDestroy()
        {
            if (mother != null)
                mother.Drank -= DrinkWithMother;
            if (decay != null) decay.UnregisterContainer(Inventory);
            Inventory.Changed -= RememberInventoryFood;
            if (den != null) den.GetStorage().Changed -= RememberStorageFood;
        }

        private bool CanDrink() => !cub.CanNurse && !cub.IsSleeping && !cub.IsReturningHome && !cub.IsRunningToHide && !cub.IsLyingLow
            && !cub.IsSeekingWater && !cub.IsDrinking && !IsNursing && stats.IsAlive() && !stats.NeedsFrozen
            && !IsStormUnderway;

        private void DrinkWithMother()
        {
            if (!CanDrink() || (!cub.IsFollowing && !IsInReach()))
                return;

            Transform motherBody = mother.transform;
            WaterSource source = FindNearestWater(motherBody.position);
            if (source != null && cub.TrySeekWater(source, motherBody.position + motherBody.right * 0.8f))
            {
                quietWaterTrip = false;
                secondDrinkCallAt = 0f;
            }
        }

        private void TryDrinkAlone()
        {
            if (cub.GetStage() != CubStage.Companion || !CanDrink() || clock == null || clock.GetDeltaTime() <= 0f
                || !IsHydrationBelow(independentDrinkingThreshold) || Time.time < nextWaterCheck)
                return;

            nextWaterCheck = Time.time + waterSearchRetryDelay;
            Vector3 position = transform.position;
            WaterSource nearby = FindWaterNearBoth(position);
            bool needsEmergencyTrip = nearby == null && IsHydrationBelow(waterSearchThreshold);
            WaterSource destination = needsEmergencyTrip ? FindNearestWater(position) : nearby;
            if (destination == null || !cub.TrySeekWater(destination, position))
                return;

            quietWaterTrip = !needsEmergencyTrip;
            secondDrinkCallAt = 0f;
            if (needsEmergencyTrip)
            {
                stats.PlayNeedCall();
                secondDrinkCallAt = Time.time + SecondDrinkCallDelay;
            }
            NoticeShown?.Invoke("Mláďa sa išlo napiť.");
        }

        private WaterSource FindWaterNearBoth(Vector3 cubPosition)
        {
            if (mother == null) return null;

            Vector3 motherPosition = mother.transform.position;
            float rangeSquared = independentDrinkingRange * independentDrinkingRange;
            float nearestDistance = float.PositiveInfinity;
            WaterSource nearest = null;
            foreach (WaterSource source in waterSources)
            {
                if (source == null || !source.isActiveAndEnabled
                    || !source.TryFindNearestWater(cubPosition, out Vector3 waterNearCub))
                    continue;

                float distance = (waterNearCub - cubPosition).sqrMagnitude;
                if (distance > rangeSquared || distance >= nearestDistance
                    || !source.TryFindNearestWater(motherPosition, out Vector3 waterNearMother)
                    || (waterNearMother - motherPosition).sqrMagnitude > rangeSquared)
                    continue;

                nearestDistance = distance;
                nearest = source;
            }
            return nearest;
        }

        private void CallAgainOnWayToWater()
        {
            if (secondDrinkCallAt <= 0f || Time.time < secondDrinkCallAt)
                return;
            secondDrinkCallAt = 0f;
            if (cub.IsSeekingWater && stats.IsAlive())
                stats.PlayNeedCall();
        }

        private bool IsHydrationBelow(float portion) => stats.GetHydration() < stats.GetMaximumHydration() * portion;

        private WaterSource FindNearestWater(Vector3 point)
        {
            WaterSource nearest = null;
            float nearestDistance = float.PositiveInfinity;
            foreach (WaterSource source in waterSources)
            {
                if (source == null)
                    continue;

                float distance = (source.transform.position - point).sqrMagnitude;
                if (distance < nearestDistance)
                {
                    nearest = source;
                    nearestDistance = distance;
                }
            }
            return nearest;
        }

        private void Drink()
        {
            stats.Drink();
            cub.PlayDrinking();
            AudioController.Instance?.PlayDrink(cub.transform, isCub: true);
            Drank?.Invoke();
        }

        // A hungry cub eats what it carries first, anywhere. Only then from the den storage while inside.
        private void TryFeedFromStorage()
        {
            if (!CanEatSolidFood || cub.IsSleeping || !stats.IsAlive() || stats.NeedsFrozen
                || decay == null || clock == null || clock.GetDeltaTime() <= 0f || Time.time < nextStorageCheck)
                return;
            // the feeding task waits until it is on screen, then the cub eats whatever its hunger
            bool feedingTask = IsFeedingTaskActive;
            if (feedingTask ? !IsFeedingTaskShown : stats.GetSatiety() > stats.GetMaximumSatiety() * storageFeedingThreshold)
                return;

            nextStorageCheck = Time.time + 1f;
            decay.UpdateFreshness();
            // below the threshold the cub always eats its own smallest portion first, even a large one
            ItemInstance own = FindSmallestFood(Inventory);
            if (own != null)
            {
                TryEat(Inventory, own);
                return;
            }
            if (den == null || !den.IsCubInside()) return;
            ItemInstance oldest = FindOldestFood(den.GetStorage());
            if (oldest != null && (feedingTask || CanBenefitFrom(oldest.GetDefinition())))
                TryEat(den.GetStorage(), oldest, feedingTask);
        }

        private const float FeedingTaskDelay = 2f;
        private bool IsFeedingTaskActive => story != null && story.CurrentObjective?.Goal == TaskGoal.FeedCub;
        private bool IsFeedingTaskShown => !story.HidesObjective && Time.time >= story.ObjectiveRevealTime + FeedingTaskDelay;
        // what the HUD says after the cub ate, empty when the mother has just given the food
        internal string LastMealNote { get; private set; } = string.Empty;

        // Food the mother has just put down counts as fed by her. Only food that already lay
        // in the cub's inventory or the den storage for a while is reported as eaten alone.
        private const float OwnMealDelay = 10f;
        private Dictionary<ItemInstance, float> inventoryArrivals = new Dictionary<ItemInstance, float>();
        private Dictionary<ItemInstance, float> storageArrivals = new Dictionary<ItemInstance, float>();

        private void RememberInventoryFood() => inventoryArrivals = RememberArrivals(Inventory, inventoryArrivals);
        private void RememberStorageFood() => storageArrivals = RememberArrivals(den.GetStorage(), storageArrivals);

        private static Dictionary<ItemInstance, float> RememberArrivals(ItemContainer source,
            Dictionary<ItemInstance, float> known)
        {
            var arrivals = new Dictionary<ItemInstance, float>();
            foreach (ItemInstance item in source.GetItems())
                arrivals[item] = known.TryGetValue(item, out float time) ? time : Time.time;
            return arrivals;
        }

        private string MealNote(ItemContainer source, ItemInstance item, bool feedingTask)
        {
            Dictionary<ItemInstance, float> arrivals = source == Inventory ? inventoryArrivals : storageArrivals;
            if (!arrivals.TryGetValue(item, out float arrived) || Time.time - arrived < OwnMealDelay)
                return string.Empty;
            if (source == Inventory) return "Mláďa zjedlo jedlo, ktoré nieslo.";
            return feedingTask ? "Mláďa zjedlo jedlo, ktoré ostalo pripravené v zásobách." : "Mláďa sa najedlo zo zásob v brlohu.";
        }

        private void TryGoEatAlone()
        {
            if (cub.GetStage() != CubStage.Companion || !CanDrink() || cub.IsSwimming || clock == null || clock.GetDeltaTime() <= 0f
                || stats.GetSatiety() >= stats.GetMaximumSatiety() * foodSearchThreshold || Time.time < nextFoodSearch
                || den == null || den.IsCubInside() || FindOldestFood(Inventory) != null
                || FindOldestFood(den.GetStorage()) == null)
                return;

            nextFoodSearch = Time.time + waterSearchRetryDelay;
            cub.TryReturnHomeToEat();
        }

        // food served from the den storage during the feeding task, eaten after a short moment
        internal void ServeFood()
        {
            if (foodServed)
                return;

            foodServed = true;
            servedFoodAt = Time.time + ServedFoodDelay;
        }

        // Food the mother puts straight into the cub's mouth is eaten right away,
        // unless the cub is already full. Then it keeps carrying it.
        internal void ReceiveItemFromPlayer(ItemInstance item)
        {
            if (item == null || !Inventory.Contains(item)) return;

            story?.ReportItemGivenToCub();
            if (item.IsFood() && CanEatSolidFood && stats.IsAlive()
                && (IsFeedingTaskActive || CanBenefitFrom(item.GetDefinition())))
                TryEat(Inventory, item);
        }

        private void EatServedFood()
        {
            if (Time.time < servedFoodAt)
                return;

            foodServed = false;
            ItemContainer source = den != null ? den.GetStorage() : null;
            ItemInstance food = source != null ? FindOldestFood(source) : null;
            if (food != null)
                TryEat(source, food);
        }

        private ItemInstance FindOldestFood(ItemContainer source)
        {
            ItemInstance oldest = null;
            for (int slot = 0; slot < source.GetCapacity(); slot++)
            {
                ItemInstance item = source.GetOldestFood(slot);
                if (item != null && stats.GetFoodSatietyGain(item.GetDefinition()) > 0f
                    && (oldest == null || item.GetRemainingFreshness() < oldest.GetRemainingFreshness()))
                    oldest = item;
            }
            return oldest;
        }

        private bool CanBenefitFrom(ItemData food) =>
            stats.GetSatiety() < stats.GetMaximumSatiety()
            || (food.HydrationRestore > 0f && stats.GetHydration() < stats.GetMaximumHydration());

        // the portion that restores the least satiety, the older one when two are equal
        private ItemInstance FindSmallestFood(ItemContainer source)
        {
            ItemInstance smallest = null;
            float smallestGain = float.PositiveInfinity;
            foreach (ItemInstance item in source.GetItems())
            {
                if (!item.IsFood() || item.IsSpoiled()) continue;
                float gain = stats.GetFoodSatietyGain(item.GetDefinition());
                if (gain <= 0f) continue;
                if (gain < smallestGain || (gain == smallestGain
                    && item.GetRemainingFreshness() < smallest.GetRemainingFreshness()))
                {
                    smallest = item;
                    smallestGain = gain;
                }
            }
            return smallest;
        }

        private bool TryEat(ItemContainer source, ItemInstance item, bool feedingTask = false)
        {
            string note = MealNote(source, item, feedingTask);
            if (item.IsSpoiled() || !source.TryRemove(item)) return false;
            LastMealNote = note;
            stats.ApplyFood(item.GetDefinition());
            AudioController.Instance?.PlayCubEat(cub.transform.position);
            Fed?.Invoke();
            return true;
        }
    }
}
