using UnityEngine;
using UnityEngine.Rendering;

namespace StayClose.Game.Presentation
{
    public class LightningBolt : MonoBehaviour
    {
        private const float Height = 140f;
        private const float Width = 4.5f;
        private const float Duration = 0.9f;
        private const float Spread = 7f;
        private const int Segments = 14;

        private LineRenderer line;
        private float age;

        internal static void Strike(Material material, Vector3 target)
        {
            if (material == null)
                return;

            var bolt = new GameObject("Lightning Bolt").AddComponent<LightningBolt>();
            bolt.CreateLine(material, target);
        }

        private void CreateLine(Material material, Vector3 target)
        {
            line = gameObject.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.startWidth = Width;
            line.endWidth = Width * 0.4f;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.positionCount = Segments + 1;
            for (int i = 0; i <= Segments; i++)
            {
                float left = 1f - i / (float)Segments;
                Vector2 offset = i < Segments ? Random.insideUnitCircle * Spread : Vector2.zero;
                line.SetPosition(i, target + new Vector3(offset.x, Height * left, offset.y));
            }
        }

        private void Update()
        {
            age += Time.deltaTime;
            if (age >= Duration)
            {
                Destroy(gameObject);
                return;
            }

            float flicker = Random.Range(0.6f, 1f);
            Color color = new Color(1f, 1f, 1f, flicker * Mathf.Clamp01(2f * (1f - age / Duration)));
            line.startColor = line.endColor = color;
        }
    }
}
