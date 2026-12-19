// strieborná guľka poľovníka, ktorá letí, zastaví sa o prekážku a zraní matku iba pri skutočnom zásahu

using StayClose.Game.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace StayClose.Game.Hunter
{
    public class HunterBullet : MonoBehaviour
    {
        private const float Radius = 0.035f;
        private static Material silver;

        private Transform shooter;
        private Vector3 velocity;
        private float damage;
        private float lifetime;

        internal static void Fire(Transform shooter, Vector3 from, Vector3 target, float speed, float lifetime,
            float damage, Material trailMaterial)
        {
            Vector3 direction = target - from;
            if (direction.sqrMagnitude < 0.0001f) direction = shooter.forward;

            HunterBullet bullet = CreateModel(from, trailMaterial).gameObject.AddComponent<HunterBullet>();
            bullet.shooter = shooter;
            bullet.velocity = direction.normalized * speed;
            bullet.damage = damage;
            bullet.lifetime = lifetime;
        }

        // only the silver ball with its trail, the ravine ending moves it itself
        internal static Transform CreateModel(Vector3 from, Material trailMaterial)
        {
            GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.name = "Hunter Bullet";
            // the bullet checks hits itself, its own collider would only get in the way
            Destroy(ball.GetComponent<Collider>());
            ball.transform.position = from;
            ball.transform.localScale = Vector3.one * Radius * 2f;
            Renderer renderer = ball.GetComponent<Renderer>();
            renderer.sharedMaterial = GetSilver();
            renderer.shadowCastingMode = ShadowCastingMode.Off;

            if (trailMaterial != null)
            {
                TrailRenderer trail = ball.AddComponent<TrailRenderer>();
                trail.sharedMaterial = trailMaterial;
                trail.time = 0.08f;
                trail.startWidth = Radius * 1.6f;
                trail.endWidth = 0f;
                trail.startColor = new Color(0.9f, 0.92f, 0.95f, 0.8f);
                trail.endColor = new Color(0.9f, 0.92f, 0.95f, 0f);
                trail.shadowCastingMode = ShadowCastingMode.Off;
                trail.receiveShadows = false;
            }
            return ball.transform;
        }

        private static Material GetSilver()
        {
            if (silver != null) return silver;
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            silver = new Material(shader) { name = "Hunter Bullet Silver" };
            Color color = new Color(0.82f, 0.84f, 0.88f);
            silver.color = color;
            if (silver.HasProperty("_BaseColor")) silver.SetColor("_BaseColor", color);
            if (silver.HasProperty("_Metallic")) silver.SetFloat("_Metallic", 0.9f);
            if (silver.HasProperty("_Smoothness")) silver.SetFloat("_Smoothness", 0.8f);
            return silver;
        }

        private void Update()
        {
            float delta = Time.deltaTime;
            if (delta <= 0f) return;

            lifetime -= delta;
            Vector3 position = transform.position;
            Vector3 step = velocity * delta;
            if (TryFindHit(position, step, out RaycastHit hit))
            {
                PlayerStats mother = hit.collider.GetComponentInParent<PlayerStats>();
                if (mother != null) mother.TakeDamage(damage, fromHunterShot: true);
                Destroy(gameObject);
                return;
            }

            transform.position = position + step;
            if (lifetime <= 0f) Destroy(gameObject);
        }

        // the nearest solid collider on the way, the hunter himself is skipped
        private bool TryFindHit(Vector3 position, Vector3 step, out RaycastHit nearest)
        {
            nearest = default;
            float distance = step.magnitude;
            RaycastHit[] hits = Physics.SphereCastAll(position, Radius, step / distance, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            bool found = false;
            foreach (RaycastHit hit in hits)
            {
                if (shooter != null && hit.collider.transform.IsChildOf(shooter)) continue;
                if (found && hit.distance >= nearest.distance) continue;
                nearest = hit;
                found = true;
            }
            return found;
        }
    }
}
