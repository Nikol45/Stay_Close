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
        private BoxCollider shape;
        private bool collected;
        [SerializeField, HideInInspector, Min(0f)] private float dropHeight = 0.25f;
        private Vector3? landingPosition;
        private Quaternion? landingRotation;
        private bool falling;

        internal bool IsFallingIntoVoid => falling && !landingPosition.HasValue;

        internal void SetDropLanding(Vector3? position) => landingPosition = position;

        public void PlayDropAnimation() =>
            StartCoroutine(AnimateDrop(transform.position + Vector3.up * dropHeight, transform.rotation));

        // the item already stands where it lands and falls there from the given pose
        internal void PlayFallFrom(Vector3 start, Quaternion startRotation, Action<Vector3> onLanding = null)
        {
            landingPosition = transform.position;
            landingRotation = transform.rotation;
            StartCoroutine(AnimateDrop(start, startRotation, onLanding));
        }

        private System.Collections.IEnumerator AnimateDrop(Vector3 start, Quaternion startRotation, Action<Vector3> onLanding = null)
        {
            falling = true;
            Vector3 end = landingPosition ?? start + Vector3.down * WorldController.DropFallDepth;
            Quaternion endRotation = landingRotation ?? transform.rotation;
            float height = start.y - end.y;
            float gravity = Mathf.Max(0.01f, -Physics.gravity.y);
            transform.SetPositionAndRotation(start, startRotation);
            float elapsed = 0f;
            float fallen = 0f;
            while (fallen < height)
            {
                yield return null;
                elapsed += Time.deltaTime;
                fallen = Mathf.Min(height, 0.5f * gravity * elapsed * elapsed);
                float progress = fallen / height;
                transform.SetPositionAndRotation(Vector3.Lerp(start, end, progress),
                    Quaternion.Slerp(startRotation, endRotation, progress));
            }

            if (IsFallingIntoVoid)
            {
                RemoveFromWorld();
                yield break;
            }
            transform.SetPositionAndRotation(end, endRotation);
            falling = false;
            onLanding?.Invoke(end);
        }

        private WorldController world;
        public ItemData Definition => definition;
        internal bool IsFood => definition != null && definition.IsEdible;
        public BoxCollider Shape
        {
            get
            {
                if (shape == null) TryGetComponent(out shape);
                return shape;
            }
        }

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

        public override string GetPrompt(PlayerInteraction player) => string.Empty;

        public override void Interact(PlayerInteraction player)
        {
            if (!IsFood && CanInteract(player)) player.GetInventory().TryPickup(this);
        }

        public bool TryEat(PlayerStats player)
        {
            if (world != null) world.UpdateFreshness();
            if (!isActiveAndEnabled || collected || player == null || !player.IsAlive() || Time.timeScale <= 0f ||
                GetItem() == null || !item.IsFood() || item.IsSpoiled()) return false;
            PlayerInventory inventory = player.GetComponent<PlayerInventory>();
            if (inventory == null || !inventory.CanUseItems() || !inventory.CanMotherEat(item.GetDefinition())) return false;
            player.ApplyFood(item.GetDefinition());
            inventory.ReportEaten(item.GetDefinition());
            RemoveFromWorld();
            return true;
        }

        public override void SetInteractionHighlight(bool highlighted)
        {
            if (highlight != null || TryGetComponent(out highlight))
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
                position = falling ? landingPosition.GetValueOrDefault(transform.position) : transform.position,
                rotation = falling ? landingRotation.GetValueOrDefault(transform.rotation) : transform.rotation, scale = transform.lossyScale };
        }
    }
}
