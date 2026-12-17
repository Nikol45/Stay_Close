using UnityEngine;
using UnityEngine.Rendering;

namespace StayClose.Game.Presentation
{
    public class BulletTracer : MonoBehaviour
    {
        private const float Speed = 110f;
        private const float Length = 4f;
        private const float Width = 0.08f;
        private const float MissDistance = 35f;

        private LineRenderer line;
        private Vector3 start;
        private Vector3 direction;
        private float range;
        private float travelled;

        internal static void Fire(Material material, Vector3 from, Vector3 to, bool hits)
        {
            if (material == null)
                return;

            var tracer = new GameObject("Bullet Tracer").AddComponent<BulletTracer>();
            tracer.start = from;
            tracer.direction = (to - from).normalized;
            tracer.range = Vector3.Distance(from, to) + (hits ? 0f : MissDistance);
            tracer.CreateLine(material);
        }

        private void CreateLine(Material material)
        {
            line = gameObject.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.positionCount = 2;
            line.startWidth = Width;
            line.endWidth = 0f;
            line.startColor = Color.white;
            line.endColor = new Color(1f, 1f, 1f, 0f);
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            DrawStreak();
        }

        private void Update()
        {
            travelled += Speed * Time.deltaTime;
            if (travelled - Length >= range)
                Destroy(gameObject);
            else
                DrawStreak();
        }

        private void DrawStreak()
        {
            line.SetPosition(0, start + direction * Mathf.Min(travelled, range));
            line.SetPosition(1, start + direction * Mathf.Max(0f, travelled - Length));
        }
    }
}
