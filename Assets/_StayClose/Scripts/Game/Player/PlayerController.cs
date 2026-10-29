// ovláda pohyb hráča

using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Animals;

namespace StayClose.Game.Player
{
    [RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider))]
    public class PlayerController : MonoBehaviour
    {
        public struct PouncePlan {
            public Vector3 Start;
            public Vector3 Landing;
            public Vector3 GroundPoint;
            public Vector3 GroundNormal;
            public Quaternion Rotation;
            public float Height;
            public float Duration;
            public bool HasGround;
            public bool IsClear;
            public bool IsValid => IsClear;
        }

        [Header("Movement Settings")]
        [SerializeField]
        private float walkSpeed = 5f;
        [SerializeField]
        private float sprintSpeed = 8f;
        [SerializeField, Range(0f, 1f)]
        private float crouchSpeedMultiplier = 0.7f;
        [SerializeField]
        private float jumpForce = 5f;
        [SerializeField, Min(0f)]
        private float turnSpeed = 720f;
        [SerializeField, Min(0f)]
        private float carefulTurnSpeed = 15f;
        [SerializeField, Range(0f, 1f)]
        private float pounceMoveMultiplier = 0.5f;

        [Header("Pounce")]
        [SerializeField, Min(0.01f)] private float pounceDuration = 0.5f;
        [SerializeField, Min(0f)] private float pounceHeight = 1.5f;
        [SerializeField, Min(0.1f)] private float pounceGroundSearch = 3f;
        [SerializeField, Min(0.001f)] private float pounceSkin = 0.02f;

        [Header("Ground Check")]
        [SerializeField]
        private float groundRayDistance = 1.1f;
        [SerializeField]
        private LayerMask groundMask = ~0;

        [Header("Stamina")]
        [SerializeField, Min(0f)] private float sprintStaminaPerSecond = 35f;
        [SerializeField, Min(0f)] private float jumpStaminaCost = 15f;

        [Header("Fall Damage")]
        [SerializeField] private float safeFallDistance = 4f;
        [SerializeField] private float fallDamageMultiplier = 15f;
        private float fallStartY;
        private bool wasGrounded = true;

        private Rigidbody rb;
        private CapsuleCollider bodyCollider;
        private PlayerHunt playerHunt;
        private PlayerStats playerStats;
        private GameInput gameInput;
        private PlayerCamera playerCamera;
        private Transform movementReference;
        private readonly RaycastHit[] pounceHits = new RaycastHit[32];
        private PouncePlan activePounce;
        private float pounceElapsed;
        private bool pounceEnding;
        private bool gravityBeforePounce;
        private CollisionDetectionMode collisionModeBeforePounce;
        private Vector2 currentInput;
        private bool isGrounded;
        private bool isPouncing;
        private bool movementLocked;

        public bool IsMovementLocked => movementLocked;

        private void Awake() {
            rb = GetComponent<Rigidbody>();
            bodyCollider = GetComponent<CapsuleCollider>();
            // Fyzika liskou neotaca, smer meni iba vstup cez MoveRotation.
            rb.constraints = RigidbodyConstraints.FreezeRotation;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            playerHunt = GetComponent<PlayerHunt>();
            playerStats = GetComponent<PlayerStats>();
            gameInput = FindFirstObjectByType<GameInput>();
            FindMovementReference();
        }

        private void OnEnable() {
            // Referencie obnovime aj po prekompilovani pocas hrania.
            if (rb == null)
                rb = GetComponent<Rigidbody>();
            if (bodyCollider == null)
                bodyCollider = GetComponent<CapsuleCollider>();
        }

        void Update() {
            if (movementLocked || IsDead()) {
                currentInput = Vector2.zero;
                return;
            }

            bool inputEnabled = gameInput == null || gameInput.GameplayEnabled;
            currentInput = inputEnabled ? GameInput.ReadMovement() : Vector2.zero;

            isGrounded = Physics.Raycast(transform.position, Vector3.down, groundRayDistance, groundMask);
            UpdateFallDamage();

            if (inputEnabled && GameInput.WasJumpPressed()) {
                TryJump();
            }

        }

        private void UpdateFallDamage() {
            if (!wasGrounded && isGrounded) {
                float fallDistance = fallStartY - transform.position.y;
                if (fallDistance > safeFallDistance && playerStats != null) {
                    playerStats.TakeDamage((fallDistance - safeFallDistance) * fallDamageMultiplier);
                    Debug.Log($"Fell {fallDistance} units. Took damage.");
                }
            }
            else if (!isGrounded && (wasGrounded || transform.position.y > fallStartY)) {
                // Pad meriame od najvyssieho bodu vo vzduchu.
                fallStartY = transform.position.y;
            }

            wasGrounded = isGrounded;
        }

        private bool IsDead() {
            return playerStats != null && !playerStats.IsAlive();
        }

        private void FixedUpdate() {
            if (movementLocked || IsDead()) {
                StopHorizontalMovement();
                return;
            }

            if (isPouncing) {
                UpdatePounce(Time.fixedDeltaTime);
                return;
            }

            if (gameInput != null && !gameInput.GameplayEnabled) {
                StopHorizontalMovement();
                return;
            }

            Move(currentInput);
        }

        public void SetMovementLocked(bool locked) {
            movementLocked = locked;
            if (locked) {
                if (isPouncing)
                    FinishPounce();
                currentInput = Vector2.zero;
                StopHorizontalMovement();
            }
        }

        private void StopHorizontalMovement() {
            rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
        }

        private void Move(Vector2 input) {
            Quaternion viewRotation = GetViewRotation();
            Vector3 direction = viewRotation * new Vector3(input.x, 0f, input.y);
            bool aiming = playerHunt != null && playerHunt.IsAiming();
            bool faceCameraDirection = aiming || (playerCamera != null && playerCamera.IsFirstPerson);
            Vector3 facing = faceCameraDirection ? viewRotation * Vector3.forward : direction;

            if (facing.sqrMagnitude > 0.0001f) {
                float rotationSpeed = aiming ? carefulTurnSpeed : turnSpeed;
                rb.MoveRotation(Quaternion.RotateTowards(rb.rotation, Quaternion.LookRotation(facing),
                    rotationSpeed * Time.fixedDeltaTime));
            }

            Vector3 velocity = direction * GetMovementSpeed();
            rb.linearVelocity = new Vector3(velocity.x, rb.linearVelocity.y, velocity.z);

            if (IsSprinting() && playerStats != null)
                playerStats.TrySpendStamina(GetSprintStaminaCost());
        }

        private void FindMovementReference() {
            Camera mainCamera = Camera.main;
            if (mainCamera == null)
                return;

            movementReference = mainCamera.transform;
            playerCamera = mainCamera.GetComponent<PlayerCamera>();
        }

        private Quaternion GetViewRotation() {
            if (movementReference == null)
                FindMovementReference();

            if (playerCamera != null)
                return playerCamera.PlanarRotation;

            return movementReference != null
                ? Quaternion.Euler(0f, movementReference.eulerAngles.y, 0f) : rb.rotation;
        }

        public float GetMovementSpeed() {
            if (movementLocked)
                return 0f;

            float speed = walkSpeed;
            if (playerHunt != null && playerHunt.IsAiming())
                speed = walkSpeed * pounceMoveMultiplier;
            else if (IsSprinting())
                speed = sprintSpeed;
            else if (IsCrouching())
                speed = walkSpeed * crouchSpeedMultiplier;

            return playerStats != null ? speed * playerStats.GetMovementMultiplier() : speed;
        }

        public bool IsSprinting() {
            return !movementLocked && !isPouncing && !IsCrouching() && currentInput.sqrMagnitude > 0.0001f
                && (playerHunt == null || !playerHunt.IsAiming()) && GameInput.IsSprintHeld()
                && (playerStats == null || playerStats.CanSpendStamina(GetSprintStaminaCost()));
        }

        private float GetSprintStaminaCost() {
            return sprintStaminaPerSecond * Time.fixedDeltaTime;
        }

        public bool IsCrouching() {
            return GameInput.IsCrouchHeld();
        }

        public bool TryJump() {
            if (!movementLocked && !isPouncing && isGrounded && (playerHunt == null || !playerHunt.IsAiming())
                && (playerStats == null || playerStats.TrySpendStamina(jumpStaminaCost))) {
                rb.AddForce(Vector3.up * jumpForce, ForceMode.Impulse);
                return true;
            }
            return false;
        }

        public bool IsMoving() {
            return !movementLocked && !isPouncing && currentInput.sqrMagnitude > 0.0001f;
        }

        public bool IsMovingBackwards() {
            bool facingView = (playerCamera != null && playerCamera.IsFirstPerson)
                || (playerHunt != null && playerHunt.IsAiming());
            return IsMoving() && facingView && currentInput.y < 0f;
        }

        public bool IsPouncing() {
            return isPouncing;
        }

        public bool TryPounce(Vector3 targetPosition, float range, float strength = 1f) {
            if (!TryPlanPounce(targetPosition, range, strength, out PouncePlan plan))
                return false;
            return TryPounce(plan);
        }

        public Vector3 GetPounceAimPoint(float range, float strength) {
            return rb.position + GetViewRotation() * Vector3.forward * range * Mathf.Clamp01(strength);
        }

        // Tento vypocet pouziva kruh, vyber koristi aj samotny odraz.
        public bool TryPlanPounce(Vector3 targetPosition, float range, float strength,
            out PouncePlan plan) {
            strength = Mathf.Clamp01(strength);
            plan = new PouncePlan {
                Start = rb.position,
                GroundNormal = Vector3.up,
                Rotation = rb.rotation
            };
            Vector3 direction = targetPosition - rb.position;
            direction.y = 0f;
            direction = Vector3.ClampMagnitude(direction, Mathf.Max(0f, range * strength));
            // Kratky dopad ma nizsi a kratsi skok aj pri plnom nabiti.
            float distanceStrength = range > 0f ? Mathf.Clamp01(direction.magnitude / range) : 0f;
            // Aj pri dopade na mieste nechame kratky odraz.
            distanceStrength = Mathf.Max(distanceStrength, Mathf.Min(strength, 0.2f));
            plan.Height = pounceHeight * distanceStrength;
            plan.Duration = Mathf.Max(0.01f, pounceDuration * Mathf.Sqrt(distanceStrength));
            plan.Landing = rb.position + direction;
            plan.GroundPoint = plan.Landing;
            if (range <= 0f || strength <= 0f || rb.isKinematic)
                return false;

            if (direction.sqrMagnitude > 0.0001f)
                plan.Rotation = Quaternion.LookRotation(direction, Vector3.up);
            GetWorldCapsule(plan.Start, plan.Rotation, out Vector3 pointA, out Vector3 pointB, out float radius);
            float bottomOffset = plan.Start.y - (Mathf.Min(pointA.y, pointB.y) - radius);
            float probeHeight = Mathf.Max(pounceHeight, plan.Height) + groundRayDistance;
            // Skok povolime aj bez podlahy pod cielom. Po nom znovu posobi gravitacia.
            plan.IsClear = true;
            if (!FindPounceGround(plan.Landing, probeHeight, pounceGroundSearch, out RaycastHit ground))
                return true;

            plan.HasGround = true;
            plan.GroundPoint = ground.point;
            plan.GroundNormal = ground.normal;
            plan.Landing.y = ground.point.y + bottomOffset + pounceSkin;
            // Na svahu musi ostat nad zemou cela vodorovna kapsula, nielen jej stred.
            GetWorldCapsule(plan.Landing, plan.Rotation, out pointA, out pointB, out radius);
            float clearance = Mathf.Min(Vector3.Dot(pointA - ground.point, ground.normal),
                Vector3.Dot(pointB - ground.point, ground.normal)) - radius;
            plan.Landing.y += Mathf.Max(0f, (pounceSkin - clearance) / ground.normal.y);
            // Na vyssi povrch sa musime dostat dostatocne vysokym oblukom.
            float climb = Mathf.Max(0f, plan.Landing.y - plan.Start.y);
            plan.Height = Mathf.Max(plan.Height, climb);
            plan.Duration = Mathf.Max(plan.Duration, pounceDuration
                * Mathf.Sqrt(Mathf.Clamp01(climb / Mathf.Max(0.01f, pounceHeight))));
            return true;
        }

        public bool TryPounce(PouncePlan plan) {
            if (!isActiveAndEnabled || movementLocked || isPouncing || !plan.IsValid
                || (rb.position - plan.Start).sqrMagnitude > 0.0001f)
                return false;

            activePounce = plan;
            pounceElapsed = 0f;
            pounceEnding = false;
            gravityBeforePounce = rb.useGravity;
            collisionModeBeforePounce = rb.collisionDetectionMode;
            rb.useGravity = false;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            isPouncing = true;
            return true;
        }

        public bool TryGetPounceGround(Vector3 point, out RaycastHit ground) {
            return FindPounceGround(point, 0.75f, 1.5f, out ground);
        }

        private bool FindPounceGround(Vector3 point, float probeHeight, float drop, out RaycastHit ground) {
            // Tela zvierat nesmu byt povazovane za podlahu pod kruhom.
            ground = default;
            Vector3 origin = point + Vector3.up * probeHeight;
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, pounceHits,
                probeHeight + drop, groundMask, QueryTriggerInteraction.Ignore);
            if (count == pounceHits.Length)
                return false;

            float nearest = Mathf.Infinity;
            bool foundGround = false;
            for (int i = 0; i < count; i++) {
                RaycastHit hit = pounceHits[i];
                if (!IsPounceObstacle(hit.collider) || hit.normal.y < 0.5f || hit.distance >= nearest)
                    continue;
                if (hit.collider.GetComponentInParent<PreyController>() != null
                    || hit.collider.GetComponentInParent<PlayerController>() != null)
                    continue;
                nearest = hit.distance;
                ground = hit;
                foundGround = true;
            }
            return foundGround;
        }

        private static Vector3 GetPouncePosition(PouncePlan plan, float t) {
            t = Mathf.Clamp01(t);
            Vector3 position = Vector3.Lerp(plan.Start, plan.Landing, t);
            position.y += Mathf.Sin(t * Mathf.PI) * plan.Height;
            return position;
        }

        private void UpdatePounce(float deltaTime) {
            if (pounceEnding) {
                FinishPounce();
                return;
            }

            pounceElapsed += deltaTime;
            float t = Mathf.Clamp01(pounceElapsed / activePounce.Duration);
            Vector3 nextPosition = GetPouncePosition(activePounce, t);
            Vector3 step = nextPosition - rb.position;
            float distance = step.magnitude;
            float clearDistance = FindPounceClearDistance(rb.position, activePounce.Rotation, step, distance);

            // Rychlost riesi fyzika. Nikdy nepresuvame Rigidbody cez prekazku.
            rb.linearVelocity = distance > 0.0001f
                ? step / distance * clearDistance / deltaTime : Vector3.zero;
            rb.MoveRotation(activePounce.Rotation);
            pounceEnding = t >= 1f || clearDistance < distance;
        }

        private float FindPounceClearDistance(Vector3 position, Quaternion rotation, Vector3 step,
            float distance) {
            if (distance <= 0.0001f)
                return distance;

            GetWorldCapsule(position, rotation, out Vector3 pointA, out Vector3 pointB, out float radius);
            Vector3 direction = step / distance;
            // Mensia kapsula a odstup zabranuju zachyteniu o zem uz pri odraze.
            int count = Physics.CapsuleCastNonAlloc(pointA, pointB, Mathf.Max(0.001f, radius - pounceSkin),
                direction, pounceHits, distance + pounceSkin, ~0, QueryTriggerInteraction.Ignore);
            if (count == pounceHits.Length)
                return 0f;

            float clearDistance = distance;
            for (int i = 0; i < count; i++) {
                RaycastHit hit = pounceHits[i];
                if (!IsPounceObstacle(hit.collider) || Vector3.Dot(direction, hit.normal) >= 0f)
                    continue;
                clearDistance = Mathf.Min(clearDistance, Mathf.Max(0f, hit.distance - pounceSkin));
            }
            return clearDistance;
        }

        private bool IsPounceObstacle(Collider other) {
            return other != null && other.attachedRigidbody != rb && !other.transform.IsChildOf(transform)
                && !Physics.GetIgnoreLayerCollision(gameObject.layer, other.gameObject.layer)
                && !Physics.GetIgnoreCollision(bodyCollider, other);
        }

        private void GetWorldCapsule(Vector3 position, Quaternion rotation,
            out Vector3 pointA, out Vector3 pointB, out float radius) {
            Vector3 scale = transform.lossyScale;
            scale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
            int axis = bodyCollider.direction;
            float radiusScale = axis == 0 ? Mathf.Max(scale.y, scale.z)
                : axis == 1 ? Mathf.Max(scale.x, scale.z) : Mathf.Max(scale.x, scale.y);
            radius = bodyCollider.radius * radiusScale;
            Vector3 localAxis = axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward;
            float halfSegment = Mathf.Max(0f, bodyCollider.height * scale[axis] * 0.5f - radius);
            Vector3 center = position + rotation * Vector3.Scale(bodyCollider.center, transform.lossyScale);
            Vector3 offset = rotation * localAxis * halfSegment;
            pointA = center + offset;
            pointB = center - offset;
        }

        private void FinishPounce() {
            isPouncing = false;
            pounceEnding = false;
            rb.linearVelocity = Vector3.zero;
            rb.useGravity = gravityBeforePounce;
            rb.collisionDetectionMode = collisionModeBeforePounce;
        }

        public void Teleport(Vector3 position, Quaternion rotation) {
            if (isPouncing)
                FinishPounce();

            rb.position = position;
            rb.rotation = rotation;
            transform.SetPositionAndRotation(position, rotation);
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            currentInput = Vector2.zero;
            // Presun nesmie byt vyhodnoteny ako pad.
            fallStartY = position.y;
            wasGrounded = true;
        }

        private void OnDisable() {
            if (isPouncing)
                FinishPounce();
        }
    }
}
