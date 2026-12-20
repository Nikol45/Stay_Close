using UnityEngine;
using UnityEngine.AI;
using StayClose.Game.Data;
using StayClose.Game.Player;
using StayClose.Game.Presentation;
using StayClose.Game.Core;
using StayClose.Game.Hunter;
using StayClose.Game.Inventory;
using StayClose.Game.UI;
using StayClose.Game.World;

namespace StayClose.Game.Animals
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NavMeshAgent))]
    public class PreyController : MonoBehaviour
    {
        [Header("Species Settings")]
        [Tooltip("Movement, sight and hearing are set in the assigned PreyData asset.")]
        [SerializeField] private PreyData data;
        [SerializeField] private bool reactsToCub;
        internal PreyData Data => data;

        [Header("Audio")]
        [SerializeField] private AudioVariants idleCalls = new AudioVariants();
        [Tooltip("Random pause between idle calls in seconds.")]
        [SerializeField, HideInInspector] private Vector2 idleCallInterval = new Vector2(6f, 14f);
        [Tooltip("Idle calls play only when the mother is closer than this.")]
        [SerializeField, HideInInspector, Min(1f)] private float callDistance = 25f;
        [Tooltip("Multiplies the volume of idle and alarm calls.")]
        [SerializeField, Range(0f, 2f)] private float callVolume = 1f;
        [SerializeField] private AudioVariants alarmCalls = new AudioVariants();
        [Tooltip("Played where the prey was caught. Empty uses the alarm calls.")]
        [SerializeField] private AudioVariants catchCalls = new AudioVariants();
        [SerializeField, HideInInspector, Range(0.5f, 1.5f)] private float catchPitch = 1f;
        [SerializeField, Range(0f, 1f)] private float catchVolume = 0.8f;
        [SerializeField] private AudioClip waterSplash;
        private AudioSource voice;
        private float nextCall;
        // keeps a whole flock or pond from calling at the same moment
        private static float lastIdleCall;

        [Header("Navigation")]
        [SerializeField, HideInInspector, Min(1f)]
        private float fallbackFleeDistance = 4f;

        [SerializeField, HideInInspector, Min(0.1f)]
        private float threatAvoidanceRadius = 1.5f;

        [Header("Model")]
        [SerializeField, HideInInspector]
        private float modelYawOffset = 180f;
        [SerializeField] private Animator animator;
        [Tooltip("The idle walk goes at most 90 degrees left or right of where the animal looks, never back.")]
        [SerializeField, HideInInspector] private bool wanderAhead;

        [Header("Burrow")]
        [SerializeField, HideInInspector, Min(0.1f)] private float burrowDangerRadius = 5f;
        [SerializeField, HideInInspector, Min(0.05f)]
        private float burrowEmergeDuration = 0.6f;

        private Transform player;
        private PlayerController playerMovement;
        private Collider playerBody;
        private Collider cubBody;
        private Transform cub;
        private CoopDefenses chickenYard;
        private bool playerOnYardNavigation, cubOnYardNavigation;
        private const float YardEdgeInset = 0.2f;
        private const float YardNavigationTolerance = 0.45f;
        private Transform[] burrows = new Transform[0];
        private Transform burrow;
        private bool isBurrowDetour;

        private NavMeshAgent agent;
        private Collider body;
        private NavMeshPath path;
        private NavMeshPath burrowLegPath;
        private FrogController frogController;

        private struct BurrowRoute
        {
            public Transform Entrance;
            public Vector3 FirstGoal;
            public float Length;
            public bool UsesDetour;
        }

        private bool IsWaterEscaping
        {
            get { return frogController != null && frogController.IsEscaping; }
        }

        private static readonly int SpeedParameter = Animator.StringToHash("Speed");
        private static readonly int MovingParameter = Animator.StringToHash("Moving");
        private static readonly int IdleState = Animator.StringToHash("Idle");
        private static readonly int RunState = Animator.StringToHash("Run");

        private static readonly float[] EscapeAngles =
        {
            0f, 45f, -45f, 90f, -90f
        };

        private Vector3 homePosition;
        private Vector3 destination;

        private float pauseTimer;
        private float hopTimer;
        private float fleeRepathTimer;
        private float referenceTimer;
        private GameObject[] burrowObjects;
        private readonly RaycastHit[] sightHits = new RaycastHit[16];
        private float calmTimer;
        private RunAcceleration runAcceleration;
        private float navigationAcceleration;
        internal bool IsEscapeWalking { get; private set; }
        internal float EscapeRunSpeed => runAcceleration.Speed;
        private float EscapeSpeed => IsEscapeWalking ? data.WalkSpeed : EscapeRunSpeed;
        private const float CloseDetectionTime = 0.2f;
        private const float SuspicionDecayTime = 2f;
        private const float MinAnimatedSpeed = 0.05f;
        private const float MaxAnimatedSpeed = 3.5f;
        private const float HopLength = 0.7f;
        private const float LandingPhase = 0.95f;
        private const float LandingBlend = 0.1f;
        private float suspicion;
        private float escapeIndicatorProgress;
        // a chicken that saw another one caught keeps the red indicator until this time
        private float alarmShownUntil;
        private bool sensesThreat;
        private DetectionIndicator detectionIndicator;

        private bool initialized;
        private bool isWandering;
        private Vector3 idleTurn;
        private bool isFleeing;
        private bool caught;
        private bool catchBlocked;
        private bool navMeshWarning;

        private bool isEmerging;
        private float emergenceElapsed;
        private float hiddenBodyHeight;
        private Vector3 emergenceStart;
        private Vector3 emergenceSurface;
        private Vector3 emergenceExit;
        private Vector3 emergenceNavigationPosition;
        private bool emergenceUpdatedPosition;

        public bool IsEmerging
        {
            get { return isEmerging; }
        }

        private bool isHiding;
        private float hideTimer;
        private Renderer[] hiddenRenderers;
        private bool[] rendererEnabledStates;
        private Collider[] hiddenColliders;
        private bool[] colliderEnabledStates;

        public bool IsHiding
        {
            get { return isHiding || (frogController != null && frogController.IsSubmerged); }
        }

        private string playerIssue;
        private string cubIssue;
        private string burrowIssue;

        private AgentGrounding grounding;

        private void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            navigationAcceleration = agent.acceleration;
            grounding = new AgentGrounding(agent);
            agent.updateRotation = false;
            body = GetComponent<Collider>();
            frogController = GetComponent<FrogController>();
        }

        internal Quaternion DebugFacing(Vector3 forward) =>
            Quaternion.LookRotation(forward) * Quaternion.Euler(0f, modelYawOffset, 0f);

        private void OnEnable()
        {
            if (frogController != null)
                frogController.CancelEscape();
            RestoreEmergencePosition();
            RestoreHiddenComponents();
            isHiding = false;
            hideTimer = 0f;
            initialized = false;
            caught = false;
            isWandering = false;
            isFleeing = false;
            idleTurn = Vector3.zero;

            ClearDetection();
            ResetEscapePace();
            referenceTimer = 0f;

            burrow = null;
        }

        private void LateUpdate()
        {
            grounding.Fit();
            UpdateDetectionIndicator();
            UpdateAnimation();

            if (!initialized || !IsAgentReady() || isHiding || IsWaterEscaping || (frogController != null && frogController.IsShoreHopping))
                return;

            // standing still it can slowly turn to the side before the next walk
            FaceDirection(agent.velocity.sqrMagnitude > 0.01f ? agent.velocity : idleTurn);
        }

        private void UpdateAnimation()
        {
            if (animator == null)
                return;

            float speed = agent.velocity.magnitude;
            bool moving = speed > MinAnimatedSpeed;
            animator.SetBool(MovingParameter, moving);
            if (moving)
                animator.SetFloat(SpeedParameter, Mathf.Clamp(speed, data.HopSpeed, MaxAnimatedSpeed));
        }

        // when a chicken is caught, all the other chickens of the yard show red for a few seconds
        private const float YardAlarmDuration = 5f;

        internal void ShowAlarm(float seconds) => alarmShownUntil = Time.time + seconds;

        private void ShowYardAlarm()
        {
            var hunter = chickenYard != null ? GetComponentInParent<StayClose.Game.Hunter.HunterController>() : null;
            if (hunter == null) return;
            foreach (PreyController chicken in hunter.Chickens)
                if (chicken != null && chicken != this) chicken.ShowAlarm(YardAlarmDuration);
        }

        private void UpdateDetectionIndicator()
        {
            escapeIndicatorProgress = sensesThreat
                ? 0f
                : Mathf.MoveTowards(escapeIndicatorProgress, 0f, Time.deltaTime / SuspicionDecayTime);
            float progress = isFleeing || Time.time < alarmShownUntil ? 1f : Mathf.Max(suspicion, escapeIndicatorProgress);
            if (!initialized || caught || IsHiding || !IsActive(player)
                || (frogController != null && frogController.IsReturning) || progress <= 0f)
            {
                if (detectionIndicator != null)
                    detectionIndicator.Hide();
                return;
            }

            if (detectionIndicator == null)
                detectionIndicator = DetectionIndicator.Create(transform, body);
            detectionIndicator.Show(progress);
        }

        private void FaceDirection(Vector3 direction)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f)
                return;

            Quaternion rotation = Quaternion.LookRotation(direction) * Quaternion.Euler(0f, modelYawOffset, 0f);
            // the turn slows down near the end so it never stops abruptly
            float turnSpeed = Mathf.Min(agent.angularSpeed, Quaternion.Angle(transform.rotation, rotation) * 5f + 20f);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, rotation, turnSpeed * Time.deltaTime);
        }

        private void Update()
        {
            if (data == null)
            {
                Debug.LogError(name + ": Assign a Prey Data asset to this prefab.", this);

                StopAgent();

                enabled = false;

                return;
            }

            // retry lookups so spawned or replaced scene objects can be found
            referenceTimer -= Time.unscaledDeltaTime;

            if (referenceTimer <= 0f)
            {
                referenceTimer = 1f;
                RefreshSceneReferences();
            }

            if (IsWaterEscaping)
            {
                bool wasSheltered = frogController.IsSubmerged || frogController.IsReturning;
                if (Time.deltaTime > 0f && !wasSheltered)
                    UpdateDetection();
                frogController.TickEscape(data, player, cub);
                if (!frogController.IsEscaping)
                    FinishEscape(!wasSheltered);
                return;
            }

            if (frogController != null && frogController.IsShoreHopping &&
                (data.EscapeMode != PreyEscapeMode.Water || !IsAgentReady()))
                frogController.CancelEscape();

            if (isHiding)
            {
                if (isEmerging)
                    UpdateEmergence();
                else
                    UpdateHiding();
                return;
            }

            if (!IsAgentReady())
            {
                if (!navMeshWarning)
                {
                    Debug.LogWarning(name + ": Place this agent on a baked NavMesh with a matching Agent Type. Waiting for navigation.", this);
                }

                navMeshWarning = true;

                initialized = false;

                return;
            }

            navMeshWarning = false;

            if (!IsActive(player))
            {
                StopAgent();

                return;
            }

            if (!initialized)
            {
                initialized = true;

                homePosition = transform.position;

                agent.stoppingDistance = 0.15f;
                agent.autoBraking = agent.autoBraking && !data.Hops;

                isFleeing = false;
                ClearDetection();

                BeginPause();
            }

            if (Time.deltaTime <= 0f)
                return;

            Transform threat = UpdateDetection();

            if (isFleeing)
            {
                UpdateFlee();

                return;
            }

            if (suspicion >= 1f)
            {
                Flee();
                return;
            }

            if (threat != null && (frogController == null || !frogController.IsShoreHopping))
            {
                if (isWandering) BeginPause();
                idleTurn = Vector3.zero;
                FaceDirection(threat.position - transform.position);
                return;
            }

            if (idleCalls.HasClips && Time.time >= nextCall)
            {
                bool near = IsActive(player) && FlatDistanceSquared(transform.position, player.position) < callDistance * callDistance;
                if (nextCall > 0f && near && Time.time - lastIdleCall > 0.7f)
                {
                    AudioController.PlaySpatial(ref voice, transform, idleCalls.Next(), Random.Range(0.27f, 0.35f) * callVolume,
                        maxDistance: callDistance, pitch: AudioController.RandomPitch(0.1f));
                    lastIdleCall = Time.time;
                }
                nextCall = Time.time + Random.Range(idleCallInterval.x, idleCallInterval.y);
            }

            if (data.EscapeMode == PreyEscapeMode.Water)
            {
                EnsureFrogController();
                frogController.TickShore(data, homePosition, modelYawOffset);
                return;
            }

            if (isWandering)
            {
                if (data.Hops)
                    UpdateHopping();
                else if (HasArrived() || (!agent.pathPending && (!agent.hasPath || agent.pathStatus != NavMeshPathStatus.PathComplete)))
                {
                    BeginPause();
                }

                return;
            }

            pauseTimer -= Time.deltaTime;

            if (pauseTimer <= 0f)
                BeginWander();
        }

        private void RefreshSceneReferences()
        {
            if (!IsActive(player))
            {
                player = FindUniqueTagged(SceneReferences.PlayerTag, true, ref playerIssue);
                playerMovement = null;
                playerBody = null;
            }
            if (player != null)
            {
                if (playerMovement == null) player.TryGetComponent(out playerMovement);
                if (playerBody == null) player.TryGetComponent(out playerBody);
            }

            if (reactsToCub)
            {
                if (!IsActive(cub))
                {
                    cub = FindUniqueTagged(SceneReferences.CubTag, false, ref cubIssue);
                    cubBody = null;
                }
                if (cub != null && cubBody == null) cub.TryGetComponent(out cubBody);
            }

            // only burrow prey depend on MouseBurrow tags or objects
            if (data.EscapeMode != PreyEscapeMode.Burrow)
                return;

            try
            {
                GameObject[] matches = SceneReferences.FindTaggedThisFrame(SceneReferences.MouseBurrowTag);
                if (matches == burrowObjects) return;
                burrowObjects = matches;
                if (burrows.Length != matches.Length) burrows = new Transform[matches.Length];

                for (int i = 0; i < matches.Length; i++)
                    burrows[i] = matches[i].transform;

                ReportOnce(ref burrowIssue, matches.Length == 0 ? "No active objects tagged 'MouseBurrow'. Using open-ground escape until burrows are available." : null);
            }
            catch (UnityException)
            {
                burrows = new Transform[0];

                ReportOnce(ref burrowIssue, "Define the 'MouseBurrow' tag and assign it to burrow entrances.");
            }
        }

        private Transform FindUniqueTagged(string tag, bool required, ref string issue)
        {
            try
            {
                GameObject[] matches = SceneReferences.FindTaggedThisFrame(tag);

                if (matches.Length == 1)
                {
                    issue = null;
                    return matches[0].transform;
                }

                ReportOnce(ref issue, matches.Length == 0 && !required ? null : "Expected one active object tagged '" + tag + "', found " + matches.Length + ". Will retry.");
            }
            catch (UnityException)
            {
                ReportOnce(ref issue, "Define the '" + tag + "' tag in Tags and Layers.");
            }

            return null;
        }

        private void ReportOnce(ref string previous, string message)
        {
            if (message != null && message != previous)
                Debug.LogWarning(name + ": " + message, this);

            previous = message;
        }

        private void UpdateHopping()
        {
            hopTimer -= Time.deltaTime;
            if (agent.isStopped)
            {
                if (hopTimer > 0f)
                    return;

                agent.isStopped = false;
                hopTimer = RandomIn(data.HopTime);
                return;
            }

            bool arriving = !agent.pathPending && agent.remainingDistance < HopLength;
            if ((hopTimer > 0f && !arriving) || !IsLanding())
                return;

            if (animator != null)
            {
                animator.SetFloat(SpeedParameter, 0f);
                animator.CrossFadeInFixedTime(IdleState, LandingBlend);
            }
            agent.velocity = Vector3.zero;
            if (arriving)
            {
                BeginPause();
                return;
            }

            agent.isStopped = true;
            hopTimer = RandomIn(data.HopRest);
        }

        private bool IsLanding()
        {
            if (animator == null || agent.velocity.magnitude <= MinAnimatedSpeed)
                return HasArrived();

            AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
            return state.shortNameHash == RunState
                && state.normalizedTime % 1f + Time.deltaTime / state.length >= LandingPhase;
        }

        private static float RandomIn(Vector2 range) => Random.Range(range.x, range.y);

        // where the animal's head looks, without the model offset
        private Vector3 LookDirection => Vector3.ProjectOnPlane(
            Quaternion.AngleAxis(-modelYawOffset, Vector3.up) * transform.forward, Vector3.up).normalized;

        private void BeginPause()
        {
            StopAgent();

            isWandering = false;

            pauseTimer = Random.Range(data.MinPauseDuration, data.MaxPauseDuration);
        }

        private void BeginWander()
        {
            // try some random points around the home position until we find a valid one
            for (int attempt = 0; attempt < 8; attempt++)
            {
                Vector2 offset = Random.insideUnitCircle * data.WanderRadius;

                Vector3 candidate = homePosition + new Vector3(offset.x, 0f, offset.y);
                if (wanderAhead)
                    candidate = transform.position + Quaternion.AngleAxis(Random.Range(-90f, 90f), Vector3.up)
                        * LookDirection * Random.Range(0.5f, data.WanderRadius);

                if (TryMoveTo(candidate, data.Hops ? data.HopSpeed : data.WanderingSpeed, true))
                {
                    isWandering = true;
                    idleTurn = Vector3.zero;
                    hopTimer = RandomIn(data.HopTime);

                    return;
                }
            }

            // at the edge of its area it first turns 90 degrees toward home, then walks on
            if (wanderAhead)
            {
                Vector3 side = Vector3.Cross(Vector3.up, LookDirection);
                idleTurn = Vector3.Dot(side, homePosition - transform.position) >= 0f ? side : -side;
            }

            // if we can't find a valid point, pause and try again later
            BeginPause();
        }

        public void Flee()
        {
            if (!isActiveAndEnabled || caught || isHiding || IsWaterEscaping || isFleeing || data == null || !IsAgentReady())
            {
                return;
            }

            isWandering = false;
            isFleeing = true;
            if (voice != null) voice.Stop();
            AudioController.PlaySpatial(ref voice, transform, alarmCalls.Next(), 0.6f * callVolume,
                maxDistance: 35f, pitch: AudioController.RandomPitch(0.08f));
            nextCall = 0f;

            ResetEscapePace();
            StartEscapeRun();
            fleeRepathTimer = 0f;

            if (data.EscapeMode == PreyEscapeMode.Water)
            {
                EnsureFrogController();
                frogController.TryBeginEscape(data, player, cub, modelYawOffset);
            }
            else
            {
                fleeRepathTimer = 0.25f;
                RefreshFleePath();
            }
        }

        private void EnsureFrogController()
        {
            if (frogController == null)
                frogController = GetComponent<FrogController>();
            if (frogController == null)
                frogController = gameObject.AddComponent<FrogController>();
        }

        private void UpdateFlee()
        {
            if (data.EscapeMode == PreyEscapeMode.Water)
            {
                fleeRepathTimer -= Time.deltaTime;
                if (fleeRepathTimer <= 0f)
                {
                    fleeRepathTimer = 0.5f;
                    EnsureFrogController();
                    if (!frogController.TryBeginEscape(data, player, cub, modelYawOffset))
                        StopAgent();
                }
                return;
            }

            if (data.EscapeMode == PreyEscapeMode.RunAway)
            {
                bool wasWalking = IsEscapeWalking;
                if (UpdateOpenEscapePace(true))
                {
                    FinishEscape(showIndicatorDecay: true);
                    return;
                }

                if (wasWalking != IsEscapeWalking)
                {
                    fleeRepathTimer = 0f;
                }
            }
            else if (burrow != null && IsBurrowBlocked(burrow))
            {
                // if burrow occupied by fox or cub, forget it and try to find another one
                burrow = null;
                fleeRepathTimer = 0f;
            }

            agent.speed = EscapeSpeed;
            agent.acceleration = IsEscapeWalking ? navigationAcceleration
                : Mathf.Max(navigationAcceleration, runAcceleration.AccelerationFloor);

            if (data.EscapeMode == PreyEscapeMode.Burrow && !IsBurrowBlocked(burrow) && HasArrived())
            {
                if (!isBurrowDetour)
                {
                    HideInBurrow();
                    return;
                }
                fleeRepathTimer = 0f;
            }

            fleeRepathTimer -= Time.deltaTime;

            if (fleeRepathTimer <= 0f)
            {
                fleeRepathTimer = 0.25f;
                RefreshFleePath();
            }
        }

        private void StartEscapeRun()
        {
            float currentSpeed = data.EscapeMode == PreyEscapeMode.Water && frogController != null
                ? frogController.CurrentHopSpeed
                : agent.velocity.magnitude;
            runAcceleration.Begin(currentSpeed, data.RunSpeed);
        }

        internal void ResumeRunToWater()
        {
            if (IsEscapeWalking)
                runAcceleration.Begin(0f, data.RunSpeed);
            ResetEscapePace();
        }

        internal void ResetEscapePace()
        {
            IsEscapeWalking = false;
            calmTimer = 0f;
        }

        internal bool UpdateOpenEscapePace(bool canChangePace)
        {
            float safeDistance = Mathf.Max(data.SafeDistance, data.DetectionDistance + 1f);
            if (ThreatDistanceSquared(transform.position) < safeDistance * safeDistance ||
                sensesThreat)
            {
                if (IsEscapeWalking)
                    StartEscapeRun();
                ResetEscapePace();
                return false;
            }

            calmTimer += Time.deltaTime;
            if (!canChangePace || calmTimer < data.CalmDownDuration)
                return false;

            if (IsEscapeWalking)
            {
                ResetEscapePace();
                return true;
            }

            IsEscapeWalking = true;
            calmTimer = 0f;
            return false;
        }

        private void HideInBurrow()
        {
            hiddenBodyHeight = body != null && body.enabled
                ? Mathf.Max(0.1f, body.bounds.extents.y * 2f)
                : 0.25f;
            StopAgent();
            isHiding = true;
            isFleeing = false;
            isWandering = false;
            ClearDetection();
            calmTimer = 0f;
            hideTimer = Mathf.Max(0.1f, data.BurrowHideDuration);

            // keep this object active so its hiding timer can continue running
            hiddenRenderers = GetComponentsInChildren<Renderer>(true);
            rendererEnabledStates = new bool[hiddenRenderers.Length];
            
            for (int i = 0; i < hiddenRenderers.Length; i++)
            {
                rendererEnabledStates[i] = hiddenRenderers[i].enabled;
                hiddenRenderers[i].enabled = false;
            }

            hiddenColliders = GetComponentsInChildren<Collider>(true);
            colliderEnabledStates = new bool[hiddenColliders.Length];
            
            for (int i = 0; i < hiddenColliders.Length; i++)
            {
                colliderEnabledStates[i] = hiddenColliders[i].enabled;
                hiddenColliders[i].enabled = false;
            }
        }

        private void UpdateHiding()
        {
            if (Time.deltaTime <= 0f)
                return;

            hideTimer = Mathf.Max(0f, hideTimer - Time.deltaTime);
            
            if (hideTimer > 0f || !IsActive(player) || !IsAgentReady())
                return;

            Vector3 entrance = IsActive(burrow) ? burrow.position : transform.position;
            
            float dangerDistanceSquared = burrowDangerRadius * burrowDangerRadius;

            // wait inside while the player or cub is close to the entrance
            if ((IsActive(player) && FlatDistanceSquared(player.position, entrance) <= dangerDistanceSquared) ||
                (IsActive(cub) && FlatDistanceSquared(cub.position, entrance) <= dangerDistanceSquared))
                return;

            BeginEmergence(entrance);
        }

        private void BeginEmergence(Vector3 entrance)
        {
            StopAgent();
            
            emergenceExit = transform.position;
            emergenceNavigationPosition = agent.nextPosition;
            emergenceUpdatedPosition = agent.updatePosition;
            
            emergenceElapsed = 0f;
            emergenceSurface = new Vector3(entrance.x, emergenceExit.y, entrance.z);

            float dangerDistanceSquared = burrowDangerRadius * burrowDangerRadius;
            
            if (IsThreatNearEmergence(player, dangerDistanceSquared) ||
                IsThreatNearEmergence(cub, dangerDistanceSquared))
                return;

            isEmerging = true;

            // keep navigation at its valid position while the visible body emerges from the hole
            agent.updatePosition = false;
            
            emergenceStart = emergenceSurface - Vector3.up * hiddenBodyHeight;
            
            transform.position = emergenceStart;

            Vector3 outward = emergenceExit - emergenceSurface;
            outward.y = 0f;
            
            if (outward.sqrMagnitude > 0.0001f)
            {
                transform.rotation = Quaternion.LookRotation(outward) *
                    Quaternion.Euler(0f, modelYawOffset, 0f);
            }

            // colliders remain disabled until the body reaches the navigable exit
            RestoreHiddenRenderers();
        }

        private void UpdateEmergence()
        {
            if (Time.deltaTime <= 0f)
                return;

            float dangerDistanceSquared = burrowDangerRadius * burrowDangerRadius;
            if (!IsActive(player) || !IsAgentReady() ||
                IsThreatNearEmergence(player, dangerDistanceSquared) ||
                IsThreatNearEmergence(cub, dangerDistanceSquared))
            {
                AbortEmergence();
               
                return;
            }

            emergenceElapsed += Time.deltaTime;
            float progress = Mathf.Clamp01(emergenceElapsed / Mathf.Max(0.05f, burrowEmergeDuration));

            // rise at the center first, then move smoothly toward the navigable exit
            if (progress < 0.5f)
            {
                float t = progress * 2f;
                t = t * t * (3f - 2f * t);
                transform.position = Vector3.Lerp(emergenceStart, emergenceSurface, t);
            }
            else
            {
                float t = (progress - 0.5f) * 2f;
                t = t * t * (3f - 2f * t);
                transform.position = Vector3.Lerp(emergenceSurface, emergenceExit, t);
            }

            if (progress < 1f)
                return;

            RestoreEmergencePosition();
            RestoreHiddenComponents();
            
            isHiding = false;
            burrow = null;
            homePosition = transform.position;
            ClearDetection();
            calmTimer = 0f;
            
            BeginPause();
        }

        private bool IsThreatNearEmergence(Transform threat, float dangerDistanceSquared)
        {
            return IsActive(threat) &&
                (FlatDistanceSquared(threat.position, emergenceSurface) <= dangerDistanceSquared ||
                 FlatDistanceSquared(threat.position, emergenceExit) <= dangerDistanceSquared);
        }

        private void AbortEmergence()
        {
            if (hiddenRenderers != null)
            {
                for (int i = 0; i < hiddenRenderers.Length; i++)
                {
                    if (hiddenRenderers[i] != null)
                        hiddenRenderers[i].enabled = false;
                }
            }

            RestoreEmergencePosition();
            hideTimer = 0f;
        }

        private void RestoreEmergencePosition()
        {
            if (!isEmerging)
                return;

            transform.position = emergenceExit;
            if (agent != null)
            {
                if (IsAgentReady())
                    agent.nextPosition = emergenceNavigationPosition;
                agent.updatePosition = emergenceUpdatedPosition;
            }

            isEmerging = false;
            emergenceElapsed = 0f;
        }

        private void RestoreHiddenRenderers()
        {
            if (hiddenRenderers != null)
            {
                for (int i = 0; i < hiddenRenderers.Length; i++)
                {
                    if (hiddenRenderers[i] != null)
                        hiddenRenderers[i].enabled = rendererEnabledStates[i];
                }
            }
        }

        private void RestoreHiddenComponents()
        {
            RestoreHiddenRenderers();

            if (hiddenColliders != null)
            {
                for (int i = 0; i < hiddenColliders.Length; i++)
                {
                    if (hiddenColliders[i] != null)
                        hiddenColliders[i].enabled = colliderEnabledStates[i];
                }
            }

            hiddenRenderers = null;
            rendererEnabledStates = null;
            
            hiddenColliders = null;
            colliderEnabledStates = null;
        }

        private void RefreshFleePath()
        {
            BurrowRoute lastResort = default;
            if (data.EscapeMode == PreyEscapeMode.Burrow)
            {
                BurrowRoute safeRoute = FindBurrowRoute(out lastResort);
                if (TryFollowBurrowRoute(safeRoute))
                    return;

                burrow = null;
            }

            if (TryFleeWithoutBurrow() || TryFollowBurrowRoute(lastResort))
                return;

            StopAgent();
        }

        private BurrowRoute FindBurrowRoute(out BurrowRoute lastResort)
        {
            BurrowRoute shortest = new BurrowRoute { Length = Mathf.Infinity };
            lastResort = shortest;

            foreach (Transform entrance in burrows)
            {
                if (IsBurrowBlocked(entrance) || !TryCalculatePath(entrance.position))
                    continue;

                Vector3[] corners = path.corners;
                Vector3 goal = corners[corners.Length - 1];
                float length = PathLength(corners);
                bool blockedByPlayer = !HasThreatClearance(corners, player);
                bool blockedByCub = !HasThreatClearance(corners, cub);
                if (!blockedByPlayer && !blockedByCub)
                {
                    if (length < shortest.Length)
                        shortest = new BurrowRoute { Entrance = entrance, FirstGoal = goal, Length = length };
                    continue;
                }

                if (length < lastResort.Length)
                    lastResort = new BurrowRoute { Entrance = entrance, FirstGoal = goal, Length = length };

                if (blockedByPlayer)
                    ConsiderBurrowDetours(entrance, goal, player.position, ref shortest);
                if (blockedByCub)
                    ConsiderBurrowDetours(entrance, goal, cub.position, ref shortest);
            }

            return shortest;
        }

        private void ConsiderBurrowDetours(Transform entrance, Vector3 goal, Vector3 threat, ref BurrowRoute shortest)
        {
            Vector3 towardEntrance = goal - threat;
            towardEntrance.y = 0f;
            float detourOffset = threatAvoidanceRadius + 0.25f;
            Vector3 along = towardEntrance.normalized * detourOffset;
            Vector3 side = Vector3.Cross(Vector3.up, along);

            // Try both sides of the threat so the mouse can go around it without cutting through its range.
            for (int direction = -1; direction <= 1; direction += 2)
            {
                Vector3 middle = threat + side * direction;
                Vector3 near = middle - along;
                Vector3 far = middle + along;
                ConsiderBurrowDetour(entrance, goal, middle, null, ref shortest);
                ConsiderBurrowDetour(entrance, goal, near, null, ref shortest);
                ConsiderBurrowDetour(entrance, goal, far, null, ref shortest);
                ConsiderBurrowDetour(entrance, goal, near, far, ref shortest);
            }
        }

        private void ConsiderBurrowDetour(Transform entrance, Vector3 goal, Vector3 first, Vector3? second,
            ref BurrowRoute shortest)
        {
            if (!TryCalculatePath(first))
                return;

            Vector3[] corners = path.corners;
            Vector3 firstGoal = corners[corners.Length - 1];
            float arrivalTolerance = agent.stoppingDistance + 0.05f;
            if (FlatDistanceSquared(agent.nextPosition, firstGoal) <= arrivalTolerance * arrivalTolerance ||
                !IsEscapePathSafe(corners))
                return;

            NavMeshQueryFilter filter = GetNavMeshFilter();
            float length = PathLength(corners);
            Vector3 from = firstGoal;
            if (second.HasValue)
            {
                if (!NavMesh.SamplePosition(second.Value, out NavMeshHit waypoint, 1f, filter))
                    return;
                length += SafeBurrowLegLength(from, waypoint.position, filter);
                from = waypoint.position;
            }

            if (length >= shortest.Length)
                return;
            length += SafeBurrowLegLength(from, goal, filter);
            if (length < shortest.Length)
                shortest = new BurrowRoute { Entrance = entrance, FirstGoal = firstGoal, Length = length, UsesDetour = true };
        }

        private float SafeBurrowLegLength(Vector3 from, Vector3 goal, NavMeshQueryFilter filter)
        {
            if (burrowLegPath == null)
                burrowLegPath = new NavMeshPath();
            if (!NavMesh.CalculatePath(from, goal, filter, burrowLegPath) || burrowLegPath.status != NavMeshPathStatus.PathComplete)
                return Mathf.Infinity;

            Vector3[] corners = burrowLegPath.corners;
            return IsEscapePathSafe(corners) ? PathLength(corners) : Mathf.Infinity;
        }

        private bool TryFollowBurrowRoute(BurrowRoute route)
        {
            if (route.Entrance == null || !TryMoveTo(route.FirstGoal, EscapeRunSpeed, false))
                return false;

            burrow = route.Entrance;
            isBurrowDetour = route.UsesDetour;
            return true;
        }

        private static float PathLength(Vector3[] corners)
        {
            float length = 0f;
            for (int i = 1; i < corners.Length; i++)
                length += Vector3.Distance(corners[i - 1], corners[i]);
            return length;
        }

        private bool IsBurrowBlocked(Transform entrance)
        {
            return !IsActive(entrance) ||
                (IsActive(player) && FlatDistanceSquared(player.position, entrance.position) <= burrowDangerRadius * burrowDangerRadius) ||
                (IsActive(cub) && FlatDistanceSquared(cub.position, entrance.position) <= burrowDangerRadius * burrowDangerRadius);
        }

        private bool TryFleeWithoutBurrow()
        {
            Vector3 current = transform.position;
            Transform threat = IsRelevantThreat(player) ? player : null;

            if (IsRelevantThreat(cub) && (threat == null || FlatDistanceSquared(current, cub.position) < FlatDistanceSquared(current, threat.position)))
            {
                threat = cub;
            }

            if (threat == null)
                return false;

            Vector3 away = current - threat.position;
            away.y = 0f;

            if (away.sqrMagnitude < 0.001f)
                away = Vector3.forward;

            away.Normalize();

            float currentSafety = ThreatDistanceSquared(current);

            float targetSpeed = IsEscapeWalking ? data.WalkSpeed : data.RunSpeed;
            float brakingDistance = targetSpeed * targetSpeed / (2f * Mathf.Max(0.1f, navigationAcceleration));
            float runDistance = brakingDistance + targetSpeed * 0.25f;
            float distance = Mathf.Max(fallbackFleeDistance, runDistance);
            float speed = EscapeSpeed;

            // Try a longer path at high speed, then use the usual fallback distances.
            int attempts = distance > fallbackFleeDistance ? 4 : 3;
            for (int attempt = 0; attempt < attempts; attempt++)
            {
                foreach (float angle in EscapeAngles)
                {
                    Vector3 direction = Quaternion.Euler(0f, angle, 0f) * away;

                    if (!TryCalculatePath(
                        current + direction * distance))
                    {
                        continue;
                    }

                    Vector3[] corners = path.corners;
                    Vector3 goal = corners[corners.Length - 1];

                    // reject goals too close to the current position or not farther from nearby threats
                    if (FlatDistanceSquared(current, goal) < 0.25f || ThreatDistanceSquared(goal) <= currentSafety + 0.01f || !IsEscapePathSafe(corners))
                    {
                        continue;
                    }

                    if (ApplyPath(goal, speed))
                        return true;
                }

                distance = distance > fallbackFleeDistance ? fallbackFleeDistance : distance * 0.5f;
            }

            return false;
        }

        private bool IsEscapePathSafe(Vector3[] corners)
        {
            bool allowCloserStart = data.EscapeMode != PreyEscapeMode.Burrow;
            return HasThreatClearance(corners, player, allowCloserStart) &&
                HasThreatClearance(corners, cub, allowCloserStart);
        }

        private bool HasThreatClearance(Vector3[] corners, Transform threat, bool allowCloserStart = false)
        {
            if (!IsRelevantThreat(threat))
                return true;

            Vector2 center = new Vector2(threat.position.x, threat.position.z);
            float clearance = threatAvoidanceRadius;
            if (allowCloserStart)
                clearance = Mathf.Min(clearance, Mathf.Max(0f,
                    Mathf.Sqrt(FlatDistanceSquared(transform.position, threat.position)) - 0.05f));
            float radiusSquared = clearance * clearance;

            for (int i = 1; i < corners.Length; i++)
            {
                Vector2 start = new Vector2(corners[i - 1].x, corners[i - 1].z);
                Vector2 end = new Vector2(corners[i].x, corners[i].z);
                // A mouse already inside the circle can move out without getting any closer.
                float clearanceSquared = allowCloserStart
                    ? radiusSquared
                    : Mathf.Min(radiusSquared, (center - start).sqrMagnitude) - 0.0001f;
                if (DistanceToSegmentSquared(center, start, end) < clearanceSquared)
                    return false;
            }

            return true;
        }

        private static float DistanceToSegmentSquared(Vector2 point, Vector2 start, Vector2 end)
        {
            Vector2 segment = end - start;
            float lengthSquared = segment.sqrMagnitude;
            float fraction = lengthSquared > 0.0001f
                ? Mathf.Clamp01(Vector2.Dot(point - start, segment) / lengthSquared)
                : 0f;
            return (point - (start + segment * fraction)).sqrMagnitude;
        }

        private bool TryMoveTo(Vector3 target, float speed, bool wandering)
        {
            if (!TryCalculatePath(target))
                return false;

            Vector3[] corners = path.corners;
            Vector3 goal = corners[corners.Length - 1];

            // exclude points that are too close to the current position to avoid jittery movement
            if (wandering &&
                (FlatDistanceSquared(goal, homePosition) > data.WanderRadius * data.WanderRadius || (goal - transform.position).sqrMagnitude < 0.09f))
            {
                return false;
            }

            return ApplyPath(goal, speed);
        }

        private bool TryCalculatePath(Vector3 target)
        {
            if (!IsAgentReady())
                return false;

            // the NavMeshPath may be lost after recompiling in Play Mode
            if (path == null)
                path = new NavMeshPath();

            NavMeshHit hit;

            NavMeshQueryFilter filter = GetNavMeshFilter();
            return NavMesh.SamplePosition(target, out hit, 1f, filter) &&
                agent.CalculatePath(hit.position, path) &&
                path.status == NavMeshPathStatus.PathComplete &&
                path.corners.Length >= 2;
        }

        private NavMeshQueryFilter GetNavMeshFilter()
        {
            return new NavMeshQueryFilter
            {
                agentTypeID = agent.agentTypeID,
                areaMask = agent.areaMask
            };
        }

        private bool ApplyPath(Vector3 goal, float speed)
        {
            if (!IsAgentReady() || path == null)
                return false;

            agent.speed = speed;
            agent.isStopped = false;

            if (!agent.SetPath(path))
            {
                agent.isStopped = true;
                return false;
            }

            destination = goal;

            return true;
        }

        private Transform UpdateDetection()
        {
            if (catchBlocked && chickenYard == null)
            {
                ClearDetection();
                return null;
            }

            if (chickenYard != null)
            {
                playerOnYardNavigation = IsOnYardNavigation(player);
                cubOnYardNavigation = IsOnYardNavigation(cub);
            }

            bool playerClose = false;
            bool cubClose = false;
            bool playerInRange = IsRelevantThreat(player);
            bool seesPlayer = playerInRange && CanSeeTarget(player, out playerClose);
            // crouching in tall grass hides the fox from prey even after it was noticed, the hunter still sees it
            if (seesPlayer && playerMovement != null && playerMovement.IsHiddenInGrass())
            {
                seesPlayer = false;
                playerClose = false;
            }
            bool seesCub = IsRelevantThreat(cub) && CanSeeTarget(cub, out cubClose);
            // frogs are deaf, they notice the fox only by sight
            bool deaf = data.EscapeMode == PreyEscapeMode.Water;
            FootstepDetection footsteps = playerInRange && playerMovement != null && !deaf
                ? playerMovement.GetFootstepDetection(transform.position, data.DetectionDistance, data.CloseSightRange)
                : FootstepDetection.None;
            bool hearsPlayer = footsteps != FootstepDetection.None;
            sensesThreat = seesPlayer || seesCub || hearsPlayer;

            if (sensesThreat)
            {
                bool close = playerClose || cubClose;
                float seconds = close ? CloseDetectionTime : data.DetectionTime;
                if (seesPlayer && !seesCub && !close && !hearsPlayer
                    && playerMovement != null && playerMovement.IsCrouching())
                    seconds *= data.CrouchDetectionTimeMultiplier;
                if ((seesPlayer || hearsPlayer) && !seesCub && playerMovement != null)
                    seconds *= playerMovement.GetCoverDetectionMultiplier();

                suspicion = footsteps == FootstepDetection.Immediate || seconds <= 0f
                    ? 1f
                    : Mathf.MoveTowards(suspicion, 1f, Time.deltaTime / seconds);
            }
            else
            {
                suspicion = Mathf.MoveTowards(suspicion, 0f, Time.deltaTime / SuspicionDecayTime);
            }

            if (seesPlayer || hearsPlayer) return player;
            return seesCub ? cub : null;
        }

        internal void SetChickenYard(CoopDefenses yard) => chickenYard = yard;

        private bool IsOnYardNavigation(Transform target)
        {
            if (!IsActive(target) || !chickenYard.IsInsideYard(target.position, YardEdgeInset))
                return false;

            var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
            return NavMesh.SamplePosition(target.position, out NavMeshHit hit, YardNavigationTolerance, filter)
                && chickenYard.IsInsideYard(hit.position, YardEdgeInset);
        }

        private bool IsRelevantThreat(Transform threat) => IsActive(threat) && (chickenYard == null
            || (threat == player ? playerOnYardNavigation : cubOnYardNavigation));

        private void FinishEscape(bool showIndicatorDecay)
        {
            isFleeing = false;
            isWandering = false;
            ClearDetection();
            escapeIndicatorProgress = showIndicatorDecay ? 1f : 0f;
            homePosition = transform.position;
            if (IsAgentReady())
                BeginPause();
        }

        private void ClearDetection()
        {
            suspicion = 0f;
            escapeIndicatorProgress = 0f;
            sensesThreat = false;
        }

        private bool CanSeeTarget(Transform target, out bool close)
        {
            close = false;
            if (!IsActive(target) || data == null)
                return false;

            Collider targetBody = GetSightCollider(target);
            
            bool hasBody = body != null && body.enabled;
            bool hasTargetBody = targetBody != null && targetBody.enabled;

            Vector3 preyPosition = hasBody ? body.bounds.center : transform.position;
            Vector3 targetPosition = hasTargetBody ? targetBody.bounds.center : target.position;
            Vector3 forward = Quaternion.AngleAxis(-modelYawOffset, Vector3.up) * transform.forward;
            if (!PhysicsQueries.IsInsideViewCone(forward, targetPosition - preyPosition, data.FieldOfView))
                return false;

            Vector3 nearTarget = hasTargetBody ? targetBody.ClosestPoint(preyPosition) : targetPosition;
            Vector3 nearPrey = hasBody ? body.ClosestPoint(nearTarget) : preyPosition;
            float distanceSquared = FlatDistanceSquared(nearTarget, nearPrey);
            if (distanceSquared > data.DetectionDistance * data.DetectionDistance || !HasClearSight(target, targetPosition))
                return false;

            close = data.CloseSightRange > 0f && distanceSquared <= data.CloseSightRange * data.CloseSightRange;
            return true;
        }

        public bool HasLineOfSightTo(Transform target)
        {
            if (!IsActive(target))
                return false;

            Collider targetBody = GetSightCollider(target);

            Vector3 point = targetBody != null && targetBody.enabled ? targetBody.bounds.center : target.position;
            return HasClearSight(target, point);
        }

        private Collider GetSightCollider(Transform target)
        {
            if (target == player) return playerBody;
            if (target == cub) return cubBody;
            return target.GetComponent<Collider>();
        }

        private bool HasClearSight(Transform target, Vector3 point)
        {
            Vector3 eye = body != null && body.enabled ? body.bounds.center + Vector3.up * body.bounds.extents.y * 0.5f : transform.position + Vector3.up * 0.1f;
            Vector3 direction = point - eye;
            float distance = direction.magnitude;

            if (distance < 0.001f)
                return true;

            var ray = new Ray(eye, direction / distance);
            RaycastHit[] hits = PhysicsQueries.Raycast(ray, distance, sightHits, out int count,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Transform hitObject = hits[i].collider.transform;

                // ignore colliders that belong to the prey itself or the target
                if (hitObject == transform || hitObject.IsChildOf(transform) || hitObject == target || hitObject.IsChildOf(target))
                {
                    continue;
                }

                return false;
            }

            return true;
        }

        public float GetDetectionLevel()
        {
            return isFleeing ? 1f : suspicion;
        }

        internal void CalmDown()
        {
            isFleeing = false;
            calmTimer = 0f;
            ClearDetection();
            BeginPause();
        }

        public bool IsFleeing()
        {
            return isFleeing;
        }

        public Collider GetBodyCollider()
        {
            return body;
        }

        public bool CanBeCaught()
        {
            return initialized &&
                (frogController == null || frogController.CanBeCaughtOnShore) &&
                !isHiding &&
                !caught &&
                !catchBlocked &&
                isActiveAndEnabled;
        }

        public void SetCatchBlocked(bool blocked) => catchBlocked = blocked;

        public bool TryCatch() => TryCatch(null);

        // the cub puts its catch into its own inventory, otherwise the loot goes to the mother
        internal bool TryCatch(ItemContainer catcher)
        {
            if (!CanBeCaught())
                return false;

            if (data == null || data.LootItem == null)
            {
                Debug.LogWarning(name + ": PreyData nema priradeny lootItem.", this);
                return false;
            }
            var item = new ItemInstance(data.LootItem);
            PlayerInventory inventory = null;
            if (catcher == null)
                SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out inventory, false);
            caught = true;
            bool stored = catcher != null ? catcher.TryAdd(item) : inventory != null && inventory.TryReceiveLoot(item);
            if (!stored)
            {
                if (!SceneReferences.TryFindUnique<WorldController>(SceneReferences.SystemsTag, this, out var world)
                    || !world.TrySpawnLoot(item, transform, out _))
                {
                    caught = false;
                    return false;
                }
            }

            gameObject.SetActive(false);
            if (inventory != null) inventory.ReportSuccessfulHunt();
            ShowYardAlarm();
            // the prey is destroyed, so the sound plays from its own object
            AudioClip death = catchCalls.HasClips ? catchCalls.Next() : alarmCalls.Next();
            AudioController.PlayAt(death, transform.position, catchVolume, 20f, catchPitch * AudioController.RandomPitch(0.06f));
            Destroy(gameObject);
            return true;
        }

        internal void PlayWaterSplash() =>
            AudioController.PlayAt(waterSplash, transform.position, 0.6f, 20f, AudioController.RandomPitch(0.08f));

        private float ThreatDistanceSquared(Vector3 point)
        {
            float distance = IsRelevantThreat(player) ? FlatDistanceSquared(point, player.position) : Mathf.Infinity;

            if (IsRelevantThreat(cub))
            {
                distance = Mathf.Min(distance, FlatDistanceSquared(point, cub.position));
            }

            return distance;
        }

        private static float FlatDistanceSquared(Vector3 a, Vector3 b)
        {
            Vector3 difference = a - b;

            // ignore vertical distance, we only care about horizontal proximity
            difference.y = 0f;

            return difference.sqrMagnitude;
        }

        private static bool IsActive(Transform value)
        {
            return value != null && value.gameObject.activeInHierarchy;
        }

        private bool HasArrived()
        {
            float tolerance = agent.stoppingDistance + 0.05f;

            return !agent.pathPending &&
                agent.remainingDistance <= tolerance &&
                (transform.position - destination).sqrMagnitude <= tolerance * tolerance;
        }

        private bool IsAgentReady()
        {
            return agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh;
        }

        private void StopAgent()
        {
            if (!IsAgentReady())
                return;

            agent.acceleration = navigationAcceleration;
            agent.isStopped = true;
            agent.ResetPath();
        }

        private void OnDisable()
        {
            if (detectionIndicator != null)
                detectionIndicator.Hide();
            
            if (frogController != null)
                frogController.CancelEscape();
            
            RestoreEmergencePosition();
            RestoreHiddenComponents();
            
            isHiding = false;
            hideTimer = 0f;
            
            StopAgent();
            
            initialized = false;
        }

        private void OnDestroy()
        {
            if (detectionIndicator != null)
                Destroy(detectionIndicator.gameObject);
        }
    }
}
