// riadi krádež poľovníkovej visiacej koristi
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

        [SerializeField, Min(1)] private int hangingFromDay = 10;
        [SerializeField] private ItemData lootItem;
        [SerializeField, Min(1)] private int portions = 2;
        [SerializeField] private string objectiveId = "Day10_StealLoot";
        [SerializeField, TextArea] private string stolenSubtitle = "Úlovok spadol na zem. Rýchlo ho odnes do brloha.";
        [SerializeField] private GameObject hangingModel;
        [SerializeField, Min(0.1f)] private float pullDuration = 5f;
        [SerializeField, Min(0f)] private float quietPullTolerance = 0.4f;

        private StoryController story;
        private WorldController world;
        private HunterController hunter;
        private PlayerInteraction puller;
        private float pullProgress;
        private float quietPullTime;

        private bool IsHanging => story != null && story.CurrentDay >= hangingFromDay
            && !story.IsEventCompleted(StolenEventId);

        private bool IsHunterSnoring => hunter == null || hunter.IsSnoring;

        private bool IsHunterSleeping => hunter == null || hunter.IsSleeping;

        private void Start()
        {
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
            if (puller != null && !IsHunterSnoring)
                return "Pusti E, poľovník nechrápe!";

            int percent = Mathf.RoundToInt(pullProgress / pullDuration * 100f);
            return "Drž E - Ťahať úlovok (" + percent + " %)";
        }

        public override void Interact(PlayerInteraction player)
        {
            if (CanInteract(player))
                puller = player;
        }

        private void Update()
        {
            if (puller == null)
                return;

            if (!GameInput.IsInteractHeld() || puller.GetTarget() != this || !CanInteract(puller))
            {
                StopPulling();
                return;
            }

            if (IsHunterSnoring)
            {
                quietPullTime = 0f;
                pullProgress += Time.deltaTime;

                if (pullProgress >= pullDuration)
                    DropLoot();
            }
            else
            {
                quietPullTime += Time.deltaTime;

                if (!IsHunterSleeping || quietPullTime > quietPullTolerance)
                    AlertHunter();
            }
        }

        private void StopPulling()
        {
            puller = null;
            quietPullTime = 0f;
        }

        private void AlertHunter()
        {
            StopPulling();
            hunter.InvestigateLoot(transform.position);
        }

        private void DropLoot()
        {
            StopPulling();
            pullProgress = 0f;

            int dropped = 0;
            for (int i = 0; i < portions; i++)
            {
                if (world.TrySpawnLoot(new ItemInstance(lootItem), transform, out _))
                    dropped++;
            }

            if (dropped == 0)
                return;

            story.TryCompleteEvent(StolenEventId, stolenSubtitle);
            story.CompleteObjective(objectiveId);

            if (hunter != null)
                hunter.ReportLootTheft(transform.position);
        }

        private void RefreshModel()
        {
            if (hangingModel != null)
                hangingModel.SetActive(IsHanging);
        }
    }
}
