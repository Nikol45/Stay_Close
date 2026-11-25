using UnityEngine;
using UnityEngine.AI;
using StayClose.Game.Core;

namespace StayClose.Game.World
{
    public enum SpawnPointType
    {
        PlayerStart = 0,
        CubStart = 1,
        Hunter = 4
    }

    [DisallowMultipleComponent]
    public class SpawnPoint : MonoBehaviour
    {
        private const float NavMeshSearchRadius = 5f;

        [SerializeField] private SpawnPointType type;

        public SpawnPointType Type => type;

        public static SpawnPoint Find(SpawnPointType type)
        {
            foreach (GameObject candidate in SceneReferences.FindAllTagged(SceneReferences.SpawnPointTag))
            {
                if (candidate.TryGetComponent(out SpawnPoint point) && point.Type == type)
                    return point;
            }

            return null;
        }

        public static bool TryFindNavMeshPosition(Vector3 position, out Vector3 navMeshPosition)
        {
            bool found = NavMesh.SamplePosition(position, out NavMeshHit hit, NavMeshSearchRadius, NavMesh.AllAreas);
            navMeshPosition = found ? hit.position : position;
            return found;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(transform.position, 0.4f);
            Gizmos.DrawLine(transform.position, transform.position + transform.forward);
        }
    }
}
