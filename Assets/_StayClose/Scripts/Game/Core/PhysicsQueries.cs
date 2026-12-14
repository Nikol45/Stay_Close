using UnityEngine;

namespace StayClose.Game.Core
{
    internal static class PhysicsQueries
    {
        internal static bool IsInsideViewCone(Vector3 forward, Vector3 offset, float angle)
        {
            forward.y = 0f;
            offset.y = 0f;
            if (offset.sqrMagnitude < 0.0001f)
                return true;

            float minimumDot = Mathf.Cos(angle * 0.5f * Mathf.Deg2Rad);
            return Vector3.Dot(forward.normalized, offset.normalized) >= minimumDot;
        }

        internal static RaycastHit[] Raycast(Ray ray, float distance, RaycastHit[] buffer, out int count,
            int layers, QueryTriggerInteraction triggers)
        {
            count = Physics.RaycastNonAlloc(ray, buffer, distance, layers, triggers);
            if (count < buffer.Length) return buffer;

            // retry without the buffer when hits may have been omitted
            RaycastHit[] hits = Physics.RaycastAll(ray, distance, layers, triggers);
            count = hits.Length;
            return hits;
        }

        internal static RaycastHit[] SphereCast(Ray ray, float radius, float distance, RaycastHit[] buffer, out int count,
            int layers, QueryTriggerInteraction triggers)
        {
            count = Physics.SphereCastNonAlloc(ray, radius, buffer, distance, layers, triggers);
            if (count < buffer.Length) return buffer;

            RaycastHit[] hits = Physics.SphereCastAll(ray, radius, distance, layers, triggers);
            count = hits.Length;
            return hits;
        }
    }
}
