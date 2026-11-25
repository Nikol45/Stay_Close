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
using StayClose.Game.UI;

namespace StayClose.Game.Cub
{
    [DisallowMultipleComponent, RequireComponent(typeof(CubController))]
    public class CubCare : Interactable
    {
        private const float CubNursingLoopStart = 3f + 10f / 24f;

        [SerializeField, Min(0.1f)] private float careDistance = 2f;
        private CubController cub;
        private CubStats stats;
        private PlayerStats mother;
        private PlayerController movement;
        private PlayerInventory inventory;
        private InventoryPanel panel;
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
        private int startedFrame;
        private int stoppedFrame = -1;
        private float messageUntil;
        private string message;
        public bool IsNursing { get; private set; }
        public event Action Fed;
        public event Action NursedToFull;
        public string Message => Time.unscaledTime < messageUntil ? message : string.Empty;
        public bool NursingAvailable => cub != null && cub.CanNurse;
        public float NursingProgress => Mathf.Min(stats.GetSatiety() / stats.GetMaximumSatiety(),
            stats.GetHydration() / stats.GetMaximumHydration());

        private void Awake()
        {
            cub = GetComponent<CubController>();
            stats = GetComponent<CubStats>();
            cubAnimator = GetComponent<Animator>();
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
            }
            SceneReferences.TryFindUnique(SceneReferences.InventoryPanelTag, this, out panel, false);
            SceneReferences.TryFindUnique(SceneReferences.DenTag, this, out den, false);
            SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out decay, false);
            SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out clock);
            SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out input, false);
        }
        public bool IsInReach() => mother != null && Vector3.Distance(mother.transform.position, transform.position) <= careDistance;
        private bool CanCare() => isActiveAndEnabled && stats.IsAlive() && mother != null && mother.IsAlive()
            && IsInReach() && Time.timeScale > 0f && clock != null && clock.IsRunning();
        public override bool CanInteract(PlayerInteraction player) => player != null && player.GetPlayerStats() == mother
            && CanCare() && !IsNursing && !cub.IsReturningHome && Time.frameCount != stoppedFrame
            && inventory != null && inventory.CanUseItems();
        public override string GetPrompt(PlayerInteraction player) => cub.GetStage() == CubStage.Newborn
            ? "E - Kojiť mláďa" : "E - Starostlivosť o mláďa";
        public override void Interact(PlayerInteraction player)
        {
            if (!CanInteract(player)) return;
            if (cub.GetStage() == CubStage.Newborn) TryNurse();
            else if (panel != null) panel.OpenCare(this);
        }
        private bool Reject(string reason)
        {
            message = reason;
            messageUntil = Time.unscaledTime + 3f;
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
                || !ActorAnimation.HasActionState(cubAnimator, ActorAnimation.NursingCubState)
                || !motherAnimation.TryStartNursing())
                return Reject("Starostlivosť teraz nie je dostupná.");

            if (panel != null) panel.Close();
            BeginApproach();
            IsNursing = true;
            startedFrame = Time.frameCount;
            return true;
        }

        private void BeginApproach()
        {
            Vector3 offset = motherAnimation.NursingCubOffset;
            Vector3 localCub = mother.transform.InverseTransformPoint(cubBody.position);
            approachIndex = 0;
            approachCount = 0;
            if (localCub.x > 0f)
            {
                float around = localCub.z >= 0f ? 0.85f : -0.85f;
                approachPoints[approachCount++] = new Vector3(localCub.x, 0f, around);
                approachPoints[approachCount++] = new Vector3(offset.x, 0f, around);
            }
            approachPoints[approachCount++] = offset;

            reachedApproachPoints.Clear();
            reachedApproachPoints.Add(cubBody.position);
            cub.BeginGuidedMovement();
            nursingPhase = NursingPhase.Approaching;
            cub.SetWalking(true);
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
            Vector3 faceMother = (motherAnimation.NursingCubOffset.x < 0f ? parent.right : -parent.right);
            bool atPoint = delta.sqrMagnitude < 0.0025f;
            if (approaching && atPoint && approachIndex + 1 < approachCount)
            {
                reachedApproachPoints.Add(current);
                approachIndex++;
                return;
            }

            Vector3 facing = approaching && !atPoint ? delta : faceMother;
            if (!cub.TryStepOnGround(goal, Quaternion.LookRotation(facing), parent))
            {
                Reject("Mláďa sa nevie dostať k matke.");
                EndNursing(true);
                return;
            }
            if (!approaching || !atPoint || Quaternion.Angle(cubBody.rotation, Quaternion.LookRotation(faceMother)) > 5f)
                return;

            nursingPhase = NursingPhase.LyingDown;
            cub.SetWalking(false);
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
            if (!IsNursing) return;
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
            if (motherAnimation) motherAnimation.FinishNursing(false);
        }

        private void EndNursing(bool animate)
        {
            if (!IsNursing) return;
            IsNursing = false;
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
        public bool TryFeed(ItemContainer source, int slotIndex)
        {
            return TryFeedItem(source, source != null ? source.GetOldestFood(slotIndex) : null);
        }

        public bool TryFeedItem(ItemContainer source, ItemInstance item)
        {
            if (!CanCare() || IsNursing || inventory == null || !inventory.CanUseItems()) return Reject("Príď bližšie k mláďaťu.");
            if (cub.GetStage() == CubStage.Newborn) return Reject("Novorodenec prijíma iba mlieko.");
            bool mouth = source != null && source == inventory.GetContainer();
            bool storage = den != null && source != null && source == den.GetStorage() && den.CanOpenMenu();
            if (!mouth && !storage) return Reject("Zdroj potravy nie je dostupný.");
            if (decay == null) return Reject("Čerstvosť potravy nie je dostupná.");
            decay.UpdateFreshness();
            if (item != null && !source.Contains(item)) return Reject("Potrava už nie je dostupná.");
            if (item == null || item.IsSpoiled()) return Reject("Vyber platný kus potravy.");
            var food = item.GetDefinition();
            if (!((stats.GetFoodSatietyGain(food) > 0f && stats.GetSatiety() < stats.GetMaximumSatiety())
                || (food.HydrationRestore > 0f && stats.GetHydration() < stats.GetMaximumHydration())))
                return Reject("Táto potrava teraz nič nedoplní.");
            if (!source.TryRemove(item)) return Reject("Potrava už nie je dostupná.");
            stats.ApplyFood(food);
            Fed?.Invoke();
            return true;
        }
    }
}
