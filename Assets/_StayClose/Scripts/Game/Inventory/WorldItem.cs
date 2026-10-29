// predstavuje interaktívny predmet na zemi

using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Interaction;
using StayClose.Game.Data;
using StayClose.Game.Player;
using StayClose.Game.Presentation;
using StayClose.Game.Save;
using StayClose.Game.World;
using System;

namespace StayClose.Game.Inventory
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider), typeof(ScentTarget))]
    public class WorldItem : Interactable
    {
        [SerializeField] private ItemData definition;
        [SerializeField] private string objectId;
        private ItemInstance item;
        private ScentTarget highlight;
        private bool collected;
        [SerializeField, Min(0f)] private float dropHeight = 0.25f;
        [SerializeField, Min(0.05f)] private float dropDuration = 0.35f;
        private Vector3 landingPosition;
        private bool falling;

        public Bounds GetRestingBounds()
        {
            Bounds bounds = Shape.bounds;
            if (falling)
                bounds.center += landingPosition - transform.position;
            return bounds;
        }

        public void PlayDropAnimation()
        {
            landingPosition = transform.position;
            StartCoroutine(AnimateDrop());
        }

        private System.Collections.IEnumerator AnimateDrop()
        {
            falling = true;
            float elapsed = 0f;
            while (elapsed < dropDuration)
            {
                float progress = elapsed / dropDuration;
                transform.position = landingPosition + Vector3.up * dropHeight * (1f - progress * progress);
                elapsed += Time.deltaTime;
                yield return null;
            }
            transform.position = landingPosition;
            falling = false;
        }

        private WorldController world;
        public ItemData Definition => definition;
        public BoxCollider Shape => GetComponent<BoxCollider>();

        private void Awake() => highlight = GetComponent<ScentTarget>();

        private void Start()
        {
            if (world == null && SceneReferences.TryFindUnique<WorldController>(SceneReferences.SystemsTag, this, out var owner, false))
                owner.RegisterItem(this);
        }

        internal void BindWorld(WorldController owner) => world = owner;

        public void Initialize(ItemInstance instance, string id)
        {
            item = instance;
            definition = instance.GetDefinition();
            objectId = id;
            collected = false;
        }

        public ItemInstance GetItem()
        {
            if (collected || definition == null) return null;
            if (item == null) item = new ItemInstance(definition);
            return item;
        }

        public override bool CanInteract(PlayerInteraction player) => !collected && !falling && definition != null &&
            player != null && player.GetInventory() != null && GetItem() != null && !item.IsSpoiled();

        public override string GetPrompt(PlayerInteraction player)
        {
            if (!CanInteract(player)) return string.Empty;
            ItemContainer container = player.GetInventory().GetContainer();
            string prompt = container != null && container.CanAdd(definition)
                ? "E - Zdvihnúť: " + definition.DisplayName : "Plná papuľa - " + definition.DisplayName;
            return definition.IsEdible ? prompt + " | Alt+E - Zjesť" : prompt;
        }

        public override void Interact(PlayerInteraction player)
        {
            if (CanInteract(player)) player.GetInventory().TryPickup(this);
        }

        public bool TryEat(PlayerStats player)
        {
            if (world != null) world.UpdateFreshness();
            if (!isActiveAndEnabled || collected || player == null || !player.IsAlive() || Time.timeScale <= 0f ||
                GetItem() == null || !item.IsFood() || item.IsSpoiled()) return false;
            PlayerInventory inventory = player.GetComponent<PlayerInventory>();
            if (inventory == null || !inventory.CanUseItems()) return false;
            player.ApplyFood(item.GetDefinition());
            RemoveFromWorld();
            return true;
        }

        public override void SetInteractionHighlight(bool highlighted)
        {
            if (highlight == null) highlight = GetComponent<ScentTarget>();
            highlight.SetInteractionHighlight(highlighted);
        }

        public void RemoveFromWorld()
        {
            if (collected) return;
            collected = true;
            if (world != null) world.UnregisterItem(this);
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (world != null) world.UnregisterItem(this);
        }

        public WorldItemSaveData CaptureState()
        {
            if (string.IsNullOrEmpty(objectId)) objectId = Guid.NewGuid().ToString("N");
            return new WorldItemSaveData { objectId = objectId, item = GetItem().CaptureState(),
                position = falling ? landingPosition : transform.position, rotation = transform.rotation, scale = transform.lossyScale };
        }
    }
}
