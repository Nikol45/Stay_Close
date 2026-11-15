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
        [Tooltip("Rýchlosť zakrádania v m/s.")]
        [SerializeField, Min(0f)]
        private float stealthSpeed = 1.1f;
        [SerializeField]
        private float walkSpeed = 1.7f;
        [SerializeField]
        private float sprintSpeed = 4.5f;
        [SerializeField]
        private float jumpForce = 3.535534f;
        [SerializeField, Min(0f)]
        private float turnSpeed = 480f;
        [SerializeField, Min(0f)]
        private float carefulTurnSpeed = 180f;
        [SerializeField, Range(0f, 1f)]
        private float pounceMoveMultiplier = 0.5f;

        [Header("Movement response")]
        [SerializeField, Min(0.1f)] private float acceleration = 18f;
        [SerializeField, Min(0.1f)] private float braking = 28f;
        [SerializeField, Min(0.1f)] private float airAcceleration = 4f;
        [SerializeField, Range(0.1f, 1f)] private float sidewaysMultiplier = 0.6f;
        [SerializeField, Range(0.1f, 1f)] private float backwardsMultiplier = 0.55f;
        [SerializeField, Range(0f, 0.3f)] private float jumpBuffer = 0.12f;
        [SerializeField, Range(0f, 0.2f)] private float coyoteTime = 0.08f;

        [Header("Ground contact")]
        [SerializeField, Min(0.01f)] private float groundProbeDistance = 0.12f;
        [SerializeField, Range(0f, 75f)] private float maximumSlope = 50f;
        [SerializeField, Min(0f)] private float groundStickSpeed = 0.4f;
        private Vector3 groundNormal = Vector3.up;
        private Vector3 steepNormal;
        private float lastGroundedTime = float.NegativeInfinity;
        private float jumpRequestedAt = float.NegativeInfinity;
        private float ignoreGroundUntil;
        private float takeoffSpeed;

        [Header("Pounce")]
        [SerializeField, Min(0.01f)] private float pounceDuration = 0.5f;
        [SerializeField, Min(0f)] private float pounceHeight = 1.27421f;
        [SerializeField, Min(0.1f)] private float pounceGroundSearch = 3f;
        [SerializeField, Min(0.001f)] private float pounceSkin = 0.02f;

        [Header("Ground Check")]
        [SerializeField]
        private float groundRayDistance = 1.1f;
        [SerializeField]
        private LayerMask groundMask = ~0;

        [Header("Stamina")]
        [SerializeField, Min(0f)] private float sprintStaminaPerSecond = 12f;
        [SerializeField, Min(0f)] private float jumpStaminaCost = 7.5f;

        [Header("Fall Damage")]
        [SerializeField] private float safeFallDistance = 4f;
        [SerializeField] private float fallDamageMultiplier = 15f;
        private float fallStartY;
        private bool wasGrounded = true;

        [Header("Temporary Creative Mode")]
        [SerializeField] private bool creativeMode;
        [SerializeField, Min(0.1f)] private float flightSpeed = 12f;
        [SerializeField, Min(1f)] private float flightBoostMultiplier = 4f;
        private const float FlightDoubleTapTime = 0.3f;
        private float lastJumpPressedAt = float.NegativeInfinity;
        private float flightVerticalInput;
        private bool flightBoostHeld;
        private bool isFlying;
        private bool gravityBeforeFlight;
        private bool ignoreFlightLandingDamage;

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
        private float noiseMultiplier = 1f;

        public bool IsMovementLocked => movementLocked;
        public bool IsCreativeMode => creativeMode;
        public bool IsFlying => isFlying;
        public float NoiseMultiplier => noiseMultiplier;

        public void SetNoiseMultiplier(float multiplier) {
            noiseMultiplier = Mathf.Max(0f, multiplier);
        }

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
                lastJumpPressedAt = float.NegativeInfinity;
                return;
            }

            bool inputEnabled = gameInput == null || gameInput.GameplayEnabled;
            currentInput = inputEnabled ? GameInput.ReadMovement() : Vector2.zero;

            if (!inputEnabled) {
                lastJumpPressedAt = float.NegativeInfinity;
                return;
            }

            if (GameInput.WasJumpPressed()) {
                if (creativeMode && Time.time - lastJumpPressedAt <= FlightDoubleTapTime) {
                    SetFlying(!isFlying);
                    lastJumpPressedAt = float.NegativeInfinity;
                }
                else {
                    lastJumpPressedAt = Time.time;
                    if (!isFlying)
                        jumpRequestedAt = Time.time;
                }
            }

            flightVerticalInput = (GameInput.IsJumpHeld() ? 1f : 0f)
                - (GameInput.IsCrouchHeld() ? 1f : 0f);
            flightBoostHeld = GameInput.IsSprintHeld();
        }

        private void UpdateFallDamage() {
            if (ignoreFlightLandingDamage) {
                fallStartY = transform.position.y;
                wasGrounded = isGrounded;
                if (isGrounded)
                    ignoreFlightLandingDamage = false;
                return;
            }

            if (!wasGrounded && isGrounded) {
                float fallDistance = fallStartY - transform.position.y;
                if (fallDistance > safeFallDistance && playerStats != null) {
                    playerStats.TakeDamage((fallDistance - safeFallDistance) * fallDamageMultiplier);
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
            if (isFlying && (!creativeMode || movementLocked || IsDead()))
                SetFlying(false);

            if (isFlying) {
                if (gameInput != null && !gameInput.GameplayEnabled)
                    rb.linearVelocity = Vector3.zero;
                else
                    MoveFlying();
                return;
            }

            UpdateGroundContact();
            UpdateFallDamage();
            if (movementLocked || IsDead()) {
                jumpRequestedAt = float.NegativeInfinity;
                StopHorizontalMovement();
                return;
            }

            if (isPouncing) {
                UpdatePounce(Time.fixedDeltaTime);
                return;
            }

            if (gameInput != null && !gameInput.GameplayEnabled) {
                jumpRequestedAt = float.NegativeInfinity;
                StopHorizontalMovement();
                return;
            }

            if (Time.time - jumpRequestedAt <= jumpBuffer && TryJump())
                jumpRequestedAt = float.NegativeInfinity;
            Move(currentInput);
        }

        private void SetFlying(bool flying) {
            if (isFlying == flying)
                return;

            if (isPouncing)
                FinishPounce();
            if (flying) {
                gravityBeforeFlight = rb.useGravity;
                rb.useGravity = false;
                isGrounded = false;
                wasGrounded = false;
            }
            else {
                rb.useGravity = gravityBeforeFlight;
            }
            isFlying = flying;
            ignoreFlightLandingDamage = true;
            jumpRequestedAt = lastGroundedTime = float.NegativeInfinity;
            rb.linearVelocity = Vector3.zero;
        }

        private void MoveFlying() {
            Vector3 direction = GetViewRotation() * new Vector3(currentInput.x, 0f, currentInput.y);
            direction.y = flightVerticalInput;
            float speed = flightSpeed * (flightBoostHeld ? flightBoostMultiplier : 1f);
            rb.linearVelocity = Vector3.ClampMagnitude(direction, 1f) * speed;
            if (currentInput.sqrMagnitude > 0.001f)
                rb.MoveRotation(GetViewRotation());
        }

        private void UpdateGroundContact()
        {
            bool previouslyGrounded = isGrounded;
            isGrounded = false;
            groundNormal = Vector3.up;
            steepNormal = Vector3.zero;
            if (previouslyGrounded)
                takeoffSpeed = GetHorizontalSpeed();
            if (isPouncing || Time.time < ignoreGroundUntil || (!previouslyGrounded && rb.linearVelocity.y > 1f))
                return;

            GetWorldCapsule(rb.position, rb.rotation, out Vector3 first, out Vector3 second, out float radius);
            const float lift = 0.05f;
            RaycastHit[] hits = Physics.CapsuleCastAll(first + Vector3.up * lift, second + Vector3.up * lift,
                Mathf.Max(0.01f, radius - 0.02f), Vector3.down, groundProbeDistance + lift,
                groundMask, QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            float nearestSteep = float.PositiveInfinity;
            float minimumNormal = Mathf.Cos(maximumSlope * Mathf.Deg2Rad);
            foreach (RaycastHit hit in hits)
            {
                if (!IsPounceObstacle(hit.collider) || hit.collider.GetComponentInParent<PreyController>() != null)
                    continue;
                if (hit.normal.y < minimumNormal)
                {
                    if (hit.normal.y > 0.01f && hit.distance < nearestSteep)
                    {
                        steepNormal = hit.normal;
                        nearestSteep = hit.distance;
                    }
                    continue;
                }
                if (hit.distance >= nearest)
                    continue;
                nearest = hit.distance;
                groundNormal = hit.normal;
                isGrounded = true;
            }
            if (isGrounded)
                lastGroundedTime = Time.time;
        }

        public bool IsGrounded => isGrounded;

        public float GetHorizontalSpeed()
        {
            if (rb == null)
                return 0f;
            return new Vector2(rb.linearVelocity.x, rb.linearVelocity.z).magnitude;
        }

        public void SetMovementLocked(bool locked) {
            movementLocked = locked;
            if (locked) {
                if (isFlying)
                    SetFlying(false);
                if (isPouncing)
                    FinishPounce();
                currentInput = Vector2.zero;
                StopHorizontalMovement();
            }
        }

        private void StopHorizontalMovement() {
            if (isGrounded && !isPouncing && !isFlying) {
                rb.linearVelocity = Vector3.zero;
                rb.AddForce(-Physics.gravity, ForceMode.Acceleration);
                return;
            }
            rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
        }

        private void Move(Vector2 input)
        {
            Quaternion viewRotation = GetViewRotation();
            bool aiming = playerHunt != null && playerHunt.IsAiming();
            bool faceView = aiming || (playerCamera != null && playerCamera.IsFirstPerson);
            Vector2 movement = input;
            if (faceView && !IsSprinting())
            {
                movement.x *= sidewaysMultiplier;
                if (movement.y < 0f)
                    movement.y *= backwardsMultiplier;
            }
            Vector3 direction = viewRotation * new Vector3(movement.x, 0f, movement.y);
            Vector3 facing = faceView ? viewRotation * Vector3.forward : direction;
            float alignment = 1f;
            if (facing.sqrMagnitude > 0.0001f)
            {
                float rotationSpeed = aiming ? carefulTurnSpeed : turnSpeed;
                Quaternion rotation = Quaternion.RotateTowards(rb.rotation, Quaternion.LookRotation(facing),
                    rotationSpeed * Time.fixedDeltaTime);
                rb.MoveRotation(rotation);
                // Pri prudkej otocke najprv zabrzdime, az potom vyrazime novym smerom.
                alignment = Mathf.Clamp01((Vector3.Dot(rotation * Vector3.forward, facing.normalized) + 0.2f) / 1.2f);
            }

            float speed = GetMovementSpeed();
            if (!isGrounded)
                speed = Mathf.Max(speed, takeoffSpeed);
            Vector3 desired = direction * speed * alignment;
            if (isGrounded && desired.sqrMagnitude > 0.0001f)
                desired = Vector3.ProjectOnPlane(desired, groundNormal).normalized * desired.magnitude;
            else if (steepNormal.sqrMagnitude > 0.01f)
            {
                Vector3 uphill = Vector3.ProjectOnPlane(Vector3.up, steepNormal);
                uphill.y = 0f;
                uphill.Normalize();
                float climb = Vector3.Dot(desired, uphill);
                if (climb > 0f)
                    desired -= uphill * climb;
            }

            Vector3 current = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
            Vector3 targetVelocity = new Vector3(desired.x, 0f, desired.z);
            bool slowing = targetVelocity.sqrMagnitude < current.sqrMagnitude || Vector3.Dot(current, targetVelocity) < 0f;
            float response = isGrounded ? (slowing ? braking : acceleration) : airAcceleration;
            Vector3 horizontal = Vector3.MoveTowards(current, targetVelocity, response * Time.fixedDeltaTime);
            float vertical = rb.linearVelocity.y;
            Vector3 stick = Vector3.zero;
            if (isGrounded)
            {
                vertical = -(groundNormal.x * horizontal.x + groundNormal.z * horizontal.z) / groundNormal.y;
                bool standing = targetVelocity.sqrMagnitude < 0.0001f && horizontal.sqrMagnitude < 0.0001f;
                if (standing)
                {
                    rb.AddForce(-Physics.gravity, ForceMode.Acceleration);
                }
                else
                {
                    stick = -groundNormal * groundStickSpeed;
                    rb.AddForce(-Vector3.ProjectOnPlane(Physics.gravity, groundNormal), ForceMode.Acceleration);
                }
            }

            // Naklad sa aplikuje v PlayerStats. Pri tlaceni do steny sprint neuctujeme.
            if (IsSprinting() && current.magnitude > walkSpeed * 1.1f && playerStats != null)
                playerStats.TrySpendStamina(GetSprintStaminaCost());
            rb.linearVelocity = new Vector3(horizontal.x, vertical, horizontal.z) + stick;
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
                speed = stealthSpeed;

            return playerStats != null ? speed * playerStats.GetMovementMultiplier() : speed;
        }

        public bool IsSprinting() {
            return !movementLocked && !isPouncing && !IsCrouching() && currentInput.sqrMagnitude > 0.01f
                && isGrounded && (gameInput == null || gameInput.GameplayEnabled)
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
            if (!movementLocked && !isFlying && !isPouncing && (isGrounded || Time.time - lastGroundedTime <= coyoteTime)
                && (gameInput == null || gameInput.GameplayEnabled) && (playerHunt == null || !playerHunt.IsAiming())
                && (playerStats == null || playerStats.TrySpendStamina(jumpStaminaCost))) {
                Vector3 velocity = rb.linearVelocity;
                rb.linearVelocity = new Vector3(velocity.x, Mathf.Max(0f, velocity.y), velocity.z);
                rb.AddForce(Vector3.up * jumpForce, ForceMode.Impulse);
                takeoffSpeed = GetHorizontalSpeed();
                isGrounded = false;
                lastGroundedTime = float.NegativeInfinity;
                ignoreGroundUntil = Time.time + 0.15f;
                return true;
            }
            return false;
        }

        public bool IsMoving() {
            return !movementLocked && !isPouncing && isGrounded && GetHorizontalSpeed() > 0.06f;
        }

        public bool IsMovingBackwards()
        {
            Vector3 velocity = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
            return IsMoving() && Vector3.Dot(transform.forward, velocity) < -0.05f;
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
            plan.Height = pounceHeight * strength;
            plan.Duration = Mathf.Max(0.01f, pounceDuration * Mathf.Sqrt(strength));
            plan.Landing = rb.position + direction;
            plan.GroundPoint = plan.Landing;
            if (range <= 0f || strength <= 0f || rb.isKinematic || isFlying)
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
            // Vyssi ciel nesmie automaticky zvysit vysku nad povolene nabitie.
            plan.IsClear = plan.Landing.y - plan.Start.y <= plan.Height;
            return plan.IsClear;
        }

        public bool TryPounce(PouncePlan plan) {
            if (!isActiveAndEnabled || movementLocked || isFlying || isPouncing || !plan.IsValid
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
            float climb = plan.Landing.y - plan.Start.y;
            // Parabola ma vrchol presne plan.Height nad odrazom aj pri rozdielnej vyske terenu.
            float arc = (plan.Height - climb * 0.5f
                + Mathf.Sqrt(Mathf.Max(0f, plan.Height * (plan.Height - climb)))) * 0.5f;
            position.y += 4f * arc * t * (1f - t);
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
            if (isFlying)
                SetFlying(false);
            if (isPouncing)
                FinishPounce();

            rb.position = position;
            rb.rotation = rotation;
            transform.SetPositionAndRotation(position, rotation);
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            currentInput = Vector2.zero;
            jumpRequestedAt = lastGroundedTime = float.NegativeInfinity;
            ignoreGroundUntil = 0f;
            takeoffSpeed = 0f;
            // Presun nesmie byt vyhodnoteny ako pad.
            fallStartY = position.y;
            wasGrounded = true;
        }

        private void OnDisable() {
            if (isFlying)
                SetFlying(false);
            if (isPouncing)
                FinishPounce();
        }
    }
}
