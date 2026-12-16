using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using StayClose.Game.Animals;
using StayClose.Game.Core;
using StayClose.Game.Player;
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
            WeakAlarm,
            CheckingCoop,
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
            SearchTerritoryEdge
        }

        [Header("Objects Inside This Prefab")]
        [SerializeField] private NavMeshAgent actor;
        [SerializeField] private Transform coopPoint;
        [SerializeField] private Transform[] patrolPoints;
        [SerializeField] private Transform dayFourTerracePose;

        [Header("Assets")]
        [SerializeField] private PreyController chickenPrefab;

        [Header("Movement")]
        [SerializeField, Min(0.1f)] private float wanderingSpeed = 1f;
        [SerializeField, Min(0.1f)] private float walkSpeed = 1.4f;
        [SerializeField, Min(0.1f)] private float chaseSpeed = 3f;
        [SerializeField, InspectorName("Territory Radius (m)"), Min(5f)] private float territoryRadius = 35f;
        [Header("Sight")]
        [SerializeField, InspectorName("Outer Range (m)"), Min(0.1f)] private float sightRange = 14f;
        [Tooltip("Walking is heard in this range. Running here is detected immediately and is audible halfway to the outer range.")]
        [SerializeField, InspectorName("Close Range (m)"), Min(0f)] private float closeSightRange = 3.5f;
        [SerializeField, InspectorName("Outer Detection Time (s)"), Min(0f)] private float sightConfirmationTime = 1.5f;
        [SerializeField, Range(1f, 360f)] private float sightFieldOfView = 120f;
        [SerializeField, Min(1f)] private float sneakDetectionTimeMultiplier = 2f;

        [Header("Coop Alarm")]
        [SerializeField, InspectorName("Coop Alarm Range (m)"), Min(0f)] private float hearingRange = 25f;

        [Header("Traps")]
        [SerializeField, InspectorName("Trap Hearing Range (m)"), Min(0f)] private float trapHearingRange = 60f;
        [SerializeField, Min(0f)] private float trapCheckTimeout = 20f;

        [Header("Loot Theft")]
        [SerializeField, Min(0.1f)] private float lootCheckSpeed = 1.3f;
        [SerializeField, Min(0f)] private float lootInspectionTime = 4f;
        [SerializeField, Min(1f)] private float gorgeSearchDuration = 40f;
        [SerializeField, Min(1f)] private float gorgeTravelTimeout = 300f;

        [Header("Presence")]
        [SerializeField, Min(1)] private int presentFromDay = 7;

        [Header("Snoring")]
        [SerializeField, Min(0.1f)] private float snoreDuration = 4f;
        [SerializeField, Min(0.1f)] private float quietDuration = 2.5f;

        [Header("Combat")]
        [SerializeField, InspectorName("Shot Range (m)"), Min(0f)] private float shotRange = 12f;
        [SerializeField, Min(0f)] private float shotDamage = 20f;

        private const float CloseDetectionTime = 0.2f;
        private const float SuspicionDecayTime = 2f;
        private const float LootReachTimeout = 20f;
        private const float LookAroundSpeed = 90f;
        private const float TravelStep = 20f;
        private const float RoutePointRadius = 2f;
        private const float TerritoryReacquireMargin = 5f;
        private State state;
        private float suspicion;
        private bool searchingForPlayer;
        private DetectionIndicator detectionIndicator;
        private SleepIndicator sleepIndicator;

        private PlayerStats player;
        private DayProgression dayProgression;
        private StoryController story;
        private PlayerController playerMovement;
        private Collider playerBody;
        private PreyController[] chickens;
        private Pose[] chickenStarts;
        private bool[] missing;
        private bool coopClosed;
        private NavMeshPath path;

        private Vector3 home;
        private HunterRoute gorgeRoute;
        private int routeIndex;
        private Vector3 lootCheckPosition;
        private bool lootCheckPending;
        private bool lootStolen;
        private float snoreTime;
        private Vector3 lastKnownPosition;
        private float age;
        private float restTime;
        private float noiseTime;
        private float lostTime;
        private float shotTimer;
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
        private bool theftPending => pendingThefts > 0;

        private bool AgentReady =>
            actor != null &&
            actor.isActiveAndEnabled &&
            actor.isOnNavMesh;

        public bool IsSleeping => state == State.Sleeping;

        private bool IsPresent => story == null || story.CurrentDay >= presentFromDay;
        private bool OnTerraceDay => dayFourTerracePose != null && dayProgression != null
            && dayProgression.GetCurrentDay() == 4;
        private bool onTerrace;

        public bool IsSnoring => IsSleeping && snoreTime < snoreDuration;

        private void Awake()
        {
            if (actor != null)
                navigationAcceleration = actor.acceleration;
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

            player.TryGetComponent(out playerBody);
            player.TryGetComponent(out playerMovement);
            SceneReferences.TryFindUnique(SceneReferences.HunterRouteTag, this, out gorgeRoute, false);
            chickens = GetComponentsInChildren<PreyController>();
            chickenStarts = new Pose[chickens.Length];
            for (int i = 0; i < chickens.Length; i++)
                chickenStarts[i] = new Pose(chickens[i].transform.position, chickens[i].transform.rotation);

            SetCoopClosed(coopClosed);
            missing = new bool[chickens.Length];

            MoveToSpawnPoint();
            home = actor.transform.position;
            
            lastKnownPosition = coopPoint.position;
            
            ChangeState(State.Patrol);

            if (SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out dayProgression, false))
                dayProgression.DayStarted += StartNewDay;

            StartCoroutine(StartPresence());
        }

        private IEnumerator StartPresence()
        {
            yield return null;

            if (!SceneReferences.TryFindUnique(SceneReferences.StoryControllerTag, this, out story, false))
                yield break;

            story.ProgressChanged += RefreshPresence;
            RefreshPresence();
        }

        private void RefreshPresence()
        {
            bool useTerrace = OnTerraceDay;
            if (useTerrace && !onTerrace)
            {
                ChangeState(State.Sitting);
                actor.enabled = false;
                actor.transform.SetPositionAndRotation(
                    dayFourTerracePose.position + Vector3.up * actor.baseOffset, dayFourTerracePose.rotation);
            }
            else if (!useTerrace && onTerrace)
            {
                actor.transform.position = home;
                actor.enabled = true;
            }

            onTerrace = useTerrace;
            actor.gameObject.SetActive(IsPresent || useTerrace);

            foreach (PreyController chicken in chickens)
            {
                if (chicken != null)
                    chicken.gameObject.SetActive(IsPresent);
            }
        }

        private void StartNewDay(int day)
        {
            RefreshPresence();
            if (!onTerrace)
                MoveToSpawnPoint();
            lastKnownPosition = coopPoint.position;
            suspicion = 0f;
            noiseTime = 0f;
            pendingThefts = 0;
            lootCheckPending = false;
            lootStolen = false;
            ChangeState(onTerrace ? State.Sitting : State.Patrol);
        }

        public static HunterController Find(Object context)
        {
            return SceneReferences.TryFindUnique(SceneReferences.HunterTag, context, out Transform hunterActor, false)
                ? hunterActor.GetComponentInParent<HunterController>()
                : null;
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
                pendingThefts = pendingThefts,
                lootStolen = lootStolen
            };

            for (int i = 0; i < chickens.Length; i++)
            {
                if (missing[i] || chickens[i] == null)
                    data.missingChickens.Add(i);
            }

            return data;
        }

        public void RestoreState(HunterSaveData data)
        {
            if (data == null)
                return;

            RefreshPresence();
            for (int i = 0; i < chickens.Length; i++)
                RestoreChicken(i, data.missingChickens != null && data.missingChickens.Contains(i));

            if (!onTerrace)
                PlaceActor(data.position, data.rotation);
            lastKnownPosition = data.lastKnownPosition;
            pendingThefts = Mathf.Max(0, data.pendingThefts);
            lootStolen = data.lootStolen;
            suspicion = 0f;
            noiseTime = 0f;

            State restoredState = System.Enum.TryParse(data.state, out State savedState) ? savedState : State.Patrol;
            ChangeState(onTerrace ? State.Sitting : restoredState);
            patrolIndex = Mathf.Max(0, data.patrolIndex);
            restTime = data.restTime;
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
                chickens[index].SetCatchBlocked(coopClosed);
                chickens[index].gameObject.SetActive(IsPresent);
            }

            missing[index] = isMissing || chickens[index] == null;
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
            return actor.gameObject;
        }

        internal void EndRavineSequence()
        {
            if (sequenceState == null) return;
            actor.transform.SetPositionAndRotation(sequenceState.position, sequenceState.rotation);
            actor.gameObject.SetActive(sequenceActorActive);
            actor.enabled = sequenceAgentEnabled;
            enabled = true;
            HunterSaveData saved = sequenceState;
            sequenceState = null;
            RestoreState(saved);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private bool debugPaused;
        internal string DebugStatus => debugPaused ? $"{state} (pozastavený)" : state.ToString();
        internal Transform DebugActor => actor != null ? actor.transform : null;
        internal (Transform Pose, float Range, float Angle) DebugVision => (DebugActor, sightRange, sightFieldOfView);
        internal void DebugSetPaused(bool paused) => debugPaused = paused;
#endif

        private void Update()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (debugPaused) { Stop(); return; }
#endif
            if (!AgentReady || player == null || !player.isActiveAndEnabled || !player.IsAlive() ||
                player.GetHealth() <= 0f)
            {
                if (detectionIndicator != null)
                    detectionIndicator.Hide();
                Stop();
                return;
            }

            if (Time.deltaTime <= 0f)
            {
                Stop();
                return;
            }

            float delta = Time.deltaTime;
            
            age += delta;
            moveTimer -= delta;
            shotTimer -= delta;

            CheckChickens(delta);

            bool pursuing = state is State.ChaseShoot or State.InvestigateFootsteps;
            bool hunterInTerritory = IsInTerritory(actor.transform.position, territoryRadius);
            if (pursuing && (!hunterInTerritory || !IsInTerritory(player.transform.position, territoryRadius)))
            {
                lastKnownPosition = ClampToTerritory(lastKnownPosition);
                suspicion = 0f;
                ChangeState(State.SearchTerritoryEdge);
                pursuing = false;
            }

            float detectionRadius = pursuing ? territoryRadius : territoryRadius - TerritoryReacquireMargin;
            bool canDetect = hunterInTerritory && IsInTerritory(player.transform.position, detectionRadius);
            bool close = false;
            bool visible = canDetect && CanSeePlayer(out close);
            if (visible && suspicion <= 0f && state != State.ChaseShoot
                && playerMovement != null && playerMovement.IsHiddenInGrass())
            {
                visible = false;
                close = false;
            }
            FootstepDetection footsteps = canDetect && playerMovement != null
                ? playerMovement.GetFootstepDetection(actor.transform.position, sightRange, closeSightRange)
                : FootstepDetection.None;
            bool heard = footsteps != FootstepDetection.None;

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
                    restTime += delta;

                    if (state == State.Sleeping)
                        UpdateSnoring(delta);

                    if (restTime >= 30f)
                        ChangeState(State.Patrol);
                    else if (age >= 10f)
                        ChangeState(state == State.Sitting ? State.Sleeping : State.Sitting);
                    break;

                case State.WeakAlarm:
                    if (age >= 2f)
                        ChangeState(State.CheckingCoop);
                    break;

                case State.CheckingCoop:
                    Move(coopPoint.position, walkSpeed);

                    if (Near(coopPoint.position))
                    {
                        Stop();
                        
                        inspectionTime += delta;

                        if (inspectionTime >= 2f)
                            ChangeState(theftPending || noiseTime > 0f ? State.StrongAlarm : State.Patrol);
                    }
                    else
                        inspectionTime = 0f;
                    break;

                case State.StrongAlarm:
                    if (age >= 1f)
                        ChangeState(State.Search);
                    break;

                case State.ChaseShoot:
                    if (!visible)
                    {
                        lostTime += delta;
                        
                        MoveToChase(lastKnownPosition);

                        if (lostTime >= 2.5f)
                            ChangeState(State.Search);

                        break;
                    }

                    if (!Near(player.transform.position, shotRange))
                    {
                        MoveToChase(player.transform.position);
                        
                        break;
                    }

                    Stop();

                    Vector3 direction = player.transform.position - actor.transform.position;
                    
                    direction.y = 0f;

                    if (direction.sqrMagnitude > 0.001f)
                        actor.transform.rotation = Quaternion.LookRotation(direction);

                    if (shotTimer <= 0f)
                    {
                        player.TakeDamage(shotDamage);
                        
                        shotTimer = 3f;
                        
                        Debug.Log("Hunter fired.", this);
                    }
                    break;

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
                            ChangeState(State.Patrol);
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

                case State.Search:
                case State.PostTheftSearch:
                    bool expanded = state == State.PostTheftSearch;
                    
                    searchTimer -= delta;

                    if (age >= (expanded ? 25f : 12f))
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
                            ChangeState(State.Patrol);
                        }
                    }
                    else if (searchTimer <= 0f)
                    {
                        searchTimer = 2f;

                        Vector2 offset = Random.insideUnitCircle * (expanded ? 12f : 5f);

                        Move(lastKnownPosition + new Vector3(offset.x, 0f, offset.y), walkSpeed);
                    }
                    break;

                case State.CheckingLoot:
                    if (!Near(lastKnownPosition, 1.5f) && age < LootReachTimeout)
                    {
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
                    searchTimer -= delta;

                    if (inspectionTime >= gorgeSearchDuration)
                    {
                        ChangeState(State.ReturningFromGorge);
                    }
                    else if (searchTimer <= 0f)
                    {
                        searchTimer = 2f;

                        Vector2 offset = Random.insideUnitCircle * 6f;

                        Move(gorgeRoute.End + new Vector3(offset.x, 0f, offset.y), walkSpeed);
                    }
                    break;

                case State.ReturningFromGorge:
                    if (gorgeRoute == null || routeIndex < 0 || age >= gorgeTravelTimeout)
                        ChangeState(State.ReturningHome);
                    else
                        FollowRoute(-1);
                    break;

                case State.Patrol:
                    if (patrolIndex >= patrolPoints.Length)
                    {
                        ChangeState(theftPending ? State.PostTheftSearch : State.ReturningHome);
                        break;
                    }

                    Vector3 point = patrolPoints[patrolIndex].position;
                    
                    Move(point, wanderingSpeed);

                    if (Near(point))
                    {
                        patrolIndex++;
                        
                        moveTimer = 0f;
                    }
                    break;

                case State.ReturningHome:
                    Travel(home, walkSpeed);

                    if (Near(home))
                        ChangeState(State.Sitting);
                    break;
            }

            UpdateDetectionIndicator();
        }

        internal bool ShowsDetection => AgentReady && (searchingForPlayer || suspicion > 0f);

        private void UpdateDetectionIndicator()
        {
            if (!ShowsDetection)
            {
                if (detectionIndicator != null)
                    detectionIndicator.Hide();
                return;
            }

            if (detectionIndicator == null)
                detectionIndicator = DetectionIndicator.Create(actor.transform, actor.GetComponent<Collider>());
            detectionIndicator.Show(suspicion);
        }

        private void CheckChickens(float delta)
        {
            bool noisy = false;

            for (int i = 0; i < chickens.Length; i++)
            {
                if (missing[i])
                    continue;

                if (chickens[i] == null || !chickens[i].gameObject.activeInHierarchy)
                {
                    missing[i] = true;
                    
                    pendingThefts++;
                    
                    Alarm(true);
                }
                else if (chickens[i].IsFleeing())
                {
                    noisy = true;
                }
            }

            noiseTime = noisy ? noiseTime + delta : 0f;

            if (noisy)
                Alarm(noiseTime >= 3f);
        }

        public void ReportLootTheft(Vector3 lootPosition) => CheckLoot(lootPosition, true);

        public void InvestigateLoot(Vector3 lootPosition) => CheckLoot(lootPosition, false);

        private void CheckLoot(Vector3 lootPosition, bool stolen)
        {
            lootCheckPosition = lootPosition;
            lootStolen = stolen;
            lootCheckPending = true;

            if (AgentReady && state != State.ChaseShoot)
                StartLootCheck();
        }

        private void StartLootCheck()
        {
            lootCheckPending = false;
            lastKnownPosition = lootCheckPosition;
            ChangeState(State.CheckingLoot);
        }

        private void UpdateSnoring(float delta)
        {
            snoreTime = (snoreTime + delta) % (snoreDuration + quietDuration);
            SetSleepIndicator(IsSnoring);
        }

        public void HearTrap(Vector3 trapPosition)
        {
            if (!AgentReady || state is State.ChaseShoot or State.SearchTerritoryEdge ||
                !IsInTerritory(trapPosition, territoryRadius) ||
                Vector3.Distance(actor.transform.position, trapPosition) > trapHearingRange)
                return;

            lastKnownPosition = trapPosition;
            ChangeState(State.InvestigateTrap);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal void DebugAlarm() => Alarm(true);
#endif

        private void Alarm(bool strong)
        {
            if (!AgentReady ||
                Vector3.Distance(actor.transform.position, coopPoint.position) > hearingRange ||
                state == State.ChaseShoot ||
                state == State.StrongAlarm ||
                state == State.Search ||
                state == State.SearchTerritoryEdge ||
                state == State.PostTheftSearch ||
                state == State.CheckingLoot ||
                state == State.GorgeSearch ||
                (state == State.Patrol && theftPending))
                return;

            if (!strong &&
                (state == State.WeakAlarm || state == State.CheckingCoop))
                return;

            lastKnownPosition = coopPoint.position;
            
            ChangeState(strong ? State.StrongAlarm : State.WeakAlarm);
        }

        private void NoticeFootsteps()
        {
            if (state is State.WeakAlarm or State.CheckingCoop or State.StrongAlarm or State.PostTheftSearch or State.CheckingLoot or State.GorgeSearch)
                return;

            lastKnownPosition = player.transform.position;
            if (state == State.ChaseShoot)
                lostTime = 0f;
            else if (state != State.InvestigateFootsteps)
                ChangeState(State.InvestigateFootsteps);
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
            close = false;
            Vector3 eye = actor.transform.position + Vector3.up * 0.7f;

            Vector3 target = playerBody != null ? playerBody.bounds.center : player.transform.position;

            Vector3 direction = target - eye;
            float distance = direction.magnitude;

            if (distance > sightRange || (state == State.Sleeping && distance > 2f)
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

                if (hitObject == actor.transform ||
                    hitObject.IsChildOf(actor.transform) ||
                    hitObject == player.transform ||
                    hitObject.IsChildOf(player.transform))
                    continue;

                return false;
            }

            close = closeSightRange > 0f && distance <= closeSightRange;
            return true;
        }

        private void MoveToChase(Vector3 destination)
        {
            if (!chaseRunning)
            {
                chaseRunning = true;
                runAcceleration.Begin(actor.velocity.magnitude, chaseSpeed);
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
            Vector3 offset = Vector3.ProjectOnPlane(point - home, Vector3.up);
            return offset.sqrMagnitude <= radius * radius;
        }

        private Vector3 ClampToTerritory(Vector3 point)
        {
            Vector3 offset = Vector3.ProjectOnPlane(point - home, Vector3.up);
            return point + (Vector3.ClampMagnitude(offset, territoryRadius) - offset);
        }

        private void Move(Vector3 destination, float speed)
        {
            if (!AgentReady)
                return;

            bool limitToTerritory = state is State.ChaseShoot or State.InvestigateFootsteps or State.InvestigateTrap
                or State.Search or State.PostTheftSearch or State.SearchTerritoryEdge;
            if (limitToTerritory)
                destination = ClampToTerritory(destination);

            actor.speed = speed;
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
                path.status != NavMeshPathStatus.PathComplete ||
                (limitToTerritory && !IsInTerritory(hit.position, territoryRadius)))
            {
                StopMovement();
                
                return;
            }

            if (limitToTerritory && IsInTerritory(actor.transform.position, territoryRadius))
            {
                foreach (Vector3 corner in path.corners)
                {
                    if (IsInTerritory(corner, territoryRadius)) continue;
                    StopMovement();
                    return;
                }
            }

            actor.isStopped = false;
            hasDestination = actor.SetPath(path);
            lastDestination = destination;
        }

        private bool Near(Vector3 position, float distance = 0.7f)
        {
            Vector3 offset = actor.transform.position - position;
            offset.y = 0f;
            
            return offset.sqrMagnitude <= distance * distance;
        }

        private void ChangeState(State next)
        {
            Stop();
            
            state = next;
            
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

            snoreTime = 0f;
            SetSleepIndicator(next == State.Sleeping);
        }

        private void SetSleepIndicator(bool visible)
        {
            if (visible && sleepIndicator == null)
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
            if (detectionIndicator != null)
                detectionIndicator.Hide();
            if (sleepIndicator != null)
                sleepIndicator.Hide();
            Stop();
        }

        private void OnDestroy()
        {
            if (dayProgression != null)
                dayProgression.DayStarted -= StartNewDay;
            if (story != null)
                story.ProgressChanged -= RefreshPresence;
            if (detectionIndicator != null)
                Destroy(detectionIndicator.gameObject);
            if (sleepIndicator != null)
                Destroy(sleepIndicator.gameObject);
        }
    }
}
