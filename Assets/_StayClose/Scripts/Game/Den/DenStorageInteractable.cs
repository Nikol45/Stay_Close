// Samostatny vstup do existujuceho skladu brloha, bez vlastneho kontajnera.
using StayClose.Game.Core;
using StayClose.Game.Interaction;
using StayClose.Game.Inventory;
using StayClose.Game.Presentation;
using StayClose.Game.UI;
using UnityEngine;

namespace StayClose.Game.Den
{
    [DisallowMultipleComponent, RequireComponent(typeof(BoxCollider), typeof(ScentTarget))]
    public class DenStorageInteractable : Interactable
    {
        [SerializeField, Min(0.1f)] private float accessDistance = 1.8f;
        private DenController den;
        private InventoryPanel panel;
        private BoxCollider shape;
        private ScentTarget highlight;
        private void Awake() { shape = GetComponent<BoxCollider>(); highlight = GetComponent<ScentTarget>(); }
        private void Start()
        {
            if (!SceneReferences.TryFindUnique(SceneReferences.DenTag, this, out den)
                || !SceneReferences.TryFindUnique(SceneReferences.InventoryPanelTag, this, out panel)) { enabled = false; return; }
            den.BindStorage(this);
        }
        public bool IsInReach(PlayerInventory inventory)
        {
            return isActiveAndEnabled && shape != null && shape.enabled && inventory != null
                && Vector3.Distance(inventory.transform.position, shape.ClosestPoint(inventory.transform.position)) <= accessDistance;
        }
        public override bool CanInteract(PlayerInteraction player) => player != null && den != null && den.CanAccessStorage()
            && IsInReach(player.GetInventory());
        public override string GetPrompt(PlayerInteraction player) => CanInteract(player) ? "E - Otvoriť sklad" : string.Empty;
        public override void Interact(PlayerInteraction player) { if (CanInteract(player)) panel.OpenStorage(den); }
        public override void SetInteractionHighlight(bool value) { if (highlight != null) highlight.SetInteractionHighlight(value); }
    }
}
