using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using StayClose.Game.Animals;
using StayClose.Game.Core;
using StayClose.Game.Player;
using StayClose.Game.Presentation;
using StayClose.Game.Save;
using StayClose.Game.Story;
using StayClose.Game.UI;
using StayClose.Game.World;

namespace StayClose.Game.Hunter
{
    [DisallowMultipleComponent]
    public class HunterController : MonoBehaviour
    {
        private enum State
        {
            Sitting,
            Sleeping,
            StrongAlarm,
            ChaseShoot,
            Search,
            Patrol,
            PostTheftSearch,
            ReturningHome,
            InvestigateFootsteps,
            InvestigateTrap,
            CheckingLoot,
            GorgeSearch,
            ReturningFromGorge,
            SearchTerritoryEdge,
            InvestigateCall,
            WakingFromLootFall
        }

        [Header("Objects Inside This Prefab")]
        [SerializeField] private NavMeshAgent actor;
        [SerializeField] private Animator animator;
        [SerializeField] private Transform coopPoint;
        [SerializeField] private Transform[] patrolPoints;
        [SerializeField] private Transform seat;

        [Header("Assets")]
        [SerializeField] private PreyController chickenPrefab;
        [SerializeField] private Material tracerMaterial;
        [Tooltip("Copy of the hunter texture with closed eyes, used while he sleeps or sits in his chair.")]
        [SerializeField] private Texture2D sleepingFace;

        [Header("Audio")]
        [Tooltip("Louder shout when he sees the mother or hears the chickens.")]
        [SerializeField] private AudioClip strongAlert;
        [Tooltip("Short 'Hm?' when he starts to suspect something or hears something.")]
        [SerializeField] private AudioClip weakAlert;
        [Tooltip("When he wakes up from sleep on his own.")]
        [SerializeField] private AudioClip yawn;
        [Tooltip("When he finds the loot stolen.")]
        [SerializeField] private AudioClip angry;
        [SerializeField] private AudioVariants grunts = new AudioVariants();
        [SerializeField] private AudioClip snoreLoop;
        [SerializeField] private AudioVariants leftSteps = new AudioVariants();
        [SerializeField] private AudioVariants rightSteps = new AudioVariants();
        [Tooltip("Pitch of the hunter's step recording, 1 keeps it as recorded.")]
        [SerializeField, HideInInspector, Range(0.5f, 1.5f)] private float stepPitch = 1f;
        [SerializeField] private AudioClip gunshot;
        [Tooltip("Gunshot heard from far away.")]
        [SerializeField] private AudioClip gunshotEcho;
        [SerializeField] private AudioVariants reloads = new AudioVariants();
        private AudioSource voice;
        private AudioSource steps;
        private AudioSource snore;
        private float stepTimer;
        private bool leftFootNext;
        private float legLength;
        private float nextGrunt;
        private float nextSuspicionVoice;
        private float reloadAt;
        // after a shot he keeps the gun at his cheek until the reload is over
        private float aimHoldUntil;
        private bool wantsToAim;
        private const float ReloadDuration = 1.1f;
        // after the first shot in a chase he fires again as soon as he sees the mother, at any distance
        private bool loadedForNextShot;
        private bool HoldsGunRaised => Time.time < aimHoldUntil;
        // how long the hunter still knows where the mother is after losing sight of her
        private const float LoseTrackTime = 0.5f;
        private const float PlayerSearchDuration = 12f;

        [Header("Kreslo")]
        [Tooltip("How far the chair rocks forward and back in degrees.")]
        [SerializeField, HideInInspector, Range(0f, 10f)] private float rockAngle = 3f;
        [SerializeField, HideInInspector, Min(0.5f)] private float rockPeriod = 2.8f;
        private Quaternion seatRestRotation;
        private float rockTime;
        private float rockWeight;
        private float seatBlend;
        private SkinnedMeshRenderer body;
        private int faceMaterial = -1;
        private MaterialPropertyBlock faceBlock;
        private bool eyesClosed;

        [Header("Movement")]
        [SerializeField, HideInInspector, Min(0.1f)] private float wanderingSpeed = 1f;
        [SerializeField, Min(0.1f)] private float walkSpeed = 1.4f;
        [SerializeField, Min(0.1f)] private float chaseSpeed = 3f;
        [SerializeField, HideInInspector, Min(0.1f)] private float alarmSpeed = 2f;
        [Tooltip("Lowest speed while the orange detection mark is above him, he walks in the fast pose.")]
        [SerializeField, HideInInspector, Min(0.1f)] private float suspiciousSpeed = 2f;
        [SerializeField, InspectorName("Territory Radius (m)"), Min(5f)] private float territoryRadius = 35f;
        [Header("Sight")]
        [SerializeField, InspectorName("Outer Range (m)"), Min(0.1f)] private float sightRange = 14f;
        [Tooltip("Base range for hearing walking and immediately detecting running. Running is audible halfway to the outer range.")]
        [SerializeField, HideInInspector, InspectorName("Close Range (m)"), Min(0f)] private float closeSightRange = 3.5f;
        [SerializeField, InspectorName("Outer Detection Time (s)"), Min(0f)] private float sightConfirmationTime = 1.5f;
        [SerializeField, Range(1f, 360f)] private float sightFieldOfView = 120f;
        [SerializeField, HideInInspector, Min(1f)] private float sneakDetectionTimeMultiplier = 2f;

        [Header("Hearing")]
        [SerializeField, InspectorName("Walk Hearing Range in Weeks 1 to 3 (m)"), Min(0f)] private float earlyWalkHearingRange = 4f;
        [SerializeField, InspectorName("Run Hearing Range in Weeks 1 to 3 (m)"), Min(0f)] private float earlyRunHearingRange = 10f;

        [Header("Traps")]
        [SerializeField, InspectorName("Trap Hearing Range (m)"), Min(0f)] private float trapHearingRange = 60f;
        [SerializeField, HideInInspector, Min(0f)] private float trapCheckTimeout = 20f;

        [Header("Cub Call")]
        [SerializeField, InspectorName("Cub Call Hearing Range (m)"), Min(0f)] private float callHearingRange = 25f;
        [SerializeField, HideInInspector, Min(1f)] private float callCheckDuration = 15f;
        [SerializeField, HideInInspector, Min(1f)] private float callSearchRadius = 4f;
        [Tooltip("From this week a distraction makes the hunter search the area and then guard his loot awake.")]
        [SerializeField, Min(1)] private int alertFromWeek = 4;
        [SerializeField, HideInInspector, Min(0f)] private float alertGuardDuration = 60f;

        [Header("Loot Guard")]
        [SerializeField, HideInInspector] private Vector2 guardSleepLength = new Vector2(5f, 7f);
        [SerializeField, HideInInspector] private Vector2 guardAwakeLength = new Vector2(2.5f, 4f);
        [SerializeField, HideInInspector] private Vector2 restlessSleepLength = new Vector2(3f, 5.5f);
        [SerializeField, HideInInspector] private Vector2 restlessAwakeLength = new Vector2(2.5f, 4.5f);
        [SerializeField, HideInInspector, Min(0f)] private float wakeWarning = 0.4f;
        [SerializeField, HideInInspector, Min(0f)] private float restlessWakeWarning = 0.3f;

        [Header("Loot Theft")]
        [SerializeField, HideInInspector, Min(0.1f)] private float lootCheckSpeed = 1.3f;
        [SerializeField, HideInInspector, Min(0f)] private float lootInspectionTime = 4f;
        [SerializeField, HideInInspector, Min(1f)] private float gorgeSearchDuration = 40f;
        [SerializeField, HideInInspector, Min(1f)] private float gorgeTravelTimeout = 300f;

        [Header("Forest Walk")]
        [Tooltip("Before this week the hunter walks in the forest near the den and the coop is empty.")]
        [SerializeField, Min(1)] private int settledFromWeek = 2;
        [SerializeField] private Transform[] forestPoints;
        [SerializeField, HideInInspector, InspectorName("Forest Radius (m)"), Min(5f)] private float forestRadius = 13f;

        [Header("Combat")]
        [SerializeField, InspectorName("Shot Range (m)"), Min(0f)] private float shotRange = 24f;
        [SerializeField, Min(0f)] private float shotDamage = 25f;
        [Tooltip("The hunter aims where the mother was this many seconds ago.")]
        [SerializeField, HideInInspector, Range(0f, 0.5f)] private float aimDelay = 0.015f;
        [SerializeField, HideInInspector, InspectorName("Bullet Speed (m/s)"), Min(1f)] private float bulletSpeed = 60f;
        [Tooltip("The bullet disappears after this many seconds of flight.")]
        [SerializeField, HideInInspector, Min(0.1f)] private float bulletLifetime = 1f;

        private const float CloseDetectionTime = 0.2f;
        private const float SuspicionDecayTime = 2f;
        private const float LootReachTimeout = 20f;
        private const float LoadedAlertDelay = 3f;
        private const float RestDuration = 30f;
        private const float RestPhaseLength = 10f;
        private const float CoopReachTimeout = 30f;
        private const float LookAroundSpeed = 90f;
        private const float TravelStep = 20f;
        private const float RoutePointRadius = 2f;
        private const float TerritoryReacquireMargin = 5f;
        private const float SeatMoveTime = 0.6f;
        private static readonly int SeatedParameter = Animator.StringToHash("Seated");
        private static readonly int AimingParameter = Animator.StringToHash("Aiming");
        private static readonly int MoveParameter = Animator.StringToHash("Move");
        private static readonly int WalkSpeedParameter = Animator.StringToHash("WalkSpeed");
        private static readonly int LocomotionState = Animator.StringToHash("Stand");
        // step lengths of HunterWalk and HunterChase as a share of the leg length, one clip cycle (1 s) has two steps
        private const float WalkStepShare = 0.878f;
        private const float ChaseStepShare = 1.127f;
        // after stopping in a chase he first raises the gun, then shoots
        private const float GunRaiseTime = 0.55f;
        private const float LootFallDetectionTime = 1f;
        private static readonly int BaseMapProperty = Shader.PropertyToID("_BaseMap");
        private State state;
        private float suspicion;
        private bool searchingForPlayer;
        private DetectionIndicator detectionIndicator;
        private float callStartDistance;
        private SleepIndicator sleepIndicator;

        private PlayerStats player;
        private WeekProgression weekProgression;
        private StoryController story;
        private PlayerController playerMovement;
        private Collider playerBody;
        private PreyController[] chickens;
        private CoopDefenses chickenYard;
        // the cub picks its target from the hunter's chickens
        internal IReadOnlyList<PreyController> Chickens => chickens;
        private Pose[] chickenStarts;
        private bool[] missing;
        private bool coopClosed;
        private NavMeshPath path;

        private Vector3 cabin;
        private HunterRoute gorgeRoute;
        private int routeIndex;
        private Vector3 lootCheckPosition;
        private bool lootCheckPending;
        private bool lootStolen;
        private bool wasSnoring;
        private Vector3 lastKnownPosition;
        private float age;
        private float restTime;
        private float restPhaseLength = RestPhaseLength;
        private float lostTime;
        private float shotTimer;
        private HunterGunAim gunAim;
        private readonly List<(float time, Vector3 position)> aimHistory = new();
        private float moveTimer;
        private RunAcceleration runAcceleration;
        private float navigationAcceleration;
        private bool chaseRunning;
        private Vector3 lastDestination;
        private bool hasDestination;
        private readonly RaycastHit[] sightHits = new RaycastHit[16];
        private float searchTimer;
        private float inspectionTime;
        private int patrolIndex;
        private int pendingThefts;
        private float guardTime;
        private float alertAfterLoad;
        private AgentGrounding grounding;
        private bool theftPending => pendingThefts > 0;

        private bool AgentReady =>
            actor != null &&
            actor.isActiveAndEnabled &&
            actor.isOnNavMesh;

        public bool IsSleeping => state == State.Sleeping;

        private bool IsSettled => weekProgression == null || weekProgression.GetCurrentWeek() >= settledFromWeek;

        private bool WalksInForest => !IsSettled && forestPoints != null && forestPoints.Length > 0;

        private float TerritoryRadius => WalksInForest ? forestRadius : territoryRadius;

        private bool IsSeated => state is State.Sitting or State.Sleeping && sequenceState == null
            && IsSettled && seat != null && Near(seat.position, 1.3f);

        private Vector3 Home => WalksInForest ? forestPoints[0].position : cabin;

        private bool IsAlert => story != null && story.CurrentWeek >= alertFromWeek;

        public bool IsSnoring => IsSleeping
            && (!GuardsLoot || age < restPhaseLength - WakeWarning);

        internal bool IsAgitated => state is State.InvestigateCall or State.Search or State.ChaseShoot
            or State.InvestigateFootsteps or State.InvestigateTrap or State.SearchTerritoryEdge
            or State.StrongAlarm or State.PostTheftSearch or State.CheckingLoot or State.WakingFromLootFall;

        internal bool IsChasing => state == State.ChaseShoot;

        private float WakeWarning => HunterLoot.IsPartlyStolen(story) ? restlessWakeWarning : wakeWarning;

        private bool GuardsLoot => IsAlert && !HunterLoot.IsFullyStolen(story);

        private bool OverlooksSneaking => IsAlert && state != State.ChaseShoot && !HunterLoot.IsBeingPulled;

        private Transform[] PatrolRoute => WalksInForest ? forestPoints : patrolPoints;

        private void Awake()
        {
            if (actor == null)
                return;

            navigationAcceleration = actor.acceleration;
            grounding = new AgentGrounding(actor);
            if (seat != null) seatRestRotation = seat.localRotation;
            gunAim = new HunterGunAim(animator);
            legLength = MeasureLegLength();
            FindFace();
        }

        private void Start()
        {
            if (actor == null || coopPoint == null || patrolPoints == null || patrolPoints.Length == 0)
            {
                Debug.LogError("HunterController: Assign Actor, Coop Point and Patrol Points.", this);
                
                enabled = false;
                
                return;
            }

            foreach (Transform point in patrolPoints)
            {
                if (point == null)
                {
                    Debug.LogError("HunterController: A patrol point is missing.", this);
                    
                    enabled = false;
                    
                    return;
                }
            }

            if (!SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out player))
            {
                enabled = false;
                
                return;
            }

            // the mother's body is her BoxCollider, the same one the bullet has to touch
            playerBody = player.GetComponent<BoxCollider>();
            if (playerBody == null) player.TryGetComponent(out playerBody);
            player.TryGetComponent(out playerMovement);
            SceneReferences.TryFindUnique(SceneReferences.HunterRouteTag, this, out gorgeRoute, false);
            chickenYard = GetComponentInChildren<CoopDefenses>();
            chickens = GetComponentsInChildren<PreyController>();
            chickenStarts = new Pose[chickens.Length];
            for (int i = 0; i < chickens.Length; i++)
            {
                chickenStarts[i] = new Pose(chickens[i].transform.position, chickens[i].transform.rotation);
                chickens[i].SetChickenYard(chickenYard);
            }

            SetCoopClosed(coopClosed);
            missing = new bool[chickens.Length];
            // the first week starts with a single chicken, each new week adds one
            SetChickenCount(1);

            MoveToSpawnPoint();
            cabin = actor.transform.position;
            lastKnownPosition = coopPoint.position;
            SceneReferences.TryFindUnique(SceneReferences.StoryControllerTag, this, out story, false);
            if (SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out weekProgression, false))
                weekProgression.WeekStarted += StartNewWeek;

            MoveToStart();
            ResumeRoutine();
            StartCoroutine(ShowChickensAfterStart());
        }

        private IEnumerator ShowChickensAfterStart()
        {
            yield return null;
            RefreshChickens();
        }

        private void RefreshChickens()
        {
            foreach (PreyController chicken in chickens)
            {
                if (chicken != null)
                    chicken.gameObject.SetActive(IsSettled);
            }
        }

        private void MoveToStart()
        {
            if (WalksInForest)
                PlaceActor(forestPoints[0].position, forestPoints[0].rotation);
            else
                MoveToSpawnPoint();
        }

        private void ResumeRoutine() => ChangeState(IsAlert ? State.ReturningHome : State.Patrol);

        private void StartNewWeek(int week)
        {
            MoveToStart();
            int alive = 0;
            for (int i = 0; i < chickens.Length; i++)
                if (!missing[i] && chickens[i] != null) alive++;
            SetChickenCount(alive + 1);
            RefreshChickens();
            lastKnownPosition = coopPoint.position;
            suspicion = 0f;
            pendingThefts = 0;
            guardTime = 0f;
            lootCheckPending = false;
            lootStolen = false;
            ResumeRoutine();
        }

        public static HunterController Find(Object context)
        {
            return SceneReferences.TryFindUnique(SceneReferences.HunterTag, context, out Transform hunterActor, false)
                ? hunterActor.GetComponentInParent<HunterController>()
                : null;
        }

        private void ReturnToNavMesh()
        {
            if (actor != null && !actor.isOnNavMesh)
                PlaceActor(actor.transform.position, actor.transform.rotation);
        }

        private void MoveToSpawnPoint()
        {
            SpawnPoint spawn = SpawnPoint.Find(SpawnPointType.Hunter);
            if (spawn != null)
                PlaceActor(spawn.transform.position, spawn.transform.rotation);
        }

        private void PlaceActor(Vector3 position, Quaternion rotation)
        {
            if (!actor.isActiveAndEnabled || !SpawnPoint.TryFindNavMeshPosition(position, out Vector3 navMeshPosition))
                return;

            actor.Warp(navMeshPosition);
            actor.transform.rotation = rotation;
        }

        public HunterSaveData CaptureState()
        {
            if (sequenceState != null) return sequenceState;
            var data = new HunterSaveData
            {
                state = state.ToString(),
                position = actor.transform.position,
                rotation = actor.transform.rotation,
                lastKnownPosition = lastKnownPosition,
                patrolIndex = patrolIndex,
                restTime = restTime,
                restPhaseLength = restPhaseLength,
                guardTime = guardTime,
                age = age,
                inspectionTime = inspectionTime,
                suspicion = suspicion,
                searchingForPlayer = searchingForPlayer,
                pendingThefts = pendingThefts,
                lootStolen = lootStolen,
                lootCheckPending = lootCheckPending,
                lootCheckPosition = lootCheckPosition,
                chickenSlots = chickens.Length
            };

            for (int i = 0; i < chickens.Length; i++)
            {
                if (missing[i] || chickens[i] == null)
                    data.missingChickens.Add(i);
            }

            return data;
        }

        // Restoring a hunter checkpoint ends the chase and puts him to sleep during the theft.
        internal HunterSaveData CaptureCheckpointState(bool asleep)
        {
            HunterSaveData data = CaptureState();
            if (sequenceState != null || (!asleep && state is not (State.ChaseShoot or State.WakingFromLootFall)))
                return data;

            State safe = asleep ? State.Sleeping : IsAlert ? State.ReturningHome : State.Patrol;
            data.state = safe.ToString();
            data.suspicion = 0f;
            data.searchingForPlayer = false;
            data.lootCheckPending = false;
            data.age = 0f;
            data.guardTime = 0f;
            data.inspectionTime = 0f;
            data.restPhaseLength = GetRestPhaseLength(safe);
            if (safe == State.Patrol)
            {
                data.patrolIndex = 0;
                data.restTime = 0f;
            }
            if (asleep)
            {
                SpawnPoint spawn = SpawnPoint.Find(SpawnPointType.Hunter);
                data.position = cabin;
                data.rotation = spawn != null ? spawn.transform.rotation : data.rotation;
            }
            return data;
        }

        // The loud fall wakes him and commits him to tracking the mother.
        internal void WakeToChase()
        {
            if (!AgentReady || player == null || state is State.ChaseShoot or State.WakingFromLootFall)
                return;

            suspicion = 0f;
            ChangeState(State.WakingFromLootFall);
        }

        private void UpdateLootFallAlert(float delta)
        {
            // Raise the gun while the warning fills, even if the mother breaks line of sight.
            lastKnownPosition = player.transform.position;
            suspicion = Mathf.Clamp01(age / LootFallDetectionTime);
            wantsToAim = true;
            FacePoint(lastKnownPosition, delta);
            if (suspicion >= 1f)
            {
                ChangeState(State.ChaseShoot);
                shotTimer = 0f;
                PlayVoice(strongAlert, 1f, true);
            }
            UpdateDetectionIndicator();
        }

        public void RestoreState(HunterSaveData data)
        {
            if (data == null)
                return;

            EnsureChickenSlots(data.chickenSlots);
            for (int i = 0; i < chickens.Length; i++)
                RestoreChicken(i, data.missingChickens != null && data.missingChickens.Contains(i));

            PlaceActor(data.position, data.rotation);
            // older saves kept the hunter inside his chair, his home is now the spot in front of it
            if (seat != null && Near(seat.position, 0.5f))
                MoveToSpawnPoint();
            lastKnownPosition = data.lastKnownPosition;
            pendingThefts = Mathf.Max(0, data.pendingThefts);
            lootStolen = data.lootStolen;
            lootCheckPending = data.lootCheckPending;
            lootCheckPosition = data.lootCheckPosition;
            suspicion = Mathf.Clamp01(data.suspicion);
            aimHistory.Clear();
            nextGrunt = nextSuspicionVoice = 0f;
            // sounds planned before the load, such as the reload after a shot, do not belong to the loaded game
            reloadAt = 0f;
            aimHoldUntil = 0f;
            loadedForNextShot = false;
            if (voice != null) voice.Stop();
            RefreshChickens();

            searchingForPlayer = false;
            if (System.Enum.TryParse(data.state, out State savedState))
                ChangeState(savedState);
            else
                ResumeRoutine();
            patrolIndex = Mathf.Max(0, data.patrolIndex);
            restTime = data.restTime;
            guardTime = data.guardTime;
            age = data.age;
            inspectionTime = data.inspectionTime;
            if (data.restPhaseLength > 0f)
            {
                restPhaseLength = data.restPhaseLength;
                searchingForPlayer = data.searchingForPlayer;
            }
            seatBlend = IsSeated ? 1f : 0f;
            alertAfterLoad = state == State.CheckingLoot ? Time.time + LoadedAlertDelay : 0f;
        }

        private void SetChickenCount(int count)
        {
            EnsureChickenSlots(count);
            for (int i = 0; i < chickens.Length; i++)
                RestoreChicken(i, i >= count);
        }

        // extra chickens start a little beside the ones placed in the yard
        private void EnsureChickenSlots(int count)
        {
            int placed = chickens.Length;
            if (count <= placed || placed == 0 || chickenPrefab == null)
                return;

            System.Array.Resize(ref chickens, count);
            System.Array.Resize(ref chickenStarts, count);
            System.Array.Resize(ref missing, count);
            for (int i = placed; i < count; i++)
            {
                Pose near = chickenStarts[i % placed];
                Vector3 position = near.position + near.rotation * Vector3.right * (0.7f * (i / placed));
                if (SpawnPoint.TryFindNavMeshPosition(position, out Vector3 onNavMesh))
                    position = onNavMesh;
                chickenStarts[i] = new Pose(position, near.rotation);
                missing[i] = true;
            }
        }

        private void RestoreChicken(int index, bool isMissing)
        {
            PreyController chicken = chickens[index];

            if (isMissing && chicken != null)
            {
                chicken.gameObject.SetActive(false);
                Destroy(chicken.gameObject);
            }
            else if (!isMissing && chicken == null && chickenPrefab != null)
            {
                Pose start = chickenStarts[index];
                chickens[index] = Instantiate(chickenPrefab, start.position, start.rotation, transform);
                chickens[index].SetChickenYard(chickenYard);
                chickens[index].SetCatchBlocked(coopClosed);
            }

            missing[index] = isMissing || chickens[index] == null;
            if (!missing[index])
                chickens[index].CalmDown();
        }

        public void SetCoopClosed(bool closed)
        {
            coopClosed = closed;
            if (chickens == null)
                return;

            foreach (PreyController chicken in chickens)
            {
                if (chicken != null)
                    chicken.SetCatchBlocked(closed);
            }
        }

        private HunterSaveData sequenceState;
        private bool sequenceAgentEnabled, sequenceActorActive;

        internal GameObject BeginRavineSequence(Vector3 groundPosition, Quaternion rotation)
        {
            if (sequenceState == null)
            {
                sequenceState = CaptureState();
                sequenceAgentEnabled = actor.enabled;
                sequenceActorActive = actor.gameObject.activeSelf;
            }
            enabled = false;
            actor.enabled = false;
            actor.gameObject.SetActive(true);
            actor.transform.SetPositionAndRotation(groundPosition + Vector3.up * actor.baseOffset, rotation);
            seatBlend = 0f;
            UpdateAnimator();
            UpdatePose();
            return actor.gameObject;
        }

        internal void EndRavineSequence()
        {
            if (sequenceState == null || actor == null) return;
            actor.transform.SetPositionAndRotation(sequenceState.position, sequenceState.rotation);
            actor.gameObject.SetActive(sequenceActorActive);
            actor.enabled = sequenceAgentEnabled;
            enabled = true;
            HunterSaveData saved = sequenceState;
            sequenceState = null;
            RestoreState(saved);
        }

        private bool debugPaused;
        internal string DebugStatus => debugPaused ? $"{state} (pozastavený)" : state.ToString();
        internal Transform DebugActor => actor != null ? actor.transform : null;
        internal (Transform Pose, float Range, float Angle) DebugVision => (DebugActor, sightRange, sightFieldOfView);
        internal void DebugSetPaused(bool paused) => debugPaused = paused;

        private void LateUpdate()
        {
            grounding?.Fit();
            UpdatePose();
            if (player != null) gunAim?.Aim(DelayedAimTarget(), animator != null && IsAimingPose, Time.deltaTime);
        }

        private void UpdatePose()
        {
            if (animator == null)
                return;

            bool seated = IsSeated;
            UpdateChairRocking(seated);
            SetEyesClosed(seated || (sequenceState == null && IsSnoring));

            // he stands in front of the chair, sitting down he slides back into it and standing up out of it
            seatBlend = Mathf.MoveTowards(seatBlend, seated ? 1f : 0f, Time.deltaTime / SeatMoveTime);
            Transform pose = animator.transform;
            pose.SetLocalPositionAndRotation(Vector3.down, Quaternion.identity);
            if (seatBlend > 0f && seat != null)
                pose.SetPositionAndRotation(Vector3.Lerp(pose.position, seat.position, seatBlend),
                    Quaternion.Slerp(pose.rotation, seat.rotation, seatBlend));
        }

        // The eyes are painted in the hunter texture, in the chair it is swapped for a copy with closed eyes.
        private void FindFace()
        {
            body = animator != null ? animator.GetComponentInChildren<SkinnedMeshRenderer>() : null;
            if (body == null || sleepingFace == null)
                return;

            Material[] materials = body.sharedMaterials;
            for (int i = 0; i < materials.Length && faceMaterial < 0; i++)
                if (materials[i] != null && !materials[i].name.ToLowerInvariant().Contains("gun")) faceMaterial = i;
        }

        private void SetEyesClosed(bool closed)
        {
            if (closed == eyesClosed || faceMaterial < 0)
                return;

            eyesClosed = closed;
            faceBlock ??= new MaterialPropertyBlock();
            faceBlock.Clear();
            if (closed) faceBlock.SetTexture(BaseMapProperty, sleepingFace);
            body.SetPropertyBlock(faceBlock, faceMaterial);
        }

        private void Update()
        {
            wantsToAim = false;
            UpdateBehaviour();
            UpdateAnimator();
        }

        private void UpdateAnimator()
        {
            if (animator == null) return;

            bool seated = IsSeated;
            bool aiming = IsAimingPose;
            animator.SetBool(SeatedParameter, seated);
            animator.SetBool(AimingParameter, aiming);
            UpdateWalk(seated, aiming);
        }

        private void UpdateBehaviour()
        {
            if (debugPaused) { Stop(); return; }
            if (!AgentReady || player == null || !player.isActiveAndEnabled || !player.IsAlive() ||
                player.GetHealth() <= 0f)
            {
                if (detectionIndicator != null)
                    detectionIndicator.Hide();
                Stop();
                ReturnToNavMesh();
                return;
            }

            if (Time.deltaTime <= 0f || Time.time < alertAfterLoad)
            {
                Stop();
                return;
            }

            float delta = Time.deltaTime;
            
            age += delta;
            moveTimer -= delta;
            shotTimer -= delta;
            RememberAimTarget();

            if (state == State.WakingFromLootFall)
            {
                UpdateLootFallAlert(delta);
                return;
            }

            UpdateSteps();
            UpdateVoice();
            CheckChickens();

            bool pursuing = state is State.ChaseShoot or State.InvestigateFootsteps;
            bool hunterInTerritory = IsInTerritory(actor.transform.position, TerritoryRadius);
            if (pursuing && !HoldsGunRaised && (!hunterInTerritory || !IsInTerritory(player.transform.position, TerritoryRadius)))
            {
                lastKnownPosition = ClampToTerritory(lastKnownPosition);
                suspicion = 0f;
                ChangeState(State.SearchTerritoryEdge);
                pursuing = false;
            }

            float detectionRadius = pursuing ? TerritoryRadius : TerritoryRadius - TerritoryReacquireMargin;
            bool canDetect = hunterInTerritory && IsInTerritory(player.transform.position, detectionRadius);
            bool close = false;
            bool visible = canDetect && CanSeePlayer(out close);
            if (visible && suspicion <= 0f && state != State.ChaseShoot
                && playerMovement != null && playerMovement.IsHiddenInGrass())
            {
                visible = false;
                close = false;
            }
            if (visible && OverlooksSneaking && playerMovement != null && playerMovement.IsCrouching())
            {
                visible = false;
                close = false;
            }
            bool useEarlyHearingRanges = weekProgression != null && weekProgression.GetCurrentWeek() <= 3;
            float walkHearingRange = useEarlyHearingRanges ? earlyWalkHearingRange : closeSightRange;
            // GetFootstepDetection uses the midpoint of the two supplied ranges for running.
            float outerHearingRange = useEarlyHearingRanges ? 2f * earlyRunHearingRange - earlyWalkHearingRange : sightRange;
            FootstepDetection footsteps = canDetect && !IsSnoring && playerMovement != null
                ? playerMovement.GetFootstepDetection(actor.transform.position, outerHearingRange, walkHearingRange)
                : FootstepDetection.None;
            bool heard = footsteps != FootstepDetection.None;

            float suspicionBefore = suspicion;
            if (visible || heard)
            {
                float detectionTime = close ? CloseDetectionTime : sightConfirmationTime;
                if (visible && !close && !heard && playerMovement != null && playerMovement.IsCrouching())
                    detectionTime *= sneakDetectionTimeMultiplier;
                if (playerMovement != null)
                    detectionTime *= playerMovement.GetCoverDetectionMultiplier();

                suspicion = footsteps == FootstepDetection.Immediate || detectionTime <= 0f
                    ? 1f
                    : Mathf.MoveTowards(suspicion, 1f, delta / detectionTime);
            }
            else
            {
                suspicion = Mathf.MoveTowards(suspicion, 0f, delta / SuspicionDecayTime);
            }

            // a quiet "Hm?" when he starts to suspect the mother, seeing her for sure gets the louder shout
            if (suspicionBefore <= 0f && suspicion > 0f && suspicion < 1f && state != State.ChaseShoot
                && Time.time >= nextSuspicionVoice)
            {
                PlayVoice(weakAlert, 0.7f, true);
                nextSuspicionVoice = Time.time + 5f;
            }

            if (visible)
            {
                lastKnownPosition = player.transform.position;
                lostTime = 0f;

                if (state == State.ChaseShoot)
                {
                    suspicion = 1f;
                }
                else if (suspicion >= 1f)
                {
                    ChangeState(State.ChaseShoot);
                    PlayVoice(strongAlert, 1f, true);
                }
                else
                {
                    if (hasDestination)
                    {
                        Stop();
                        moveTimer = 0f;
                    }
                    FacePoint(lastKnownPosition, delta);
                    UpdateDetectionIndicator();
                    return;
                }
            }
            else if (heard && suspicion >= 1f)
            {
                NoticeFootsteps();
            }

            switch (state)
            {
                case State.Sitting:
                case State.Sleeping:
                    if (IsSeated)
                        FacePoint(actor.transform.position + seat.forward, delta);

                    if (guardTime > 0f)
                    {
                        guardTime -= delta;
                        if (guardTime <= 0f)
                            ChangeState(State.Sitting);
                        break;
                    }

                    restTime += delta;

                    if (state == State.Sleeping)
                        UpdateSnoring();

                    bool restOver = restTime >= RestDuration && !IsAlert;
                    if (state == State.Sleeping && (restOver || age >= restPhaseLength))
                    {
                        // he wakes up on his own with a yawn
                        nextGrunt = 0f;
                        PlayVoice(yawn, 0.7f, true);
                    }

                    if (restOver)
                        ChangeState(State.Patrol);
                    else if (age >= restPhaseLength)
                        ChangeState(state == State.Sitting ? State.Sleeping : State.Sitting);
                    break;

                case State.StrongAlarm:
                    if (Near(coopPoint.position, 1.5f) || age >= CoopReachTimeout)
                        ChangeState(State.Search);
                    else
                        Run(coopPoint.position, alarmSpeed);
                    break;

                case State.ChaseShoot:
                {
                    if (!visible) lostTime += delta;
                    if (lostTime >= LoseTrackTime)
                    {
                        ChangeState(State.Search);
                        break;
                    }
                    // until he loses her for LoseTrackTime, he still knows where the mother is
                    if (!visible) lastKnownPosition = player.transform.position;
                    suspicion = 1f;

                    // a hidden mother is followed at a fast walk, once visible again he shoots
                    bool inShotRange = visible && (loadedForNextShot || Near(lastKnownPosition, shotRange));
                    if (!inShotRange)
                    {
                        shotTimer = Mathf.Max(shotTimer, GunRaiseTime);
                        if (!visible || !HoldsGunRaised)
                        {
                            MoveToChase(lastKnownPosition);
                            break;
                        }
                    }

                    wantsToAim = true;
                    Stop();
                    FacePoint(lastKnownPosition, delta);

                    if (inShotRange && shotTimer <= 0f && GunPoseReady && actor.velocity.sqrMagnitude < 0.01f)
                    {
                        FireBullet();
                        PlayGunshot();
                        loadedForNextShot = true;
                        shotTimer = 3f;
                    }
                    break;
                }

                case State.InvestigateFootsteps:
                    if (!heard && (Near(lastKnownPosition) || age >= 6f))
                    {
                        ChangeState(State.Search);
                        break;
                    }

                    if (Near(lastKnownPosition))
                    {
                        Stop();
                        FacePoint(lastKnownPosition, delta);
                    }
                    else
                    {
                        Move(lastKnownPosition, walkSpeed);
                    }
                    break;

                case State.InvestigateTrap:
                    if (Near(lastKnownPosition, 1.5f) || age >= trapCheckTimeout)
                        ChangeState(State.Search);
                    else
                        MoveToChase(lastKnownPosition);
                    break;

                case State.SearchTerritoryEdge:
                    if (age >= 8f || inspectionTime >= 3f)
                    {
                        if (lootCheckPending)
                            StartLootCheck();
                        else
                            ResumeRoutine();
                    }
                    else if (Near(lastKnownPosition, 1.5f))
                    {
                        Stop();
                        inspectionTime += delta;
                        actor.transform.Rotate(0f, LookAroundSpeed * delta, 0f);
                    }
                    else
                    {
                        Move(lastKnownPosition, walkSpeed);
                    }
                    break;

                case State.InvestigateCall:
                    if (inspectionTime >= callCheckDuration || age >= callCheckDuration * 3f)
                    {
                        if (IsAlert)
                        {
                            guardTime = alertGuardDuration;
                            ChangeState(State.Search);
                        }
                        else if (lootCheckPending)
                        {
                            StartLootCheck();
                        }
                        else
                        {
                            ResumeRoutine();
                        }
                    }
                    else if (inspectionTime > 0f || Near(lastKnownPosition, 1.5f))
                    {
                        inspectionTime += delta;
                        WanderAround(lastKnownPosition, callSearchRadius, wanderingSpeed, delta);
                    }
                    else
                    {
                        Move(lastKnownPosition, walkSpeed);
                        if (!hasDestination)
                            inspectionTime += delta;
                    }
                    break;

                case State.Search:
                case State.PostTheftSearch:
                    bool expanded = state == State.PostTheftSearch;

                    if (age >= (expanded ? 25f : PlayerSearchDuration))
                    {
                        if (expanded)
                        {
                            pendingThefts = Mathf.Max(0, pendingThefts - 1);

                            ChangeState(theftPending ? State.PostTheftSearch : State.ReturningHome);
                        }
                        else if (lootCheckPending)
                        {
                            StartLootCheck();
                        }
                        else
                        {
                            ResumeRoutine();
                        }
                    }
                    else
                    {
                        WanderAround(lastKnownPosition, expanded ? 12f : 5f, walkSpeed, delta);
                    }
                    break;

                case State.CheckingLoot:
                    if (!Near(lastKnownPosition, 1.5f) && age < LootReachTimeout)
                    {
                        if (GuardsLoot)
                            MoveToChase(lastKnownPosition);
                        else
                            Move(lastKnownPosition, lootCheckSpeed);
                        break;
                    }

                    if (hasDestination)
                        Stop();

                    actor.transform.Rotate(0f, LookAroundSpeed * delta, 0f);
                    inspectionTime += delta;

                    if (inspectionTime >= lootInspectionTime)
                        ChangeState(lootStolen ? State.GorgeSearch : State.Search);
                    break;

                case State.GorgeSearch:
                    if (gorgeRoute == null || age >= gorgeTravelTimeout + gorgeSearchDuration)
                    {
                        ChangeState(State.ReturningFromGorge);
                        break;
                    }

                    if (routeIndex < gorgeRoute.Count)
                    {
                        FollowRoute(1);
                        break;
                    }

                    inspectionTime += delta;

                    if (inspectionTime >= gorgeSearchDuration)
                        ChangeState(State.ReturningFromGorge);
                    else
                        WanderAround(gorgeRoute.End, 6f, walkSpeed, delta);
                    break;

                case State.ReturningFromGorge:
                    if (gorgeRoute == null || routeIndex < 0 || age >= gorgeTravelTimeout)
                        ChangeState(State.ReturningHome);
                    else
                        FollowRoute(-1);
                    break;

                case State.Patrol:
                    if (patrolIndex >= PatrolRoute.Length && WalksInForest)
                        patrolIndex = 0;
                    if (patrolIndex >= PatrolRoute.Length)
                    {
                        ChangeState(theftPending ? State.PostTheftSearch : State.ReturningHome);
                        break;
                    }

                    Vector3 point = PatrolRoute[patrolIndex].position;
                    
                    Move(point, wanderingSpeed);

                    if (Near(point))
                    {
                        patrolIndex++;
                        
                        moveTimer = 0f;
                    }
                    break;

                case State.ReturningHome:
                    Travel(Home, walkSpeed);

                    // at the cabin he walks right up to his spot in front of the chair
                    if (Near(Home, WalksInForest ? 0.7f : 0.3f))
                        ChangeState(State.Sitting);
                    break;
            }

            UpdateDetectionIndicator();
        }

        internal bool ShowsDetection => AgentReady && (searchingForPlayer || suspicion > 0f);
        // the mark is orange until the circle fills, then it turns red
        private bool IsSuspicious => ShowsDetection && suspicion < 1f;
        private bool HasSpotted => ShowsDetection && suspicion >= 1f;

        // the call ring fills on the way to the sound (first half) and while looking around there (second half)
        private float CallCheckProgress
        {
            get
            {
                if (inspectionTime > 0f)
                    return 0.5f + 0.5f * Mathf.Clamp01(inspectionTime / callCheckDuration);
                float distance = Vector3.Distance(actor.transform.position, lastKnownPosition);
                if (callStartDistance <= 0f) callStartDistance = Mathf.Max(distance, 0.1f);
                return 0.5f * (1f - Mathf.Clamp01(distance / callStartDistance));
            }
        }

        private void UpdateDetectionIndicator()
        {
            bool checksCall = AgentReady && state == State.InvestigateCall && !ShowsDetection;
            if (!ShowsDetection && !checksCall)
            {
                if (detectionIndicator != null)
                    detectionIndicator.Hide();
                return;
            }

            if (detectionIndicator == null)
                detectionIndicator = DetectionIndicator.Create(actor.transform, actor.GetComponent<Collider>(), throughWalls: true);
            if (checksCall)
                detectionIndicator.ShowCallCheck(CallCheckProgress);
            else if (searchingForPlayer && state == State.Search)
                detectionIndicator.ShowSearch(1f - age / PlayerSearchDuration);
            else if (searchingForPlayer && state != State.ChaseShoot)
                detectionIndicator.ShowSearch(1f);
            else
                detectionIndicator.Show(suspicion);
        }

        private void CheckChickens()
        {
            bool frightened = false;

            for (int i = 0; i < chickens.Length; i++)
            {
                if (missing[i] || !IsSettled)
                    continue;

                if (chickens[i] == null || !chickens[i].gameObject.activeInHierarchy)
                {
                    missing[i] = true;
                    pendingThefts++;
                    frightened = true;
                    if (story != null)
                        story.ReportChickenTheft();
                }
                else if (chickens[i].IsFleeing())
                {
                    frightened = true;
                }
            }

            if (frightened)
                Alarm();
        }

        public void InvestigateLoot(Vector3 lootPosition) => CheckLoot(lootPosition, false);

        private void CheckLoot(Vector3 lootPosition, bool stolen)
        {
            lootCheckPosition = lootPosition;
            lootStolen = stolen;
            lootCheckPending = true;

            if (AgentReady && state is not (State.ChaseShoot or State.WakingFromLootFall))
                StartLootCheck();
        }

        private void StartLootCheck()
        {
            lootCheckPending = false;
            lastKnownPosition = lootCheckPosition;
            ChangeState(State.CheckingLoot);
            PlayVoice(lootStolen ? angry : weakAlert, 0.75f, true);
        }

        // Time footsteps to the clip's two steps per cycle at the current playback speed.
        private void UpdateSteps()
        {
            if (animator == null || actor.isStopped || actor.velocity.sqrMagnitude < 0.01f
                || animator.GetCurrentAnimatorStateInfo(0).shortNameHash != LocomotionState)
            {
                stepTimer = 0f;
                return;
            }

            // the fast pose with the chest leaning forward is louder, the mother should hear him coming
            bool running = animator.GetFloat(MoveParameter) > 1.2f;
            float interval = 0.5f / Mathf.Max(animator.GetFloat(WalkSpeedParameter), 0.1f);
            // the first step sounds soon after he starts moving
            if (stepTimer <= 0f) stepTimer = interval * 0.75f;
            stepTimer += Time.deltaTime;
            if (stepTimer < interval) return;
            stepTimer = Mathf.Min(stepTimer - interval, interval);

            leftFootNext = !leftFootNext;
            AudioClip clip = (leftFootNext ? leftSteps : rightSteps).Next();
            AudioController.PlaySpatial(ref steps, actor.transform, clip, running ? 0.64f : 0.47f, allowOverlap: true,
                maxDistance: 30f, pitch: stepPitch * AudioController.RandomPitch(0.05f) * (running ? 1.05f : 1f));
        }

        // The aiming clip brings both hands to the gun after he stops.
        private bool IsAimingPose => sequenceState != null || wantsToAim;

        private bool GunPoseReady => animator == null || !animator.isActiveAndEnabled
            || (!animator.IsInTransition(0) && animator.GetCurrentAnimatorStateInfo(0).shortNameHash == AimingParameter);

        // Blend standing and walking poses, then match the clip speed to movement to avoid sliding feet.
        private void UpdateWalk(bool seated, bool aiming)
        {
            Vector3 velocity = actor != null ? actor.velocity : Vector3.zero;
            velocity.y = 0f;
            float speed = seated || aiming ? 0f : velocity.magnitude;
            float move = speed <= walkSpeed ? speed / walkSpeed : 1f + Mathf.InverseLerp(walkSpeed, chaseSpeed, speed);
            // Suspicion forces a fast walk, while a chase uses the pose that matches the actual speed.
            if (speed > 0.05f && !HasSpotted)
                move = IsSuspicious ? 2f : Mathf.Min(move, 1f);
            animator.SetFloat(MoveParameter, move, 0.15f, Time.deltaTime);

            float blended = animator.GetFloat(MoveParameter);
            float stepShare = blended <= 1f ? WalkStepShare * Mathf.Max(blended, 0.2f)
                : Mathf.Lerp(WalkStepShare, ChaseStepShare, blended - 1f);
            float playback = speed / (2f * stepShare * legLength);
            // Keep the outgoing locomotion clip at normal speed while the gun comes up.
            animator.SetFloat(WalkSpeedParameter, aiming ? 1f : Mathf.Clamp(playback, 0.1f, 3f));
        }

        // leg length in world units, the walk clips are made for it
        private float MeasureLegLength()
        {
            Transform thigh = animator != null ? FindBone(animator.transform, "LegTight_L") : null;
            Transform calf = thigh != null ? FindBone(thigh, "LegCalf_L") : null;
            Transform foot = calf != null ? FindBone(calf, "Foot_L") : null;
            if (foot == null) return 0.85f;
            return Mathf.Max(0.1f, Vector3.Distance(thigh.position, calf.position) + Vector3.Distance(calf.position, foot.position));
        }

        private static Transform FindBone(Transform root, string boneName)
        {
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
                if (child.name == boneName) return child;
            return null;
        }

        // Grunts while he sits awake or searches, the reload after a shot.
        private void UpdateVoice()
        {
            // a sleeping or seated hunter never reloads
            if (reloadAt > 0f && (state is State.Sleeping or State.Sitting))
            {
                reloadAt = 0f;
                aimHoldUntil = 0f;
            }
            if (reloadAt > 0f && Time.time >= reloadAt)
            {
                reloadAt = 0f;
                AudioController.PlayAt(reloads.Next(), actor.transform.position + Vector3.up, 0.48f, 25f,
                    AudioController.RandomPitch(0.03f));
            }

            bool searching = state is State.Search or State.PostTheftSearch or State.InvestigateFootsteps
                or State.InvestigateTrap or State.InvestigateCall or State.CheckingLoot or State.GorgeSearch
                or State.SearchTerritoryEdge;
            if (!searching && !(state == State.Sitting && IsSeated))
            {
                nextGrunt = 0f;
                return;
            }
            if (nextGrunt <= 0f)
                nextGrunt = Time.time + (searching ? Random.Range(6f, 12f) : Random.Range(15f, 35f));
            if (Time.time < nextGrunt) return;
            nextGrunt = 0f;
            PlayVoice(grunts.Next(), searching ? 0.5f : 0.35f);
        }

        // Only one hunter voice at a time. Reactions interrupt a grunt.
        private void PlayVoice(AudioClip clip, float volume, bool reaction = false)
        {
            if (clip == null || actor == null) return;
            if (!reaction && voice != null && voice.isPlaying) return;
            AudioController.PlaySpatial(ref voice, actor.transform, clip, volume, maxDistance: reaction ? 45f : 25f,
                pitch: AudioController.RandomPitch(0.03f));
        }

        // Up close the shot is dry, from far away it echoes through the forest.
        private void PlayGunshot()
        {
            Vector3 muzzle = actor.transform.position + Vector3.up * 1.4f;
            Camera listener = Camera.main;
            bool far = listener != null && Vector3.Distance(listener.transform.position, muzzle) > 50f;
            AudioClip clip = far && gunshotEcho != null ? gunshotEcho : gunshot;
            AudioController.PlayAt(clip, muzzle, 0.8f, 300f, AudioController.RandomPitch(0.03f), 20f);
            reloadAt = Time.time + Random.Range(0.8f, 1.2f);
            aimHoldUntil = reloadAt + ReloadDuration;
        }

        // The chair with the seated hunter slowly rocks, standing up returns it to rest.
        private void UpdateChairRocking(bool seated)
        {
            if (seat == null) return;
            rockWeight = Mathf.MoveTowards(rockWeight, seated ? 1f : 0f, Time.deltaTime / 0.8f);
            if (rockWeight <= 0f)
            {
                rockTime = 0f;
                seat.localRotation = seatRestRotation;
                return;
            }

            rockTime += Time.deltaTime;
            float wave = Mathf.Sin(rockTime / rockPeriod * Mathf.PI * 2f);
            seat.localRotation = seatRestRotation * Quaternion.Euler(wave * rockAngle * rockWeight, 0f, 0f);
        }

        private void UpdateSnoring()
        {
            bool isSnoring = IsSnoring;
            if (isSnoring && !wasSnoring) StartSnoring();
            // the snoring stops right at the wake warning
            if (wasSnoring && !isSnoring) StopSnoring();
            wasSnoring = isSnoring;
            SetSleepIndicator(isSnoring);
        }

        // seconds in HunterSnoreLoop.wav where a snore begins after a quiet breath
        private static readonly float[] SnoreStarts = { 18.1f, 20.4f, 22.3f, 24.9f, 27f, 28.6f, 33.6f, 36.9f, 38.9f };

        private void StartSnoring()
        {
            if (snoreLoop == null) return;
            if (snore == null)
            {
                snore = AudioController.CreateSource(actor.gameObject, 1f, 30f, 3f);
                snore.loop = true;
                snore.volume = 1f;
            }
            snore.clip = snoreLoop;
            // the recording has its own breathing rhythm, it starts right at one of its snores
            float start = SnoreStarts[Random.Range(0, SnoreStarts.Length)];
            snore.time = start < snoreLoop.length ? start : 0f;
            snore.Play();
        }

        private void StopSnoring()
        {
            if (snore != null) snore.Stop();
        }

        public bool HasPlayerInSight => AgentReady && player != null && (state == State.ChaseShoot || CanSeePlayer(out _));

        public bool CanSee(Collider target) => AgentReady && target != null && CanSee(target.bounds.center, target.transform, out _);

        public bool CanHearCall(Vector3 callPosition) => enabled && AgentReady
            && Vector3.Distance(actor.transform.position, callPosition) <= callHearingRange;

        public void InvestigateCall(Vector3 callPosition)
        {
            if (!AgentReady || state == State.WakingFromLootFall)
                return;

            var filter = new NavMeshQueryFilter { agentTypeID = actor.agentTypeID, areaMask = actor.areaMask };
            lastKnownPosition = NavMesh.SamplePosition(callPosition, out NavMeshHit reachable, 4f, filter)
                ? reachable.position : callPosition;
            ChangeState(State.InvestigateCall);
            callStartDistance = Mathf.Max(Vector3.Distance(actor.transform.position, lastKnownPosition), 0.1f);
            PlayVoice(weakAlert, 0.7f, true);
        }

        public Vector3 ActorPosition => actor.transform.position;

        public bool IsBehindTree(Vector3 point)
        {
            Vector3 eye = actor.transform.position + Vector3.up * 0.7f;
            Vector3 target = point + Vector3.up * 0.25f;
            Vector3 side = Vector3.Cross(Vector3.up, target - eye).normalized * 0.15f;
            return IsTreeBetween(eye, target) && IsTreeBetween(eye, target + side) && IsTreeBetween(eye, target - side);
        }

        private bool IsTreeBetween(Vector3 eye, Vector3 target)
        {
            Terrain terrain = Terrain.activeTerrain;
            return terrain != null
                && Physics.Linecast(target, eye, out RaycastHit hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && hit.collider is TerrainCollider
                && hit.point.y > terrain.SampleHeight(hit.point) + terrain.transform.position.y + 0.1f;
        }

        public void HearTrap(Vector3 trapPosition)
        {
            if (!AgentReady || state is State.ChaseShoot or State.SearchTerritoryEdge or State.WakingFromLootFall ||
                !IsInTerritory(trapPosition, TerritoryRadius) ||
                Vector3.Distance(actor.transform.position, trapPosition) > trapHearingRange)
                return;

            lastKnownPosition = trapPosition;
            ChangeState(State.InvestigateTrap);
            PlayVoice(weakAlert, 0.7f, true);
        }

        internal void DebugAlarm() => Alarm();

        private void Alarm()
        {
            bool searchesCoop = state is State.Search or State.PostTheftSearch
                && (lastKnownPosition - coopPoint.position).sqrMagnitude < 1f;
            if (!AgentReady || searchesCoop || state is State.ChaseShoot or State.StrongAlarm or State.WakingFromLootFall
                or State.CheckingLoot or State.GorgeSearch or State.ReturningFromGorge)
                return;

            lastKnownPosition = coopPoint.position;
            ChangeState(State.StrongAlarm);
            PlayVoice(strongAlert, 0.75f, true);
        }

        private void NoticeFootsteps()
        {
            if (state is State.StrongAlarm or State.PostTheftSearch or State.CheckingLoot or State.GorgeSearch)
                return;

            lastKnownPosition = player.transform.position;
            if (state == State.ChaseShoot)
                lostTime = 0f;
            else if (state != State.InvestigateFootsteps)
            {
                ChangeState(State.InvestigateFootsteps);
                PlayVoice(weakAlert, 0.7f, true);
            }
        }

        // the hunter aims at the middle of the mother's body collider
        private Vector3 AimTarget => playerBody != null ? playerBody.bounds.center : player.transform.position;

        // remembers where the mother was in the last moments, the hunter aims a little behind her
        private void RememberAimTarget()
        {
            float now = Time.time;
            aimHistory.Add((now, AimTarget));
            // keep only one sample older than the delay, it is needed to blend to the exact moment
            while (aimHistory.Count > 2 && aimHistory[1].time <= now - aimDelay)
                aimHistory.RemoveAt(0);
        }

        private Vector3 DelayedAimTarget()
        {
            if (aimHistory.Count == 0) return AimTarget;
            float moment = Time.time - aimDelay;
            (float time, Vector3 position) older = aimHistory[0];
            foreach (var sample in aimHistory)
            {
                if (sample.time <= moment)
                {
                    older = sample;
                    continue;
                }
                float blend = Mathf.InverseLerp(older.time, sample.time, moment);
                return Vector3.Lerp(older.position, sample.position, blend);
            }
            // the newest sample is already older than the delay
            return AimTarget;
        }

        // the end of the gun barrel, or a point in front of the hunter if the gun was not found
        private Vector3 Muzzle
        {
            get
            {
                if (gunAim != null && gunAim.IsReady) return gunAim.Muzzle;
                Transform shooter = actor.transform;
                return shooter.position + shooter.forward * 0.7f + Vector3.up * 0.45f;
            }
        }

        // a real bullet: it only hurts the mother if it touches her and stops at walls and trees
        private void FireBullet()
        {
            HunterBullet.Fire(actor.transform, Muzzle, DelayedAimTarget(), bulletSpeed, bulletLifetime, shotDamage, tracerMaterial);
        }

        internal Transform CreateSequenceBullet() => HunterBullet.CreateModel(Muzzle, tracerMaterial);

        internal void AimRavineShot(Vector3 target, float delta)
        {
            if (sequenceState != null) gunAim?.Aim(target, true, delta);
        }

        internal void ShowShot(Vector3 target, bool hits)
        {
            BulletTracer.Fire(tracerMaterial, Muzzle, target, hits);
        }

        private void FacePoint(Vector3 point, float delta)
        {
            Vector3 bearing = point - actor.transform.position;
            bearing.y = 0f;
            if (bearing.sqrMagnitude > 0.001f)
                actor.transform.rotation = Quaternion.RotateTowards(actor.transform.rotation,
                    Quaternion.LookRotation(bearing), actor.angularSpeed * delta);
        }

        private bool CanSeePlayer(out bool close)
        {
            Vector3 target = playerBody != null ? playerBody.bounds.center : player.transform.position;
            return CanSee(target, player.transform, out close);
        }

        private bool CanSee(Vector3 target, Transform targetRoot, out bool close)
        {
            close = false;
            Vector3 eye = actor.transform.position + Vector3.up * 0.7f;
            Vector3 direction = target - eye;
            float distance = direction.magnitude;

            if (IsSeated || distance > sightRange || (state == State.Sleeping && distance > 2f)
                || !PhysicsQueries.IsInsideViewCone(actor.transform.forward, direction, sightFieldOfView))
                return false;

            if (distance < 0.001f)
            {
                close = closeSightRange > 0f;
                return true;
            }

            var ray = new Ray(eye, direction / distance);
            RaycastHit[] hits = PhysicsQueries.Raycast(ray, distance, sightHits, out int count,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hits[i];
                Transform hitObject = hit.collider.transform;

                if (hitObject.IsChildOf(actor.transform) || hitObject.IsChildOf(targetRoot))
                    continue;

                return false;
            }

            close = closeSightRange > 0f && distance <= closeSightRange;
            return true;
        }

        private void MoveToChase(Vector3 destination) => Run(destination, chaseSpeed);

        private void Run(Vector3 destination, float topSpeed)
        {
            if (!chaseRunning)
            {
                chaseRunning = true;
                runAcceleration.Begin(actor.velocity.magnitude, topSpeed);
                moveTimer = 0f;
            }

            actor.acceleration = Mathf.Max(navigationAcceleration, runAcceleration.AccelerationFloor);
            Move(destination, runAcceleration.Speed);
        }

        private void FollowRoute(int direction)
        {
            Vector3 point = gorgeRoute.GetPoint(routeIndex);
            Travel(point, walkSpeed);

            if (Near(point, RoutePointRadius))
            {
                routeIndex += direction;
                moveTimer = 0f;
            }
        }

        private void Travel(Vector3 destination, float speed)
        {
            Vector3 offset = destination - actor.transform.position;
            offset.y = 0f;

            if (offset.magnitude <= TravelStep)
            {
                Move(destination, speed);
                return;
            }

            Vector3 waypoint = actor.transform.position + offset.normalized * TravelStep;
            if (NavMesh.SamplePosition(waypoint, out NavMeshHit hit, TravelStep * 0.5f, actor.areaMask))
                Move(hit.position, speed);
        }

        private bool IsInTerritory(Vector3 point, float radius)
        {
            Vector3 offset = Vector3.ProjectOnPlane(point - Home, Vector3.up);
            return offset.sqrMagnitude <= radius * radius;
        }

        private Vector3 ClampToTerritory(Vector3 point)
        {
            Vector3 offset = Vector3.ProjectOnPlane(point - Home, Vector3.up);
            return point + (Vector3.ClampMagnitude(offset, TerritoryRadius) - offset);
        }

        private void Move(Vector3 destination, float speed)
        {
            if (!AgentReady)
                return;

            bool limitToTerritory = state is State.ChaseShoot or State.InvestigateFootsteps or State.InvestigateTrap
                or State.Search or State.PostTheftSearch or State.SearchTerritoryEdge or State.InvestigateCall;
            if (limitToTerritory)
                destination = ClampToTerritory(destination);

            // with the orange mark above him he hurries in the fast pose
            actor.speed = IsSuspicious ? Mathf.Max(speed, suspiciousSpeed) : speed;
            if (moveTimer > 0f)
                return;

            moveTimer = 0.4f;
            if (hasDestination && (lastDestination - destination).sqrMagnitude < 0.04f
                && actor.hasPath && !actor.isStopped && !actor.isPathStale && actor.pathStatus == NavMeshPathStatus.PathComplete)
                return;

            var filter = new NavMeshQueryFilter
            {
                agentTypeID = actor.agentTypeID,
                areaMask = actor.areaMask
            };

            // A script reload in Play Mode can clear the cached path without rerunning Start.
            path ??= new NavMeshPath();
            if (!NavMesh.SamplePosition(
                    destination, out NavMeshHit hit, 1.5f, filter) ||
                !actor.CalculatePath(hit.position, path) ||
                path.status == NavMeshPathStatus.PathInvalid ||
                (limitToTerritory && !IsInTerritory(hit.position, TerritoryRadius)))
            {
                StopMovement();
                
                return;
            }

            if (limitToTerritory && IsInTerritory(actor.transform.position, TerritoryRadius))
            {
                foreach (Vector3 corner in path.corners)
                {
                    if (IsInTerritory(corner, TerritoryRadius)) continue;
                    StopMovement();
                    return;
                }
            }

            actor.isStopped = false;
            hasDestination = actor.SetPath(path);
            lastDestination = destination;
        }

        private void WanderAround(Vector3 center, float radius, float speed, float delta)
        {
            searchTimer -= delta;
            if (searchTimer > 0f && hasDestination && actor.remainingDistance > actor.stoppingDistance + 0.2f)
                return;

            Vector2 offset = Random.insideUnitCircle * radius;
            searchTimer = 3f;
            moveTimer = 0f;
            Move(center + new Vector3(offset.x, 0f, offset.y), speed);
        }

        private bool Near(Vector3 position, float distance = 0.7f)
        {
            Vector3 offset = actor.transform.position - position;
            offset.y = 0f;
            
            return offset.sqrMagnitude <= distance * distance;
        }

        private void ChangeState(State next)
        {
            loadedForNextShot = false;
            Stop();
            
            if (IsSleeping) StopSnoring();
            state = next;
            restPhaseLength = GetRestPhaseLength(next);
            
            age = 0f;
            moveTimer = 0f;
            searchTimer = 0f;
            inspectionTime = 0f;

            if (next == State.ChaseShoot)
            {
                searchingForPlayer = true;
                shotTimer = 1.5f;
                
                lostTime = 0f;
            }
            else if (next == State.SearchTerritoryEdge)
            {
                searchingForPlayer = true;
            }
            else if (next != State.Search)
            {
                searchingForPlayer = false;
            }

            if (next == State.Patrol)
            {
                patrolIndex = 0;

                restTime = 0f;
            }

            if (gorgeRoute != null && (next == State.GorgeSearch || next == State.ReturningFromGorge))
                routeIndex = gorgeRoute.FindClosest(actor.transform.position);

            wasSnoring = false;
            SetSleepIndicator(next == State.Sleeping);
        }

        private float GetRestPhaseLength(State next)
        {
            if (!GuardsLoot)
                return RestPhaseLength;

            bool restless = HunterLoot.IsPartlyStolen(story);
            Vector2 length = next == State.Sleeping
                ? restless ? restlessSleepLength : guardSleepLength
                : restless ? restlessAwakeLength : guardAwakeLength;
            return Random.Range(length.x, length.y);
        }

        private void SetSleepIndicator(bool visible)
        {
            if (visible && sleepIndicator == null && gameObject.scene.isLoaded)
                sleepIndicator = SleepIndicator.Create(actor.transform, actor.GetComponent<Collider>(), UIFactory.FindFont(this));

            if (sleepIndicator != null)
                sleepIndicator.SetVisible(visible);
        }

        private void Stop()
        {
            chaseRunning = false;
            if (AgentReady)
                actor.acceleration = navigationAcceleration;
            StopMovement();
        }

        private void StopMovement()
        {
            hasDestination = false;
            if (!AgentReady)
                return;

            actor.isStopped = true;
            actor.ResetPath();
        }

        private void OnValidate() => closeSightRange = Mathf.Clamp(closeSightRange, 0f, sightRange);

        private void OnDisable()
        {
            wantsToAim = false;
            if (voice != null) voice.Stop();
            if (steps != null) steps.Stop();
            StopSnoring();
            loadedForNextShot = false;
            reloadAt = 0f;
            aimHoldUntil = 0f;
            if (detectionIndicator != null)
                detectionIndicator.Hide();
            if (sleepIndicator != null)
                sleepIndicator.Hide();
            Stop();
        }

        private void OnDestroy()
        {
            if (weekProgression != null)
                weekProgression.WeekStarted -= StartNewWeek;
            if (detectionIndicator != null)
                Destroy(detectionIndicator.gameObject);
            if (sleepIndicator != null)
                Destroy(sleepIndicator.gameObject);
        }
    }
}
