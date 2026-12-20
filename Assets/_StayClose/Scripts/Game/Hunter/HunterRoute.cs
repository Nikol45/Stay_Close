using UnityEngine;

namespace StayClose.Game.Hunter
{
    [DisallowMultipleComponent]
    public class HunterRoute : MonoBehaviour
    {
        // The patrol follows the order of the waypoints in the hierarchy.
        public int Count => transform.childCount;

        public Vector3 End => GetPoint(Count - 1);

        public Vector3 GetPoint(int index) => transform.GetChild(index).position;

        public int FindClosest(Vector3 position)
        {
            int closest = 0;
            float closestDistance = float.MaxValue;

            for (int i = 0; i < Count; i++)
            {
                float distance = (GetPoint(i) - position).sqrMagnitude;
                if (distance < closestDistance)
                {
                    closest = i;
                    closestDistance = distance;
                }
            }

            return closest;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = Color.yellow;
            for (int i = 1; i < Count; i++)
                Gizmos.DrawLine(GetPoint(i - 1), GetPoint(i));
        }
    }
}
