// ovláda pohyb hráča

using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Animals;
using StayClose.Game.Presentation;

namespace StayClose.Game.Player
{
    [RequireComponent(typeof(Rigidbody), typeof(BoxCollider))]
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
        private float stealthSpeed = 0.4f;
        [SerializeField]
        private float walkSpeed = 1f;
        [SerializeField]
        private float sprintSpeed = 2.7f;
        [SerializeField]
        private float jumpForce = 3.535534f;
        [SerializeField, Min(0f)]
        private float turnSpeed = 300f;
        [SerializeField, Min(1f)] private float sprintTurnSpeed = 160f;
        [Tooltip("Shift with S turns the whole body around this fast and the fox runs back like forward.")]
        [SerializeField, Min(1f)] private float turnAroundSpeed = 720f;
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
        private Vector3? terrainTiltNormal;
        private TerrainCollider groundTerrain;
        private Vector3 groundPoint;
        private float groundSeatSpeed;
        private bool uphillBlocked;
        private readonly RaycastHit[] supportHits = new RaycastHit[16];
        private Transform groundSupport;
        private Matrix4x4 groundSupportMatrix;
        private Vector3 groundVelocity;
        private Vector3 previousGroundVelocity;
        private float lastGroundedTime = float.NegativeInfinity;
        private float jumpRequestedAt = float.NegativeInfinity;
        private float ignoreGroundUntil;
        private float takeoffSpeed;

        [Header("Pounce")]
        [SerializeField, Min(0.01f)] private float pounceDuration = 0.8f;
        [SerializeField, Min(0f)] private float pounceHeight = 1.27421f;
        [SerializeField, Min(0.1f)] private float pounceGroundSearch = 3f;
        [SerializeField, Min(0.001f)] private float pounceSkin = 0.02f;

        [Header("Ground Check")]
        [SerializeField]
        private float groundRayDistance = 1.1f;
        [SerializeField]
        private LayerMask groundMask = ~0;

        [Header("Stamina")]
        [SerializeField, Min(0f)] private float sprintStaminaPerSecond = 8.5f;
        [SerializeField, Min(0f)] private float jumpStaminaCost = 7.5f;

        [Header("Swimming")]
        [SerializeField, Min(0.1f)] private float swimSpeed = 0.8f;
        [Tooltip("Water depth over the paws when the fox stops wading and starts to swim.")]
        [SerializeField, Min(0.05f)] private float swimStartDepth = 0.32f;
        [Tooltip("How deep the fox floats below the surface, measured to its paws.")]
        [SerializeField, Min(0f)] private float swimFloatDepth = 0.3f;
        [SerializeField, Range(0.1f, 1f)] private float wadeSpeedMultiplier = 0.6f;
        [SerializeField, Min(0.1f)] private float swimBuoyancy = 4f;
        private const float SwimExitMargin = 0.08f;
        private const float MaximumSwimVerticalSpeed = 1.5f;
        private const float CrouchBlockingDepth = 0.1f;
        private SwimmingWater water;
        private float waterSurface;
        private float wadingDepth;
        private bool isSwimming;
        private bool gravityBeforeSwim;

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
        private BoxCollider bodyCollider;
        private PlayerHunt playerHunt;
        private PlayerStats playerStats;
        private TallGrassCover grassCover;
        private GameInput gameInput;
        private PlayerCamera playerCamera;
        private Transform movementReference;
        private readonly RaycastHit[] pounceHits = new RaycastHit[32];
        private PouncePlan activePounce;
        private float pounceElapsed;
        private bool pounceEnding;
        private bool pounceReachedLanding;
        // the pounce plays its landing when the front paws touch the ground, the fall check stays quiet
        private bool skipLandingSound;
        private enum PouncePhase { Windup, Flight, Recovery }
        private PouncePhase pouncePhase;
        // In the imported in-place clip all paws are planted through frame 16.
        internal const float PounceClipFrameRate = 24f;
        internal const float PounceTakeoffFrame = 16f;
        internal const float PounceContactFrame = 28f;
        internal const float PounceLastFrame = 38f;
        private bool gravityBeforePounce;
        private CollisionDetectionMode collisionModeBeforePounce;
        private Vector2 currentInput;
        private bool isGrounded;
        private bool isPouncing;
        private bool movementLocked;
        private bool guidedMovement;
        private bool gravityBeforeGuided;
        private bool kinematicBeforeGuided;
        private bool restFrozen;
        private bool kinematicBeforeRest;
        private float guidedSpeed;
        private bool guidedAligning;
        private CollisionDetectionMode collisionModeBeforeGuided;
        internal Collider GuidedSupport { get; private set; }
        internal Vector3 GuidedNormal => groundNormal;
        internal float GuidedLeanAngle { get; set; }
        public bool IsGuidedMovement => guidedMovement;
        internal float PounceAnimationProgress
        {
            get
            {
                float frame = pouncePhase switch
                {
                    PouncePhase.Windup => Mathf.Min(PounceTakeoffFrame, pounceElapsed * PounceClipFrameRate),
                    PouncePhase.Flight => Mathf.Lerp(PounceTakeoffFrame, PounceContactFrame,
                        pounceElapsed / activePounce.Duration),
                    _ => Mathf.Min(PounceLastFrame, PounceContactFrame + pounceElapsed * PounceClipFrameRate)
                };
                return frame / PounceLastFrame;
            }
        }
        internal float JumpAnimationProgress
        {
            get
            {
                float takeoffSpeed = jumpForce / rb.mass;
                float flight = Mathf.InverseLerp(takeoffSpeed, -takeoffSpeed, rb.linearVelocity.y);
                return Mathf.Lerp(PounceTakeoffFrame, PounceContactFrame, flight) / PounceLastFrame;
            }
        }
        // the final ravine jump copies a full pounce
        internal float PounceHeight => pounceHeight;
        internal float PounceDuration => pounceDuration;
        internal bool IsPounceRecovering => isPouncing && pouncePhase == PouncePhase.Recovery;
        private Collider ravineFallSupport;
        internal bool IsRavineFalling => ravineFallSupport != null;
        private float noiseMultiplier = 1f;

        public bool IsMovementLocked => movementLocked;
        public bool IsCreativeMode => creativeMode;
        public bool IsFlying => isFlying;
        public bool IsSwimming => isSwimming;
        public float NoiseMultiplier => noiseMultiplier;
        private bool IsInWater => isSwimming || wadingDepth > CrouchBlockingDepth;
        internal uint TeleportVersion { get; private set; }
        internal bool IsJumping { get; private set; }

        public void SetNoiseMultiplier(float multiplier) {
            noiseMultiplier = Mathf.Max(0f, multiplier);
        }

        private void Awake() {
            rb = GetComponent<Rigidbody>();
            bodyCollider = GetComponent<BoxCollider>();
            // only movement input turns the fox through MoveRotation
            rb.constraints = RigidbodyConstraints.FreezeRotation;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            playerHunt = GetComponent<PlayerHunt>();
            playerStats = GetComponent<PlayerStats>();
            gameInput = FindFirstObjectByType<GameInput>();
            FindMovementReference();
        }

        private void OnEnable() {
            // referencie obnovime aj po prekompilovani pocas hrania
            if (rb == null)
                rb = GetComponent<Rigidbody>();
            if (bodyCollider == null)
                bodyCollider = GetComponent<BoxCollider>();
        }

        private void Start() {
            water = new SwimmingWater(GetComponentsInChildren<Collider>());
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
            if (isSwimming) {
                fallStartY = transform.position.y;
                wasGrounded = false;
                return;
            }

            if (ignoreFlightLandingDamage) {
                fallStartY = transform.position.y;
                if (isGrounded && !wasGrounded && AudioController.Instance != null)
                    AudioController.Instance.PlayLanding(0.4f);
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
                // small steps down a slope are not a landing
                if (fallDistance > 0.5f && !skipLandingSound && AudioController.Instance != null)
                    AudioController.Instance.PlayLanding(Mathf.InverseLerp(0.5f, safeFallDistance, fallDistance));
            }
            else if (!isGrounded && (wasGrounded || transform.position.y > fallStartY)) {
                // pad meriame od najvyssieho bodu vo vzduchu
                fallStartY = transform.position.y;
            }

            if (isGrounded && !isPouncing)
                skipLandingSound = false;
            wasGrounded = isGrounded;
        }

        private bool IsDead() {
            return playerStats != null && !playerStats.IsAlive();
        }

        private void FixedUpdate() {
            // The sequence is the sole writer of the kinematic body until it releases control.
            if (guidedMovement || IsRavineFalling || restFrozen) return;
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
            UpdateSwimming();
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

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal void DebugSetFlying(bool enabled, bool originalCreativeMode) {
            creativeMode = enabled || originalCreativeMode;
            SetFlying(enabled);
        }
#endif

        private void SetFlying(bool flying) {
            if (isFlying == flying)
                return;

            if (isPouncing)
                FinishPounce();
            if (isSwimming)
                StopSwimming();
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
            IsJumping = false;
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

        private void UpdateSwimming()
        {
            bool inWater = water != null && !isPouncing && water.TryGetSurface(rb.position, out waterSurface);
            float depth = inWater ? waterSurface - rb.position.y : 0f;
            wadingDepth = inWater && !isSwimming ? Mathf.Max(0f, depth) : 0f;

            if (!isSwimming && inWater && depth >= swimStartDepth)
                StartSwimming();
            else if (isSwimming && (!inWater || (isGrounded && depth < swimStartDepth - SwimExitMargin)))
                StopSwimming();

            if (!isSwimming)
                return;

            float rise = (waterSurface - swimFloatDepth - rb.position.y) * swimBuoyancy;
            Vector3 velocity = rb.linearVelocity;
            rb.linearVelocity = new Vector3(velocity.x,
                Mathf.Clamp(rise, -MaximumSwimVerticalSpeed, MaximumSwimVerticalSpeed), velocity.z);
        }

        private void StartSwimming()
        {
            isSwimming = true;
            wadingDepth = 0f;
            gravityBeforeSwim = rb.useGravity;
            rb.useGravity = false;
            IsJumping = false;
            jumpRequestedAt = float.NegativeInfinity;
        }

        private void StopSwimming()
        {
            isSwimming = false;
            rb.useGravity = gravityBeforeSwim;
            fallStartY = transform.position.y;
        }

        private void UpdateGroundContact()
        {
            bool previouslyGrounded = isGrounded;
            bool previouslyBlocked = uphillBlocked;
            Transform previousSupport = groundSupport;
            previousGroundVelocity = groundVelocity;
            if (previouslyGrounded)
            {
                Vector3 relativeVelocity = rb.linearVelocity - groundVelocity;
                takeoffSpeed = new Vector2(relativeVelocity.x, relativeVelocity.z).magnitude;
            }

            isGrounded = false;
            uphillBlocked = false;
            groundSeatSpeed = 0f;
            groundNormal = Vector3.up;
            terrainTiltNormal = null;
            groundTerrain = null;
            groundVelocity = Vector3.zero;
            groundSupport = null;
            if ((isPouncing && pouncePhase == PouncePhase.Flight)
                || Time.time < ignoreGroundUntil || (!previouslyGrounded && rb.linearVelocity.y > 1f))
                return;

            Quaternion rotation = rb.rotation;
            GetWorldBox(rb.position, rotation, out Vector3 center, out Vector3 halfExtents);
            const float lift = 0.05f;
            const float skin = 0.02f;
            Vector3 probeExtents = InsetBox(halfExtents, skin);
            int count = Physics.BoxCastNonAlloc(center + Vector3.up * lift, probeExtents, Vector3.down,
                supportHits, rotation, groundProbeDistance + lift, groundMask, QueryTriggerInteraction.Ignore);
            RaycastHit[] hits = supportHits;
            if (count == hits.Length)
            {
                hits = Physics.BoxCastAll(center + Vector3.up * lift, probeExtents, Vector3.down,
                    rotation, groundProbeDistance + lift, groundMask, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }
            RaycastHit support = default;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.distance <= 0f || hit.normal.y < 0.25f || !CanUseGround(hit.collider))
                    continue;
                if (!support.collider || hit.distance < support.distance)
                    support = hit;
            }
            if (!support.collider)
                return;

            float inset = BoxRadius(halfExtents - probeExtents, rotation, support.normal);
            float gap = support.distance - lift - inset / support.normal.y;
            float slope = Vector3.Angle(Vector3.up, support.normal);
            float limit = previouslyBlocked ? Mathf.Max(0f, maximumSlope - 3f) : maximumSlope;
            groundNormal = support.normal;
            groundPoint = support.point;
            uphillBlocked = slope > limit;
            // only let steep ground support the body near physical contact
            if (uphillBlocked && gap > 0.025f)
                return;

            bool landing = IsJumping;
            if (landing && gap > Mathf.Max(0.015f, -rb.linearVelocity.y * Time.fixedDeltaTime))
                return;

            isGrounded = true;
            IsJumping = false;
            lastGroundedTime = Time.time;
            float seatLimit = landing ? float.PositiveInfinity : groundStickSpeed;
            groundSeatSpeed = gap > 0.003f ? Mathf.Min(seatLimit, gap / Time.fixedDeltaTime) : 0f;
            UpdateGroundVelocity(support, previousSupport);
            if (support.collider is TerrainCollider terrain)
            {
                groundTerrain = terrain;
                terrainTiltNormal = SampleTerrainNormal(terrain);
            }
        }

        private Vector3 SampleTerrainNormal(TerrainCollider terrain)
        {
            const float halfWidth = 0.08f;
            const float halfLength = 0.17f;
            Vector3 right = rb.rotation * Vector3.right;
            Vector3 forward = rb.rotation * Vector3.forward;
            Vector3 center = rb.position;
            float frontLeft = TerrainHeight(terrain, center - right * halfWidth + forward * halfLength);
            float frontRight = TerrainHeight(terrain, center + right * halfWidth + forward * halfLength);
            float backLeft = TerrainHeight(terrain, center - right * halfWidth - forward * halfLength);
            float backRight = TerrainHeight(terrain, center + right * halfWidth - forward * halfLength);
            float sideRise = (frontRight - frontLeft + backRight - backLeft) / (4f * halfWidth);
            float forwardRise = (frontLeft - backLeft + frontRight - backRight) / (4f * halfLength);
            return (Vector3.up - right * sideRise - forward * forwardRise).normalized;
        }

        private float TerrainHeight(TerrainCollider terrain, Vector3 point)
        {
            float height = GetGroundHeight(point);
            point.y = height + 0.12f;
            return terrain.Raycast(new Ray(point, Vector3.down), out RaycastHit hit, 0.24f) ? hit.point.y : height;
        }

        private void UpdateGroundVelocity(RaycastHit hit, Transform previousSupport)
        {
            Rigidbody surfaceBody = hit.rigidbody;
            groundSupport = surfaceBody ? surfaceBody.transform : hit.collider.transform;
            Matrix4x4 matrix = surfaceBody
                ? Matrix4x4.TRS(surfaceBody.position, surfaceBody.rotation, groundSupport.lossyScale)
                : groundSupport.localToWorldMatrix;
            // use the ground under the body so the capsule's front/back hit does not change its carry speed
            bool dynamic = surfaceBody && !surfaceBody.isKinematic;
            if (dynamic || (previousSupport == groundSupport && matrix != groundSupportMatrix))
            {
                Vector3 point = rb.position;
                point.y -= Vector3.Dot(point - hit.point, groundNormal) / groundNormal.y;
                if (dynamic)
                    groundVelocity = surfaceBody.GetPointVelocity(point);
                else
                {
                    Vector3 localPoint = matrix.inverse.MultiplyPoint3x4(point);
                    Vector3 previousPoint = groundSupportMatrix.MultiplyPoint3x4(localPoint);
                    groundVelocity = (point - previousPoint) / Time.fixedDeltaTime;
                }
            }
            if (previousSupport != groundSupport)
                previousGroundVelocity = Vector3.zero;
            groundSupportMatrix = matrix;
        }

        public bool IsGrounded => isGrounded;
        internal Vector3? TerrainTiltNormal => isGrounded ? terrainTiltNormal : null;
        internal TerrainCollider GroundTerrain => isGrounded ? groundTerrain : null;
        internal float MaximumSlope => maximumSlope;
        internal float GetGroundHeight(Vector3 point) =>
            point.y - Vector3.Dot(point - groundPoint, groundNormal) / groundNormal.y;
        private Vector3 GetGroundRelativeVelocity() => isGrounded
            ? Vector3.ProjectOnPlane(rb.linearVelocity - groundVelocity, groundNormal)
            : Vector3.zero;

        public float GetHorizontalSpeed()
        {
            if (guidedMovement) return guidedSpeed;
            if (rb == null)
                return 0f;
            return new Vector2(rb.linearVelocity.x, rb.linearVelocity.z).magnitude;
        }

        // spiaca matka sa nehýbe, inak by ju fyzika po štarte dosadila o pár milimetrov
        internal void SetRestFrozen(bool frozen) {
            if (restFrozen == frozen || (frozen && guidedMovement)) return;
            restFrozen = frozen;
            if (frozen) {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                kinematicBeforeRest = rb.isKinematic;
                rb.isKinematic = true;
            }
            else
                rb.isKinematic = kinematicBeforeRest;
        }

        public void SetMovementLocked(bool locked) {
            if (locked) turnStepSpeed = TurnAngle = TurnVelocity = 0f;
            movementLocked = locked;
            if (locked) {
                if (isFlying)
                    SetFlying(false);
                if (isPouncing)
                    FinishPounce();
                currentInput = Vector2.zero;
                if (!guidedMovement && !restFrozen) StopHorizontalMovement();
            }
        }

        public bool BeginGuidedMovement(Collider support)
        {
            if (isSwimming) StopSwimming();
            wadingDepth = 0f;
            if (guidedMovement || movementLocked || IsDead() || IsFlying || isPouncing || rb.isKinematic)
                return false;
            SetMovementLocked(true);
            gravityBeforeGuided = rb.useGravity;
            kinematicBeforeGuided = rb.isKinematic;
            collisionModeBeforeGuided = rb.collisionDetectionMode;
            rb.linearVelocity = rb.angularVelocity = Vector3.zero;
            rb.useGravity = false;
            rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
            rb.isKinematic = true;
            guidedMovement = true;
            GuidedSupport = support;
            GuidedLeanAngle = 0f;
            guidedAligning = true;
            isGrounded = true;
            IsJumping = false;
            groundTerrain = null;
            terrainTiltNormal = null;
            groundVelocity = previousGroundVelocity = Vector3.zero;
            jumpRequestedAt = lastGroundedTime = float.NegativeInfinity;
            return true;
        }

        internal float GuidedFootOffset =>
            (bodyCollider.center.y - bodyCollider.size.y * 0.5f) * transform.lossyScale.y;

        internal void MoveGuided(Vector3 position, Quaternion rotation, RaycastHit support, float speed, bool aligning)
        {
            if (!guidedMovement) return;
            groundPoint = support.point;
            groundNormal = support.normal;
            MoveGuided(position, rotation, speed, aligning);
        }

        internal void MoveGuided(Vector3 position, Quaternion rotation, float speed, bool aligning)
        {
            if (!guidedMovement) return;
            guidedSpeed = Mathf.Max(0f, speed);
            guidedAligning = aligning;
            rb.MovePosition(position);
            rb.MoveRotation(rotation);
        }

        public void EndGuidedMovement()
        {
            if (!guidedMovement) return;
            guidedMovement = false;
            guidedSpeed = 0f;
            GuidedSupport = null;
            GuidedLeanAngle = 0f;
            rb.isKinematic = kinematicBeforeGuided;
            rb.useGravity = gravityBeforeGuided;
            rb.collisionDetectionMode = collisionModeBeforeGuided;
            // Reset ground and fall history before normal physics resumes.
            Teleport(rb.position, rb.rotation);
            SetMovementLocked(false);
        }

        internal void BeginRavineFall(Collider support, Vector3 velocity)
        {
            EndGuidedMovement();
            SetMovementLocked(true);
            ravineFallSupport = support;
            Physics.IgnoreCollision(bodyCollider, support, true);
            rb.linearVelocity = velocity;
        }

        internal bool HasLandedOnRavineBank()
        {
            const float maxBankDrop = 1.25f;
            UpdateGroundContact();
            return GroundTerrain != null && !uphillBlocked && fallStartY - groundPoint.y <= maxBankDrop;
        }

        internal void EndRavineFall()
        {
            if (!IsRavineFalling) return;
            Physics.IgnoreCollision(bodyCollider, ravineFallSupport, false);
            ravineFallSupport = null;
            GuidedLeanAngle = 0f;
            SetMovementLocked(false);
        }

        private void StopHorizontalMovement() {
            turnStepSpeed = TurnAngle = TurnVelocity = 0f;
            if (isGrounded && !isPouncing && !isFlying && !isSwimming) {
                rb.linearVelocity = groundVelocity - Vector3.up * groundSeatSpeed;
                rb.AddForce(-Vector3.ProjectOnPlane(Physics.gravity, groundNormal), ForceMode.Acceleration);
                return;
            }
            rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
        }

        internal float TurnAngle { get; private set; }
        internal float TurnVelocity { get; private set; }
        private float turnStepSpeed;

        private Quaternion TurnTowards(Vector3 direction, float rate)
        {
            TurnAngle = Vector3.SignedAngle(rb.rotation * Vector3.forward, direction, Vector3.up);
            Quaternion rotation = Quaternion.RotateTowards(rb.rotation, Quaternion.LookRotation(direction), rate * Time.fixedDeltaTime);
            TurnVelocity = Mathf.DeltaAngle(rb.rotation.eulerAngles.y, rotation.eulerAngles.y) / Time.fixedDeltaTime;
            rb.MoveRotation(rotation);
            return rotation;
        }

        private void Move(Vector2 input)
        {
            Quaternion viewRotation = GetViewRotation();
            bool aiming = playerHunt != null && playerHunt.IsAiming();
            bool faceView = aiming || (playerCamera != null && playerCamera.IsFirstPerson);
            bool backingUp = IsBackingUp(input);
            bool sprinting = IsSprinting();
            Vector2 movement = GetDirectionalInput(input, faceView, sprinting);
            Vector3 direction = viewRotation * new Vector3(movement.x, 0f, movement.y);
            Vector3 facing = faceView ? viewRotation * Vector3.forward : backingUp ? -direction : direction;
            float alignment = 1f;
            turnStepSpeed = TurnAngle = TurnVelocity = 0f;
            bool steeringJump = IsJumping && !faceView && facing.sqrMagnitude > 0.0001f;
            if ((!IsJumping || steeringJump) && facing.sqrMagnitude > 0.0001f)
            {
                float turnRate = aiming ? carefulTurnSpeed : sprinting ? sprintTurnSpeed : turnSpeed;
                // running back with Shift and S turns around quickly instead of the slow sprint turn
                if (!faceView && GameInput.IsSprintHeld() && Vector3.Angle(rb.rotation * Vector3.forward, facing) > 100f)
                    turnRate = Mathf.Max(turnRate, turnAroundSpeed);
                Quaternion rotation = TurnTowards(facing, backingUp && !faceView ? turnRate * 0.75f : turnRate);
                alignment = Mathf.Clamp01(Vector3.Dot(rotation * Vector3.forward, facing.normalized));
                if (steeringJump)
                {
                    direction = rotation * (backingUp ? Vector3.back : Vector3.forward) * movement.magnitude;
                    alignment = 1f;
                }
                else if (!faceView && isGrounded && !isSwimming)
                {
                    // Travel in the body's direction, braking before a tight turn.
                    direction = rotation * (backingUp ? Vector3.back : Vector3.forward) * movement.magnitude;
                    if (!backingUp && Mathf.Abs(TurnAngle) > 20f && new Vector2(rb.linearVelocity.x, rb.linearVelocity.z).magnitude < 0.2f)
                        turnStepSpeed = 0.4f;
                }
            }

            bool onGround = isGrounded && !isSwimming;
            float speed = movementLocked ? 0f : GetMovementSpeed(sprinting);
            if (!isGrounded && !isSwimming)
                speed = Mathf.Max(speed, takeoffSpeed);
            Vector3 desired = direction * speed * alignment;
            if (onGround && desired.sqrMagnitude > 0.0001f)
                desired = Vector3.ProjectOnPlane(desired, groundNormal).normalized * desired.magnitude;

            Vector3 relativeVelocity = rb.linearVelocity - (onGround ? previousGroundVelocity : Vector3.zero);
            Vector3 current = new Vector3(relativeVelocity.x, 0f, relativeVelocity.z);
            Vector3 targetVelocity = new Vector3(desired.x, 0f, desired.z);
            bool slowing = targetVelocity.sqrMagnitude < current.sqrMagnitude || Vector3.Dot(current, targetVelocity) < 0f;
            float groundResponse = slowing ? braking : acceleration;
            float response = onGround || isSwimming || steeringJump ? groundResponse : airAcceleration;
            Vector3 horizontal = Vector3.MoveTowards(current, targetVelocity, response * Time.fixedDeltaTime);
            if (uphillBlocked)
            {
                Vector3 uphill = new Vector3(-groundNormal.x, 0f, -groundNormal.z).normalized;
                horizontal -= uphill * Mathf.Max(0f, Vector3.Dot(horizontal, uphill));
            }
            float vertical = rb.linearVelocity.y;
            if (onGround)
            {
                vertical = -(groundNormal.x * horizontal.x + groundNormal.z * horizontal.z) / groundNormal.y;
                // close probe gaps vertically so mismatched contacts cannot push the fox uphill
                vertical -= groundSeatSpeed;
                rb.AddForce(-Vector3.ProjectOnPlane(Physics.gravity, groundNormal), ForceMode.Acceleration);
            }

            // playerStats handles sprint costs, which are skipped while pushing against a wall
            if (sprinting && current.magnitude > walkSpeed * 1.1f && playerStats != null)
                playerStats.TrySpendStamina(GetSprintStaminaCost());
            rb.linearVelocity = new Vector3(horizontal.x, vertical, horizontal.z)
                + (onGround ? groundVelocity : Vector3.zero);
        }

        private void FindMovementReference() {
            Camera mainCamera = Camera.main;
            if (mainCamera == null)
                return;

            movementReference = mainCamera.transform;
            playerCamera = mainCamera.GetComponent<PlayerCamera>();
        }

        private Vector2 GetDirectionalInput(Vector2 input, bool faceView, bool sprinting)
        {
            if (!sprinting && IsBackingUp(input))
                return input * backwardsMultiplier;

            if (!sprinting && faceView)
            {
                input.x *= sidewaysMultiplier;
                if (input.y < 0f)
                    input.y *= backwardsMultiplier;
            }
            return input;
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

            return GetMovementSpeed(IsSprinting());
        }

        internal float StealthSpeed => stealthSpeed;

        private float GetMovementSpeed(bool sprinting)
        {
            float speed = IsCrouching() ? stealthSpeed : walkSpeed;
            if (isSwimming)
                speed = sprinting ? sprintSpeed : swimSpeed;
            else if (playerHunt != null && playerHunt.IsAiming())
                speed = walkSpeed * pounceMoveMultiplier;
            else if (sprinting)
                speed = sprintSpeed;

            if (wadingDepth > 0f)
                speed *= Mathf.Lerp(1f, wadeSpeedMultiplier, wadingDepth / swimStartDepth);

            return playerStats != null ? speed * playerStats.GetMovementMultiplier() : speed;
        }

        public bool IsSprinting() {
            return (isGrounded || isSwimming) && WantsSprint();
        }

        private bool HasLocomotionInput => !movementLocked && !isPouncing && !isFlying && !IsDead()
            && currentInput.sqrMagnitude > 0.01f && (gameInput == null || gameInput.GameplayEnabled);

        // S alone backs up slowly, with Shift the fox turns around and runs instead
        private bool IsBackingUp(Vector2 input) => (isGrounded || IsJumping) && !isSwimming && input.y < -0.01f
            && !WantsRunBack();

        private bool WantsRunBack() => GameInput.IsSprintHeld() && !IsCrouching()
            && (playerHunt == null || !playerHunt.IsAiming()) && (playerCamera == null || !playerCamera.IsFirstPerson);

        private bool WantsSprint() => HasLocomotionInput && !IsCrouching() && !IsBackingUp(currentInput)
                && (playerHunt == null || !playerHunt.IsAiming()) && GameInput.IsSprintHeld()
                && (playerStats == null || playerStats.CanSpendStamina(GetSprintStaminaCost()));

        internal float GetLocomotionInput(out bool sprinting)
        {
            if (!guidedMovement && !movementLocked && turnStepSpeed > 0f)
            {
                sprinting = false;
                return Mathf.Max(turnStepSpeed, new Vector2(rb.linearVelocity.x, rb.linearVelocity.z).magnitude);
            }
            if (guidedMovement)
            {
                float speed = Time.timeScale > 0f && (guidedAligning
                    || (gameInput != null && gameInput.TraversalEnabled && GameInput.IsTraversalForwardHeld())) ? guidedSpeed : 0f;
                sprinting = false;
                return speed;
            }
            sprinting = WantsSprint();
            if (!HasLocomotionInput)
                return 0f;

            bool faceView = (playerHunt != null && playerHunt.IsAiming())
                || (playerCamera != null && playerCamera.IsFirstPerson);
            Vector2 input = GetDirectionalInput(currentInput, faceView, sprinting);
            float pace = GetMovementSpeed(sprinting) * Mathf.Clamp01(input.magnitude);
            bool backingUp = IsBackingUp(currentInput) || (faceView && input.y < -0.01f);
            return backingUp && !sprinting ? -pace : pace;
        }

        private float GetSprintStaminaCost() {
            return sprintStaminaPerSecond * Time.fixedDeltaTime;
        }

        public bool IsCrouching() {
            return !movementLocked && !IsInWater && GameInput.IsCrouchHeld();
        }

        // vysoká tráva predĺži čas, kým AI líšku odhalí
        internal float GetCoverDetectionMultiplier() {
            if (grassCover == null) TryGetComponent(out grassCover);
            return grassCover != null && isGrounded ? grassCover.DetectionTimeMultiplier : 1f;
        }

        // skrčená líška vo vysokej tráve, ktorú AI ešte nezačala podozrievať, je neviditeľná
        internal bool IsHiddenInGrass() {
            if (grassCover == null) TryGetComponent(out grassCover);
            return grassCover != null && isGrounded && IsCrouching() && grassCover.IsInGrass;
        }

        public bool TryJump() {
            if (!movementLocked && !isFlying && !isPouncing && !isSwimming && (isGrounded || Time.time - lastGroundedTime <= coyoteTime)
                && (gameInput == null || gameInput.GameplayEnabled) && (playerHunt == null || !playerHunt.IsAiming())
                && (playerStats == null || playerStats.TrySpendStamina(jumpStaminaCost))) {
                Vector3 velocity = rb.linearVelocity;
                rb.linearVelocity = new Vector3(velocity.x, Mathf.Max(0f, velocity.y), velocity.z);
                rb.AddForce(Vector3.up * jumpForce, ForceMode.Impulse);
                Vector3 relativeVelocity = velocity - groundVelocity;
                takeoffSpeed = new Vector2(relativeVelocity.x, relativeVelocity.z).magnitude;
                isGrounded = false;
                IsJumping = true;
                uphillBlocked = false;
                groundSupport = null;
                groundVelocity = Vector3.zero;
                lastGroundedTime = float.NegativeInfinity;
                ignoreGroundUntil = Time.time + 0.15f;
                return true;
            }
            return false;
        }

        public bool IsMoving() {
            if (guidedMovement) return guidedSpeed > 0.001f && Time.timeScale > 0f;
            return !movementLocked && !isPouncing && GetGroundRelativeVelocity().sqrMagnitude > 0.06f * 0.06f;
        }

        internal FootstepDetection GetFootstepDetection(Vector3 listener, float outerRange, float closeRange)
        {
            if (!isActiveAndEnabled || !isGrounded || !HasLocomotionInput || IsCrouching() || !IsMoving())
                return FootstepDetection.None;

            float noise = Mathf.Clamp01(NoiseMultiplier);
            if (noise <= 0f)
                return FootstepDetection.None;

            bool sprinting = IsSprinting();
            float distanceSquared = (transform.position - listener).sqrMagnitude;
            float close = closeRange * noise;
            if (close > 0f && distanceSquared <= close * close)
                return sprinting ? FootstepDetection.Immediate : FootstepDetection.Delayed;

            float middle = Mathf.Lerp(closeRange, outerRange, 0.5f) * noise;
            return sprinting && middle > 0f && distanceSquared <= middle * middle
                ? FootstepDetection.Delayed
                : FootstepDetection.None;
        }

        public bool IsMovingBackwards()
        {
            return IsMoving() && Vector3.Dot(transform.forward, GetGroundRelativeVelocity()) < -0.05f;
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

        // the landing circle, prey selection and takeoff share this calculation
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
            float probeHeight = Mathf.Max(pounceHeight, plan.Height) + groundRayDistance;
            // allow jumping without ground under the target and resume gravity afterward
            plan.IsClear = true;
            if (!FindPounceGround(plan.Landing, probeHeight, pounceGroundSearch, out RaycastHit ground))
                return true;

            plan.HasGround = true;
            plan.GroundPoint = ground.point;
            plan.GroundNormal = ground.normal;
            // position the entire box above the landing plane, including its lowest corner
            GetWorldBox(plan.Landing, plan.Rotation, out Vector3 center, out Vector3 halfExtents);
            float clearance = Vector3.Dot(center - ground.point, ground.normal)
                - BoxRadius(halfExtents, plan.Rotation, ground.normal);
            plan.Landing.y += (pounceSkin - clearance) / ground.normal.y;
            // vyssi ciel nesmie automaticky zvysit vysku nad povolene nabitie
            plan.IsClear = plan.Landing.y - plan.Start.y <= plan.Height;
            return plan.IsClear;
        }

        public bool TryPounce(PouncePlan plan) {
            if (!isActiveAndEnabled || movementLocked || isFlying || isPouncing || isSwimming || !plan.IsValid
                || (rb.position - plan.Start).sqrMagnitude > 0.0001f)
                return false;

            activePounce = plan;
            pounceElapsed = 0f;
            pounceEnding = false;
            pounceReachedLanding = false;
            pouncePhase = PouncePhase.Windup;
            gravityBeforePounce = rb.useGravity;
            collisionModeBeforePounce = rb.collisionDetectionMode;
            rb.useGravity = false;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            IsJumping = false;
            isPouncing = true;
            return true;
        }

        public bool TryGetPounceGround(Vector3 point, out RaycastHit ground) {
            return FindPounceGround(point, 0.75f, 1.5f, out ground);
        }

        private bool FindPounceGround(Vector3 point, float probeHeight, float drop, out RaycastHit ground) {
            // tela zvierat nesmu byt povazovane za podlahu pod kruhom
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
                if (!CanCollideWith(hit.collider) || hit.normal.y < 0.5f || hit.distance >= nearest)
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

        internal static Vector3 GetPouncePosition(PouncePlan plan, float t) {
            t = Mathf.Clamp01(t);
            Vector3 position = Vector3.Lerp(plan.Start, plan.Landing, t);
            float climb = plan.Landing.y - plan.Start.y;
            // the arc peaks exactly plan.Height above takeoff even when the landing height differs
            float arc = (plan.Height - climb * 0.5f
                + Mathf.Sqrt(Mathf.Max(0f, plan.Height * (plan.Height - climb)))) * 0.5f;
            position.y += 4f * arc * t * (1f - t);
            return position;
        }

        private void UpdatePounce(float deltaTime) {
            if (pouncePhase == PouncePhase.Windup) {
                rb.linearVelocity = Vector3.zero;
                rb.MoveRotation(activePounce.Rotation);
                pounceElapsed += deltaTime;
                if (pounceElapsed >= PounceTakeoffFrame / PounceClipFrameRate) {
                    pounceElapsed = 0f;
                    pouncePhase = PouncePhase.Flight;
                }
                return;
            }

            if (pouncePhase == PouncePhase.Recovery) {
                rb.linearVelocity = Vector3.zero;
                pounceElapsed += deltaTime;
                if (pounceElapsed >= (PounceLastFrame - PounceContactFrame) / PounceClipFrameRate)
                    FinishPounce();
                return;
            }

            if (pounceEnding) {
                rb.linearVelocity = Vector3.zero;
                if (pounceReachedLanding && activePounce.HasGround) {
                    pounceElapsed = 0f;
                    pouncePhase = PouncePhase.Recovery;
                    // the recovery starts on the contact frame of the animation
                    if (AudioController.Instance != null)
                        AudioController.Instance.PlayLanding(0.4f);
                    skipLandingSound = true;
                }
                else {
                    FinishPounce();
                }
                return;
            }

            pounceElapsed += deltaTime;
            float t = Mathf.Clamp01(pounceElapsed / activePounce.Duration);
            Vector3 nextPosition = GetPouncePosition(activePounce, t);
            Vector3 step = nextPosition - rb.position;
            float distance = step.magnitude;
            float clearDistance = FindPounceClearDistance(rb.position, activePounce.Rotation, step, distance);

            // rychlost riesi fyzika. Nikdy nepresuvame Rigidbody cez prekazku
            rb.linearVelocity = distance > 0.0001f
                ? step / distance * clearDistance / deltaTime : Vector3.zero;
            rb.MoveRotation(activePounce.Rotation);
            pounceReachedLanding = t >= 1f && clearDistance >= distance;
            pounceEnding = pounceReachedLanding || clearDistance < distance;
        }

        private float FindPounceClearDistance(Vector3 position, Quaternion rotation, Vector3 step,
            float distance) {
            if (distance <= 0.0001f)
                return distance;

            GetWorldBox(position, rotation, out Vector3 center, out Vector3 halfExtents);
            Vector3 direction = step / distance;
            // inset the box so the pounce sweep does not catch on the ground at takeoff
            int count = Physics.BoxCastNonAlloc(center, InsetBox(halfExtents, pounceSkin), direction,
                pounceHits, rotation, distance + pounceSkin, ~0, QueryTriggerInteraction.Ignore);
            if (count == pounceHits.Length)
                return 0f;

            float clearDistance = distance;
            for (int i = 0; i < count; i++) {
                RaycastHit hit = pounceHits[i];
                if (!CanCollideWith(hit.collider) || Vector3.Dot(direction, hit.normal) >= 0f)
                    continue;
                clearDistance = Mathf.Min(clearDistance, Mathf.Max(0f, hit.distance - pounceSkin));
            }
            return clearDistance;
        }

        private bool CanCollideWith(Collider other) {
            return other != null && other.attachedRigidbody != rb && !other.transform.IsChildOf(transform)
                && !Physics.GetIgnoreLayerCollision(gameObject.layer, other.gameObject.layer)
                && (other.excludeLayers.value & (1 << gameObject.layer)) == 0
                && !Physics.GetIgnoreCollision(bodyCollider, other);
        }

        private bool CanUseGround(Collider other) => CanCollideWith(other)
            && other.GetComponentInParent<PreyController>() == null;

        private void GetWorldBox(Vector3 position, Quaternion rotation,
            out Vector3 center, out Vector3 halfExtents) {
            Vector3 scale = transform.lossyScale;
            center = position + rotation * Vector3.Scale(bodyCollider.center, scale);
            Vector3 absScale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
            halfExtents = Vector3.Scale(bodyCollider.size * 0.5f, absScale);
        }

        private static Vector3 InsetBox(Vector3 halfExtents, float skin) => new Vector3(
            Mathf.Max(0.001f, halfExtents.x - skin),
            Mathf.Max(0.001f, halfExtents.y - skin),
            Mathf.Max(0.001f, halfExtents.z - skin));

        private static float BoxRadius(Vector3 halfExtents, Quaternion rotation, Vector3 direction)
        {
            Vector3 local = Quaternion.Inverse(rotation) * direction;
            return halfExtents.x * Mathf.Abs(local.x) + halfExtents.y * Mathf.Abs(local.y)
                + halfExtents.z * Mathf.Abs(local.z);
        }

        private void FinishPounce() {
            isPouncing = false;
            pounceEnding = false;
            rb.linearVelocity = Vector3.zero;
            rb.useGravity = gravityBeforePounce;
            rb.collisionDetectionMode = collisionModeBeforePounce;
        }

        public void Teleport(Vector3 position, Quaternion rotation) {
            turnStepSpeed = TurnAngle = TurnVelocity = 0f;
            if (isFlying)
                SetFlying(false);
            if (isPouncing)
                FinishPounce();
            if (isSwimming)
                StopSwimming();
            wadingDepth = 0f;

            rb.position = position;
            rb.rotation = rotation;
            transform.SetPositionAndRotation(position, rotation);
            if (!rb.isKinematic) {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            currentInput = Vector2.zero;
            TeleportVersion++;
            isGrounded = false;
            IsJumping = false;
            uphillBlocked = false;
            groundSupport = null;
            groundVelocity = previousGroundVelocity = Vector3.zero;
            jumpRequestedAt = lastGroundedTime = float.NegativeInfinity;
            ignoreGroundUntil = 0f;
            takeoffSpeed = 0f;
            // presun nesmie byt vyhodnoteny ako pad
            fallStartY = position.y;
            wasGrounded = true;
        }

        private void OnDisable() {
            IsJumping = false;
            if (isFlying)
                SetFlying(false);
            if (isPouncing)
                FinishPounce();
            if (isSwimming)
                StopSwimming();
        }
    }
}
