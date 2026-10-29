using UnityEngine;
using StayClose.Game.Player;
using StayClose.Game.Core;
using StayClose.Game.Inventory;

namespace StayClose.Game.Interaction
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerStats))]
    public class PlayerInteraction : MonoBehaviour
    {
        [SerializeField, Min(0.1f)]
        private float interactionDistance = 2f;

        [SerializeField] private LayerMask interactionLayers = ~0;
        [SerializeField] private Interactable currentTarget;

        private PlayerStats playerStats;
        private PlayerController playerController;
        private GameInput gameInput;
        private PlayerInventory inventory;

        private void Awake()
        {
            // Get the PlayerStats component attached to the same GameObject
            playerStats = GetComponent<PlayerStats>();
            playerController = GetComponent<PlayerController>();
            inventory = GetComponent<PlayerInventory>();
            SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out gameInput, false);
        }

        private void LateUpdate()
        {
            if (!CanUseInteraction())
            {
                SetTarget(null);
                return;
            }

            UpdateTarget();

            if (GameInput.WasInteractPressed())
                TryInteract();
        }

        public PlayerStats GetPlayerStats()
        {
            return playerStats;
        }

        public PlayerInventory GetInventory()
        {
            return inventory;
        }

        public Interactable GetTarget()
        {
            return currentTarget;
        }

        public string GetPrompt()
        {
            return currentTarget != null ? currentTarget.GetPrompt(this) : string.Empty;
        }

        public bool TryInteract()
        {
            if (!CanUseInteraction())
                return false;

            UpdateTarget();

            if (currentTarget == null)
                return false;

            if (GameInput.IsEatModifierHeld() && currentTarget is WorldItem food)
                return food.TryEat(playerStats);

            currentTarget.Interact(this);
            return true;
        }

        private bool CanUseInteraction()
        {
            return isActiveAndEnabled && Time.timeScale > 0f && playerStats.IsAlive()
                && (gameInput == null || gameInput.GameplayEnabled)
                && (playerController == null
                    || (!playerController.IsMovementLocked && !playerController.IsPouncing()));
        }

        private void UpdateTarget()
        {
            Camera camera = Camera.main;
            if (camera == null)
            {
                SetTarget(null);
                return;
            }

            Ray ray = camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            float rayLength = Vector3.Distance(camera.transform.position, transform.position) + interactionDistance;
            RaycastHit[] hits = Physics.RaycastAll(ray, rayLength, interactionLayers, QueryTriggerInteraction.Collide);
            System.Array.Sort(hits, (first, second) => first.distance.CompareTo(second.distance));
            Interactable nextTarget = null;

            foreach (RaycastHit hit in hits)
            {
                if (hit.collider.transform.IsChildOf(transform))
                    continue;

                Interactable candidate = hit.collider.GetComponentInParent<Interactable>();
                if (candidate != null && candidate.isActiveAndEnabled && candidate.CanInteract(this))
                {
                    float distance = Vector3.Distance(transform.position, GetClosestPoint(hit.collider, transform.position));
                    if (distance <= interactionDistance)
                        nextTarget = candidate;
                    break;
                }

                // Bezne trigger zony neprekazaju, pevna stena ano.
                if (!hit.collider.isTrigger)
                    break;
            }

            SetTarget(nextTarget);
        }

        private void SetTarget(Interactable target)
        {
            if (currentTarget == target)
                return;

            if (currentTarget != null)
                currentTarget.SetInteractionHighlight(false);
            currentTarget = target;
            if (currentTarget != null)
                currentTarget.SetInteractionHighlight(true);
        }

        private void OnDisable()
        {
            SetTarget(null);
        }

        private static Vector3 GetClosestPoint(Collider collider, Vector3 position)
        {
            bool supported = collider is BoxCollider || collider is SphereCollider || collider is CapsuleCollider
                || (collider is MeshCollider mesh && mesh.convex);

            return supported ? collider.ClosestPoint(position) : collider.ClosestPointOnBounds(position);
        }
    }
}
