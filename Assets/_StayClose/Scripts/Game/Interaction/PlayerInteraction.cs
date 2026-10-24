using UnityEngine;
using StayClose.Game.Player;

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

        private void Awake()
        {
            // Get the PlayerStats component attached to the same GameObject
            playerStats = GetComponent<PlayerStats>();
        }

        private void Update()
        {
            UpdateTarget();

            if (Input.GetKeyDown(KeyCode.E))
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
            if (!isActiveAndEnabled)
                return false;

            UpdateTarget();

            if (currentTarget == null)
                return false;

            currentTarget.Interact(this);
            return true;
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

                float distance = (hit.ClosestPoint(position) - position).sqrMagnitude;

                if (distance < closestDistance)
                {
                    closestDistance = distance;
                    currentTarget = candidate;
                }
            }
        }
    }
}