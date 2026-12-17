// riadi krádež poľovníkovej visiacej koristi
using System.Collections.Generic;
using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Data;
using StayClose.Game.Interaction;
using StayClose.Game.Inventory;
using StayClose.Game.Save;
using StayClose.Game.Story;
using StayClose.Game.World;

namespace StayClose.Game.Hunter
{
    [DisallowMultipleComponent]
    public class HunterLoot : Interactable
    {
        public const string StolenEventId = "HunterLootStolen";
        internal const string FirstPortionEventId = "HunterLootFirstPortionStolen";
        internal const string StealObjectiveId = "Day10_StealLoot";
        internal const string TerraceObjectiveId = "Day4_TakeTerraceLoot";
        internal const string TerraceLootTaken = "Day4_TerraceLootTaken";
        internal const int TheftDay = 10;
        internal const float StealReach = 2f;
        private static readonly List<HunterLoot> activeLoot = new();
        internal static IReadOnlyList<HunterLoot> ActiveLoot => activeLoot;

        [SerializeField, Min(1)] private int hangingFromDay = TheftDay;
        [SerializeField] private ItemData lootItem;
        [SerializeField, Range(1, 2)] private int portions = 2;
        [SerializeField] private string objectiveId = StealObjectiveId;
        [SerializeField, TextArea] private string stolenSubtitle = "Les je už prázdny. Je čas vrátiť sa do brloha.";
        [SerializeField] private GameObject hangingModel;
        [SerializeField] private CapsuleCollider carcassCollider;
        [SerializeField] private Transform dayFourTerracePoint;
        [SerializeField, Min(0.1f)] private float pullDuration = 30f;
        [Tooltip("Seconds of pulling lost per second while the fox is not pulling.")]
        [SerializeField, Min(0f)] private float progressLoss = 0.25f;
        [SerializeField, Min(0f)] private float secondPortionProgressLoss = 0.35f;
        [Tooltip("Time to let go of the loot after the hunter wakes up.")]
        [SerializeField, Min(0f)] private float releaseTolerance = 0.25f;

        private StoryController story;
        private WorldController world;
        private SaveManager saves;
        private HunterController hunter;
        private PlayerInteraction puller;
        private float pullProgress;
        private float watchedPullTime;
        private bool alertedDuringPull;
        private bool waitForRelease;

        internal static bool IsTheftUnderway => activeLoot.Exists(loot => loot.ShowsProgress);

        internal static bool IsFullyStolen(StoryController story) => story.IsEventCompleted(StolenEventId);

        internal static bool IsPartlyStolen(StoryController story) =>
            story.IsEventCompleted(FirstPortionEventId) && !IsFullyStolen(story);

        private int RemainingPortions => story.IsEventCompleted(StolenEventId) ? 0
            : portions - (story.IsEventCompleted(FirstPortionEventId) ? 1 : 0);
        private Pose originalPose;
        private bool IsTerraceDay => dayFourTerracePoint != null && story != null && story.CurrentDay == 4;
        private bool IsHanging => story != null && (IsTerraceDay
            ? !story.IsEventCompleted(TerraceLootTaken)
            : story.CurrentDay >= hangingFromDay && RemainingPortions > 0);
        internal float PullProgress => pullProgress;
        internal float PullShare => Mathf.Clamp01(pullProgress / pullDuration);
        internal bool CanBePulled => IsHanging && !IsTerraceDay;
        internal bool ShowsProgress => CanBePulled && (puller != null || pullProgress > 0f);
        internal string HunterStatus => !IsHunterSleeping ? "Poľovník nespí"
            : IsHunterAboutToWake ? "Poľovník sa budí" : "Poľovník spí";

        private int CurrentPortion => portions - RemainingPortions + 1;

        private bool IsHunterSleeping => hunter == null || hunter.IsSleeping;

        internal bool IsHunterAboutToWake => hunter != null && hunter.IsSleeping && !hunter.IsSnoring;

        internal CapsuleCollider CarcassCollider => carcassCollider;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal bool DebugTryGetApproach(out Vector3 position, out Quaternion rotation)
        {
            position = default;
            rotation = Quaternion.identity;
            if (carcassCollider == null) return false;

            Transform carcass = carcassCollider.transform;
            Vector3 target = carcass.TransformPoint(carcassCollider.center);
            var directions = new[] { -transform.forward, transform.right, -transform.right, transform.forward };
            foreach (Vector3 direction in directions)
            {
                Vector3 point = target + Vector3.ProjectOnPlane(direction, Vector3.up).normalized * 1.6f;
                if (!SpawnPoint.TryFindNavMeshPosition(point, out Vector3 ground)) continue;
                Vector3 facing = Vector3.ProjectOnPlane(target - ground, Vector3.up);
                if (facing.sqrMagnitude < 0.64f || facing.sqrMagnitude > StealReach * StealReach) continue;
                position = ground;
                rotation = Quaternion.LookRotation(facing);
                return true;
            }
            return false;
        }
#endif

        private void OnEnable() => activeLoot.Add(this);

        private void OnDisable()
        {
            activeLoot.Remove(this);
            StopPulling();
        }

        private void Start()
        {
            originalPose = new Pose(transform.position, transform.rotation);
            SceneReferences.TryFindUnique(SceneReferences.StoryControllerTag, this, out story);
            SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out world);
            SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out saves, false);
            hunter = HunterController.Find(this);

            if (story != null)
                story.ProgressChanged += RefreshModel;

            RefreshModel();
        }

        private void OnDestroy()
        {
            if (story != null)
                story.ProgressChanged -= RefreshModel;
        }

        public override bool CanInteract(PlayerInteraction player) => IsHanging && world != null && lootItem != null;

        public override string GetPrompt(PlayerInteraction player)
        {
            if (!IsHanging)
                return string.Empty;
            if (IsTerraceDay)
                return "E - Vezmi korisť";
            if (waitForRelease)
                return "Pusť E a podrž ho znova.";

            return $"E - Ukradnúť porciu {CurrentPortion}/{portions}";
        }

        public override void Interact(PlayerInteraction player)
        {
            if (!CanInteract(player))
                return;

            if (IsTerraceDay)
            {
                TakeTerraceLoot(player.GetInventory());
                return;
            }
            if (waitForRelease)
                return;

            bool starting = puller == null && pullProgress <= 0f && CurrentPortion == 1;
            puller = player;
            if (starting && IsHunterSleeping)
                SaveProgress();
        }

        private void TakeTerraceLoot(PlayerInventory inventory)
        {
            var item = new ItemInstance(lootItem);
            if ((inventory == null || !inventory.TryReceiveLoot(item)) && !world.TrySpawnLoot(item, transform, out _))
                return;

            story.TryCompleteEvent(TerraceLootTaken);
            story.CompleteObjective(TerraceObjectiveId);
        }

        private void SaveProgress()
        {
            if (saves != null)
                saves.CreateCheckpointOutsideDen();
        }

        private void Update()
        {
            if (!GameInput.IsInteractHeld())
                waitForRelease = false;
            if (saves != null && hunter != null && hunter.IsSleeping)
                saves.CalmHunterAfterTheft(hunter);
            if (puller == null)
            {
                if (pullProgress > 0f)
                    LoseProgress();
                return;
            }

            if (!GameInput.IsInteractHeld() || puller.GetTarget() != this || !CanInteract(puller))
            {
                StopPulling();
                return;
            }

            watchedPullTime = IsHunterSleeping ? 0f : watchedPullTime + Time.deltaTime;
            if (watchedPullTime > releaseTolerance && !alertedDuringPull)
            {
                alertedDuringPull = true;
                hunter.InvestigateLoot(transform.position);
            }

            pullProgress += Time.deltaTime;
            if (pullProgress >= pullDuration)
                TakePortion(puller.GetInventory());
        }

        private void LoseProgress()
        {
            float loss = IsPartlyStolen(story) ? secondPortionProgressLoss : progressLoss;
            pullProgress = Mathf.Max(0f, pullProgress - loss * Time.deltaTime);
        }

        private void StopPulling()
        {
            puller = null;
            watchedPullTime = 0f;
            alertedDuringPull = false;
        }

        internal void RestorePullProgress(float progress)
        {
            StopPulling();
            waitForRelease = GameInput.IsInteractHeld();
            pullProgress = WorldController.Finite(progress) ? Mathf.Clamp(progress, 0f, pullDuration) : 0f;
        }

        private void TakePortion(PlayerInventory inventory)
        {
            StopPulling();
            waitForRelease = true;

            var item = new ItemInstance(lootItem);
            bool received = inventory != null && inventory.TryReceiveLoot(item);
            if (!received && !world.TrySpawnLoot(item, transform, out _))
                return;

            string dropped = received ? string.Empty : "Porcia spadla na zem. ";
            pullProgress = 0f;
            if (RemainingPortions > 1)
            {
                story.TryCompleteEvent(FirstPortionEventId, dropped + "Prvá porcia je tvoja. Poľovník niečo začul, schovaj sa!");
                if (hunter != null)
                    hunter.InvestigateLoot(transform.position);
                SaveProgress();
                return;
            }

            story.TryCompleteEvent(StolenEventId, dropped + stolenSubtitle);
            story.CompleteObjective(objectiveId);
            SaveProgress();
            if (hunter != null)
                hunter.ReportLootTheft(transform.position);
        }

        private void RefreshModel()
        {
            if (dayFourTerracePoint != null)
            {
                Pose pose = IsTerraceDay
                    ? new Pose(dayFourTerracePoint.position, dayFourTerracePoint.rotation)
                    : originalPose;
                transform.SetPositionAndRotation(pose.position, pose.rotation);
            }
            if (hangingModel != null)
                hangingModel.SetActive(IsHanging);
        }
    }
}
