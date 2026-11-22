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

        private StoryController story;
        private WorldController world;
        private HunterController hunter;

        private bool IsHanging => story != null && story.CurrentDay >= hangingFromDay
            && !story.IsEventCompleted(StolenEventId);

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

        public override string GetPrompt(PlayerInteraction player) => "E - Stiahnuť úlovok";

        public override void Interact(PlayerInteraction player)
        {
            if (!CanInteract(player))
                return;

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
                hunter.ReportTheft();
        }

        private void RefreshModel()
        {
            if (hangingModel != null)
                hangingModel.SetActive(IsHanging);
        }
    }
}
