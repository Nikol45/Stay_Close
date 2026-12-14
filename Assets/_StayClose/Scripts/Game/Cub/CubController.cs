// riadi rast, pohyb a správanie mláďaťa

using System.Collections.Generic;
using UnityEngine;
using StayClose.Game.Core;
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
        [SerializeField, Min(1)] private int olderFromDay = 4;
        [Tooltip("Od tohto dna mlada chodi s matkou aj na vypravy.")]
        [SerializeField, Min(1)] private int companionFromDay = 7;

        [Header("Following")]
        [SerializeField, Min(0f)] private float followCallRange = 8f;
        [SerializeField, Min(0.5f)] private float followStartDistance = 1.8f;
        [SerializeField, Min(0.5f)] private float followStopDistance = 1.2f;
        [SerializeField, Min(0f)] private float followRunDistance = 5f;
        [SerializeField, Min(0.1f)] private float followRunSpeed = 3.2f;

        [Header("Swimming")]
        [Tooltip("How deep the cub's paws sink below the water surface while swimming.")]
        [SerializeField, Min(0f)] private float swimDepth = 0.2f;

        [Header("Head Tilt")]
        [SerializeField] private Transform gazeHead;
        [SerializeField, Min(0f)] private float headTiltRange = 2f;
        [SerializeField, Range(0f, 180f)] private float headTiltFieldOfView = 90f;
        [SerializeField, Min(0f)] private float headTiltLookTime = 2f;
        [SerializeField, Min(0f)] private float headTiltCooldown = 60f;

        private CubStats stats;
        private DayProgression dayProgression;
        private Animator animator;
        private PlayerStats mother;
        private PlayerController motherMovement;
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
        private Vector3 homePosition;
        private Quaternion homeRotation;
        private readonly List<Vector3> returnWaypoints = new(3);
        private Transform returnIgnoredActor;
        private bool waitingToStand;
        private bool guidedMovement;
        private bool wasKinematic;
        private RigidbodyConstraints originalConstraints;

        private const string SitState = "FoxCubSit";
        private const string HeadTiltState = "FoxCubSitHeadTilt";
        private const string WalkState = "FoxWalk_40";
        private const string RunState = "FoxRun_17";
        private const string LayDownState = "FoxLayDown_108";
        private const string SleepState = "FoxSleep_80";
        private const string GetUpState = "FoxGetUp_80";
        private const float RunReferenceSpeed = 1.82f;
        private const float WalkSpeed = 0.95f;
        public bool IsReturningHome { get; private set; }
        public bool IsFollowing { get; private set; }
        public bool IsSleeping { get; private set; }
        public bool IsSwimming { get; private set; }
        public bool CanFollow => GetStage() != CubStage.Newborn && stats.IsAlive();
        private bool IsMoving => animator && animator.isActiveAndEnabled && (animator.GetBool("Walk") || animator.GetBool("Run"));
        private bool IsRunning => animator && animator.isActiveAndEnabled && animator.GetBool("Run");
        private bool running;
        private SwimmingWater water;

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
        [SerializeField] private CareSettings newborn = new CareSettings { satietyDrainMultiplier = 3f };
        [SerializeField] private CareSettings weaning = new CareSettings {
            satietyDrainMultiplier = 2f, motherSatietyPerPoint = 0.1f, motherEnergyPerPoint = 0.05f,
            motherSatietyForFullMeal = 0.3f
        };
        [SerializeField] private CareSettings older = new CareSettings();

        public CareSettings CurrentCare => GetStage() switch { CubStage.Newborn => newborn, CubStage.Weaning => weaning, _ => older };
        public bool CanNurse => GetStage() is CubStage.Newborn or CubStage.Weaning;

        private void Awake()
        {
            stats = GetComponent<CubStats>();
            animator = GetComponentInChildren<Animator>();
            body = GetComponent<Rigidbody>();
            bodyCollider = GetComponent<CapsuleCollider>();
            homePosition = transform.position;
            homeRotation = transform.rotation;
            SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out dayProgression, false);
        }

        private void Start()
        {
            SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out mother, false);
            if (mother != null)
                motherMovement = mother.GetComponent<PlayerController>();
            SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out input, false);
            hasHeadTilt = animator && ActorAnimation.HasActionState(animator, HeadTiltState);
            water = new SwimmingWater(GetComponentsInChildren<Collider>());
            PlayWaitingPose();

            if (dayProgression != null)
                dayProgression.DayStarted += StartNewDay;
        }

        private void OnDestroy()
        {
            if (dayProgression != null)
                dayProgression.DayStarted -= StartNewDay;
        }

        private void StartNewDay(int day) => PlaceAt(homePosition, homeRotation);

        private void Update()
        {
            if (input == null || !input.GameplayEnabled || !GameInput.WasFollowPressed())
                return;

            if (!IsFollowing)
                StartFollowing();
            else if (!IsSwimming)
                StopFollowing();
        }

        public void StartFollowing()
        {
            if (IsFollowing || IsSleeping || IsReturningHome || guidedMovement || !CanFollow || mother == null || !body || !bodyCollider
                || (mother.transform.position - transform.position).sqrMagnitude > followCallRange * followCallRange)
                return;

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
            EndGuidedMovement();
            PlayWaitingPose(true);
        }

        public void Sleep()
        {
            if (IsSleeping || !stats.IsAlive())
                return;

            StopFollowing();
            StopReturnHome();
            IsSleeping = true;
            PlayAction(LayDownState);
        }

        internal void EnterSleepingPose()
        {
            sitAfterWake = false;
            StopFollowing();
            StopReturnHome();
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

            Vector3 offset = Vector3.ProjectOnPlane(mother.transform.position - body.position, Vector3.up);
            float distance = offset.magnitude;
            if (distance > followRunDistance)
                running = true;

            bool moving = distance > (IsMoving ? followStopDistance : followStartDistance);
            if (moving)
                moving = TryStepOnGround(mother.transform.position, Quaternion.LookRotation(offset), mother.transform,
                    running ? followRunSpeed : WalkSpeed);

            if (!moving)
                running = false;

            if (moving && running)
            {
                if (!IsRunning)
                    SetRunning();
            }
            else if (moving != IsMoving || IsRunning)
            {
                SetWalking(moving);
            }
        }

        private void SetRunning()
        {
            if (!animator || !animator.isActiveAndEnabled)
                return;

            animator.SetBool("Idle", false);
            animator.SetBool("Walk", false);
            animator.SetBool("Run", true);
            animator.SetFloat("RunPlaybackSpeed", followRunSpeed / RunReferenceSpeed);
            ActorAnimation.BlendToAction(animator, RunState, 0.2f);
        }

        private void LateUpdate()
        {
            if (!animator || !animator.isActiveAndEnabled) return;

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

        internal void ReturnHome(IReadOnlyList<Vector3> approachPath, Transform ignoredActor, bool waitForGetUp)
        {
            StopFollowing();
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
            if (IsFollowing)
                FollowMother();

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
                StopReturnHome();
                PlayWaitingPose(true);
                return;
            }
            if (reached && Quaternion.Angle(body.rotation, homeRotation) <= 3f)
            {
                body.rotation = homeRotation;
                StopReturnHome();
                PlayWaitingPose(true);
                return;
            }
            if (!TryStepOnGround(goal, facing, returnIgnoredActor))
            {
                StopReturnHome();
                PlayWaitingPose(true);
            }
        }

        private void StopReturnHome()
        {
            if (!IsReturningHome)
                return;
            IsReturningHome = false;
            waitingToStand = false;
            returnIgnoredActor = null;
            returnWaypoints.Clear();
            EndGuidedMovement();
        }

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
                animator.SetFloat("WalkDirection", 1.56f);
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

        internal bool TryStepOnGround(Vector3 goal, Quaternion facing, Transform ignoredActor, float speed = WalkSpeed)
        {
            if (!TryGetStep(body.position, goal, ignoredActor, speed * Time.fixedDeltaTime,
                out Vector3 next, out bool swimming))
                return false;

            body.MovePosition(next);
            body.MoveRotation(Quaternion.RotateTowards(body.rotation, facing, 420f * Time.fixedDeltaTime));
            IsSwimming = swimming;
            return true;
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
            out Vector3 next, out bool swimming)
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
                RaycastHit[] hits = PhysicsQueries.SphereCast(ray, radius, step.magnitude, movementHits, out int count,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                    if (hits[i].normal.y < 0.6f && CanBlockStep(hits[i].collider, ignoredActor)) return false;
            }

            return true;
        }

        private bool TryGetStepHeight(Vector3 point, Transform ignoredActor, out float height, out bool swimming)
        {
            bool grounded = TryGetGroundHeight(point, ignoredActor, out height);
            swimming = false;
            if (water == null || !water.TryGetSurface(point, out float surface))
                return grounded;

            float swimHeight = surface - swimDepth + FeetOffset;
            if (!grounded || height < swimHeight)
            {
                height = swimHeight;
                swimming = true;
            }

            return true;
        }

        internal float FeetOffset => (bodyCollider.radius - bodyCollider.center.y) * transform.lossyScale.y + 0.005f;

        private bool TryGetGroundHeight(Vector3 point, Transform ignoredActor, out float height)
        {
            height = point.y;
            float closest = float.PositiveInfinity;
            var ray = new Ray(point + Vector3.up * 0.25f, Vector3.down);
            RaycastHit[] hits = PhysicsQueries.Raycast(ray, 0.55f, movementHits, out int count,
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
            StopFollowing();
            StopReturnHome();
        }

        // stadium mladata vyplyva z hratelneho dna
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal CubStage? DebugStage { get; set; }
#endif

        public CubStage GetStage()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (DebugStage.HasValue) return DebugStage.Value;
#endif
            int day = dayProgression != null ? dayProgression.GetCurrentDay() : 1;
            if (day >= companionFromDay) return CubStage.Companion;
            return day >= olderFromDay ? CubStage.WaterTrips : day >= 2 ? CubStage.Weaning : CubStage.Newborn;
        }

        public CubStats GetStats() => stats;

        public CubMovementSaveData CaptureState() => new CubMovementSaveData
        {
            stage = GetStage(),
            position = IsReturningHome ? homePosition : transform.position,
            rotation = IsReturningHome ? homeRotation : transform.rotation
        };

        public void RestoreState(CubMovementSaveData data) => PlaceAt(data.position, data.rotation);

        public void PlaceAt(Vector3 position, Quaternion rotation)
        {
            sitAfterWake = false;
            StopFollowing();
            StopReturnHome();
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
