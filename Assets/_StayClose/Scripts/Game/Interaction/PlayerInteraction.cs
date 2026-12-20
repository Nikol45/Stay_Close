using UnityEngine;
using StayClose.Game.Player;
using StayClose.Game.Core;
using StayClose.Game.Den;
using StayClose.Game.Cub;
using StayClose.Game.Hunter;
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
        [SerializeField, HideInInspector] private Interactable currentTarget;

        [Tooltip("Priemer viditelneho kruzku v pixeloch pri vyske obrazu 1080.")]
        [SerializeField, HideInInspector, Min(4f)] private float aimCircleSize = 16f;
        [Tooltip("Neviditelna oblast vyberu lootu voci priemeru viditelneho kruzku.")]
        [SerializeField, HideInInspector, Min(1f)] private float lootAimMultiplier = 4f;
        [Tooltip("How long E is held at the den entrance before the family goes to sleep.")]
        [SerializeField, Min(0.1f)] private float sleepHoldTime = 1f;
        private float sleepHold = -1f;

        public float GetAimCircleDiameter(Camera camera) => aimCircleSize * camera.pixelHeight / 1080f;

        private DenController nearbyDen;
        private CubCare nearbyCub;
        private PlayerStats playerStats;
        private PlayerController playerController;
        private GameInput gameInput;
        private PlayerInventory inventory;
        private readonly RaycastHit[] aimHits = new RaycastHit[16];
        private readonly RaycastHit[] sightHits = new RaycastHit[16];
        private readonly Collider[] lootHits = new Collider[16];

        private void Awake()
        {
            playerStats = GetComponent<PlayerStats>();
            playerController = GetComponent<PlayerController>();
            inventory = GetComponent<PlayerInventory>();
            SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out gameInput, false);
        }

        private void Start()
        {
            SceneReferences.TryFindUnique(SceneReferences.DenTag, this, out nearbyDen, false);
            SceneReferences.TryFindUnique(SceneReferences.CubTag, this, out nearbyCub, false);
        }

        private bool HasSharedDenPrompt() => (currentTarget == nearbyDen || currentTarget == nearbyCub)
            && nearbyDen != null && nearbyCub != null
            && nearbyDen.CanInteract(this) && nearbyCub.CanInteract(this)
            && nearbyDen.IsNearEntrance(nearbyCub.transform.position, interactionDistance);

        public bool ReservesEatShortcut()
        {
            if (!CanUseInteraction()) return false;
            // Inventory reads F before this component's LateUpdate, so refresh the target here.
            UpdateTarget();
            return GetCubToNurse() != null;
        }

        private CubCare GetCubToNurse() => HasSharedDenPrompt() ? nearbyCub : currentTarget as CubCare;

        // At the den, hold E to sleep, press R for storage, and press F to nurse or open the cub's inventory.
        public bool IsAtDen => currentTarget != null && nearbyDen != null
            && (currentTarget == nearbyDen || HasSharedDenPrompt());
        internal DenController Den => nearbyDen;
        internal bool CanNurseAtDen => IsAtDen && GetCubToNurse() != null;
        internal float SleepHoldProgress => sleepHold < 0f ? 0f : Mathf.Clamp01(sleepHold / sleepHoldTime);

        // the cub is not called with R while R opens the den storage
        public bool ReservesFollowShortcut() => CanUseInteraction() && IsAtDen;

        private void LateUpdate()
        {
            if (!CanUseInteraction())
            {
                sleepHold = -1f;
                SetTarget(null);
                return;
            }

            UpdateTarget();
            if (IsAtDen)
            {
                UpdateDenActions();
                return;
            }

            sleepHold = -1f;
            if (GameInput.WasInteractPressed() || (currentTarget is HunterLoot && GameInput.IsInteractHeld()))
                InteractWithTarget();
            else if (GameInput.WasEatPressed())
                GetCubToNurse()?.Interact(this);
        }

        private void UpdateDenActions()
        {
            // a refused sleep says why right away, not after the hold
            if (GameInput.WasInteractPressed())
            {
                string refusal = nearbyDen.GetSleepRefusal();
                if (refusal.Length > 0) nearbyDen.RefuseSleep(refusal);
                else
                {
                    nearbyDen.WarnIfShelteringWithLowNeeds();
                    sleepHold = 0f;
                }
            }

            if (sleepHold >= 0f)
            {
                if (!GameInput.IsInteractHeld())
                    sleepHold = -1f;
                else if ((sleepHold += Time.deltaTime) >= sleepHoldTime)
                {
                    sleepHold = -1f;
                    nearbyDen.TrySleep();
                }
            }

            if (GameInput.WasFollowPressed())
                nearbyDen.OpenStorage();
            else if (GameInput.WasEatPressed())
                GetCubToNurse()?.Interact(this);
        }

        public PlayerStats GetPlayerStats() => playerStats;
        public PlayerInventory GetInventory() => inventory;
        public Interactable GetTarget() => currentTarget;
        public string GetPrompt() => IsAtDen ? string.Empty
            : currentTarget != null ? currentTarget.GetPrompt(this) : string.Empty;

        public bool TryInteract()
        {
            if (!CanUseInteraction())
                return false;

            UpdateTarget();
            return InteractWithTarget();
        }

        private bool InteractWithTarget()
        {
            if (currentTarget == null || IsAtDen) return false;
            if (currentTarget is WorldItem item)
                return GameInput.IsEatModifierHeld() ? item.TryEat(playerStats) : TryPickup(item);

            currentTarget.Interact(this);
            return true;
        }

        private bool CanUseInteraction()
        {
            // A locked or pouncing fox cannot interact even while gameplay input is enabled.
            return isActiveAndEnabled && Time.timeScale > 0f && playerStats.IsAlive()
                && (gameInput == null || gameInput.GameplayEnabled)
                && (playerController == null
                    || (!playerController.IsMovementLocked && !playerController.IsPouncing()));
        }

        private bool TryPickup(WorldItem item)
        {
            if (item == null || !item.isActiveAndEnabled || !item.CanInteract(this) || !inventory.TryPickup(item))
                return false;
            if (currentTarget == item)
                SetTarget(null);
            return true;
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
            HunterLoot hangingLoot = FindHangingLoot(camera, ray.direction);
            if (hangingLoot != null)
            {
                SetTarget(hangingLoot);
                return;
            }

            Vector3 pointer = camera.ViewportToScreenPoint(new Vector3(0.5f, 0.5f, 0f));
            float rayLength = Vector3.Distance(camera.transform.position, transform.position) + interactionDistance;
            RaycastHit[] hits = PhysicsQueries.Raycast(ray, rayLength, aimHits, out int count, interactionLayers, QueryTriggerInteraction.Collide);
            System.Array.Sort(hits, 0, count, RayDistanceComparer.Instance);
            Interactable nextTarget = null;

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.collider.transform.IsChildOf(transform))
                    continue;

                Interactable candidate = hit.collider.GetComponentInParent<Interactable>();
                if (candidate is HunterLoot)
                    candidate = null;
                if (candidate is DenController den && !den.IsEntranceTarget(hit.collider))
                    candidate = null;
                if (candidate != null && candidate.isActiveAndEnabled && candidate.CanInteract(this))
                {
                    float distance = Vector3.Distance(transform.position, GetClosestPoint(hit.collider, transform.position));
                    if (distance <= interactionDistance)
                        nextTarget = candidate;
                    break;
                }

                // Solid walls block interaction, while ordinary triggers let the ray through.
                if (!hit.collider.isTrigger)
                    break;
            }

            if (nextTarget == null)
                nextTarget = FindNearbyLoot(camera, ray, pointer);

            SetTarget(nextTarget);
        }

        private HunterLoot FindHangingLoot(Camera camera, Vector3 aimDirection)
        {
            Vector3 horizontalAim = Vector3.ProjectOnPlane(aimDirection, Vector3.up);
            float closestDistanceSquared = HunterLoot.StealReach * HunterLoot.StealReach;
            HunterLoot target = null;
            foreach (HunterLoot loot in HunterLoot.ActiveLoot)
            {
                CapsuleCollider collider = loot.CarcassCollider;
                if (collider == null || !collider.enabled || !collider.gameObject.activeInHierarchy
                    || !loot.CanInteract(this) || (interactionLayers.value & (1 << collider.gameObject.layer)) == 0)
                    continue;

                Vector3 center = collider.bounds.center;
                Vector3 offset = Vector3.ProjectOnPlane(center - transform.position, Vector3.up);
                float distanceSquared = offset.sqrMagnitude;
                if (distanceSquared > closestDistanceSquared)
                    continue;

                // Aim a flat ray at the meat's height to preserve the reticle's horizontal direction.
                Vector3 origin = camera.transform.position;
                origin.y = center.y;
                if (!collider.Raycast(new Ray(origin, horizontalAim), out _, Mathf.Infinity)
                    || !HasClearView(camera, collider, loot))
                    continue;

                closestDistanceSquared = distanceSquared;
                target = loot;
            }

            return target;
        }

        private Interactable FindNearbyLoot(Camera camera, Ray ray, Vector2 pointer)
        {
            WorldItem target = null;
            float tolerance = GetAimCircleDiameter(camera) * lootAimMultiplier * 0.5f;
            float closestPixels = tolerance * tolerance;
            Collider[] nearby = lootHits;
            int count = Physics.OverlapSphereNonAlloc(transform.position, interactionDistance, nearby,
                interactionLayers, QueryTriggerInteraction.Collide);
            if (count == nearby.Length)
            {
                nearby = Physics.OverlapSphere(transform.position, interactionDistance, interactionLayers, QueryTriggerInteraction.Collide);
                count = nearby.Length;
            }

            for (int i = 0; i < count; i++)
            {
                Collider collider = nearby[i];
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
                if (pixels > closestPixels || (GetClosestPoint(collider, transform.position) - transform.position).sqrMagnitude
                    > interactionDistance * interactionDistance || !HasClearView(camera, collider, item))
                    continue;

                closestPixels = pixels;
                target = item;
            }
            return target;
        }

        private bool HasClearView<T>(Camera camera, Collider collider, T target) where T : Interactable
        {
            Vector3 origin = camera.transform.position;
            Vector3 direction = collider.bounds.center - origin;
            RaycastHit[] hits = PhysicsQueries.Raycast(new Ray(origin, direction), direction.magnitude, sightHits,
                out int count, interactionLayers, QueryTriggerInteraction.Collide);
            float itemDistance = float.PositiveInfinity;
            float blockerDistance = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.collider.transform.IsChildOf(transform))
                    continue;
                if (hit.collider.GetComponentInParent<T>() == target)
                    itemDistance = Mathf.Min(itemDistance, hit.distance);
                else if (!hit.collider.isTrigger)
                    blockerDistance = Mathf.Min(blockerDistance, hit.distance);
            }
            return itemDistance <= blockerDistance;
        }

        private sealed class RayDistanceComparer : System.Collections.Generic.IComparer<RaycastHit>
        {
            public static readonly RayDistanceComparer Instance = new();
            public int Compare(RaycastHit first, RaycastHit second) => first.distance.CompareTo(second.distance);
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

        private void OnDisable() => SetTarget(null);

        private static Vector3 GetClosestPoint(Collider collider, Vector3 position)
        {
            bool supported = collider is BoxCollider || collider is SphereCollider || collider is CapsuleCollider
                || (collider is MeshCollider mesh && mesh.convex);

            return supported ? collider.ClosestPoint(position) : collider.ClosestPointOnBounds(position);
        }
    }
}
