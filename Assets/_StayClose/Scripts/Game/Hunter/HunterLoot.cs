// riadi krádež poľovníkovej visiacej koristi
using System.Collections.Generic;
using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Data;
using StayClose.Game.Interaction;
using StayClose.Game.Inventory;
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
        internal const float StealReach = 2f;
        private static readonly List<HunterLoot> activeLoot = new();
        internal static IReadOnlyList<HunterLoot> ActiveLoot => activeLoot;

        [SerializeField, Min(1)] private int hangingFromDay = 10;
        [SerializeField] private ItemData lootItem;
        [SerializeField, Range(1, 2)] private int portions = 2;
        [SerializeField] private string objectiveId = StealObjectiveId;
        [SerializeField, TextArea] private string stolenSubtitle = "Les je už prázdny. Je čas vrátiť sa do brloha.";
        [SerializeField] private GameObject hangingModel;
        [SerializeField] private CapsuleCollider carcassCollider;
        [SerializeField] private Transform dayFourTerracePoint;
        [SerializeField, Min(0.1f)] private float pullDuration = 5f;
        [SerializeField, Min(0f)] private float quietPullTolerance = 0.4f;

        private StoryController story;
        private WorldController world;
        private HunterController hunter;
        private PlayerInteraction puller;
        private float pullProgress;
        private float quietPullTime;
        private bool alertedDuringPull;
        private bool waitForRelease;

        internal static bool HasStolenPortion(StoryController story) =>
            story.IsEventCompleted(FirstPortionEventId) || story.IsEventCompleted(StolenEventId);

        private int RemainingPortions => story.IsEventCompleted(StolenEventId) ? 0
            : portions - (story.IsEventCompleted(FirstPortionEventId) ? 1 : 0);
        private Pose originalPose;
        private bool IsTerraceDay => dayFourTerracePoint != null && story != null && story.CurrentDay == 4;
        private bool IsHanging => story != null && (IsTerraceDay
            ? !story.IsEventCompleted(TerraceLootTaken)
            : story.CurrentDay >= hangingFromDay && RemainingPortions > 0);
        internal float PullProgress => pullProgress;

        private bool IsHunterSnoring => hunter == null || hunter.IsSnoring;

        private bool IsHunterSleeping => hunter == null || hunter.IsSleeping;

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

            int percent = Mathf.FloorToInt(Mathf.Clamp01(pullProgress / pullDuration) * 100f);
            int portion = portions - RemainingPortions + 1;
            string prompt = $"Drž E - Porcia {portion}/{portions} ({percent} %)";
            return IsHunterSnoring ? prompt : prompt + " - Poľovník nechrápe!";
        }

        public override void Interact(PlayerInteraction player)
        {
            if (!CanInteract(player))
                return;

            if (IsTerraceDay)
            {
                var item = new ItemInstance(lootItem);
                PlayerInventory inventory = player.GetInventory();
                if ((inventory != null && inventory.TryReceiveLoot(item))
                    || world.TrySpawnLoot(item, transform, out _))
                {
                    story.TryCompleteEvent(TerraceLootTaken);
                    story.CompleteObjective(TerraceObjectiveId);
                }
                return;
            }

            if (!waitForRelease)
                puller = player;
        }

        private void Update()
        {
            if (!GameInput.IsInteractHeld())
                waitForRelease = false;
            if (puller == null)
                return;

            if (!GameInput.IsInteractHeld() || puller.GetTarget() != this || !CanInteract(puller))
            {
                StopPulling();
                return;
            }

            if (IsHunterSnoring)
                quietPullTime = 0f;
            else if (!alertedDuringPull)
            {
                quietPullTime += Time.deltaTime;

                if (!IsHunterSleeping || quietPullTime > quietPullTolerance)
                {
                    alertedDuringPull = true;
                    hunter.InvestigateLoot(transform.position);
                }
            }

            pullProgress += Time.deltaTime;
            if (pullProgress >= pullDuration)
                TakePortion(puller.GetInventory());
        }

        private void StopPulling()
        {
            puller = null;
            quietPullTime = 0f;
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

            bool lastPortion = RemainingPortions == 1;
            pullProgress = 0f;
            if (!HasStolenPortion(story))
            {
                string subtitle = received ? stolenSubtitle : "Porcia spadla na zem. " + stolenSubtitle;
                story.TryCompleteEvent(FirstPortionEventId, subtitle);
                story.CompleteObjective(objectiveId);
            }

            if (!lastPortion) return;
            string lastSubtitle = null;
            if (portions > 1)
                lastSubtitle = received ? "Získala si aj druhú porciu." : "Druhá porcia spadla na zem.";
            story.TryCompleteEvent(StolenEventId, lastSubtitle);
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
