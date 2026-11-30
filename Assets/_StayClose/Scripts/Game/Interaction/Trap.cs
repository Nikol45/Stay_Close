using System.Collections;
using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Hunter;
using StayClose.Game.Player;
using StayClose.Game.Presentation;

namespace StayClose.Game.Interaction
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider))]
    public class Trap : MonoBehaviour
    {
        private const float PawSearchRadius = 1.5f;

        [SerializeField, Min(0f)] private float damage = 20f;
        [SerializeField, Min(0f)] private float holdDuration = 1f;
        [SerializeField, Min(0f)] private float pawContactHeight = 0.05f;

        private BoxCollider plate;
        private float activationRadius;
        private PlayerStats player;
        private PlayerController playerMovement;
        private GroundTilt playerPaws;
        private HunterController hunter;
        private bool used;
        private bool holdingPlayer;

        private void Awake()
        {
            plate = GetComponent<BoxCollider>();
            plate.isTrigger = true;
            activationRadius = GetActivationRadius(plate);
        }

        private void Start()
        {
            if (!SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out player))
            {
                enabled = false;
                return;
            }

            playerMovement = player.GetComponent<PlayerController>();
            playerPaws = player.GetComponentInChildren<GroundTilt>();
            hunter = HunterController.Find(this);

            if (playerPaws == null || playerPaws.Paws == null || playerPaws.Paws.Length == 0)
            {
                Debug.LogWarning("Trap: Assign the fox paws in GroundTilt so traps can detect steps.", this);
                enabled = false;
            }
        }

        private void Update()
        {
            if (used || !player.IsAlive() || player.GetHealth() <= 0f)
                return;

            if ((player.transform.position - transform.position).sqrMagnitude > PawSearchRadius * PawSearchRadius)
                return;

            if (IsPawOnPlate())
                Spring();
        }

        private bool IsPawOnPlate()
        {
            foreach (Transform paw in playerPaws.Paws)
            {
                if (paw != null && IsOnPlate(GroundTilt.GetPawPad(paw)))
                    return true;
            }

            return false;
        }

        private bool IsOnPlate(Vector3 point)
        {
            Bounds area = plate.bounds;
            if (point.y > area.max.y + pawContactHeight)
                return false;

            Vector3 offset = point - area.center;
            offset.y = 0f;
            return offset.sqrMagnitude <= activationRadius * activationRadius;
        }

        private static float GetActivationRadius(BoxCollider box)
        {
            Vector3 size = Vector3.Scale(box.size, box.transform.lossyScale);
            return Mathf.Max(Mathf.Abs(size.x), Mathf.Abs(size.z)) * 0.5f;
        }

        private void OnDrawGizmosSelected()
        {
            BoxCollider box = GetComponent<BoxCollider>();
            if (box == null)
                return;

            float radius = GetActivationRadius(box);
            Gizmos.color = Color.red;
            Vector3 center = box.bounds.center;
            Vector3 previous = center + Vector3.forward * radius;
            for (int i = 1; i <= 32; i++)
            {
                float angle = i * Mathf.PI * 2f / 32f;
                Vector3 next = center + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * radius;
                Gizmos.DrawLine(previous, next);
                previous = next;
            }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal bool DebugReset()
        {
            if (holdingPlayer) return false;
            used = false;
            return true;
        }
#endif

        private void Spring()
        {
            used = true;

            player.TakeDamage(damage);

            if (playerMovement != null && !playerMovement.IsMovementLocked)
                StartCoroutine(HoldPlayer());

            if (hunter != null)
                hunter.HearTrap(transform.position);

            Debug.Log("Trap triggered.", this);
        }

        private IEnumerator HoldPlayer()
        {
            holdingPlayer = true;
            playerMovement.SetMovementLocked(true);

            yield return new WaitForSeconds(holdDuration);

            ReleasePlayer();
        }

        private void ReleasePlayer()
        {
            if (!holdingPlayer)
                return;

            holdingPlayer = false;
            playerMovement.SetMovementLocked(false);
        }

        private void OnDisable()
        {
            StopAllCoroutines();
            ReleasePlayer();
        }
    }
}
