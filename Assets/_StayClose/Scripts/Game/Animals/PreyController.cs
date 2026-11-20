using UnityEngine;
using UnityEngine.AI;
using StayClose.Game.Data;
using StayClose.Game.Player;
using StayClose.Game.Core;
using StayClose.Game.Inventory;
using StayClose.Game.World;

namespace StayClose.Game.Animals
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NavMeshAgent))]
    public class PreyController : MonoBehaviour
    {
        [Tooltip("Rýchlosť chôdze (Walk Speed) a úteku (Flee Speed) nastav v priradenom PreyData assete, v m/s. PreyController nimi pri pohybe prepisuje Speed na NavMeshAgent.")]
        [SerializeField] private PreyData data;

        [SerializeField, Min(0.1f)]
        private float burrowDangerRadius = 5f;

        [SerializeField, Min(1f)]
        private float fallbackFleeDistance = 4f;

        [SerializeField, Min(0.1f)]
        private float threatAvoidanceRadius = 1.5f;

        [SerializeField]
        private float modelYawOffset = 180f;

        [Header("Burrow Emergence")]
        [SerializeField, Min(0.05f)]
        private float burrowEmergeDuration = 0.6f;

        private Transform player;
        private PlayerController playerMovement;
        private Collider playerBody;
        private Collider cubBody;
        private Transform cub;
        private Transform[] burrows = new Transform[0];
        private Transform burrow;

        private NavMeshAgent agent;
        private Collider body;
        private NavMeshPath path;
        private FrogController frogController;

        private bool IsWaterEscaping
        {
            get { return frogController != null && frogController.IsEscaping; }
        }

        private static readonly float[] EscapeAngles =
        {
            0f, 45f, -45f, 90f, -90f
        };

        private Vector3 homePosition;
        private Vector3 destination;

        private float pauseTimer;
        private float fleeRepathTimer;
        private float referenceTimer;
        private GameObject[] burrowObjects;
        private readonly RaycastHit[] sightHits = new RaycastHit[16];
        private float calmTimer;
        private float detectionLevel;

        private bool initialized;
        private bool isWandering;
        private bool isFleeing;
        private bool caught;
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

        private bool isPounceLocked;
        private bool agentWasStopped;
        private bool agentUpdatedPosition;
        private PlayerController pounceHunter;

        public bool IsPounceLocked
        {
            get { return isPounceLocked; }
        }

        private string playerIssue;
        private string cubIssue;
        private string burrowIssue;

        private void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            agent.updateRotation = false;
            body = GetComponent<Collider>();
            frogController = GetComponent<FrogController>();
        }

        private void OnEnable()
        {
            ReleasePounceLock();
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

            detectionLevel = 0f;
            calmTimer = 0f;
            referenceTimer = 0f;

            burrow = null;
        }

        private void LateUpdate()
        {
            if (!initialized || !IsAgentReady() || isPounceLocked || isHiding || IsWaterEscaping || (frogController != null && frogController.IsShoreHopping))
                return;

            Vector3 direction = agent.velocity;
            direction.y = 0f;

            if (direction.sqrMagnitude < 0.0001f)
                return;

            // apply the model's forward-axis offset while facing its movement direction
            Quaternion rotation = Quaternion.LookRotation(direction) *
                Quaternion.Euler(0f, modelYawOffset, 0f);

            transform.rotation = Quaternion.RotateTowards(
                transform.rotation, rotation, agent.angularSpeed * Time.deltaTime);
        }

        internal bool CanLockForPounce => CanBeCaught() && !isPounceLocked && IsAgentReady();

        public bool TryLockForPounce(PlayerController hunter)
        {
            if (!CanLockForPounce || hunter == null || !hunter.isActiveAndEnabled || !hunter.IsPouncing())
                return false;

            isPounceLocked = true;
            pounceHunter = hunter;
            agentWasStopped = agent.isStopped;
            agentUpdatedPosition = agent.updatePosition;

            agent.isStopped = true;
            agent.velocity = Vector3.zero;
            agent.updatePosition = false;
            return true;
        }

        public void ReleasePounceLock()
        {
            if (!isPounceLocked)
                return;

            isPounceLocked = false;
            pounceHunter = null;
            fleeRepathTimer = 0f;

            if (IsAgentReady())
            {
                agent.nextPosition = transform.position;
                agent.isStopped = agentWasStopped;
            }

            if (agent != null)
                agent.updatePosition = agentUpdatedPosition;
        }

        public void Catch()
        {
            TryCatch();
        }

        private void Update()
        {
            if (isPounceLocked)
            {
                if (pounceHunter != null && pounceHunter.isActiveAndEnabled)
                    return;

                ReleasePounceLock();
            }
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
                frogController.TickEscape(data, player, cub);
                if (!frogController.IsEscaping)
                {
                    isFleeing = false;
                    isWandering = false;
                    detectionLevel = 0f;
                    homePosition = transform.position;
                    if (IsAgentReady())
                        BeginPause();
                }
                return;
            }

            if (frogController != null && frogController.IsShoreHopping &&
                (data.escapeMode != PreyEscapeMode.Water || !IsAgentReady()))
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

                isFleeing = false;
                detectionLevel = 0f;

                BeginPause();
            }

            if (Time.deltaTime <= 0f)
                return;

            // prey is fleeing
            if (isFleeing)
            {
                UpdateFlee();

                return;
            }

            bool seesPlayer = CanSeeTarget(player);
            bool seesCub = CanSeeTarget(cub);
            bool hearsPlayer = CanHearPlayer();
            bool detectsThreat = seesPlayer || seesCub || hearsPlayer;
            float detectionTime = data.detectionTime;
            if (seesPlayer && !seesCub && !hearsPlayer && playerMovement != null && playerMovement.IsCrouching())
                detectionTime *= Mathf.Max(1f, data.crouchDetectionTimeMultiplier);

            if (detectsThreat && detectionTime <= 0f)
            {
                detectionLevel = 1f;
            }
            else
            {
                detectionLevel = Mathf.MoveTowards(detectionLevel, detectsThreat ? 1f : 0f, Time.deltaTime / Mathf.Max(0.1f, detectionTime));
            }

            if (detectionLevel >= 1f)
            {
                Flee();

                return;
            }

            if (data.escapeMode == PreyEscapeMode.Water)
            {
                EnsureFrogController();
                frogController.TickShore(data, homePosition, modelYawOffset);
                return;
            }

            if (isWandering)
            {
                if (HasArrived() || (!agent.pathPending && (!agent.hasPath || agent.pathStatus != NavMeshPathStatus.PathComplete)))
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

            if (!IsActive(cub))
            {
                cub = FindUniqueTagged(SceneReferences.CubTag, false, ref cubIssue);
                cubBody = null;
            }
            if (cub != null && cubBody == null) cub.TryGetComponent(out cubBody);

            // only burrow prey depend on MouseBurrow tags or objects
            if (data.escapeMode != PreyEscapeMode.Burrow)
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

        private void BeginPause()
        {
            StopAgent();

            isWandering = false;

            pauseTimer = Random.Range(data.minPauseDuration, data.maxPauseDuration);
        }

        private void BeginWander()
        {
            // try some random points around the home position until we find a valid one
            for (int attempt = 0; attempt < 8; attempt++)
            {
                Vector2 offset = Random.insideUnitCircle * data.wanderRadius;

                Vector3 candidate = homePosition + new Vector3(offset.x, 0f, offset.y);

                if (TryMoveTo(candidate, data.walkSpeed, true))
                {
                    isWandering = true;

                    return;
                }
            }

            // if we can't find a valid point, pause and try again later
            BeginPause();
        }

        public void Flee()
        {
            if (!isActiveAndEnabled || caught || isHiding || IsWaterEscaping || isPounceLocked || isFleeing || data == null || !IsAgentReady())
            {
                return;
            }

            isWandering = false;
            isFleeing = true;

            detectionLevel = 1f;
            calmTimer = 0f;
            fleeRepathTimer = 0f;

            if (data.escapeMode == PreyEscapeMode.Water)
            {
                EnsureFrogController();
                frogController.TryBeginEscape(data, player, cub, modelYawOffset);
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
            if (data.escapeMode == PreyEscapeMode.Water)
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

            if (data.escapeMode == PreyEscapeMode.RunAway)
            {
                float safeDistance = Mathf.Max(data.safeDistance, data.detectionDistance + 1f);

                bool safe = ThreatDistanceSquared(transform.position) >= safeDistance * safeDistance;

                calmTimer = safe ? calmTimer + Time.deltaTime : 0f;

                if (calmTimer >= data.calmDownDuration)
                {
                    isFleeing = false;
                    detectionLevel = 0f;

                    // resume foraging from the current position, not the original home position
                    homePosition = transform.position;

                    BeginPause();
                    return;
                }
            }
            else if (burrow != null && IsBurrowBlocked(burrow))
            {
                // if burrow occupied by fox or cub, forget it and try to find another one
                burrow = null;
                fleeRepathTimer = 0f;
            }

            // mouse hides in burrow if it has arrived and the burrow is not blocked
            if (data.escapeMode == PreyEscapeMode.Burrow && !IsBurrowBlocked(burrow) && HasArrived())
            {
                HideInBurrow();
                return;
            }

            fleeRepathTimer -= Time.deltaTime;

            if (fleeRepathTimer <= 0f)
            {
                fleeRepathTimer = 0.25f;
                RefreshFleePath();
            }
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
            detectionLevel = 0f;
            calmTimer = 0f;
            hideTimer = Mathf.Max(0.1f, data.burrowHideDuration);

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
            detectionLevel = 0f;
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
            if (data.escapeMode == PreyEscapeMode.Burrow)
            {
                // continue fleeing to the current burrow if it is still reachable and not blocked
                if (!IsBurrowBlocked(burrow) && TryMoveTo(burrow.position, data.fleeSpeed, false))
                {
                    return;
                }

                // find a different burrow if the current one is blocked or unreachable
                burrow = FindNearestReachableBurrow();

                if (burrow != null && TryMoveTo(burrow.position, data.fleeSpeed, false))
                {
                    return;
                }

                burrow = null;
            }

            // no available burrow, or RunAway mode: flee away from the nearest threat
            if (!TryFleeWithoutBurrow())
                StopAgent();
        }

        private Transform FindNearestReachableBurrow()
        {
            Transform nearest = null;
            float shortestDistance = Mathf.Infinity;

            foreach (Transform candidate in burrows)
            {
                if (IsBurrowBlocked(candidate) || !TryCalculatePath(candidate.position))
                {
                    continue;
                }

                float distance = 0f;
                Vector3[] corners = path.corners;

                for (int i = 1; i < corners.Length; i++)
                {
                    distance += Vector3.Distance(
                        corners[i - 1],
                        corners[i]);
                }

                if (distance < shortestDistance)
                {
                    shortestDistance = distance;
                    nearest = candidate;
                }
            }

            return nearest;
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
            Transform threat = player;

            if (IsActive(cub) && (!IsActive(threat) || FlatDistanceSquared(current, cub.position) < FlatDistanceSquared(current, threat.position)))
            {
                threat = cub;
            }

            if (!IsActive(threat))
                return false;

            Vector3 away = current - threat.position;
            away.y = 0f;

            if (away.sqrMagnitude < 0.001f)
                away = Vector3.forward;

            away.Normalize();

            float currentSafety = ThreatDistanceSquared(current);

            float distance = fallbackFleeDistance;

            // if distance is too large, try to find a closer point by halving the distance each time
            for (int attempt = 0; attempt < 3; attempt++)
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

                    if (ApplyPath(goal, data.fleeSpeed))
                        return true;
                }

                distance *= 0.5f;
            }

            return false;
        }

        private bool IsEscapePathSafe(Vector3[] corners)
        {
            for (int i = 0; i < 2; i++)
            {
                Transform threat = i == 0 ? player : cub;

                if (!IsActive(threat))
                    continue;

                Vector2 threatPosition = new Vector2(threat.position.x, threat.position.z);

                float clearance = Mathf.Min(threatAvoidanceRadius, Mathf.Max(0f,
                        Mathf.Sqrt(FlatDistanceSquared(transform.position, threat.position)) - 0.05f));

                for (int j = 1; j < corners.Length; j++)
                {
                    Vector2 start = new Vector2(corners[j - 1].x, corners[j - 1].z);

                    Vector2 end = new Vector2(corners[j].x, corners[j].z);

                    Vector2 segment = end - start;

                    float t = segment.sqrMagnitude < 0.0001f ? 0f : Mathf.Clamp01(
                            Vector2.Dot(threatPosition - start, segment) / segment.sqrMagnitude);

                    Vector2 closestPoint = start + segment * t;

                    if ((threatPosition - closestPoint).sqrMagnitude < clearance * clearance)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private bool TryMoveTo(Vector3 target, float speed, bool wandering)
        {
            if (!TryCalculatePath(target))
                return false;

            Vector3[] corners = path.corners;
            Vector3 goal = corners[corners.Length - 1];

            // exclude points that are too close to the current position to avoid jittery movement
            if (wandering &&
                (FlatDistanceSquared(goal, homePosition) > data.wanderRadius * data.wanderRadius || (goal - transform.position).sqrMagnitude < 0.09f))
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

            NavMeshQueryFilter filter = new NavMeshQueryFilter
            {
                agentTypeID = agent.agentTypeID,
                areaMask = agent.areaMask
            };

            return NavMesh.SamplePosition(target, out hit, 1f, filter) &&
                agent.CalculatePath(hit.position, path) &&
                path.status == NavMeshPathStatus.PathComplete &&
                path.corners.Length >= 2;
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

        private bool CanSeeTarget(Transform target)
        {
            if (!IsActive(target) || data == null)
                return false;

            Collider targetBody = GetSightCollider(target);
            
            bool hasBody = body != null && body.enabled;
            bool hasTargetBody = targetBody != null && targetBody.enabled;

            Vector3 preyPosition = hasBody ? body.bounds.center : transform.position;
            Vector3 targetPosition = hasTargetBody ? targetBody.bounds.center : target.position;
            Vector3 forward = Quaternion.AngleAxis(-modelYawOffset, Vector3.up) * transform.forward;
            if (!PhysicsQueries.IsInsideViewCone(forward, targetPosition - preyPosition, data.fieldOfView))
                return false;

            Vector3 nearTarget = hasTargetBody ? targetBody.ClosestPoint(preyPosition) : targetPosition;
            Vector3 nearPrey = hasBody ? body.ClosestPoint(nearTarget) : preyPosition;
            return FlatDistanceSquared(nearTarget, nearPrey) <= data.detectionDistance * data.detectionDistance
                && HasClearSight(target, targetPosition);
        }

        private bool CanHearPlayer()
        {
            if (playerMovement == null || !playerMovement.isActiveAndEnabled)
                return false;

            float range = data.detectionDistance * playerMovement.GetFootstepAudibility(data.walkHearingFraction);
            return range > 0f && (playerMovement.transform.position - transform.position).sqrMagnitude <= range * range;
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
            return detectionLevel;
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
                !IsWaterEscaping &&
                !isHiding &&
                !caught &&
                isActiveAndEnabled;
        }

        public bool TryCatch() => TryCatch(null, Vector3.up);

        internal bool TryCatch(Vector3? fallbackGround, Vector3 fallbackNormal)
        {
            if (!CanBeCaught())
                return false;

            if (data == null || data.lootItem == null)
            {
                Debug.LogWarning(name + ": PreyData nema priradeny lootItem.", this);
                return false;
            }
            var item = new ItemInstance(data.lootItem);
            SceneReferences.TryFindUnique<PlayerInventory>(SceneReferences.PlayerTag, this, out var inventory, false);
            caught = true;
            if (inventory == null || !inventory.TryPickupHuntLoot(item))
            {
                if (!SceneReferences.TryFindUnique<WorldController>(SceneReferences.SystemsTag, this, out var world)
                    || !world.TrySpawnLoot(item, transform, out _, fallbackGround, fallbackNormal))
                {
                    caught = false;
                    return false;
                }
            }

            ReleasePounceLock();
            StopAgent();
            gameObject.SetActive(false);
            Destroy(gameObject);
            return true;
        }

        private float ThreatDistanceSquared(Vector3 point)
        {
            float distance = IsActive(player) ? FlatDistanceSquared(point, player.position) : Mathf.Infinity;

            if (IsActive(cub))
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

            agent.isStopped = true;
            agent.ResetPath();
        }

        private void OnDisable()
        {
            ReleasePounceLock();
            
            if (frogController != null)
                frogController.CancelEscape();
            
            RestoreEmergencePosition();
            RestoreHiddenComponents();
            
            isHiding = false;
            hideTimer = 0f;
            
            StopAgent();
            
            initialized = false;
        }
    }
}
