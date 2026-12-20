// Draws both the landing point and the area where an assisted hit can count.

using StayClose.Game.Animals;
using StayClose.Game.Player;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace StayClose.Game.Presentation
{
    [DisallowMultipleComponent]
    public class PounceIndicator : MonoBehaviour
    {
        [SerializeField] private Color neutralColor = new Color(0.95f, 0.95f, 0.85f, 0.9f);
        [SerializeField] private Color targetColor = new Color(0.3f, 1f, 0.45f, 0.95f);
        [SerializeField, HideInInspector, Range(0f, 1f)] private float opacity = 0.5f;
        [SerializeField, HideInInspector, Min(0.005f)] private float lineWidth = 0.025f;
        [SerializeField, HideInInspector, Min(0.005f)] private float surfaceOffset = 0.02f;

        private const int RingSegments = 32;
        private const int LandingSegments = 12;
        private const int TargetSegments = 24;
        private const int MaxSegments = RingSegments + LandingSegments + TargetSegments;
        private readonly Vector3[] vertices = new Vector3[MaxSegments * 4];
        private readonly Color[] colors = new Color[MaxSegments * 4];
        private readonly int[] triangles = new int[MaxSegments * 6];
        private readonly Vector3[] points = new Vector3[RingSegments];
        private readonly Vector3[] normals = new Vector3[RingSegments];
        private readonly bool[] hasGround = new bool[RingSegments];
        private GameObject visual;
        private Mesh mesh;
        private MeshRenderer meshRenderer;
        private int vertexCount;
        private int indexCount;
        private float hideAt = Mathf.Infinity;

        private bool EnsureVisual() {
            if (visual != null)
                return true;
            Material material = Resources.Load<Material>("PounceIndicator");
            if (material == null) {
                Debug.LogError("PounceIndicator nema material Resources/PounceIndicator.", this);
                return false;
            }

            visual = new GameObject("Pounce landing indicator");
            SceneManager.MoveGameObjectToScene(visual, gameObject.scene);
            mesh = new Mesh { name = "Pounce indicator mesh" };
            mesh.MarkDynamic();
            visual.AddComponent<MeshFilter>().sharedMesh = mesh;
            meshRenderer = visual.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = material;
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            meshRenderer.lightProbeUsage = LightProbeUsage.Off;
            meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return true;
        }

        public void Show(PlayerController controller, PlayerController.PouncePlan basePlan,
            PlayerController.PouncePlan landingPlan, float radius, PreyController target, float keepSeconds = 0f) {
            if (!isActiveAndEnabled || !EnsureVisual())
                return;
            vertexCount = indexCount = 0;
            Color color = target != null ? targetColor : neutralColor;

            AddCircle(controller, basePlan.GroundPoint, radius, lineWidth, RingSegments,
                color, basePlan.HasGround);
            if (landingPlan.IsValid) {
                AddCircle(controller, landingPlan.GroundPoint, 0.045f, 0.04f, LandingSegments, color, landingPlan.HasGround);
                if (target != null) {
                    Collider body = target.GetBodyCollider();
                    Vector3 position = body != null ? body.bounds.center : target.transform.position;
                    position.y = landingPlan.GroundPoint.y;
                    float targetRadius = body != null
                        ? Mathf.Clamp(new Vector2(body.bounds.extents.x, body.bounds.extents.z).magnitude + 0.05f, 0.1f, 0.4f)
                        : 0.1f;
                    AddCircle(controller, position, targetRadius, lineWidth * 0.65f, TargetSegments, targetColor, true);
                }
            }

            mesh.Clear(false);
            mesh.SetVertices(vertices, 0, vertexCount);
            mesh.SetColors(colors, 0, vertexCount);
            mesh.SetIndices(triangles, 0, indexCount, MeshTopology.Triangles, 0, true);
            meshRenderer.enabled = true;
            hideAt = keepSeconds > 0f ? Time.time + keepSeconds : Mathf.Infinity;
        }

        private void AddCircle(PlayerController controller, Vector3 center, float radius, float width,
            int segments, Color color, bool projectToGround) {
            color.a *= opacity;
            for (int i = 0; i < segments; i++) {
                float angle = i * Mathf.PI * 2f / segments;
                Vector3 point = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                normals[i] = Vector3.up;
                hasGround[i] = true;
                if (projectToGround) {
                    hasGround[i] = controller.TryGetPounceGround(point, out RaycastHit hit)
                        && Mathf.Abs(hit.point.y - center.y) < 0.6f;
                    if (hasGround[i]) {
                        point = hit.point;
                        normals[i] = hit.normal;
                    }
                }
                points[i] = point + normals[i] * surfaceOffset;
            }

            for (int i = 0; i < segments; i++) {
                int next = (i + 1) % segments;
                if (!hasGround[i] || !hasGround[next]
                    || Mathf.Abs(points[i].y - points[next].y) > 0.35f)
                    continue;
                Vector3 side = Vector3.Cross((normals[i] + normals[next]).normalized,
                    points[next] - points[i]).normalized * width * 0.5f;
                int start = vertexCount;
                vertices[vertexCount++] = points[i] - side;
                vertices[vertexCount++] = points[i] + side;
                vertices[vertexCount++] = points[next] + side;
                vertices[vertexCount++] = points[next] - side;
                for (int j = start; j < vertexCount; j++)
                    colors[j] = color;
                triangles[indexCount++] = start;
                triangles[indexCount++] = start + 1;
                triangles[indexCount++] = start + 2;
                triangles[indexCount++] = start;
                triangles[indexCount++] = start + 2;
                triangles[indexCount++] = start + 3;
            }
        }

        public void Hide() {
            if (meshRenderer != null)
                meshRenderer.enabled = false;
            hideAt = Mathf.Infinity;
        }

        private void Update() {
            if (Time.time >= hideAt)
                Hide();
        }

        private void OnDisable() => Hide();

        private void OnDestroy() {
            if (Application.isPlaying) {
                if (visual != null) Destroy(visual);
                if (mesh != null) Destroy(mesh);
            }
            else {
                if (visual != null) DestroyImmediate(visual);
                if (mesh != null) DestroyImmediate(mesh);
            }
        }
    }
}
