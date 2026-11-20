using UnityEngine;
using UnityEngine.Serialization;
using StayClose.Game.Player;
using StayClose.Game.Core;
using StayClose.Game.Den;
using StayClose.Game.Inventory;

namespace StayClose.Game.Interaction
{
    [DisallowMultipleComponent, DefaultExecutionOrder(10)]
    [RequireComponent(typeof(PlayerStats))]
    public class PlayerInteraction : MonoBehaviour
    {
        [SerializeField, Min(0.1f)]
        private float interactionDistance = 2f;

        [SerializeField] private LayerMask interactionLayers = ~0;
        [SerializeField] private Interactable currentTarget;

        [Tooltip("Priemer viditelneho kruzku v pixeloch pri vyske obrazu 1080.")]
        [SerializeField, Min(4f)] private float aimCircleSize = 16f;
        [Tooltip("Neviditelna oblast vyberu lootu voci priemeru viditelneho kruzku.")]
        [SerializeField, Min(1f)] private float lootAimMultiplier = 2f;

        [Header("Mouth pickup")]
        [Tooltip("Select loot under the fox's head instead of using the aim circle.")]
        [SerializeField] private bool useMouthPickup;
        [FormerlySerializedAs("foodPickupHead")]
        [SerializeField] private Transform pickupHead;
        [Tooltip("Offset from the head in the player's local axes.")]
        [FormerlySerializedAs("foodPickupOffset")]
        [SerializeField] private Vector3 pickupOffset = new Vector3(0f, -0.235f, 0.12f);
        [FormerlySerializedAs("foodPickupRadius")]
        [SerializeField, Min(0.01f)] private float pickupRadius = 0.22f;

        public float GetAimCircleDiameter(Camera camera) => aimCircleSize * camera.pixelHeight / 1080f;

        private PlayerStats playerStats;
        private PlayerController playerController;
        private GameInput gameInput;
        private PlayerInventory inventory;
        private WorldItem mouthTarget;
        private readonly Collider[] mouthHits = new Collider[16];
        private readonly RaycastHit[] mouthObstacles = new RaycastHit[16];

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
                SetMouthTarget(null);
                return;
            }

            UpdateTarget();
            SetMouthTarget(useMouthPickup ? FindLootUnderHead(GameInput.IsEatModifierHeld()) : null);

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
            return currentTarget != null && (!useMouthPickup || mouthTarget == null)
                ? currentTarget.GetPrompt(this) : string.Empty;
        }

        public bool TryInteract()
        {
            if (!CanUseInteraction())
                return false;

            bool eat = GameInput.IsEatModifierHeld();
            SetMouthTarget(useMouthPickup ? FindLootUnderHead(eat) : null);
            if (mouthTarget != null)
            {
                if (!eat)
                    return TryPickup(mouthTarget);
                if (!mouthTarget.TryEat(playerStats))
                    return false;
                SetMouthTarget(null);
                return true;
            }

            UpdateTarget();

            if (currentTarget == null)
                return false;

            if (eat && currentTarget is WorldItem food)
                return food.TryEat(playerStats);

            if (currentTarget is WorldItem loot)
                return TryPickup(loot);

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

        private bool TryPickup(WorldItem item)
        {
            if (item == null || !item.isActiveAndEnabled || !item.CanInteract(this) || !inventory.TryPickup(item))
                return false;
            if (mouthTarget == item)
                SetMouthTarget(null);
            if (currentTarget == item)
                SetTarget(null);
            return true;
        }

        private bool CanReachUnderHead() => pickupHead != null && inventory != null && inventory.CanUseItems()
            && (playerController == null || (playerController.IsGrounded && !playerController.IsJumping && !playerController.IsFlying));

        private Vector3 GetPickupCenter() => pickupHead.position + transform.TransformVector(pickupOffset);

        private WorldItem FindLootUnderHead(bool foodOnly)
        {
            if (!CanReachUnderHead())
                return null;

            Vector3 head = pickupHead.position;
            Vector3 center = GetPickupCenter();
            Collider[] candidates = mouthHits;
            int count = Physics.OverlapSphereNonAlloc(center, pickupRadius, candidates,
                interactionLayers, QueryTriggerInteraction.Collide);
            if (count == candidates.Length)
            {
                candidates = Physics.OverlapSphere(center, pickupRadius, interactionLayers, QueryTriggerInteraction.Collide);
                count = candidates.Length;
            }

            WorldItem best = null;
            float bestDistance = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                Collider collider = candidates[i];
                WorldItem item = collider.GetComponentInParent<WorldItem>();
                if (item == null || (foodOnly && !item.IsFood)
                    || !item.isActiveAndEnabled || !item.CanInteract(this))
                    continue;

                float distance = (item.Shape.bounds.center - center).sqrMagnitude;
                if (distance > bestDistance || (distance == bestDistance && best != null
                    && item.GetInstanceID() >= best.GetInstanceID()))
                    continue;
                if (!CanReachLoot(head, GetClosestPoint(collider, center)))
                    continue;

                best = item;
                bestDistance = distance;
            }
            return best;
        }

        private bool CanReachLoot(Vector3 head, Vector3 point)
        {
            Vector3 reach = point - head;
            float distance = reach.magnitude;
            if (distance <= 0.001f)
                return true;
            int count = Physics.RaycastNonAlloc(head, reach / distance, mouthObstacles, distance,
                interactionLayers, QueryTriggerInteraction.Ignore);
            if (count == mouthObstacles.Length)
                return false;

            for (int i = 0; i < count; i++)
            {
                Collider blocker = mouthObstacles[i].collider;
                if (!blocker.transform.IsChildOf(transform) && (blocker.excludeLayers.value & (1 << gameObject.layer)) == 0
                    && blocker.GetComponentInParent<WorldItem>() == null)
                    return false;
            }
            return true;
        }

        private void SetMouthTarget(WorldItem target)
        {
            if (mouthTarget == target)
                return;

            if (mouthTarget != null)
                mouthTarget.SetInteractionHighlight(false);
            mouthTarget = target;
            if (mouthTarget != null)
                mouthTarget.SetInteractionHighlight(true);
        }

        private void UpdateTarget()
        {
            Camera camera = Camera.main;
            if (camera == null)
            {
                SetTarget(null);
                return;
            }

            Vector3 pointer = camera.ViewportToScreenPoint(new Vector3(0.5f, 0.5f, 0f));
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
                if (candidate is DenController den && !den.IsEntranceTarget(hit.collider))
                    candidate = null;
                if (useMouthPickup && candidate is WorldItem)
                    continue;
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

            if (!useMouthPickup && nextTarget == null)
                nextTarget = FindNearbyLoot(camera, ray, pointer);

            SetTarget(nextTarget);
        }

        private Interactable FindNearbyLoot(Camera camera, Ray ray, Vector2 pointer)
        {
            WorldItem target = null;
            float tolerance = GetAimCircleDiameter(camera) * lootAimMultiplier * 0.5f;
            float closestPixels = tolerance * tolerance;
            Collider[] nearby = Physics.OverlapSphere(transform.position, interactionDistance,
                interactionLayers, QueryTriggerInteraction.Collide);

            foreach (Collider collider in nearby)
            {
                WorldItem item = collider.GetComponentInParent<WorldItem>();
                if (item == null || !item.isActiveAndEnabled || !item.CanInteract(this))
                    continue;

                float depth = Vector3.Dot(collider.bounds.center - ray.origin, ray.direction);
                if (depth <= 0f)
                    continue;

                Vector3 point = GetClosestPoint(collider, ray.GetPoint(depth));
                Vector3 screenPoint = camera.WorldToScreenPoint(point);
                if (screenPoint.z <= 0f)
                    continue;

                float pixels = ((Vector2)screenPoint - pointer).sqrMagnitude;
                if (pixels > closestPixels || !HasClearView(camera, collider, item))
                    continue;

                if (Vector3.Distance(transform.position, GetClosestPoint(collider, transform.position)) > interactionDistance)
                    continue;

                closestPixels = pixels;
                target = item;
            }
            return target;
        }

        private bool HasClearView(Camera camera, Collider collider, WorldItem item)
        {
            Vector3 direction = collider.bounds.center - camera.transform.position;
            RaycastHit[] hits = Physics.RaycastAll(camera.transform.position, direction.normalized,
                direction.magnitude, interactionLayers, QueryTriggerInteraction.Collide);
            System.Array.Sort(hits, (first, second) => first.distance.CompareTo(second.distance));
            foreach (RaycastHit hit in hits)
            {
                if (hit.collider.transform.IsChildOf(transform))
                    continue;
                if (hit.collider.GetComponentInParent<WorldItem>() == item)
                    return true;
                if (!hit.collider.isTrigger)
                    return false;
            }
            return true;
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
            SetMouthTarget(null);
        }

        private static Vector3 GetClosestPoint(Collider collider, Vector3 position)
        {
            bool supported = collider is BoxCollider || collider is SphereCollider || collider is CapsuleCollider
                || (collider is MeshCollider mesh && mesh.convex);

            return supported ? collider.ClosestPoint(position) : collider.ClosestPointOnBounds(position);
        }
    }
}
