using UnityEngine;

namespace StayClose.Game.Animals
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider))]
    public class FrogWaterArea : MonoBehaviour
    {
        [SerializeField, HideInInspector, Min(0.01f)] private float entryInset = 0.35f;
        [SerializeField] private float surfaceHeightOffset;
        private BoxCollider volume;

        private BoxCollider Volume
        {
            get
            {
                if (volume == null)
                    volume = GetComponent<BoxCollider>();
                return volume;
            }
        }

        private void Awake()
        {
            if (Volume != null)
                Volume.isTrigger = true;
        }

        private void Reset()
        {
            if (Volume != null)
                Volume.isTrigger = true;
        }

        public bool ContainsXZ(Vector3 point)
        {
            if (!isActiveAndEnabled || Volume == null || !Volume.enabled)
                return false;
            
            Vector3 local = transform.InverseTransformPoint(point) - Volume.center;
            Vector3 half = Volume.size * 0.5f;
            
            return Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.z) <= half.z;
        }

        public Vector3 ClosestPoint(Vector3 point)
        {
            Vector3 center = Volume.center;
            Vector3 half = Volume.size * 0.5f;
            Vector3 local = transform.InverseTransformPoint(point) - center;
            local.x = Mathf.Clamp(local.x, -half.x, half.x);
            local.z = Mathf.Clamp(local.z, -half.z, half.z);
            Vector3 closest = transform.TransformPoint(local + center);
            closest.y = point.y;
            return closest;
        }

        public bool IntersectsXZ(Vector3 start, Vector3 end)
        {
            if (!isActiveAndEnabled || Volume == null || !Volume.enabled)
                return false;
            
            Vector3 a = transform.InverseTransformPoint(start) - Volume.center;
            Vector3 b = transform.InverseTransformPoint(end) - Volume.center;
            Vector3 half = Volume.size * 0.5f;
            
            float enter = 0f;
            float exit = 1f;
            
            return ClipAxis(a.x, b.x - a.x, -half.x, half.x, ref enter, ref exit) &&
                ClipAxis(a.z, b.z - a.z, -half.z, half.z, ref enter, ref exit);
        }

        // the first candidate is the nearest boundary point; the rest allow alternate reachable banks
        public int GetEntryCandidates(Vector3 from, float shoreOffset, Vector3[] shores, Vector3[] water)
        {
            if (!isActiveAndEnabled || Volume == null || !Volume.enabled ||
                shores == null || water == null || shores.Length < 5 || water.Length < 5)
                return 0;

            Vector3 center = Volume.center;
            center.y = surfaceHeightOffset;
            Vector3 half = Volume.size * 0.5f;
            
            if (half.x < 0.001f || half.z < 0.001f)
                return 0;
            
            Vector3 local = transform.InverseTransformPoint(from) - center;
            float x = Mathf.Clamp(local.x, -half.x, half.x);
            float z = Mathf.Clamp(local.z, -half.z, half.z);
            
            if (Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.z) <= half.z)
            {
                float nearest = half.x + local.x;
                x = -half.x;
                if (half.x - local.x < nearest) { nearest = half.x - local.x; x = half.x; }
                if (half.z + local.z < nearest) { nearest = half.z + local.z; x = local.x; z = -half.z; }
                if (half.z - local.z < nearest) { x = local.x; z = half.z; }
            }

            Vector3 boundary = transform.TransformPoint(center + new Vector3(x, 0f, z));
            Vector3 outward = from - boundary;
            
            outward.y = 0f;
            
            if (outward.sqrMagnitude < 0.0001f)
                outward = boundary - transform.TransformPoint(center);
            else if (ContainsXZ(from))
                outward = outward * -1f;
            
            outward.y = 0f;
            outward.Normalize();
            
            SetCandidate(0, x, z, outward, shoreOffset, shores, water);

            SetCandidate(1, -half.x, Mathf.Clamp(local.z, -half.z, half.z), WorldDirection(new Vector3(-1f, 0f, 0f)), shoreOffset, shores, water);
            SetCandidate(2, half.x, Mathf.Clamp(local.z, -half.z, half.z), WorldDirection(new Vector3(1f, 0f, 0f)), shoreOffset, shores, water);
            SetCandidate(3, Mathf.Clamp(local.x, -half.x, half.x), -half.z, WorldDirection(new Vector3(0f, 0f, -1f)), shoreOffset, shores, water);
            SetCandidate(4, Mathf.Clamp(local.x, -half.x, half.x), half.z, WorldDirection(new Vector3(0f, 0f, 1f)), shoreOffset, shores, water);
            
            return 5;
        }

        private void SetCandidate(int index, float x, float z, Vector3 outward, float shoreOffset, Vector3[] shores, Vector3[] water)
        {
            Vector3 center = Volume.center;
            center.y = surfaceHeightOffset;
            
            Vector3 half = Volume.size * 0.5f;
            Vector3 scale = transform.lossyScale;
            
            float insetX = Mathf.Min(half.x * 0.9f, Mathf.Max(0.01f, entryInset) / Mathf.Max(0.0001f, Mathf.Abs(scale.x)));
            float insetZ = Mathf.Min(half.z * 0.9f, Mathf.Max(0.01f, entryInset) / Mathf.Max(0.0001f, Mathf.Abs(scale.z)));
            
            Vector3 boundary = transform.TransformPoint(center + new Vector3(x, 0f, z));
            
            shores[index] = boundary + outward * Mathf.Max(0.1f, shoreOffset);
            
            water[index] = transform.TransformPoint(center + new Vector3(
                Mathf.Clamp(x, -half.x + insetX, half.x - insetX), 0f,
                Mathf.Clamp(z, -half.z + insetZ, half.z - insetZ)));
        }

        private Vector3 WorldDirection(Vector3 direction)
        {
            Vector3 origin = transform.TransformPoint(Vector3.zero);
            Vector3 result = transform.TransformPoint(direction) - origin;
            
            result.y = 0f;
            result.Normalize();
            
            return result;
        }

        private static bool ClipAxis(float start, float direction, float minimum, float maximum, ref float enter, ref float exit)
        {
            if (Mathf.Abs(direction) < 0.00001f)
                return start >= minimum && start <= maximum;
            
            float a = (minimum - start) / direction;
            float b = (maximum - start) / direction;
            
            if (a > b) { float temporary = a; a = b; b = temporary; }
            enter = Mathf.Max(enter, a);
            
            exit = Mathf.Min(exit, b);
            
            return enter <= exit;
        }
    }
}