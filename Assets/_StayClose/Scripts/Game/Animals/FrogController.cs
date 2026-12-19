using UnityEngine;
using UnityEngine.AI;
using StayClose.Game.Data;
using StayClose.Game.Core;

namespace StayClose.Game.Animals
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PreyController), typeof(NavMeshAgent))]
    public class FrogController : MonoBehaviour
    {
        private enum EscapeState { Shore, ApproachingWater, JumpingToWater, Submerged, ReturningToShore }

        private EscapeState state;
        private PreyController prey;
        private NavMeshAgent agent;
        private Collider body;
        private readonly RaycastHit[] jumpHits = new RaycastHit[16];
        private Renderer[] renderers;
        private bool[] rendererStates;
        private Collider[] colliders;
        private bool[] colliderStates;
        private bool hasSnapshot;
        private bool savedUpdatePosition;
        private bool savedIsStopped;
        private Vector3 shorePosition;
        private Vector3 navigationPosition;
        private Vector3 waterPosition;
        private Vector3 jumpStart;
        private Vector3 jumpEnd;
        private float jumpElapsed;
        private float jumpDuration;
        private float jumpHeight;
        private float rayHeight;
        private float hideTimer;
        private float returnRetryTimer;
        private float yawOffset;
        private Transform waterPoint;
        private string issue;
        private NavMeshPath landPath;
        private NavMeshPath approachPath;
        private readonly Vector3[] shoreCandidates = new Vector3[5];
        private readonly Vector3[] waterCandidates = new Vector3[5];
        private static readonly float[] FallbackAngles = { 0f, 45f, -45f, 90f, -90f };
        private GameObject[] waterObjects = new GameObject[0];
        private FrogWaterArea[] waterAreas = new FrogWaterArea[0];
        private int[] nearestAreas = new int[0];
        private float[] areaDistances = new float[0];
        private const int MaxPlannedAreas = 12;
        private const float BankSearchRadius = 0.5f;
        private float waterLookupTimer;
        private bool waterTagMissing;
        private bool planValid;
        private bool areaPlan;
        private Vector3 approachPosition;
        private float planTimer;
        private float hopPauseTimer;
        private bool idleInitialized;
        private float idleTimer;
        private bool shoreHopping;
        private float hopElapsed;
        private float hopDuration;
        private float landingPause;
        private float hopHeight;
        private Vector3 hopStart;
        private Vector3 hopEnd;
        private Vector3 hopStartNavigation;
        private Vector3 hopEndNavigation;
        private bool hopUpdatedPosition;
        private bool hopWasStopped;

        public bool IsShoreHopping
        {
            get { return shoreHopping; }
        }

        internal float CurrentHopSpeed => shoreHopping
            ? Mathf.Sqrt(FlatDistanceSquared(hopStart, hopEnd)) / hopDuration
            : 0f;

        public bool IsEscaping
        {
            get { return state != EscapeState.Shore; }
        }

        internal bool CanBeCaughtOnShore => state == EscapeState.Shore || state == EscapeState.ApproachingWater;

        public bool IsSubmerged
        {
            get { return state == EscapeState.Submerged; }
        }

        public bool IsReturning
        {
            get { return state == EscapeState.ReturningToShore; }
        }

        private void Awake()
        {
            FindComponents();
        }

        public void TickShore(PreyData data, Vector3 home, float modelYawOffset)
        {
            if (!isActiveAndEnabled || IsEscaping || data == null ||
                data.EscapeMode != PreyEscapeMode.Water || Time.deltaTime <= 0f)
                return;
            
            FindComponents();
            
            if (!IsAgentReady())
                return;
            
            yawOffset = modelYawOffset;
            
            UpdateRayHeight();
            RefreshWaterAreas();

            if (shoreHopping)
            {
                if (AdvanceLandHop(Time.deltaTime))
                    idleTimer = landingPause;
                return;
            }
            
            if (!idleInitialized)
            {
                idleInitialized = true;
                idleTimer = Random.Range(data.MinPauseDuration, data.MaxPauseDuration);
                
                StopAgent();
                
                return;
            }
            
            idleTimer -= Time.deltaTime;
            
            if (idleTimer > 0f)
                return;

            for (int attempt = 0; attempt < 8; attempt++)
            {
                Vector2 offset = Random.insideUnitCircle * data.WanderRadius;
                Vector3 wanted = home + new Vector3(offset.x, 0f, offset.y);
                
                float pause = Random.Range(data.MinPauseDuration, data.MaxPauseDuration);
                if (TryStartLandHop(wanted, data.FrogCalmHopDistance, data.WanderingSpeed,
                    pause / (data.FrogCalmHopDuration + pause),
                    data.FrogCalmHopHeight, true, home, data.WanderRadius, null, null, false))
                    
                    return;
            }
            
            StopAgent();
            idleTimer = Random.Range(data.MinPauseDuration, data.MaxPauseDuration);
        }

        public bool TryBeginEscape(PreyData data, Transform player, Transform cub, float modelYawOffset)
        {
            if (!isActiveAndEnabled || IsEscaping || data == null || data.EscapeMode != PreyEscapeMode.Water)
                return false;
            
            FindComponents();
            
            if (prey == null || !prey.CanBeCaught() || !IsAgentReady())
                return false;

            UpdateRayHeight();
            
            yawOffset = modelYawOffset;
            state = EscapeState.ApproachingWater;
            
            idleInitialized = false;
            planValid = false;
            planTimer = 0f;
            
            hopPauseTimer = 0f;
            
            if (shoreHopping)
                RunCurrentHop(data.RunSpeed);
            else
                StartEscapeAction(data, player, cub);
            return true;
        }

        // preyController drives this method so pounce locks and normal AI share one update order
        public void TickEscape(PreyData data, Transform player, Transform cub)
        {
            if (!IsEscaping || Time.deltaTime <= 0f)
                return;

            if (data == null || data.EscapeMode != PreyEscapeMode.Water)
            {
                CancelEscape();
                return;
            }

            if (state == EscapeState.ApproachingWater)
            {
                RefreshWaterAreas();
                planTimer = Mathf.Max(0f, planTimer - Time.deltaTime);
                
                if (!IsAgentReady())
                {
                    CancelLandHop();
                    return;
                }

                if (!planValid)
                {
                    bool wasWalking = prey.IsEscapeWalking;
                    if (prey.UpdateOpenEscapePace(!shoreHopping))
                    {
                        CancelEscape();
                        return;
                    }

                    if (wasWalking && !prey.IsEscapeWalking)
                    {
                        hopPauseTimer = 0f;
                        if (shoreHopping)
                            RunCurrentHop(data.RunSpeed);
                    }
                }

                if (shoreHopping)
                {
                    float hopDelta = prey.IsEscapeWalking ? Time.deltaTime : EscapeJumpDelta(data);
                    if (AdvanceLandHop(hopDelta))
                        hopPauseTimer = prey.IsEscapeWalking ? landingPause : data.FrogFleeHopPause;
                    return;
                }
                
                hopPauseTimer -= Time.deltaTime;
                
                if (hopPauseTimer <= 0f)
                    StartEscapeAction(data, player, cub);
                
                return;
            }

            if (state == EscapeState.Submerged)
            {
                hideTimer = Mathf.Max(0f, hideTimer - Time.deltaTime);
                returnRetryTimer -= Time.deltaTime;
                
                if (hideTimer > 0f || returnRetryTimer > 0f)
                    return;

                returnRetryTimer = 0.5f;
                
                if (!IsAgentReady() || !IsReturnSafe(data, player, cub) ||
                    !IsArcClear(waterPosition, shorePosition, data.WaterJumpHeight, waterPoint))
                    return;

                ShowOriginalRenderers();
                
                state = EscapeState.ReturningToShore;
                
                BeginJump(waterPosition, shorePosition, data);
                
                return;
            }

            if (state == EscapeState.ReturningToShore &&
                (!IsAgentReady() || !IsReturnSafe(data, player, cub)))
            {
                Submerge(0f);
                return;
            }

            jumpElapsed += state == EscapeState.JumpingToWater ? EscapeJumpDelta(data) : Time.deltaTime;
            
            float progress = Mathf.Clamp01(jumpElapsed / jumpDuration);
            transform.position = ArcPoint(jumpStart, jumpEnd, progress, jumpHeight);
            
            if (progress < 1f)
                return;

            if (state == EscapeState.JumpingToWater)
                Submerge(Mathf.Max(0.1f, data.WaterHideDuration));
            else
                CancelEscape();
        }

        private void FindComponents()
        {
            // navMeshPath uses Unity's native API and must not be created in a field initializer
            if (landPath == null)
                landPath = new NavMeshPath();
            if (approachPath == null)
                approachPath = new NavMeshPath();
            if (prey == null)
                prey = GetComponent<PreyController>();
            if (agent == null)
                agent = GetComponent<NavMeshAgent>();
            if (body == null)
                body = GetComponent<Collider>();
        }

        private void UpdateRayHeight()
        {
            rayHeight = body != null && body.enabled ? Mathf.Max(0.05f, body.bounds.extents.y * 0.5f) : 0.05f;
        }

        private void RefreshWaterAreas()
        {
            if (Time.unscaledTime < waterLookupTimer) return;
            waterLookupTimer = Time.unscaledTime + 1f;

            try
            {
                GameObject[] found = SceneReferences.FindTaggedThisFrame("FrogWater");
                if (found == waterObjects) return;
                waterObjects = found;
                waterTagMissing = false;
            }
            catch (UnityException)
            {
                waterObjects = new GameObject[0];
                waterTagMissing = true;
            }
            
            if (waterAreas.Length != waterObjects.Length) waterAreas = new FrogWaterArea[waterObjects.Length];
            
            for (int i = 0; i < waterObjects.Length; i++)
                waterAreas[i] = waterObjects[i].GetComponent<FrogWaterArea>();
        }

        private void SortWaterAreasByDistance()
        {
            if (nearestAreas.Length != waterObjects.Length)
            {
                nearestAreas = new int[waterObjects.Length];
                areaDistances = new float[waterObjects.Length];
            }

            for (int i = 0; i < waterObjects.Length; i++)
            {
                nearestAreas[i] = i;
                areaDistances[i] = waterObjects[i] == null || !waterObjects[i].activeInHierarchy ? float.PositiveInfinity
                    : waterAreas[i] != null ? (waterAreas[i].ClosestPoint(transform.position) - transform.position).sqrMagnitude
                    : FlatDistanceSquared(waterObjects[i].transform.position, transform.position);
            }

            System.Array.Sort(areaDistances, nearestAreas);
        }

        private bool FindWaterPlan(PreyData data)
        {
            RefreshWaterAreas();
            SortWaterAreasByDistance();
            
            planValid = false;
            waterPoint = null;
            
            if (waterTagMissing)
            {
                ReportIssue("Define the 'FrogWater' tag and assign it to the pond's FrogWaterArea.");
                return false;
            }
            
            NavMeshHit currentNav;
            
            if (!NavMesh.SamplePosition(transform.position, out currentNav, 1.5f, QueryFilter()))
                return false;

            float bestScore = Mathf.Infinity;
            float shoreOffset = Mathf.Max(data.WaterShoreOffset, agent.radius + 0.05f);
            float maximumJump = Mathf.Max(0.5f, data.WaterJumpDistance);
            
            int plannedAreas = Mathf.Min(waterObjects.Length, MaxPlannedAreas);
            for (int order = 0; order < plannedAreas; order++)
            {
                int areaIndex = nearestAreas[order];
                GameObject point = waterObjects[areaIndex];
                if (point == null || !point.activeInHierarchy)
                    continue;
                
                FrogWaterArea area = waterAreas[areaIndex];
                
                if (area == null)
                {
                    // existing point markers still work; a water area enables automatic nearest-bank selection
                    Vector3 difference = point.transform.position - transform.position;
                    
                    float score = difference.magnitude;
                    
                    if (difference.x * difference.x + difference.z * difference.z < 0.04f ||
                        score > maximumJump || score >= bestScore ||
                        !IsArcClear(transform.position, point.transform.position, data.WaterJumpHeight, point.transform))
                        continue;
                    
                    bestScore = score;
                    
                    approachPosition = transform.position;
                    
                    waterPosition = point.transform.position;
                    waterPoint = point.transform;
                    
                    areaPlan = false;
                    planValid = true;
                    
                    continue;
                }

                int count = area.GetEntryCandidates(transform.position, shoreOffset, shoreCandidates, waterCandidates);
                
                for (int i = 0; i < count; i++)
                {
                    float shortestPath = Mathf.Sqrt(FlatDistanceSquared(transform.position, shoreCandidates[i])) - BankSearchRadius;
                    if (shortestPath >= bestScore)
                        continue;

                    NavMeshHit bank;
                    
                    if (!NavMesh.SamplePosition(shoreCandidates[i], out bank, BankSearchRadius, QueryFilter()) ||
                        !IsDryPoint(bank.position) || !agent.CalculatePath(bank.position, approachPath) ||
                        approachPath.status != NavMeshPathStatus.PathComplete)
                        continue;
                    
                    Vector3[] corners = approachPath.corners;
                    if (corners.Length == 0 || !IsDryPath(corners)) continue;

                    Vector3 bankRoot = transform.position + bank.position - currentNav.position;
                    
                    if ((waterCandidates[i] - bankRoot).sqrMagnitude > maximumJump * maximumJump ||
                        !IsArcClear(bankRoot, waterCandidates[i], data.WaterJumpHeight, point.transform))
                        continue;
                    
                    float score = PathLength(corners);
                    
                    if (score >= bestScore)
                        continue;
                    
                    bestScore = score;
                    
                    approachPosition = bankRoot;
                    
                    waterPosition = waterCandidates[i];
                    waterPoint = point.transform;
                    
                    areaPlan = true;
                    planValid = true;
                }
            }
            if (!planValid)
                ReportIssue("No reachable water entry is available. Using escape hops and retrying.");
            else
                ReportIssue(null);
            
            return planValid;
        }

        private void StartEscapeAction(PreyData data, Transform player, Transform cub)
        {
            if (!planValid || planTimer <= 0f || waterPoint == null || !waterPoint.gameObject.activeInHierarchy)
            {
                FindWaterPlan(data);
                planTimer = 0.5f;
            }
            if (planValid)
            {
                if (!areaPlan || FlatDistanceSquared(transform.position, approachPosition) <= 0.04f)
                {
                    float range = Mathf.Max(0.5f, data.WaterJumpDistance);
                    
                    if ((waterPosition - transform.position).sqrMagnitude <= range * range &&
                        IsArcClear(transform.position, waterPosition, data.WaterJumpHeight, waterPoint))
                    {
                        prey.ResumeRunToWater();
                        CaptureState();
                        StopAgent();
                        
                        agent.updatePosition = false;
                        
                        SetColliders(false);
                        state = EscapeState.JumpingToWater;
                        
                        BeginJump(transform.position, waterPosition, data);
                        
                        return;
                    }
                    planValid = false;
                }
                else if (TryStartLandHop(approachPosition, data.FrogFleeHopDistance, data.RunSpeed, 0f,
                    data.FrogFleeHopHeight, false, Vector3.zero, 0f, player, cub, false))
                {
                    prey.ResumeRunToWater();
                    return;
                }
                else
                    planValid = false;
            }

            Transform threat = IsActive(player) ? player : cub;
            
            if (IsActive(cub) && (!IsActive(threat) ||
                FlatDistanceSquared(transform.position, cub.position) < FlatDistanceSquared(transform.position, threat.position)))
                threat = cub;
            if (IsActive(threat))
            {
                bool walking = prey.IsEscapeWalking;
                float distance = walking ? data.FrogCalmHopDistance : data.FrogFleeHopDistance;
                float speed = walking ? data.WalkSpeed : data.RunSpeed;
                float height = walking ? data.FrogCalmHopHeight : data.FrogFleeHopHeight;
                float pauseShare = walking ? data.FrogFleeHopPause / (data.FrogCalmHopDuration + data.FrogFleeHopPause) : 0f;
                Vector3 away = transform.position - threat.position;
                
                away.y = 0f;
                
                if (away.sqrMagnitude < 0.0001f)
                    away = Vector3.forward;
                away.Normalize();
                foreach (float angle in FallbackAngles)
                {
                    Vector3 wanted = transform.position + Quaternion.Euler(0f, angle, 0f) * away * distance;
                    if (TryStartLandHop(wanted, distance, speed, pauseShare,
                        height, false, Vector3.zero, 0f, player, cub, true))
                        
                        return;
                }
            }
            
            StopAgent();
            hopPauseTimer = 0.25f;
        }

        private bool TryStartLandHop(Vector3 wanted, float distance, float speed, float pauseShare, float height,
            bool constrainHome, Vector3 home, float homeRadius, Transform player, Transform cub, bool awayOnly)
        {
            NavMeshHit start;
            NavMeshHit target;
            
            if (!NavMesh.SamplePosition(transform.position, out start, 1.5f, QueryFilter()) ||
                !NavMesh.SamplePosition(wanted, out target, 0.5f, QueryFilter()) ||
                !agent.CalculatePath(target.position, landPath) || landPath.status != NavMeshPathStatus.PathComplete)
                return false;
            
            Vector3[] corners = landPath.corners;
            if (corners.Length < 2) return false;
            Vector3 firstLeg = corners[1] - start.position;
            
            float length = firstLeg.magnitude;
            
            if (length < 0.05f)
                return false;
            
            Vector3 step = start.position + firstLeg * (Mathf.Min(Mathf.Max(0.1f, distance), length) / length);
            NavMeshHit landing;
            
            if (!NavMesh.SamplePosition(step, out landing, 0.25f, QueryFilter()) ||
                !agent.CalculatePath(landing.position, landPath) || landPath.status != NavMeshPathStatus.PathComplete ||
                !IsDrySegment(start.position, landing.position))
                return false;

            corners = landPath.corners;
            if (corners.Length < 2 || PathLength(corners) > Mathf.Max(0.1f, distance) + 0.15f || !IsDryPath(corners))
                return false;
            
            Vector3 rootGoal = transform.position + landing.position - start.position;
            
            if (FlatDistanceSquared(rootGoal, transform.position) < 0.0025f ||
                (constrainHome && FlatDistanceSquared(rootGoal, home) > homeRadius * homeRadius))
                return false;
            if (awayOnly && ThreatDistanceSquared(rootGoal, player, cub) <=
                ThreatDistanceSquared(transform.position, player, cub) + 0.01f)
                return false;
            if (!IsArcClear(transform.position, rootGoal, height, null))
                return false;

            hopStart = transform.position;
            hopEnd = rootGoal;
            hopStartNavigation = agent.nextPosition;
            hopEndNavigation = agent.nextPosition + landing.position - start.position;
            hopUpdatedPosition = agent.updatePosition;
            hopWasStopped = agent.isStopped;
            hopElapsed = 0f;
            float cycleDuration = Mathf.Sqrt(FlatDistanceSquared(hopStart, hopEnd)) / Mathf.Max(0.01f, speed);
            landingPause = cycleDuration * pauseShare;
            hopDuration = cycleDuration - landingPause;
            hopHeight = Mathf.Max(0f, height);
            
            StopAgent();
            
            agent.updatePosition = false;
            shoreHopping = true;
            
            FaceDirection(hopEnd - hopStart);
            
            return true;
        }

        private void RunCurrentHop(float speed)
        {
            float progress = Mathf.Clamp01(hopElapsed / hopDuration);
            hopDuration = Mathf.Sqrt(FlatDistanceSquared(hopStart, hopEnd)) / Mathf.Max(0.01f, speed);
            hopElapsed = progress * hopDuration;
        }

        private float EscapeJumpDelta(PreyData data)
        {
            return Time.deltaTime * prey.EscapeRunSpeed / Mathf.Max(0.01f, data.RunSpeed);
        }

        private bool AdvanceLandHop(float delta)
        {
            hopElapsed += delta;
            
            float progress = Mathf.Clamp01(hopElapsed / hopDuration);
            
            transform.position = ArcPoint(hopStart, hopEnd, progress, hopHeight);
            
            if (progress < 1f)
                return false;

            bool landed = IsAgentReady() && agent.Warp(hopEndNavigation);
            
            if (landed)
                transform.position = hopEnd;
            else
            {
                transform.position = hopStart;
                
                if (IsAgentReady())
                    agent.nextPosition = hopStartNavigation;
                ReportIssue("A frog hop could not reconnect to navigation. Waiting and retrying.");
            }
            if (agent != null)
            {
                agent.updatePosition = hopUpdatedPosition;
                if (IsAgentReady())
                    agent.isStopped = true;
            }
            
            shoreHopping = false;
            
            return true;
        }

        private void CancelLandHop()
        {
            if (!shoreHopping)
                return;
            
            transform.position = hopStart;
            
            if (agent != null)
            {
                if (IsAgentReady())
                {
                    agent.nextPosition = hopStartNavigation;
                    agent.isStopped = hopWasStopped;
                }
                agent.updatePosition = hopUpdatedPosition;
            }
            
            shoreHopping = false;
        }

        private bool IsDryPoint(Vector3 point)
        {
            foreach (FrogWaterArea area in waterAreas)
                if (area != null && area.ContainsXZ(point))
                    return false;
            
            return true;
        }

        private bool IsDrySegment(Vector3 start, Vector3 end)
        {
            foreach (FrogWaterArea area in waterAreas)
                if (area != null && area.IntersectsXZ(start, end))
                    return false;
            
            return true;
        }

        private bool IsDryPath(Vector3[] corners)
        {
            foreach (Vector3 point in corners)
                if (!IsDryPoint(point))
                    return false;
            
            for (int i = 1; i < corners.Length; i++)
                if (!IsDrySegment(corners[i - 1], corners[i]))
                    return false;
            
            return true;
        }

        private static float PathLength(Vector3[] corners)
        {
            float length = 0f;
            
            for (int i = 1; i < corners.Length; i++)
                length += Vector3.Distance(corners[i - 1], corners[i]);
           
            return length;
        }

        private NavMeshQueryFilter QueryFilter()
        {
            return new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
        }

        private static bool IsActive(Transform target)
        {
            return target != null && target.gameObject.activeInHierarchy;
        }

        private static float ThreatDistanceSquared(Vector3 point, Transform player, Transform cub)
        {
            float distance = IsActive(player) ? FlatDistanceSquared(point, player.position) : Mathf.Infinity;
            
            return IsActive(cub) ? Mathf.Min(distance, FlatDistanceSquared(point, cub.position)) : distance;
        }

        private void FaceDirection(Vector3 direction)
        {
            direction.y = 0f;
            
            if (direction.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.LookRotation(direction) * Quaternion.Euler(0f, yawOffset, 0f);
        }

        private bool IsArcClear(Vector3 start, Vector3 end, float height, Transform targetWater)
        {
            const int segments = 12;
            
            Vector3 previous = start + Vector3.up * rayHeight;
            
            for (int segment = 1; segment <= segments; segment++)
            {
                Vector3 next = ArcPoint(start, end, segment / (float)segments, Mathf.Max(0f, height)) + Vector3.up * rayHeight;
                Vector3 direction = next - previous;
                
                float distance = direction.magnitude;
                
                if (distance > 0.0001f)
                {
                    int count = Physics.RaycastNonAlloc(previous, direction / distance, jumpHits, distance,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                    
                    if (count == jumpHits.Length)
                        return false;

                    for (int i = 0; i < count; i++)
                    {
                        if (jumpHits[i].collider == null)
                            continue;
                        
                        Transform hit = jumpHits[i].collider.transform;
                        
                        // ignore this frog and the water object's own collider hierarchy
                        if (hit.IsChildOf(transform) || (targetWater != null &&
                            (hit.IsChildOf(targetWater) || targetWater.IsChildOf(hit))))
                            continue;
                        
                        return false;
                    }
                }
                previous = next;
            }
            return true;
        }

        private void CaptureState()
        {
            shorePosition = transform.position;
            navigationPosition = agent.nextPosition;
            
            savedUpdatePosition = agent.updatePosition;
            savedIsStopped = agent.isStopped;
            
            renderers = GetComponentsInChildren<Renderer>(true);
            rendererStates = new bool[renderers.Length];
            
            for (int i = 0; i < renderers.Length; i++)
                rendererStates[i] = renderers[i].enabled;
            colliders = GetComponentsInChildren<Collider>(true);
            colliderStates = new bool[colliders.Length];
            
            for (int i = 0; i < colliders.Length; i++)
                colliderStates[i] = colliders[i].enabled;
            
            hasSnapshot = true;
        }

        private void BeginJump(Vector3 start, Vector3 end, PreyData data)
        {
            jumpStart = start;
            jumpEnd = end;
            jumpElapsed = 0f;
            jumpDuration = state == EscapeState.JumpingToWater
                ? Mathf.Max(0.01f, Mathf.Sqrt(FlatDistanceSquared(start, end)) / Mathf.Max(0.01f, data.RunSpeed))
                : Mathf.Max(0.05f, data.WaterJumpDuration);
            jumpHeight = Mathf.Max(0f, data.WaterJumpHeight);
            
            transform.position = start;
            
            Vector3 direction = end - start;
            
            direction.y = 0f;
            
            if (direction.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.LookRotation(direction) * Quaternion.Euler(0f, yawOffset, 0f);
        }

        private void Submerge(float duration)
        {
            transform.position = waterPosition;
            if (prey != null) prey.PlayWaterSplash();
            
            if (renderers != null)
            {
                foreach (Renderer renderer in renderers)
                    if (renderer != null)
                        renderer.enabled = false;
            }
            
            state = EscapeState.Submerged;
            hideTimer = duration;
            returnRetryTimer = 0f;
        }

        private bool IsReturnSafe(PreyData data, Transform player, Transform cub)
        {
            if (player == null || !player.gameObject.activeInHierarchy)
                return false;
            
            float radius = Mathf.Max(0.1f, data.WaterReturnSafetyRadius);
            
            return !IsThreatNear(player, radius * radius) && !IsThreatNear(cub, radius * radius);
        }

        private bool IsThreatNear(Transform threat, float radiusSquared)
        {
            if (threat == null || !threat.gameObject.activeInHierarchy)
                return false;
            
            return FlatDistanceSquared(threat.position, shorePosition) <= radiusSquared ||
                FlatDistanceSquared(threat.position, waterPosition) <= radiusSquared;
        }

        private static float FlatDistanceSquared(Vector3 a, Vector3 b)
        {
            Vector3 difference = a - b;
            
            difference.y = 0f;
            
            return difference.sqrMagnitude;
        }

        private static Vector3 ArcPoint(Vector3 start, Vector3 end, float progress, float height)
        {
            return Vector3.Lerp(start, end, progress) + Vector3.up * (4f * height * progress * (1f - progress));
        }

        private void SetColliders(bool value)
        {
            if (colliders == null)
                return;
            foreach (Collider collider in colliders)
                if (collider != null)
                    collider.enabled = value;
        }

        private void ShowOriginalRenderers()
        {
            if (renderers == null)
                return;
            
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] != null)
                    renderers[i].enabled = rendererStates[i];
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
            agent.velocity = Vector3.zero;
        }

        public void CancelEscape()
        {
            CancelLandHop();
            
            idleInitialized = false;
            
            planValid = false;
            
            if (!hasSnapshot)
            {
                state = EscapeState.Shore;
                waterPoint = null;
                return;
            }

            transform.position = shorePosition;
            
            if (agent != null)
            {
                if (IsAgentReady())
                {
                    agent.nextPosition = navigationPosition;
                    agent.isStopped = savedIsStopped;
                }
                agent.updatePosition = savedUpdatePosition;
            }
            
            ShowOriginalRenderers();
            
            if (colliders != null)
            {
                for (int i = 0; i < colliders.Length; i++)
                    if (colliders[i] != null)
                        colliders[i].enabled = colliderStates[i];
            }
            
            state = EscapeState.Shore;
            
            hasSnapshot = false;
            
            waterPoint = null;
            renderers = null;
            rendererStates = null;
            
            colliders = null;
            colliderStates = null;
        }

        private void ReportIssue(string message)
        {
            if (message != null && message != issue)
                Debug.LogWarning(name + ": " + message, this);
            issue = message;
        }

        private void OnDisable()
        {
            CancelEscape();
        }
    }
}
