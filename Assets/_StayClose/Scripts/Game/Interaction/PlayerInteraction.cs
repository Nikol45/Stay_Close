using UnityEngine;
using StayClose.Game.Player;
using StayClose.Game.Core;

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

        private void Awake()
        {
            // Get the PlayerStats component attached to the same GameObject
            playerStats = GetComponent<PlayerStats>();
            playerController = GetComponent<PlayerController>();
            gameInput = FindFirstObjectByType<GameInput>();
        }

        private void Update()
        {
            if (!CanUseInteraction())
            {
                currentTarget = null;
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
            currentTarget = null;

            float closestDistance = float.PositiveInfinity;
            
            Vector3 position = transform.position;

            Collider[] hits = Physics.OverlapSphere(
                position,
                interactionDistance,
                interactionLayers,
                QueryTriggerInteraction.Collide);

            foreach (Collider hit in hits)
            {
                Interactable candidate = hit.GetComponentInParent<Interactable>();

                if (candidate == null || !candidate.isActiveAndEnabled || !candidate.CanInteract(this))
                    continue;

                float distance = (GetClosestPoint(hit, position) - position).sqrMagnitude;

                if (distance < closestDistance)
                {
                    closestDistance = distance;
                    currentTarget = candidate;
                }
            }
        }

        private static Vector3 GetClosestPoint(Collider collider, Vector3 position)
        {
            bool supported = collider is BoxCollider || collider is SphereCollider || collider is CapsuleCollider
                || (collider is MeshCollider mesh && mesh.convex);

            return supported ? collider.ClosestPoint(position) : collider.ClosestPointOnBounds(position);
        }
    }
}
