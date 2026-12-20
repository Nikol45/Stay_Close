using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Serialization;
using StayClose.Game.Animals;
using StayClose.Game.Core;
using StayClose.Game.Den;
using StayClose.Game.Hunter;
using StayClose.Game.Interaction;
using StayClose.Game.Inventory;
using StayClose.Game.Player;
using StayClose.Game.Presentation;
using StayClose.Game.Save;
using StayClose.Game.World;

namespace StayClose.Game.Cub
{
    [DisallowMultipleComponent, RequireComponent(typeof(CubStats))]
    public class CubController : MonoBehaviour
    {
        [Tooltip("Pred tymto dnom je mlada novorodenec a prijima iba mlieko. Od neho je starsie a je pevnu potravu.")]
        [SerializeField, Min(1)] private int olderFromWeek = 2;
        [Tooltip("Od tohto dna mlada chodi s matkou aj na vypravy.")]
        [SerializeField, Min(1)] private int companionFromWeek = 3;

        [Header("Following")]
        [FormerlySerializedAs("followCallRange")]
        [SerializeField, Min(0f)] private float denCallRange = 8f;
        [FormerlySerializedAs("hiddenCallRange")]
        [SerializeField, Min(0f)] private float outsideCallRange = 30f;
        [SerializeField, HideInInspector, Min(0.5f)] private float followStartDistance = 1.8f;
        [SerializeField, HideInInspector, Min(0.5f)] private float followStopDistance = 1.2f;
        [SerializeField, HideInInspector, Min(0f)] private float followRunDistance = 5f;
        [SerializeField, Min(0.1f)] private float followRunSpeed = 3.2f;
        [SerializeField, Min(0.1f)] private float sneakSpeed = 0.6f;
        [SerializeField, HideInInspector, Range(0.1f, 1f)] private float weakSpeedMultiplier = 0.6f;

        [Header("Stuck Recovery")]
        [SerializeField, HideInInspector, Min(0.5f)] private float safePointSpacing = 2f;
        [SerializeField, HideInInspector, Min(1)] private int safePointCount = 10;
        [SerializeField, HideInInspector, Min(0.1f)] private float stuckRecoveryTime = 2f;

        [Header("Drinking")]
        [SerializeField, HideInInspector, Min(0f)] private float drinkDuration = 2f;
        [SerializeField, HideInInspector, Min(1f)] private float waterSearchRadius = 15f;

        [Header("Obstacles")]
        [SerializeField, HideInInspector, Range(0.2f, 1.5f)] private float maxJumpHeight = 0.9f;
        [SerializeField, HideInInspector, Min(0.8f)] private float maxJumpDistance = 2f;

        [Header("Chicken Theft")]
        [Tooltip("Pounce length and height at a chicken in the open yard.")]
        [SerializeField, HideInInspector, Min(0.5f)] private float pounceDistance = 1.6f;
        [SerializeField, HideInInspector, Min(0.05f)] private float pounceHeight = 0.45f;
        [Tooltip("Under the net over the yard the pounce stays short and low.")]
        [SerializeField, HideInInspector, Min(0.5f)] private float netPounceDistance = 1f;
        [SerializeField, HideInInspector, Min(0.05f)] private float netPounceHeight = 0.18f;
        [SerializeField, Range(0f, 1f)] private float pounceSuccessChance = 0.5f;

        // Keep growth ratios here so an older scene override cannot change the cub's size.
        private static readonly float[] WeekHeightPercent = { 45f, 60f, 70f, 80f };

        [Header("Swimming")]
        [Tooltip("How deep the cub's paws sink below the water surface while swimming.")]
        [SerializeField, HideInInspector, Min(0f)] private float swimDepth = 0.2f;

        [Header("Head Tilt")]
        [SerializeField] private Transform gazeHead;
        [SerializeField, HideInInspector, Min(0f)] private float headTiltRange = 2f;
        [SerializeField, HideInInspector, Range(0f, 180f)] private float headTiltFieldOfView = 90f;
        [SerializeField, HideInInspector, Min(0f)] private float headTiltLookTime = 2f;
        [SerializeField, HideInInspector, Min(0f)] private float headTiltCooldown = 60f;

        private CubStats stats;
        private WeekProgression weekProgression;
        private Animator animator;
        private PlayerStats mother;
        private PlayerController motherMovement;
        private Transform motherModel;
        private GameInput input;
        private readonly RaycastHit[] sightHits = new RaycastHit[12];
        private readonly RaycastHit[] movementHits = new RaycastHit[16];
        private float gazeTime;
        private float nextHeadTiltAt;
        private bool headTiltPlaying;
        private bool sitAfterWake;
        private bool hasHeadTilt;
        private Rigidbody body;
        private CapsuleCollider bodyCollider;
        private DenController den;
        private Vector3 homePosition;
        private Quaternion homeRotation;
        private readonly List<Vector3> returnWaypoints = new(3);
        private Transform returnIgnoredActor;
        private bool waitingToStand;
        private bool hurryingHome;
        private bool guidedMovement;
        private bool wasKinematic;
        private RigidbodyConstraints originalConstraints;
        private readonly List<Vector3> safePoints = new();
        private float stuckTime;
        private float drinkingUntil;
        // the drinking pose starts a little after the cub reaches the water
        private float drinkAnimationAt;
        private float growthScale = 1f;
        private readonly List<Vector3> waterRoute = new();
        private readonly List<Vector3> homeRoute = new();
        private readonly List<Vector3> hideRoute = new();
        private NavMeshPath routePath;
        private WaterSource targetWater;
        private float nearestToWater;
        private float waterStuckTime;
        private Action<bool> hiddenCallback;
        private CubCare care;
        private float trappedUntil;
        private const float JoinDistance = 1.2f;
        private int passThroughLayers;
        private Collider motherCollider;
        private readonly List<Vector3> followRoute = new();
        private float nextFollowPlan;
        private bool canWalkToMother;
        private int detourSide = 1;
        private bool leaping;
        private Action afterLeap;
        private Vector3 leapStart;
        private Vector3 leapEnd;
        private float leapHeight;
        private float leapTime;
        private float leapDuration;
        private Quaternion visualTilt = Quaternion.identity;
        private bool followAfterDrinking;
        private Quaternion drinkingFacing;
        private enum SlipPhase { None, Crouching, ShakingHead }
        private SlipPhase slipPhase;
        private float slipPhaseTime;
        private float slipCrouchDuration;
        private bool isLyingLow;
        private Quaternion hideFacing;
        private enum TheftPhase { ToHole, Entering, Hunting, Leaving }
        private TheftPhase theftPhase;
        private CoopHole theftHole;
        private PreyController theftTarget;
        private readonly List<Vector3> theftRoute = new();
        private float nextPounceAt;
        private float theftStuckTime;
        private const float TheftStuckLimit = 4f;
        private const float PounceRecovery = 0.7f;
        private const float PounceCatchReach = 1.2f;
        public bool IsStealingChicken { get; private set; }

        private const string OutOfCallRange = "Mláďa je príliš ďaleko, nepočuje ťa.";
        internal const string AlreadyFollowing = "Mláďa je už s tebou.";
        private const string SitState = "FoxCubSit";
        private const string DrinkState = "FoxSniffing_100";
        private const string HeadTiltState = "FoxCubSitHeadTilt";
        private const string WalkState = "FoxWalk_40";
        private const string RunState = "FoxRun_17";
        private const string SleepState = "FoxSleep_80";
        private const string GetUpState = "FoxGetUp_80";
        private const float RunReferenceSpeed = 1.82f;
        private const float WalkSpeed = 0.95f;
        private const float WalkPlayback = 1.56f;
        private const float SlipCrouchFrame = 14f;
        private const float SlipCrouchBlend = 0.2f;
        private const float SlipHeadShakeDuration = 0.65f;
        private const float SlipHeadShakeAngle = 24f;
        private const int SlipHeadShakes = 3;
        private const float TwoSidedReach = 0.3f;
        private const int RouteStartDirections = 12;
        private const float MouthReach = 0.5f;
        private const float DrinkSpotTolerance = 1.5f;
        private const float DrinkAnimationDelay = 0.5f;
        private const float WaterStuckLimit = 5f;
        private const float MaxVisualDrop = 0.15f;
        private const float MaxVisualTilt = 26f;
        private const float TiltSampleLength = 0.25f;
        private const float TiltSampleWidth = 0.12f;
        private const float NoseLength = 0.35f;
        private const float FollowPlanInterval = 0.3f;
        private const float LeapCrouchFrame = 8f;
        private const float LeapCrouchTime = 0.2f;
        private const float LeapLandingTime = 0.2f;
        private const float LeapClearance = 0.25f;
        private const float StealthBlendTime = 0.08f;
        private const string LeapState = "FoxPounce";
        private static readonly float[] DetourAngles = { 40f, 75f, 105f };
        public bool IsReturningHome { get; private set; }
        public bool IsSeekingWater { get; private set; }
        public bool IsRunningToHide { get; private set; }
        internal bool IsLyingLow => isLyingLow;
        internal Transform Head => gazeHead;

        internal bool IsReactingToSlip => slipPhase != SlipPhase.None;
        public bool IsDrinking => Time.time < drinkingUntil;
        internal bool HasReachedWater { get; private set; }
        public bool IsFollowing { get; private set; }
        public bool IsSleeping { get; private set; }
        public bool IsSwimming { get; private set; }
        public bool CanFollow => GetStage() != CubStage.Newborn && stats.IsAlive();
        public float FollowCallRange => den != null && den.IsCubInside() ? denCallRange : outsideCallRange;
        internal float DistanceToMother => mother != null ? Vector3.Distance(mother.transform.position, transform.position) : float.PositiveInfinity;
        internal bool IsBeyondCallRange => mother != null && DistanceToMother > FollowCallRange;
        internal string CallRangeHint => $"Dosah povelov pri mláďati v brlohu je {denCallRange:0.#} m, vonku {outsideCallRange:0.#} m.";
        private bool IsMoving => animator && animator.isActiveAndEnabled && (animator.GetBool("Walk") || animator.GetBool("Run"));
        private bool IsRunning => animator && animator.isActiveAndEnabled && animator.GetBool("Run");
        private bool running;
        private SwimmingWater water;
        private bool IsWeak => GetStage() == CubStage.Companion && stats.HasLowNeeds;
        private Transform MotherBody => mother != null ? mother.transform : null;
        internal Transform Mother => MotherBody;
        internal Animator Model => animator;

        [System.Serializable]
        public class CareSettings
        {
            [Min(0f)] public float satietyDrainMultiplier = 1f;
            [Min(0f)] public float hydrationDrainMultiplier = 1f;
            [Min(0f)] public float satietyPerGameHour = 300f;
            [Min(0f)] public float hydrationPerGameHour = 300f;
            [Min(0f)] public float motherSatietyPerPoint = 0.05f;
            [Min(0f), InspectorName("Mother Rest Per Point")] public float motherEnergyPerPoint = 0.025f;
            [Tooltip("Aku cast maxima sytosti matky musi jedlo doplnit, aby naplnilo celu sytost mladata.")]
            [Range(0.01f, 1f)] public float motherSatietyForFullMeal = 0.6f;
        }

        [Header("Stage needs and nursing (game hours, costs per restored point)")]
        [SerializeField, HideInInspector] private CareSettings newborn = new CareSettings { satietyDrainMultiplier = 3.3f };
        [SerializeField, HideInInspector] private CareSettings weaning = new CareSettings {
            satietyDrainMultiplier = 2f, motherSatietyPerPoint = 0.1f, motherEnergyPerPoint = 0.05f,
            motherSatietyForFullMeal = 0.3f
        };
        [SerializeField, HideInInspector] private CareSettings older = new CareSettings { motherSatietyPerPoint = 0.1f, motherEnergyPerPoint = 0.05f };

        public CareSettings CurrentCare => GetStage() switch { CubStage.Newborn => newborn, CubStage.Weaning => weaning, _ => older };
        public bool CanNurse => GetStage() is CubStage.Newborn or CubStage.Weaning;

        private void Awake()
        {
            stats = GetComponent<CubStats>();
            animator = GetComponentInChildren<Animator>();
            body = GetComponent<Rigidbody>();
            bodyCollider = GetComponent<CapsuleCollider>();
            care = GetComponent<CubCare>();
            passThroughLayers = bodyCollider.excludeLayers;
            homePosition = transform.position;
            homeRotation = transform.rotation;
            SceneReferences.TryFindUnique(SceneReferences.DenTag, this, out den, false);
            SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out weekProgression, false);
        }

        private void Start()
        {
            SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out mother, false);
            if (mother != null)
            {
                motherMovement = mother.GetComponent<PlayerController>();
                motherCollider = mother.GetComponent<Collider>();
                Animator motherAnimator = mother.GetComponentInChildren<Animator>();
                motherModel = motherAnimator ? motherAnimator.transform : mother.transform;
            }
            SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out input, false);
            hasHeadTilt = animator && ActorAnimation.HasActionState(animator, HeadTiltState);
            water = new SwimmingWater(GetComponentsInChildren<Collider>());
            PlayWaitingPose();

            if (weekProgression != null)
                weekProgression.WeekStarted += StartNewWeek;
        }

        private void OnDestroy()
        {
            if (weekProgression != null)
                weekProgression.WeekStarted -= StartNewWeek;
        }

        private void StartNewWeek(int week) => PlaceAt(homePosition, homeRotation);

        private void Update()
        {
            ApplyGrowth();
            if (drinkAnimationAt > 0f && Time.time >= drinkAnimationAt)
            {
                drinkAnimationAt = 0f;
                if (IsDrinking) PlayAction(DrinkState);
            }
            if (drinkingUntil > 0f && !IsDrinking)
                FinishDrinking();

            if (input == null || !input.GameplayEnabled || !GameInput.WasFollowPressed())
                return;
            // at the den entrance R opens the storage instead
            if (mother != null && mother.TryGetComponent(out PlayerInteraction interaction)
                && interaction.ReservesFollowShortcut())
                return;

            if (GetStage() < CubStage.WaterTrips || (care != null && care.IsStormUnderway) || IsBeyondCallRange)
                return;

            // R only calls the cub, once it follows it stays with the mother
            string problem = GetCallProblem();
            if (problem != null)
            {
                care?.ShowMessage(problem);
                return;
            }
            AudioController.Instance?.PlayCall(true);
            StartFollowing();
        }

        public string GetCallProblem()
        {
            if (!stats.IsAlive())
                return "Mláďa už nežije.";
            if (IsBeyondCallRange)
                return OutOfCallRange;
            if (IsFollowing)
                return AlreadyFollowing;
            if (!CanFollow)
                return "Mláďa je ešte príliš malé, aby ťa nasledovalo.";
            if (IsSleeping)
                return "Mláďa spí.";
            if (IsReturningHome)
                return "Mláďa sa vracia do brlohu.";
            if (IsSeekingWater || IsDrinking)
                return "Mláďa práve pije.";
            if (IsRunningToHide)
                return "Mláďa beží do úkrytu.";
            if (IsStealingChicken)
                return "Mláďa práve kradne sliepku.";
            if (guidedMovement || mother == null)
                return "Mláďa teraz nemôže prísť.";
            return null;
        }

        // after hiding the cub comes back on its own, even when the mother went out of call range
        internal void ReturnToMother()
        {
            if (IsFollowing || IsSleeping || IsReturningHome || guidedMovement || mother == null || !stats.IsAlive()
                || !body || !bodyCollider)
                return;
            FollowMotherFromHere();
        }

        public void StartFollowing()
        {
            if (GetCallProblem() != null || !body || !bodyCollider)
                return;

            FollowMotherFromHere();
        }

        private void FollowMotherFromHere()
        {
            SitUp();
            IsFollowing = true;
            BeginGuidedMovement();
        }

        public void StopFollowing()
        {
            if (!IsFollowing)
                return;

            IsFollowing = false;
            IsSwimming = false;
            running = false;
            leaping = false;
            afterLeap = null;
            stuckTime = 0f;
            followRoute.Clear();
            nextFollowPlan = 0f;
            safePoints.Clear();
            EndGuidedMovement();
            SetGait(WalkSpeed, false);
            PlayWaitingPose(true);
        }

        internal void PlayDrinking()
        {
            bool resumeFollowing = followAfterDrinking;
            StopSeekingWater();
            followAfterDrinking = resumeFollowing;
            SetWalking(false);
            drinkAnimationAt = Time.time + DrinkAnimationDelay;
            drinkingUntil = drinkAnimationAt + drinkDuration;
        }

        private void FinishDrinking()
        {
            drinkingUntil = drinkAnimationAt = 0f;
            PlayWaitingPose(true);
            if (!followAfterDrinking)
                return;

            followAfterDrinking = false;
            StartFollowing();
        }

        internal bool TrySeekWater(WaterSource source, Vector3 approachFrom)
        {
            if (source == null || IsSeekingWater || IsDrinking || IsSleeping || IsReturningHome || IsRunningToHide
                || IsStealingChicken || !body || !bodyCollider)
                return false;

            bool found = TryFindDrinkingSpot(source, approachFrom, out Vector3 spot, out Vector3 facing);
            if (TryFindDrinkingSpot(source, body.position, out Vector3 nearestSpot, out Vector3 nearestFacing)
                && (!found || (nearestSpot - body.position).sqrMagnitude < (spot - body.position).sqrMagnitude))
            {
                spot = nearestSpot;
                facing = nearestFacing;
                found = true;
            }
            if (!found || !TryPlanRoute(spot, waterRoute))
                return false;

            bool wasFollowing = IsFollowing;
            StopFollowing();
            followAfterDrinking = wasFollowing;
            targetWater = source;
            drinkingFacing = Quaternion.LookRotation(facing);
            HasReachedWater = false;
            nearestToWater = float.PositiveInfinity;
            waterStuckTime = 0f;
            IsSeekingWater = true;
            BeginGuidedMovement();
            return true;
        }

        private bool TryFindDrinkingSpot(WaterSource source, Vector3 approachFrom, out Vector3 spot, out Vector3 facing)
        {
            if (!source.TryFindShore(approachFrom, out spot, out facing))
                return false;

            spot.y = source.SurfaceHeight;
            return TryGetGroundHeight(spot, MotherBody, out spot.y, 1f);
        }

        private bool IsMouthOverWater() => targetWater != null
            && targetWater.IsWaterAt(body.position + body.rotation * Vector3.forward * MouthReach);

        private bool TryPlanRoute(Vector3 spot, List<Vector3> route)
        {
            routePath ??= new NavMeshPath();
            route.Clear();
            if (TryFindRouteStart(out Vector3 start)
                && NavMesh.SamplePosition(spot, out NavMeshHit end, waterSearchRadius, NavMesh.AllAreas)
                && NavMesh.CalculatePath(start, end.position, NavMesh.AllAreas, routePath)
                && routePath.status != NavMeshPathStatus.PathInvalid)
                route.AddRange(routePath.corners);
            else if ((spot - body.position).sqrMagnitude > waterSearchRadius * waterSearchRadius)
                return false;

            route.Add(spot);
            return true;
        }

        private bool TryFindRouteStart(out Vector3 start)
        {
            for (float radius = 0f; radius <= 4.5f; radius += 1.5f)
            {
                for (int i = 0; i < RouteStartDirections; i++)
                {
                    Vector3 direction = Quaternion.Euler(0f, i * 360f / RouteStartDirections, 0f) * Vector3.forward;
                    if (!NavMesh.SamplePosition(body.position + direction * radius, out NavMeshHit hit, 1f, NavMesh.AllAreas)
                        || !IsWayClear(hit.position))
                        continue;

                    start = hit.position;
                    return true;
                }
            }

            start = body.position;
            return false;
        }

        private enum RouteStep { Moving, Arrived, Blocked }

        private RouteStep StepAlongRoute(List<Vector3> route, float speed)
        {
            while (route.Count > 0 && Vector3.ProjectOnPlane(route[0] - body.position, Vector3.up).sqrMagnitude <= 0.0025f)
                route.RemoveAt(0);
            if (route.Count == 0)
                return RouteStep.Arrived;

            Vector3 delta = Vector3.ProjectOnPlane(route[0] - body.position, Vector3.up);
            bool moved = TryStepOnGround(route[0], Quaternion.LookRotation(delta), MotherBody, speed)
                || (IsHeadingIntoTrap(delta, speed) && TryStepAround(delta, speed));
            return moved ? RouteStep.Moving : RouteStep.Blocked;
        }

        private readonly List<Vector3> pointRoute = new();
        private Action<bool> pointArrival;
        private Transform pointFacing;
        private bool runToPoint;
        private bool sneakToPoint;
        private bool turnRightAtPoint;

        // Run straight to bed when possible and use the NavMesh when the way is blocked.
        internal bool TryRunToBed(Action<bool> arrived)
        {
            if (!TryMoveToPoint(homePosition, true, MotherBody, arrived)) return false;
            Vector3 current = body.position;
            if (CanWalkSegment(ref current, homePosition, MotherBody))
            {
                pointRoute.Clear();
                pointRoute.Add(homePosition);
            }
            return true;
        }

        internal bool TryMoveToPoint(Vector3 destination, bool run, Transform faceOnArrival, Action<bool> arrived,
            bool turnRightOnArrival = false, bool sneak = false)
        {
            if (!isActiveAndEnabled || !stats.IsAlive() || IsSleeping || !body || !bodyCollider)
                return false;

            StopFollowing();
            StopReturnHome();
            StopErrands();
            if (guidedMovement || Time.time < trappedUntil)
                return false;

            bool atDestination = Vector3.ProjectOnPlane(destination - body.position, Vector3.up).sqrMagnitude <= 0.0025f;
            if (atDestination || !TryPlanRoute(destination, pointRoute))
                pointRoute.Add(destination);
            pointArrival = arrived;
            pointFacing = faceOnArrival;
            runToPoint = run && !sneak;
            sneakToPoint = sneak;
            turnRightAtPoint = turnRightOnArrival;
            BeginGuidedMovement();
            return true;
        }

        // the goal of a running trip moved, the cub heads straight to the new spot
        internal void RetargetPointTrip(Vector3 destination)
        {
            if (pointArrival == null) return;
            pointRoute.Clear();
            pointRoute.Add(destination);
        }

        private void AdvancePointTrip()
        {
            if (!stats.IsAlive() || Time.time < trappedUntil)
            {
                FinishPointTrip(false);
                return;
            }

            float speed = GetMoveSpeed(runToPoint, sneakToPoint);
            RouteStep step = StepAlongRoute(pointRoute, speed);
            if (step == RouteStep.Moving)
            {
                AnimateMovement(runToPoint, speed, sneakToPoint);
                return;
            }
            if (IsMoving) SetWalking(false);
            if (step == RouteStep.Arrived && pointFacing != null)
            {
                Vector3 direction = Vector3.ProjectOnPlane(pointFacing.position - body.position, Vector3.up);
                if (direction.sqrMagnitude > 0.0001f)
                {
                    Quaternion facing = Quaternion.LookRotation(direction);
                    if (Quaternion.Angle(body.rotation, facing) > 3f)
                    {
                        float stepAngle = 270f * Time.fixedDeltaTime;
                        if (turnRightAtPoint)
                        {
                            float yaw = Mathf.Repeat(facing.eulerAngles.y - body.rotation.eulerAngles.y, 360f);
                            body.MoveRotation(Quaternion.AngleAxis(Mathf.Min(yaw, stepAngle), Vector3.up) * body.rotation);
                        }
                        else
                        {
                            body.MoveRotation(Quaternion.RotateTowards(body.rotation, facing, stepAngle));
                        }
                        return;
                    }
                }
            }
            FinishPointTrip(step == RouteStep.Arrived);
        }

        private void FinishPointTrip(bool arrived)
        {
            Action<bool> callback = pointArrival;
            CancelPointTrip();
            callback?.Invoke(arrived);
        }

        internal void CancelPointTrip()
        {
            if (pointArrival == null) return;
            pointArrival = null;
            pointFacing = null;
            pointRoute.Clear();
            SetWalking(false);
            EndGuidedMovement();
        }

        private void WalkToWater()
        {
            if (!stats.IsAlive())
            {
                StopSeekingWater();
                return;
            }
            if (HasReachedWater)
                return;

            float remaining = waterRoute.Count > 0
                ? Vector3.ProjectOnPlane(waterRoute[^1] - body.position, Vector3.up).magnitude : 0f;
            bool farAway = remaining > followRunDistance;
            float speed = GetMoveSpeed(farAway, false);
            RouteStep step = IsStuckOnWayToWater(remaining) ? RouteStep.Blocked : StepAlongRoute(waterRoute, speed);
            if (step == RouteStep.Moving)
                AnimateMovement(farAway, speed, false);
            if (step == RouteStep.Arrived || (step == RouteStep.Blocked && (IsMouthOverWater() || remaining <= DrinkSpotTolerance)))
            {
                waterRoute.Clear();
                body.MoveRotation(Quaternion.RotateTowards(body.rotation, drinkingFacing, 240f * Time.fixedDeltaTime));
                HasReachedWater = Quaternion.Angle(body.rotation, drinkingFacing) < 5f;
            }
            else if (step == RouteStep.Blocked)
            {
                bool resumeFollowing = followAfterDrinking;
                StopSeekingWater();
                if (resumeFollowing)
                    StartFollowing();
            }
        }

        private bool IsStuckOnWayToWater(float remaining)
        {
            if (remaining < nearestToWater - 0.05f)
            {
                nearestToWater = remaining;
                waterStuckTime = 0f;
            }
            waterStuckTime += Time.fixedDeltaTime;
            return remaining > 0f && waterStuckTime > WaterStuckLimit;
        }

        private void StopErrands()
        {
            StopSeekingWater();
            StopStealing();
            if (IsRunningToHide)
                FinishHiding(false);
        }

        // The cub runs to the hole, slips into the yard in a straight line and pounces at chickens until one is caught.
        internal bool TryStealChicken(CoopHole hole)
        {
            if (hole == null || care == null || IsStealingChicken || leaping || IsSleeping || IsReturningHome
                || IsSeekingWater || IsDrinking || IsRunningToHide || IsSwimming || isLyingLow || !body || !bodyCollider
                || !TryPlanRoute(hole.Outside, theftRoute))
                return false;

            StopFollowing();
            IsStealingChicken = true;
            theftHole = hole;
            theftPhase = TheftPhase.ToHole;
            theftTarget = null;
            theftStuckTime = 0f;
            nextPounceAt = 0f;
            BeginGuidedMovement();
            PlayRunning();
            return true;
        }

        private void StealChicken()
        {
            if (!stats.IsAlive() || theftHole == null || !theftHole.isActiveAndEnabled)
            {
                StopStealing();
                return;
            }
            if (theftPhase == TheftPhase.Hunting)
            {
                HuntChicken();
                return;
            }
            if (!RunTheftRoute())
                return;

            theftStuckTime = 0f;
            if (theftPhase == TheftPhase.ToHole)
            {
                // the hole is closed for the chickens' path finding, so the cub goes through it straight
                theftRoute.Add(theftHole.Inside);
                theftPhase = TheftPhase.Entering;
            }
            else if (theftPhase == TheftPhase.Entering)
            {
                theftPhase = TheftPhase.Hunting;
            }
            else
            {
                StopStealing();
                StartFollowing();
            }
        }

        // true once the cub reaches the end of the route
        private bool RunTheftRoute()
        {
            float speed = GetMoveSpeed(true, false);
            RouteStep step = StepAlongRoute(theftRoute, speed);
            if (step == RouteStep.Arrived)
                return true;
            if (step == RouteStep.Moving)
            {
                theftStuckTime = 0f;
                AnimateMovement(true, speed, false);
            }
            else if ((theftStuckTime += Time.fixedDeltaTime) > TheftStuckLimit)
            {
                care.ShowMessage("Mláďa sa cez dieru v plote nedostalo.");
                StopStealing();
                StartFollowing();
            }
            return false;
        }

        private void HuntChicken()
        {
            if (theftTarget == null || !theftTarget.CanBeCaught())
                theftTarget = theftHole.FindChicken(body.position);
            if (theftTarget == null)
            {
                LeaveYard(false);
                return;
            }
            // after a miss it shakes it off for a moment
            if (Time.time < nextPounceAt)
                return;

            Vector3 offset = Vector3.ProjectOnPlane(theftTarget.transform.position - body.position, Vector3.up);
            bool underNet = theftHole.IsNetCovered;
            float reach = underNet ? netPounceDistance : pounceDistance;
            if (offset.sqrMagnitude <= reach * reach && TryPounce(theftTarget, reach, underNet ? netPounceHeight : pounceHeight))
                return;

            float speed = GetMoveSpeed(true, false);
            Vector3 direction = offset.sqrMagnitude > 0.0001f ? offset : body.rotation * Vector3.forward;
            if (TryStepOnGround(theftTarget.transform.position, Quaternion.LookRotation(direction), MotherBody, speed)
                || TryStepAround(direction, speed))
            {
                theftStuckTime = 0f;
                AnimateMovement(true, speed, false);
            }
            else if ((theftStuckTime += Time.fixedDeltaTime) > TheftStuckLimit)
            {
                LeaveYard(false);
            }
        }

        private bool TryPounce(PreyController chicken, float reach, float height)
        {
            float duration = Mathf.Sqrt(8f * height / -Physics.gravity.y);
            // aims where the running chicken will be, but never past the edge of its yard
            Vector3 aim = chicken.transform.position;
            if (chicken.TryGetComponent(out NavMeshAgent agent))
            {
                Vector3 ahead = aim + Vector3.ProjectOnPlane(agent.velocity, Vector3.up) * (LeapCrouchTime + duration);
                aim = NavMesh.Raycast(aim, ahead, out NavMeshHit edge, agent.areaMask) ? edge.position : ahead;
            }

            Vector3 offset = Vector3.ProjectOnPlane(aim - body.position, Vector3.up);
            float distance = offset.magnitude;
            if (distance < 0.05f)
                return false;
            // lands just short of the chicken, so the mouth reaches it
            Vector3 landing = body.position + offset / distance * Mathf.Clamp(distance - MouthReach * 0.8f, 0.3f, reach);
            if (!TryGetGroundHeight(landing, chicken.transform, out landing.y, 1f))
                return false;

            leaping = true;
            leapStart = body.position;
            leapEnd = landing;
            leapHeight = height;
            leapDuration = duration;
            leapTime = 0f;
            afterLeap = () => FinishPounce(chicken);
            BeginLeapPose();
            return true;
        }

        // each pounce that reaches the chicken catches it with the set chance, otherwise the chase goes on
        private void FinishPounce(PreyController chicken)
        {
            if (!IsStealingChicken)
                return;

            nextPounceAt = Time.time + PounceRecovery;
            bool inReach = chicken != null && chicken.CanBeCaught() && Vector3.ProjectOnPlane(
                chicken.transform.position - body.position, Vector3.up).sqrMagnitude <= PounceCatchReach * PounceCatchReach;
            if (!inReach || UnityEngine.Random.value >= pounceSuccessChance || !chicken.TryCatch(care.Inventory))
                return;

            theftHole.ReportStolen();
            LeaveYard(true);
        }

        private void LeaveYard(bool caught)
        {
            if (!caught)
                care.ShowMessage("Mláďa žiadnu sliepku nechytilo.");
            theftTarget = null;
            theftStuckTime = 0f;
            theftRoute.Clear();
            theftRoute.Add(theftHole.Inside);
            theftRoute.Add(theftHole.Outside);
            theftPhase = TheftPhase.Leaving;
        }

        private void StopStealing()
        {
            if (!IsStealingChicken)
                return;

            IsStealingChicken = false;
            theftHole = null;
            theftTarget = null;
            theftRoute.Clear();
            leaping = false;
            afterLeap = null;
            EndGuidedMovement();
            PlayWaitingPose(true);
        }

        internal bool TryRunToHide(Vector3 spot, Quaternion facing, Action<bool> arrived)
        {
            // on a theft the cub ignores the hunter
            if (IsRunningToHide || IsSleeping || IsReturningHome || IsSeekingWater || IsDrinking || IsSwimming
                || IsStealingChicken || !body || !bodyCollider)
                return false;
            if (leaping)
            {
                afterLeap = () => TryRunToHide(spot, facing, arrived);
                return true;
            }

            hideRoute.Clear();
            if (Vector3.ProjectOnPlane(spot - body.position, Vector3.up).sqrMagnitude > 0.04f && !TryPlanRoute(spot, hideRoute))
                return false;

            StopFollowing();
            IsRunningToHide = true;
            hideFacing = facing;
            hiddenCallback = arrived;
            BeginGuidedMovement();
            SetRunning();
            SetGait(followRunSpeed, false);
            return true;
        }

        private void RunToHide()
        {
            RouteStep step = StepAlongRoute(hideRoute, followRunSpeed);
            if (step == RouteStep.Blocked)
                FinishHiding(false);
            else if (step == RouteStep.Arrived)
                TurnAndLieLow();
            else if (!IsRunning)
                PlayRunning();
        }

        private void TurnAndLieLow()
        {
            body.MoveRotation(Quaternion.RotateTowards(body.rotation, hideFacing, 420f * Time.fixedDeltaTime));
            if (Quaternion.Angle(body.rotation, hideFacing) < 5f)
                FinishHiding(true);
        }

        internal void SitUp()
        {
            if (!isLyingLow)
                return;

            isLyingLow = false;
            PlayAction(GetUpState);
            sitAfterWake = true;
        }

        private void FinishHiding(bool arrived)
        {
            IsRunningToHide = false;
            isLyingLow = arrived;
            hideRoute.Clear();
            EndGuidedMovement();
            if (arrived)
                PlayAction(ActorAnimation.LayDownState);
            else
                PlayWaitingPose(true);

            Action<bool> callback = hiddenCallback;
            hiddenCallback = null;
            callback?.Invoke(arrived);
        }

        internal void HoldInTrap(float duration)
        {
            trappedUntil = Time.time + duration;
            PlayWaitingPose(true);
        }

        private void StopSeekingWater()
        {
            if (!IsSeekingWater)
                return;

            IsSeekingWater = false;
            HasReachedWater = false;
            IsSwimming = false;
            followAfterDrinking = false;
            waterRoute.Clear();
            EndGuidedMovement();
            PlayWaitingPose(true);
        }

        public void Sleep()
        {
            if (IsSleeping || !stats.IsAlive())
                return;

            StopFollowing();
            StopReturnHome();
            StopErrands();
            IsSleeping = true;
            PlayAction(ActorAnimation.LayDownState);
        }

        private void FinishReturnHome()
        {
            StopReturnHome();
            PlayWaitingPose(true);
        }

        internal void EnterSleepingPose()
        {
            sitAfterWake = false;
            StopFollowing();
            StopReturnHome();
            StopErrands();
            IsSleeping = true;
            ActorAnimation.ShowSleepingPose(animator);
        }

        internal void ReturnToHome() => PlaceAt(homePosition, homeRotation);

        public void WakeUp()
        {
            if (!IsSleeping)
                return;

            IsSleeping = false;
            sitAfterWake = true;
            PlayAction(GetUpState);
        }

        private void PlayAction(string state)
        {
            if (state != GetUpState) sitAfterWake = false;
            if (!animator || !animator.isActiveAndEnabled || !ActorAnimation.HasActionState(animator, state))
                return;

            SetWalking(false);
            ActorAnimation.BlendToAction(animator, state, 0.25f);
        }

        private void FollowMother()
        {
            if (!stats.IsAlive() || mother == null || !mother.IsAlive())
            {
                StopFollowing();
                return;
            }

            RememberSafePoint();

            Vector3 offset = Vector3.ProjectOnPlane(mother.transform.position - body.position, Vector3.up);
            float distance = offset.magnitude;
            bool sneaking = motherMovement != null && motherMovement.IsCrouching();
            if (sneaking)
                running = false;
            else if (distance > followRunDistance)
                running = true;

            float speed = GetMoveSpeed(running, sneaking);
            if (sneaking)
                speed = Mathf.Lerp(Mathf.Min(motherMovement.StealthSpeed, speed), speed,
                    Mathf.InverseLerp(followStopDistance, followStartDistance, distance));
            bool wantsToMove = distance > (IsMoving ? followStopDistance : followStartDistance);
            bool moving = false;
            if (wantsToMove)
            {
                Vector3 goal = GetFollowGoal();
                Vector3 direction = Vector3.ProjectOnPlane(goal - body.position, Vector3.up);
                moving = TryStepOnGround(goal, Quaternion.LookRotation(direction), MotherBody, speed, NoseLength);
                if (!moving && !canWalkToMother && TryStartLeap(offset.normalized))
                    return;
                if (!moving)
                    moving = TryStepAround(direction, speed);
            }

            if (wantsToMove && !moving)
                RecoverWhenStuck();
            else
                stuckTime = 0f;

            if (!moving)
                running = false;

            if (moving)
            {
                AnimateMovement(running, speed, sneaking);
                return;
            }
            if (IsMoving)
                SetWalking(false);
            SetGait(speed, sneaking);
        }

        private void AnimateMovement(bool run, float speed, bool sneaking)
        {
            if (run && !IsRunning)
                SetRunning();
            else if (!run && (!IsMoving || IsRunning))
                SetWalking(true);
            SetGait(speed, sneaking);
        }

        private Vector3 GetFollowGoal()
        {
            Vector3 motherPosition = mother.transform.position;
            if (Time.time >= nextFollowPlan)
            {
                nextFollowPlan = Time.time + FollowPlanInterval;
                PlanFollowRoute(motherPosition);
            }

            while (followRoute.Count > 0 && Vector3.ProjectOnPlane(followRoute[0] - body.position, Vector3.up).sqrMagnitude <= 0.04f)
                followRoute.RemoveAt(0);
            return followRoute.Count > 0 ? followRoute[0] : motherPosition;
        }

        private void PlanFollowRoute(Vector3 motherPosition)
        {
            followRoute.Clear();
            canWalkToMother = IsWayClear(motherPosition);
            if (canWalkToMother)
                return;

            routePath ??= new NavMeshPath();
            canWalkToMother = NavMesh.SamplePosition(motherPosition, out NavMeshHit end, 1f, NavMesh.AllAreas)
                && TryFindRouteStart(out Vector3 start)
                && NavMesh.CalculatePath(start, end.position, NavMesh.AllAreas, routePath)
                && routePath.status == NavMeshPathStatus.PathComplete;
            if (canWalkToMother)
                followRoute.AddRange(routePath.corners);
        }

        private bool IsWayClear(Vector3 destination)
        {
            Vector3 chest = Vector3.up * (bodyCollider.radius * transform.lossyScale.x + 0.1f);
            return IsLineClear(body.position + chest, destination + chest);
        }

        private bool IsLineClear(Vector3 from, Vector3 to) => IsCastClear(from, to) && IsCastClear(to, from);

        private bool IsCastClear(Vector3 from, Vector3 to)
        {
            Vector3 way = to - from;
            RaycastHit[] hits = PhysicsQueries.SphereCast(new Ray(from, way.normalized), bodyCollider.radius * transform.lossyScale.x,
                way.magnitude, movementHits, out int count, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (hits[i].normal.y < 0.6f && CanBlockStep(hits[i].collider, MotherBody)) return false;
            return true;
        }

        private bool TryStepAround(Vector3 forward, float speed)
        {
            for (int side = 0; side < 2; side++)
            {
                foreach (float angle in DetourAngles)
                {
                    Vector3 direction = Quaternion.AngleAxis(angle * detourSide, Vector3.up) * forward;
                    if (TryStepOnGround(body.position + direction.normalized, Quaternion.LookRotation(direction), MotherBody, speed, NoseLength))
                        return true;
                }
                detourSide = -detourSide;
            }
            return false;
        }

        private bool TryStartLeap(Vector3 direction)
        {
            if (IsSwimming || !TryMeasureObstacle(direction, out float obstacleDistance, out float obstacleHeight))
                return false;

            for (float distance = obstacleDistance + 0.6f; distance <= maxJumpDistance; distance += 0.2f)
            {
                Vector3 landing = body.position + direction * distance + Vector3.down * maxJumpHeight;
                if (!TryGetGroundHeight(landing, MotherBody, out landing.y, maxJumpHeight * 2f + 0.3f)
                    || Mathf.Abs(landing.y - body.position.y) > maxJumpHeight || !IsLandingFree(landing))
                    continue;

                Vector3 overObstacle = body.position + Vector3.up * obstacleHeight;
                if (!IsLineClear(overObstacle, new Vector3(landing.x, overObstacle.y, landing.z)))
                    return false;

                leaping = true;
                leapStart = body.position;
                leapEnd = landing;
                leapHeight = obstacleHeight + LeapClearance - (landing.y - leapStart.y) * 0.5f;
                leapDuration = Mathf.Sqrt(8f * leapHeight / -Physics.gravity.y);
                leapTime = 0f;
                BeginLeapPose();
                return true;
            }
            return false;
        }

        private bool TryMeasureObstacle(Vector3 direction, out float distance, out float height)
        {
            distance = 0f;
            float radius = bodyCollider.radius * transform.lossyScale.x;
            for (height = radius + 0.05f; height <= maxJumpHeight; height += 0.1f)
            {
                var ray = new Ray(body.position + Vector3.up * height, direction);
                RaycastHit[] hits = PhysicsQueries.SphereCast(ray, radius, 1f, movementHits, out int count,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                bool blocked = false;
                for (int i = 0; i < count; i++)
                {
                    if (hits[i].normal.y >= 0.6f || !CanBlockStep(hits[i].collider, MotherBody))
                        continue;
                    if (hits[i].collider.GetComponentInParent<NavMeshAgent>() != null)
                        return false;

                    blocked = true;
                    distance = Mathf.Max(distance, hits[i].distance + radius);
                }
                if (!blocked)
                    return true;
            }
            return false;
        }

        private bool IsLandingFree(Vector3 landing)
        {
            float radius = bodyCollider.radius * transform.lossyScale.x;
            foreach (Collider other in Physics.OverlapSphere(landing + Vector3.up * (radius + 0.1f), radius,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (other is not TerrainCollider && CanBlockStep(other, MotherBody)) return false;
            return !Trap.IsNearTrap(landing, TrapMargin);
        }

        private bool IsAirborne => leaping && leapTime >= LeapCrouchTime && leapTime < LeapCrouchTime + leapDuration;

        private void AdvanceLeap()
        {
            leapTime += Time.fixedDeltaTime;
            float flight = (leapTime - LeapCrouchTime) / leapDuration;
            float landing = (leapTime - LeapCrouchTime - leapDuration) / LeapLandingTime;
            if (flight < 0f)
            {
                Quaternion facing = Quaternion.LookRotation(Vector3.ProjectOnPlane(leapEnd - leapStart, Vector3.up));
                body.MoveRotation(Quaternion.RotateTowards(body.rotation, facing, 720f * Time.fixedDeltaTime));
                SetLeapFrame(Mathf.Lerp(LeapCrouchFrame, PlayerController.PounceTakeoffFrame, leapTime / LeapCrouchTime));
            }
            else if (flight < 1f)
            {
                body.MovePosition(Vector3.Lerp(leapStart, leapEnd, flight) + Vector3.up * (leapHeight * 4f * flight * (1f - flight)));
                PlayLeapFlight(flight);
            }
            else if (landing < 1f)
            {
                body.MovePosition(leapEnd);
                SetLeapFrame(Mathf.Lerp(PlayerController.PounceContactFrame, PlayerController.PounceLastFrame, landing));
            }
            else
            {
                FinishLeap();
            }
        }

        private void FinishLeap()
        {
            leaping = false;
            nextFollowPlan = 0f;
            PlayWaitingPose(true);
            Action action = afterLeap;
            afterLeap = null;
            action?.Invoke();
        }

        internal void BeginLeapPose()
        {
            if (!animator || !animator.isActiveAndEnabled || !ActorAnimation.HasActionState(animator, LeapState))
                return;

            SetLeapFrame(LeapCrouchFrame);
            ActorAnimation.BlendToAction(animator, LeapState, 0.08f);
        }

        internal void PlayLeapFlight(float progress) =>
            SetLeapFrame(Mathf.Lerp(PlayerController.PounceTakeoffFrame, PlayerController.PounceContactFrame, progress));

        private void SetLeapFrame(float frame)
        {
            if (animator && animator.isActiveAndEnabled)
                animator.SetFloat("PounceProgress", frame / PlayerController.PounceLastFrame);
        }

        private void UpdateSolidity()
        {
            if (motherCollider == null)
                return;

            bool passable = IsSleeping || IsReturningHome || flyingWithMother || (care != null && care.IsNursing)
                || (motherMovement != null && motherMovement.IsGuidedMovement) || IsInsideMother();
            bodyCollider.excludeLayers = passable ? passThroughLayers : passThroughLayers & ~(1 << mother.gameObject.layer);
        }

        private bool IsInsideMother() => Physics.ComputePenetration(bodyCollider, body.position, body.rotation,
            motherCollider, motherCollider.transform.position, motherCollider.transform.rotation, out _, out float depth) && depth > 0.05f;

        internal void PlayRunning()
        {
            SetRunning();
            SetGait(followRunSpeed, false);
        }

        private float GetMoveSpeed(bool run, bool sneak)
        {
            float speed = sneak ? sneakSpeed : run ? followRunSpeed : WalkSpeed;
            return IsWeak ? speed * weakSpeedMultiplier : speed;
        }

        private void SetGait(float speed, bool sneaking)
        {
            if (!animator || !animator.isActiveAndEnabled)
                return;

            animator.SetFloat("Stealth", sneaking ? 1f : 0f, StealthBlendTime, Time.deltaTime);
            animator.SetFloat("WalkDirection", WalkPlayback * speed / WalkSpeed);
            animator.SetFloat("RunPlaybackSpeed", speed / RunReferenceSpeed);
        }

        private void RememberSafePoint()
        {
            if (motherMovement == null || !motherMovement.IsGrounded)
                return;

            Vector3 point = mother.transform.position + Vector3.up * motherMovement.GuidedFootOffset;
            if (water != null && water.TryGetSurface(point, out _))
                return;
            if (safePoints.Count > 0
                && (safePoints[safePoints.Count - 1] - point).sqrMagnitude < safePointSpacing * safePointSpacing)
                return;

            safePoints.Add(point);
            if (safePoints.Count > safePointCount)
                safePoints.RemoveAt(0);
        }

        private void RecoverWhenStuck()
        {
            // the cub waits beside a trap the mother stands at instead of jumping elsewhere
            if (Trap.IsNearTrap(mother.transform.position, TrapMargin + followStopDistance))
            {
                stuckTime = 0f;
                return;
            }
            stuckTime += Time.fixedDeltaTime;
            if (stuckTime >= stuckRecoveryTime && TryMoveToSafePoint())
                stuckTime = 0f;
        }

        private bool TryMoveToSafePoint()
        {
            Camera camera = Camera.main;
            for (int i = safePoints.Count - 1; i >= 0; i--)
            {
                Vector3 point = safePoints[i];
                if (IsInCameraView(camera, point) || Trap.IsNearTrap(point, TrapMargin) || !TryGetGroundHeight(point, mother.transform, out point.y))
                    continue;

                body.position = point;
                transform.position = point;
                safePoints.RemoveRange(0, i + 1);
                return true;
            }
            return false;
        }

        private static bool IsInCameraView(Camera camera, Vector3 point)
        {
            if (!camera)
                return false;

            Vector3 viewport = camera.WorldToViewportPoint(point);
            return viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f && viewport.y >= 0f && viewport.y <= 1f;
        }

        // the debug week change resizes the cub right away
        internal void RefreshGrowth() => ApplyGrowth();

        // Checked every frame against the mother's real model scale, so nothing can leave the cub at a wrong size.
        private void ApplyGrowth()
        {
            if (!animator || motherModel == null)
                return;

            int week = GetGrowthWeek();
            float percent = WeekHeightPercent[Mathf.Clamp(week - 1, 0, WeekHeightPercent.Length - 1)];

            Transform model = animator.transform;
            Transform visual = model.parent;
            float above = Mathf.Abs(visual.parent.lossyScale.y * model.localScale.y);
            growthScale = percent / 100f * Mathf.Abs(motherModel.lossyScale.y) / Mathf.Max(above, 0.0001f);
            if (Mathf.Abs(Mathf.Abs(visual.localScale.y) - growthScale) > 0.0005f)
                visual.localScale = new Vector3(Mathf.Sign(visual.localScale.x) * growthScale, growthScale, growthScale);
        }

        private int GetGrowthWeek()
        {
            if (DebugStage.HasValue)
                return DebugStage.Value switch { CubStage.Companion => 3, CubStage.WaterTrips => 2, _ => 1 };
            return weekProgression != null ? weekProgression.GetCurrentWeek() : 1;
        }

        private void FitVisualToGround()
        {
            float drop = 0f;
            Quaternion targetTilt = Quaternion.identity;
            if (!IsSwimming && !IsAirborne && TryGetGroundHeight(transform.position, MotherBody, out float ground))
            {
                drop = Mathf.Clamp(ground - FeetOffset - transform.position.y, -MaxVisualDrop, 0f);
                targetTilt = GetGroundTilt();
            }

            visualTilt = Quaternion.RotateTowards(visualTilt, targetTilt, 120f * Time.deltaTime);
            animator.transform.parent.SetPositionAndRotation(transform.position + Vector3.up * drop, visualTilt * transform.rotation);
        }

        private Quaternion GetGroundTilt()
        {
            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            if (!TryGetGroundPoint(forward * TiltSampleLength, out Vector3 front) || !TryGetGroundPoint(-forward * TiltSampleLength, out Vector3 back)
                || !TryGetGroundPoint(right * TiltSampleWidth, out Vector3 rightSide) || !TryGetGroundPoint(-right * TiltSampleWidth, out Vector3 leftSide))
                return Quaternion.identity;

            Vector3 normal = Vector3.Cross(front - back, rightSide - leftSide).normalized;
            return Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, normal), MaxVisualTilt);
        }

        private bool TryGetGroundPoint(Vector3 offset, out Vector3 point)
        {
            point = transform.position + offset;
            return TryGetGroundHeight(point, MotherBody, out point.y, 0.4f);
        }

        private void SetRunning()
        {
            if (!animator || !animator.isActiveAndEnabled)
                return;

            animator.SetBool("Idle", false);
            animator.SetBool("Walk", false);
            animator.SetBool("Run", true);
            ActorAnimation.BlendToAction(animator, RunState, 0.2f);
        }

        private void LateUpdate()
        {
            if (!animator || !animator.isActiveAndEnabled) return;
            if (slipPhase == SlipPhase.ShakingHead)
                ShakeHead();

            FitVisualToGround();

            AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
            bool transitioning = animator.IsInTransition(0);
            if (sitAfterWake && Time.deltaTime > 0f && !transitioning && state.IsName(ActorAnimation.IdleState))
            {
                sitAfterWake = false;
                PlayAction(SitState);
                return;
            }
            if (!hasHeadTilt) return;
            if (headTiltPlaying && !transitioning && !state.IsName(HeadTiltState))
            {
                headTiltPlaying = false;
                nextHeadTiltAt = Time.time + headTiltCooldown;
            }

            if (guidedMovement || transitioning || !state.IsName(SitState) || Time.deltaTime <= 0f
                || Time.time < nextHeadTiltAt || !stats.IsAlive() || (input != null && !input.GameplayEnabled)
                || !IsWatchedByMother())
            {
                gazeTime = 0f;
                return;
            }

            gazeTime += Time.deltaTime;
            if (gazeTime < headTiltLookTime)
                return;

            gazeTime = 0f;
            headTiltPlaying = true;
            ActorAnimation.BlendToAction(animator, HeadTiltState, 0.15f);
        }

        private bool IsWatchedByMother()
        {
            if (!mother || !mother.IsAlive() || !gazeHead
                || (motherMovement != null && (!motherMovement.IsGrounded || motherMovement.IsMovementLocked || motherMovement.IsMoving())))
                return false;

            Transform motherRoot = mother.transform;
            if ((motherRoot.position - transform.position).sqrMagnitude > headTiltRange * headTiltRange)
                return false;

            Vector3 towardMother = motherRoot.position + Vector3.up * 0.25f - gazeHead.position;
            // this rig's head points along local Y
            Vector3 headForward = Vector3.ProjectOnPlane(gazeHead.up, Vector3.up);
            Vector3 flatDirection = Vector3.ProjectOnPlane(towardMother, Vector3.up);
            if (flatDirection.sqrMagnitude < 0.0001f || Vector3.Angle(headForward, flatDirection) > headTiltFieldOfView * 0.5f)
                return false;

            Camera camera = Camera.main;
            if (!camera)
                return false;
            Ray aim = camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            float aimRange = Vector3.Distance(aim.origin, transform.position) + 0.5f;
            Transform aimedAt = FirstSightHit(aim, aimRange, motherRoot);
            if (!aimedAt || !aimedAt.IsChildOf(transform))
                return false;

            Transform seenByCub = FirstSightHit(new Ray(gazeHead.position, towardMother.normalized), towardMother.magnitude, transform);
            return !seenByCub || seenByCub.IsChildOf(motherRoot);
        }

        private Transform FirstSightHit(Ray ray, float distance, Transform ignored)
        {
            RaycastHit[] hits = PhysicsQueries.Raycast(ray, distance, sightHits, out int count,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

            Transform closest = null;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.distance >= nearest || hit.collider.transform.IsChildOf(ignored))
                    continue;
                nearest = hit.distance;
                closest = hit.collider.transform;
            }
            return closest;
        }

        private void PlayWaitingPose(bool blend = false)
        {
            gazeTime = 0f;
            if (!animator || !animator.isActiveAndEnabled)
                return;

            SetWalking(false);
            if (IsSleeping && ActorAnimation.HasActionState(animator, SleepState))
            {
                animator.Play("Base Layer." + SleepState, 0, 0f);
                return;
            }

            Vector3 offset = transform.position - homePosition;
            bool atHome = Mathf.Abs(offset.y) < 0.25f && new Vector2(offset.x, offset.z).sqrMagnitude < 0.01f;
            string state = atHome && ActorAnimation.HasActionState(animator, SitState) ? SitState : ActorAnimation.IdleState;
            if (blend)
                ActorAnimation.BlendToAction(animator, state, 0.25f);
            else
                animator.Play("Base Layer." + state, 0, 0f);
        }

        public void ReturnHome() => ReturnHome(null, null, false);

        internal bool TryReturnHomeToEat()
        {
            if (IsStealingChicken || !TryPlanRoute(homePosition, homeRoute))
                return false;

            homeRoute.Reverse();
            ReturnHome(homeRoute, null, false);
            hurryingHome = IsReturningHome;
            return hurryingHome;
        }

        internal void ReturnHome(IReadOnlyList<Vector3> approachPath, Transform ignoredActor, bool waitForGetUp)
        {
            StopFollowing();
            StopErrands();
            if (!isActiveAndEnabled || !stats.IsAlive() || !body || !bodyCollider || guidedMovement)
                return;

            returnWaypoints.Clear();
            if (approachPath != null)
                for (int i = 0; i < approachPath.Count; i++) returnWaypoints.Add(approachPath[i]);
            returnIgnoredActor = ignoredActor;
            waitingToStand = waitForGetUp && animator && animator.isActiveAndEnabled;
            IsReturningHome = true;
            BeginGuidedMovement();
            if (!waitingToStand)
                SetWalking(true);
        }

        private void FixedUpdate()
        {
            UpdateSolidity();
            if (pointArrival != null)
            {
                AdvancePointTrip();
                return;
            }
            if (leaping)
            {
                AdvanceLeap();
                return;
            }
            if (Time.time < trappedUntil)
                return;

            if (IsFollowing && motherMovement != null && motherMovement.IsFlying)
            {
                FlyWithMother();
                return;
            }
            if (flyingWithMother)
                StopFlyingWithMother();

            if (IsFollowing)
                FollowMother();
            if (IsSeekingWater)
                WalkToWater();
            if (IsRunningToHide)
                RunToHide();
            if (IsStealingChicken)
                StealChicken();

            if (!IsReturningHome)
                return;
            if (!stats.IsAlive())
            {
                StopReturnHome();
                return;
            }
            if (waitingToStand)
            {
                if (animator && animator.isActiveAndEnabled &&
                    (!animator.GetCurrentAnimatorStateInfo(0).IsName(ActorAnimation.IdleState) || animator.IsInTransition(0)))
                    return;
                waitingToStand = false;
                SetWalking(true);
            }

            int last = returnWaypoints.Count - 1;
            Vector3 goal = last >= 0 ? returnWaypoints[last] : homePosition;
            Vector3 delta = Vector3.ProjectOnPlane(goal - body.position, Vector3.up);
            bool reached = delta.sqrMagnitude <= 0.000225f;
            if (reached && last >= 0)
            {
                returnWaypoints.RemoveAt(last);
                return;
            }

            Quaternion facing = reached ? homeRotation : Quaternion.LookRotation(delta);
            if (reached && Mathf.Abs(homePosition.y - body.position.y) > 0.25f)
            {
                FinishReturnHome();
                return;
            }
            if (reached && Quaternion.Angle(body.rotation, homeRotation) <= 3f)
            {
                body.rotation = homeRotation;
                FinishReturnHome();
                return;
            }
            bool runHome = hurryingHome && (homePosition - body.position).sqrMagnitude > followRunDistance * followRunDistance;
            float returnSpeed = hurryingHome ? GetMoveSpeed(runHome, false) : WalkSpeed;
            if (TryStepOnGround(goal, facing, hurryingHome ? MotherBody : returnIgnoredActor, returnSpeed))
            {
                if (hurryingHome)
                    AnimateMovement(runHome, returnSpeed, false);
            }
            else
            {
                FinishReturnHome();
            }
        }

        // debug fly: a following cub floats right behind the mother and lands with her
        private bool flyingWithMother;

        private void FlyWithMother()
        {
            if (!flyingWithMother)
            {
                BeginGuidedMovement();
                flyingWithMother = true;
                if (IsMoving) SetWalking(false);
            }

            Transform motherBody = mother.transform;
            Vector3 target = motherBody.position - motherBody.forward * 1.2f + motherBody.right * 0.5f;
            float blend = 8f * Time.fixedDeltaTime;
            body.MovePosition(Vector3.Lerp(body.position, target, blend));
            body.MoveRotation(Quaternion.Slerp(body.rotation, motherBody.rotation, blend));
        }

        private void StopFlyingWithMother()
        {
            flyingWithMother = false;
            EndGuidedMovement();
        }

        private void StopReturnHome()
        {
            if (!IsReturningHome)
                return;
            IsReturningHome = false;
            hurryingHome = false;
            waitingToStand = false;
            returnIgnoredActor = null;
            returnWaypoints.Clear();
            EndGuidedMovement();
        }

        internal void BeginLogCrossing()
        {
            StopFollowing();
            StopReturnHome();
            StopErrands();
            BeginGuidedMovement();
        }

        internal void MoveOnLog(Vector3 position, Quaternion rotation, float speed)
        {
            body.MovePosition(position);
            body.MoveRotation(rotation);
            if (IsReactingToSlip)
                AdvanceSlipReaction();
            else if (speed > 0.05f)
                AnimateMovement(false, speed, false);
            else if (IsMoving)
                SetWalking(false);
        }

        internal void EndLogCrossing()
        {
            EndSlipReaction();
            EndGuidedMovement();
            SetGait(WalkSpeed, false);
            PlayWaitingPose(true);
        }

        internal void PlaySlipReaction(float crouchDuration)
        {
            slipCrouchDuration = crouchDuration;
            slipPhase = SlipPhase.Crouching;
            slipPhaseTime = 0f;
            SetWalking(false);
            SetLeapFrame(0f);
            ActorAnimation.BlendToAction(animator, LeapState, SlipCrouchBlend);
        }

        private void AdvanceSlipReaction()
        {
            slipPhaseTime += Time.fixedDeltaTime;
            if (slipPhase == SlipPhase.Crouching)
            {
                SetLeapFrame(Mathf.Lerp(0f, SlipCrouchFrame, slipPhaseTime / SlipCrouchBlend));
                if (slipPhaseTime >= slipCrouchDuration)
                    StartHeadShake();
            }
            else if (slipPhaseTime >= SlipHeadShakeDuration)
            {
                EndSlipReaction();
            }
        }

        private void StartHeadShake()
        {
            slipPhase = SlipPhase.ShakingHead;
            slipPhaseTime = 0f;
            ActorAnimation.BlendToAction(animator, ActorAnimation.IdleState, 0.12f);
        }

        private void ShakeHead()
        {
            if (!gazeHead)
                return;

            float progress = slipPhaseTime / SlipHeadShakeDuration;
            float angle = SlipHeadShakeAngle * Mathf.Sin(progress * SlipHeadShakes * 2f * Mathf.PI) * (1f - progress);
            gazeHead.rotation = Quaternion.AngleAxis(angle, transform.up) * gazeHead.rotation;
        }

        private void EndSlipReaction() => slipPhase = SlipPhase.None;

        internal void PlayFarewellPose(bool tiltHead)
        {
            string state = tiltHead ? HeadTiltState : SitState;
            if (animator && animator.isActiveAndEnabled && ActorAnimation.HasActionState(animator, state))
                ActorAnimation.BlendToAction(animator, state, 0.15f);
        }

        internal void SetWalking(bool walking)
        {
            if (!animator || !animator.isActiveAndEnabled)
                return;
            animator.SetBool("Idle", !walking);
            animator.SetBool("Walk", walking);
            animator.SetBool("Run", false);
            if (walking)
            {
                sitAfterWake = false;
                animator.SetFloat("WalkDirection", WalkPlayback);
                ActorAnimation.BlendToAction(animator, WalkState, 0.2f);
            }
        }

        internal void BeginGuidedMovement()
        {
            wasKinematic = body.isKinematic;
            originalConstraints = body.constraints;
            if (!wasKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            body.isKinematic = true;
            body.constraints = RigidbodyConstraints.None;
            guidedMovement = true;
            isLyingLow = false;
        }

        internal void EndGuidedMovement()
        {
            if (!guidedMovement)
                return;
            guidedMovement = false;
            if (!body)
                return;
            body.constraints = originalConstraints;
            body.isKinematic = wasKinematic;
        }

        internal bool HasGround(Transform ignoredActor) => body && bodyCollider && TryGetGroundHeight(body.position, ignoredActor, out _);

        internal bool TryStepOnGround(Vector3 goal, Quaternion facing, Transform ignoredActor, float speed = WalkSpeed,
            float clearance = 0f)
        {
            if (!TryGetStep(body.position, goal, ignoredActor, speed * Time.fixedDeltaTime,
                out Vector3 next, out bool swimming, clearance)
                || Trap.IsStepIntoTrap(body.position, next, TrapMargin))
                return false;

            body.MovePosition(next);
            body.MoveRotation(Quaternion.RotateTowards(body.rotation, facing, 420f * Time.fixedDeltaTime));
            IsSwimming = swimming;
            return true;
        }

        // room kept between the cub and an armed trap, so its paws never touch the plate
        internal float TrapMargin => bodyCollider.radius * transform.lossyScale.x + 0.5f;

        private bool IsHeadingIntoTrap(Vector3 direction, float speed)
        {
            Vector3 next = body.position + direction.normalized * (speed * Time.fixedDeltaTime);
            return Trap.IsStepIntoTrap(body.position, next, TrapMargin);
        }

        internal bool CanWalkSegment(ref Vector3 current, Vector3 goal, Transform ignoredActor)
        {
            goal.y = current.y;
            float stepDistance = WalkSpeed * Time.fixedDeltaTime;
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(current, goal) / stepDistance) + 1);
            for (int i = 0; i < steps; i++)
            {
                if (!TryGetStep(current, goal, ignoredActor, stepDistance, out current, out _))
                    return false;
                if (current.x == goal.x && current.z == goal.z)
                    return true;
            }
            return false;
        }

        private bool TryGetStep(Vector3 current, Vector3 goal, Transform ignoredActor, float stepDistance,
            out Vector3 next, out bool swimming, float clearance = 0f)
        {
            goal.y = current.y;
            next = Vector3.MoveTowards(current, goal, stepDistance);
            Vector3 step = next - current;
            if (!TryGetStepHeight(next, ignoredActor, out next.y, out swimming))
                return false;
            if (step.sqrMagnitude > 0f)
            {
                float radius = bodyCollider.radius * transform.lossyScale.x;
                var ray = new Ray(current + Vector3.up * (radius + 0.1f), step.normalized);
                RaycastHit[] hits = PhysicsQueries.SphereCast(ray, radius, step.magnitude + clearance, movementHits, out int count,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                    if (hits[i].normal.y < 0.6f && CanBlockStep(hits[i].collider, ignoredActor)) return false;
                if (IsLeavingThroughWall(ray, radius, step.magnitude + clearance + TwoSidedReach, ignoredActor)) return false;
            }

            return true;
        }

        private bool IsLeavingThroughWall(Ray ray, float radius, float distance, Transform ignoredActor)
        {
            var back = new Ray(ray.GetPoint(distance), -ray.direction);
            RaycastHit[] hits = PhysicsQueries.SphereCast(back, radius, distance, movementHits, out int count,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (hits[i].collider is MeshCollider && hits[i].distance > 0f && hits[i].normal.y < 0.6f
                    && CanBlockStep(hits[i].collider, ignoredActor)) return true;
            return false;
        }

        private bool TryGetStepHeight(Vector3 point, Transform ignoredActor, out float height, out bool swimming)
        {
            bool grounded = TryGetGroundHeight(point, ignoredActor, out height);
            swimming = false;
            if (water == null || !water.TryGetSurface(point, out float surface))
                return grounded;

            float swimHeight = surface - swimDepth * growthScale + FeetOffset;
            if (!grounded || height < swimHeight)
            {
                height = swimHeight;
                swimming = true;
            }

            return true;
        }

        internal float FeetOffset => (bodyCollider.radius - bodyCollider.center.y) * transform.lossyScale.y + 0.005f;

        private bool TryGetGroundHeight(Vector3 point, Transform ignoredActor, out float height, float searchAbove = 0.25f)
        {
            height = point.y;
            float closest = float.PositiveInfinity;
            var ray = new Ray(point + Vector3.up * searchAbove, Vector3.down);
            RaycastHit[] hits = PhysicsQueries.Raycast(ray, searchAbove + 0.3f, movementHits, out int count,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.distance >= closest || hit.normal.y < 0.6f || !CanBlockStep(hit.collider, ignoredActor))
                    continue;
                closest = hit.distance;
                height = hit.point.y + FeetOffset;
            }
            return closest < float.PositiveInfinity;
        }

        private bool CanBlockStep(Collider other, Transform ignoredActor) => !other.transform.IsChildOf(transform)
            && (ignoredActor == null || !other.transform.IsChildOf(ignoredActor)) && other.GetComponentInParent<WorldItem>() == null
            && (water == null || !water.IsSurface(other));

        private void OnDisable()
        {
            sitAfterWake = false;
            FinishPointTrip(false);
            StopFollowing();
            StopReturnHome();
            StopErrands();
        }

        // Debug commands can preview a stage without advancing the week.
        internal CubStage? DebugStage { get; set; }

        public CubStage GetStage()
        {
            if (DebugStage.HasValue) return DebugStage.Value;
            int week = weekProgression != null ? weekProgression.GetCurrentWeek() : 1;
            if (week >= companionFromWeek) return CubStage.Companion;
            return week >= olderFromWeek ? CubStage.WaterTrips : week >= 2 ? CubStage.Weaning : CubStage.Newborn;
        }

        public CubStats GetStats() => stats;

        public CubMovementSaveData CaptureState() => new CubMovementSaveData
        {
            stage = GetStage(),
            followMode = IsFollowing ? CubFollowSaveMode.Following : CubFollowSaveMode.Waiting,
            position = IsReturningHome ? homePosition : transform.position,
            rotation = IsReturningHome ? homeRotation : transform.rotation
        };

        public void RestoreState(CubMovementSaveData data)
        {
            IsSleeping = isLyingLow = IsSwimming = false;
            hiddenCallback = null;
            afterLeap = null;
            trappedUntil = drinkingUntil = drinkAnimationAt = 0f;
            PlaceAt(data.position, data.rotation);
            if (data.followMode == CubFollowSaveMode.Following && CanFollow && body && bodyCollider)
                FollowMotherFromHere();
        }

        internal void PlaceOnGround(Vector3 point, Quaternion rotation) => PlaceAt(OnGround(point), rotation);

        private Vector3 OnGround(Vector3 point)
        {
            if (TryGetGroundHeight(point, MotherBody, out float height, 1f))
                point.y = height;
            return point;
        }

        internal void JoinMother()
        {
            if (mother == null || !stats.IsAlive())
                return;

            Vector3 forward = Vector3.ProjectOnPlane(mother.transform.forward, Vector3.up).normalized;
            RestoreState(new CubMovementSaveData
            {
                position = OnGround(mother.transform.position - forward * JoinDistance),
                rotation = Quaternion.LookRotation(forward, Vector3.up),
                followMode = CubFollowSaveMode.Following
            });
        }

        public void PlaceAt(Vector3 position, Quaternion rotation)
        {
            sitAfterWake = false;
            FinishPointTrip(false);
            StopFollowing();
            StopReturnHome();
            StopErrands();
            transform.SetPositionAndRotation(position, rotation);
            if (body != null)
            {
                body.position = position;
                body.rotation = rotation;
                if (!body.isKinematic)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }
            }
            PlayWaitingPose();
        }
    }
}
