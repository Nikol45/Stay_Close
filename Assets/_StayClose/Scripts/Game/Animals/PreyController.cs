using UnityEngine;
using UnityEngine.AI;
using StayClose.Game.Data;
using StayClose.Game.Player;

namespace StayClose.Game.Animals
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NavMeshAgent))]

    public class PreyController : MonoBehaviour
    {
        [SerializeField] private PreyData data;
        [SerializeField] private Transform player;
        [SerializeField] private Transform cub;
        [SerializeField] private Transform[] burrows;
        [SerializeField, Min(0.1f)] private float burrowDangerRadius = 5f;
        [SerializeField, Min(1f)] private float fallbackFleeDistance = 4f;

        private Transform burrow;

        private NavMeshAgent agent;

        private Vector3 homePosition;
        private Vector3 destination;

        private float pauseTimer;
        private float fleeRepathTimer;
        private bool isWandering;
        private bool isFleeing;

        private void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
        }

        private void Start()
        {
            if (data == null || player == null || burrows == null || burrows.Length == 0)
            {
                StopWithError("Missing References: Player, Prey Data, or Burrows!");
                return;
            }

            if (!IsAgentReady())
            {
                StopWithError("NavMeshAgent disabled or Mouse not on NavMesh!");
                return;
            }

            homePosition = transform.position;
            agent.stoppingDistance = 0.15f;

            BeginPause();
        }

        private void Update()
        {
            if (!IsAgentReady())
            {
                StopWithError("Mouse lost NavMesh!");
                return;
            }

            // Startle mouse if it sees the player or cub (while standing or walking), and it's not already fleeing.
            if (!isFleeing && (CanSeeTarget(player) || CanSeeTarget(cub)))
            {
                Flee();
                return;
            }

            // Mouse is fleeing.
            if (isFleeing)
            {
                // If burrow occupied by fox or cub, forget it and try to find another one.
                if (burrow != null && IsBurrowBlocked(burrow))
                {
                    burrow = null;
                    fleeRepathTimer = 0f;
                }

                fleeRepathTimer -= Time.deltaTime;

                if (fleeRepathTimer <= 0f)
                {
                    fleeRepathTimer = 0.2f;
                    RefreshFleePath();
                }

                // Mouse hides in burrow if it has arrived and the burrow is not blocked.
                if (!IsBurrowBlocked(burrow) && HasArrived())
                {
                    gameObject.SetActive(false);
                }

                return;
            }

            if (isWandering)
            {
                bool pathFailed = !agent.pathPending && agent.pathStatus != NavMeshPathStatus.PathComplete;

                if (HasArrived() || pathFailed)
                {
                    BeginPause();
                }

                return;
            }

            pauseTimer -= Time.deltaTime;

            if (pauseTimer <= 0f)
            {
                BeginWander();
            }
        }

        private void BeginPause()
        {
            agent.isStopped = true;
            agent.ResetPath();

            isWandering = false;

            pauseTimer = Random.Range(data.minPauseDuration, data.maxPauseDuration);
        }

        private void BeginWander()
        {
            // Try some random points around the home position until we find a valid one.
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

            // If we can't find a valid point, pause and try again later.
            BeginPause();
        }

        public void Flee()
        {
            if (isFleeing || !isActiveAndEnabled)
                return;

            if (data == null || !IsAgentReady())
            {
                StopWithError("Flee needs data and a functional agent!");
                return;
            }

            isWandering = false;
            isFleeing = true;
            fleeRepathTimer = 0.2f;

            RefreshFleePath();
        }

        private bool CanSeeTarget(Transform target)
        {
            if (target == null || data == null)
                return false;

            float distanceSquared = (target.position - transform.position).sqrMagnitude;

            if (distanceSquared > data.detectionDistance * data.detectionDistance)
                return false;

            Vector3 eyePosition = transform.position + Vector3.up * 0.1f;

            Collider mouseBody = GetComponent<Collider>();

            if (mouseBody != null)
            {
                eyePosition = mouseBody.bounds.center +
                Vector3.up * mouseBody.bounds.extents.y * 0.5f;
            }

            Vector3 targetPosition = target.position;

            Collider targetBody = target.GetComponent<Collider>();

            if (targetBody != null)
                targetPosition = targetBody.bounds.center;

            Vector3 direction = targetPosition - eyePosition;
            float sightDistance = direction.magnitude;

            if (sightDistance < 0.001f)
                return true;

            RaycastHit[] hits = Physics.RaycastAll(
                eyePosition,
                direction / sightDistance,
                sightDistance,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            foreach (RaycastHit hit in hits)
            {
                Transform hitObject = hit.collider.transform;

                // Ignore colliders that belong to the mouse itself or the target.
                if (hitObject == transform ||
                    hitObject.IsChildOf(transform) ||
                    hitObject == target ||
                    hitObject.IsChildOf(target))
                    continue;

                return false;
            }

            return true;
        }

        private Transform FindNearestReachableBurrow()
        {
            if (burrows == null)
                return null;

            Transform nearest = null;
            float shortestDistance = Mathf.Infinity;

            var filter = new NavMeshQueryFilter
            {
                agentTypeID = agent.agentTypeID,
                areaMask = agent.areaMask
            };

            var path = new NavMeshPath();

            foreach (Transform candidate in burrows)
            {
                if (IsBurrowBlocked(candidate))
                    continue;

                if (!NavMesh.SamplePosition(candidate.position, out NavMeshHit hit, 1f, filter))
                    continue;

                if (!agent.CalculatePath(hit.position, path) || path.status != NavMeshPathStatus.PathComplete)
                    continue;

                Vector3[] corners = path.corners;
                float pathDistance = 0f;

                for (int i = 1; i < corners.Length; i++)
                {
                    pathDistance += Vector3.Distance(
                        corners[i - 1], corners[i]);
                }

                if (pathDistance < shortestDistance)
                {
                    shortestDistance = pathDistance;
                    nearest = candidate;
                }
            }

            return nearest;
        }

        private bool IsBurrowBlocked(Transform entrance)
        {
            if (entrance == null || !entrance.gameObject.activeInHierarchy)
                return true;

            return IsThreatNearBurrow(player, entrance) || IsThreatNearBurrow(cub, entrance);
        }

        private bool IsThreatNearBurrow(Transform threat, Transform entrance)
        {
            if (threat == null || !threat.gameObject.activeInHierarchy)
                return false;

            Vector3 difference = threat.position - entrance.position;

            // Ignore vertical distance, we only care about horizontal proximity.
            difference.y = 0f;

            return difference.sqrMagnitude <= burrowDangerRadius * burrowDangerRadius;
        }

        private void RefreshFleePath()
        {
            // Continue fleeing to the current burrow if it's still reachable and not blocked.
            if (!IsBurrowBlocked(burrow) && TryMoveTo(burrow.position, data.fleeSpeed, false))
                return;

            // Find different burrow if the current one is blocked or unreachable.
            burrow = FindNearestReachableBurrow();

            if (burrow != null && TryMoveTo(burrow.position, data.fleeSpeed, false))
                return;

            burrow = null;

            // No available burrow, try to flee in a random direction away from the nearest threat.
            if (TryFleeWithoutBurrow())
                return;

            // If we can't find a passable escape, try again later.
            agent.isStopped = true;
            agent.ResetPath();
        }

        private bool TryFleeWithoutBurrow()
        {
            Vector3 currentPosition = transform.position;

            Transform nearestThreat = null;
            float nearestDistanceSquared = Mathf.Infinity;

            Transform[] threats = { player, cub };

            foreach (Transform threat in threats)
            {
                if (threat == null || !threat.gameObject.activeInHierarchy)
                    continue;

                Vector3 offset = currentPosition - threat.position;
                offset.y = 0f;

                if (offset.sqrMagnitude < nearestDistanceSquared)
                {
                    nearestDistanceSquared = offset.sqrMagnitude;
                    nearestThreat = threat;
                }
            }

            if (nearestThreat == null)
                return false;

            Vector3 away = currentPosition - nearestThreat.position;
            away.y = 0f;

            if (away.sqrMagnitude < 0.001f)
            {
                away = -transform.forward;
                away.y = 0f;

                if (away.sqrMagnitude < 0.001f)
                    away = Vector3.forward;
            }

            away.Normalize();

            var filter = new NavMeshQueryFilter
            {
                agentTypeID = agent.agentTypeID,
                areaMask = agent.areaMask
            };

            float[] angles = { 0f, 45f, -45f, 90f, -90f };
            float stepDistance = fallbackFleeDistance;

            var path = new NavMeshPath();

            // If distance is too large, try to find a closer point by halving the distance each time.
            for (int attempt = 0; attempt < 3; attempt++)
            {
                foreach (float angle in angles)
                {
                    Vector3 direction = Quaternion.Euler(0f, angle, 0f) * away;

                    Vector3 candidate = currentPosition + direction * stepDistance;

                    if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 1f, filter))
                        continue;

                    Vector3 movement = hit.position - currentPosition;
                    movement.y = 0f;

                    Vector3 fromThreat = hit.position - nearestThreat.position;
                    fromThreat.y = 0f;

                    // Goal is too close to the current position or not farther from the threat than the current position.
                    if (movement.sqrMagnitude < 0.25f || fromThreat.sqrMagnitude <= nearestDistanceSquared + 0.01f)
                        continue;

                    if (!agent.CalculatePath(hit.position, path) || path.status != NavMeshPathStatus.PathComplete || !IsEscapePathSafe(path))
                        continue;

                    agent.speed = data.fleeSpeed;
                    agent.isStopped = false;

                    if (!agent.SetPath(path))
                    {
                        agent.isStopped = true;
                        continue;
                    }

                    destination = hit.position;
                    return true;
                }

                stepDistance *= 0.5f;
            }

            return false;
        }

        private bool IsEscapePathSafe(NavMeshPath path)
        {
            Vector3[] corners = path.corners;

            if (corners.Length < 2)
                return false;

            Vector2 mousePosition = new Vector2(transform.position.x, transform.position.z);

            for (int i = 0; i < 2; i++)
            {
                Transform threat = i == 0 ? player : cub;

                if (threat == null || !threat.gameObject.activeInHierarchy)
                    continue;

                Vector2 threatPosition = new Vector2(threat.position.x, threat.position.z);

                float minimumDistance = Mathf.Max(0f, Vector2.Distance(mousePosition, threatPosition) - 0.05f);

                for (int j = 1; j < corners.Length; j++)
                {
                    Vector2 start = new Vector2(corners[j - 1].x, corners[j - 1].z);

                    Vector2 end = new Vector2(corners[j].x, corners[j].z);

                    Vector2 segment = end - start;

                    float t = segment.sqrMagnitude < 0.0001f ? 0f : Mathf.Clamp01(Vector2.Dot(threatPosition - start, segment) / segment.sqrMagnitude);

                    Vector2 closestPoint = start + segment * t;

                    if ((threatPosition - closestPoint).sqrMagnitude < minimumDistance * minimumDistance)
                        return false;
                }
            }

            return true;
        }

        private bool TryMoveTo(Vector3 target, float speed, bool wandering)
        {
            var filter = new NavMeshQueryFilter
            {
                agentTypeID = agent.agentTypeID,
                areaMask = agent.areaMask
            };

            if (!NavMesh.SamplePosition(target, out NavMeshHit hit, 1f, filter))
            {
                return false;
            }

            if (wandering)
            {
                Vector3 fromHome = hit.position - homePosition;
                fromHome.y = 0f;

                if (fromHome.sqrMagnitude > data.wanderRadius * data.wanderRadius)
                {
                    return false;
                }

                // Exclude points that are too close to the current position to avoid jittery movement.
                if ((hit.position - transform.position).sqrMagnitude < 0.09f)
                {
                    return false;
                }
            }

            var path = new NavMeshPath();

            if (!agent.CalculatePath(hit.position, path) || path.status != NavMeshPathStatus.PathComplete)
            {
                return false;
            }

            agent.speed = speed;
            agent.isStopped = false;

            if (!agent.SetPath(path))
            {
                agent.isStopped = true;
                return false;
            }

            destination = hit.position;
            return true;
        }

        private bool HasArrived()
        {
            if (agent.pathPending)
                return false;

            float arrivalDistance = agent.stoppingDistance + 0.05f;

            return agent.remainingDistance <= arrivalDistance && (transform.position - destination).sqrMagnitude <= arrivalDistance * arrivalDistance;
        }

        private bool IsAgentReady()
        {
            return agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh;
        }

        private void StopWithError(string message)
        {
            if (IsAgentReady())
            {
                agent.isStopped = true;
                agent.ResetPath();
            }

            Debug.LogError($"{gameObject.name}: {message}", this);
            enabled = false;
        }
    }
}