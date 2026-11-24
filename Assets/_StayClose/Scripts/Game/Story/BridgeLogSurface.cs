using UnityEngine;

namespace StayClose.Game.Story
{
    [ExecuteAlways, DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshCollider))]
    public sealed class BridgeLogSurface : MonoBehaviour
    {
        [SerializeField] private Mesh originalMesh;
        [SerializeField, Range(0f, 1.5f)] private float bend = 0.9f;
        [SerializeField, Range(0f, 15f)] private float twist = 7f;
        [SerializeField, Range(0f, 0.22f)] private float widthVariation = 0.14f;

        [Header("Drop Poses")]
        [SerializeField] private Transform afterDrop;

        internal Transform AfterDrop => afterDrop;

        private void OnDrawGizmos()
        {
            if (Application.isPlaying || originalMesh == null) return;
            Matrix4x4 previousMatrix = Gizmos.matrix;
            Color previousColor = Gizmos.color;
            DrawPoseOutline(afterDrop, new Color(1f, 0.65f, 0.2f));
            Gizmos.matrix = previousMatrix;
            Gizmos.color = previousColor;
        }

        private void DrawPoseOutline(Transform pose, Color color)
        {
            if (pose == null) return;
            Gizmos.matrix = Matrix4x4.TRS(pose.position, pose.rotation, transform.lossyScale);
            Gizmos.color = color;
            Gizmos.DrawWireMesh(originalMesh);
        }

        // The top keeps the original width and height at both banks.
        private const int Sections = 96;
        private const float TopHeight = 1.0392305f;
        private static readonly Vector2[] Profile =
        {
            new(0f, -1.04f), new(-0.56f, -1f), new(-0.88f, -0.76f), new(-1.1f, -0.43f),
            new(-1.18f, 0f), new(-1.11f, 0.38f), new(-0.91f, 0.74f), new(-0.72f, 0.95f),
            new(-0.6f, TopHeight), new(-0.3f, TopHeight), new(0f, TopHeight),
            new(0.3f, TopHeight), new(0.6f, TopHeight), new(0.73f, 0.97f), new(0.92f, 0.75f),
            new(1.12f, 0.39f), new(1.19f, 0f), new(1.08f, -0.45f), new(0.86f, -0.8f), new(0.55f, -1.01f)
        };

        private Mesh generatedMesh;
        private MeshFilter meshFilter;
        private MeshCollider meshCollider;
        private bool rebuildScheduled;

        private void OnValidate() => rebuildScheduled = true;
        private void OnEnable() => Rebuild();

        private void Update()
        {
            if (rebuildScheduled) Rebuild();
        }

        private void OnDisable() => ReleaseMesh();

        internal Vector3 WarpLocalPoint(Vector3 point)
        {
            SampleShape(point.z, out Vector2 center, out float width, out float roll);
            float sine = Mathf.Sin(roll);
            float cosine = Mathf.Cos(roll);
            float x = point.x * width;
            return new Vector3(center.x + x * cosine - point.y * sine,
                center.y + x * sine + point.y * cosine, point.z);
        }

        internal float WorldTopHalfWidth(float localZ, float localHalfWidth)
        {
            SampleShape(localZ, out _, out float width, out float roll);
            Vector3 across = new Vector3(Mathf.Cos(roll), Mathf.Sin(roll), 0f);
            return transform.TransformVector(across * (localHalfWidth * width)).magnitude;
        }

        // These intervals match the two painted patches in CliffCrossing_WetWood.
        internal static float MossWetness(float localZ)
        {
            float t = Mathf.Clamp01(localZ + 0.5f);
            return Mathf.Max(MossBand(t, 0.23f, 0.34f), MossBand(t, 0.56f, 0.79f));
        }

        private static float MossBand(float t, float start, float end)
        {
            const float feather = 0.02f;
            float edge = Mathf.Min(t - start, end - t);
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-feather, feather, edge));
        }

        private void SampleShape(float localZ, out Vector2 center, out float width, out float roll)
        {
            float t = Mathf.InverseLerp(-0.42f, 0.42f, localZ);
            float edgeEase = Mathf.Sin(t * Mathf.PI);
            edgeEase *= edgeEase;
            float wave = t * Mathf.PI * 2f;
            center = new Vector2(bend * edgeEase * Mathf.Sin(wave),
                0.055f * edgeEase * Mathf.Sin(wave * 1.5f));
            width = 1f + widthVariation * edgeEase * Mathf.Sin(wave * 1.7f + 0.5f);
            roll = twist * Mathf.Deg2Rad * edgeEase * Mathf.Sin(wave * 1.4f - 0.3f);
        }

        private void Rebuild()
        {
            rebuildScheduled = false;
            meshFilter = GetComponent<MeshFilter>();
            meshCollider = GetComponent<MeshCollider>();
            ReleaseMesh();
            generatedMesh = BuildMesh();
            meshFilter.sharedMesh = generatedMesh;
            meshCollider.sharedMesh = generatedMesh;
        }

        private void ReleaseMesh()
        {
            if (generatedMesh == null) return;
            if (meshFilter != null && meshFilter.sharedMesh == generatedMesh) meshFilter.sharedMesh = originalMesh;
            if (meshCollider != null && meshCollider.sharedMesh == generatedMesh) meshCollider.sharedMesh = originalMesh;
            if (Application.IsPlaying(gameObject)) Destroy(generatedMesh);
            else DestroyImmediate(generatedMesh);
            generatedMesh = null;
        }

        private Mesh BuildMesh()
        {
            // Repeat the underside vertex for the UV seam, on the side away from the walking surface.
            int ring = Profile.Length + 1;
            int firstCap = (Sections + 1) * ring;
            var vertices = new Vector3[firstCap + 2];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[Sections * Profile.Length * 6 + Profile.Length * 6];

            for (int section = 0; section <= Sections; section++)
            {
                float t = section / (float)Sections;
                for (int j = 0; j < ring; j++)
                {
                    Vector2 profile = Profile[j % Profile.Length];
                    int index = section * ring + j;
                    vertices[index] = WarpLocalPoint(new Vector3(profile.x, profile.y, t - 0.5f));
                    uv[index] = new Vector2(j / (float)Profile.Length, t);
                }
            }

            int triangle = 0;
            for (int section = 0; section < Sections; section++)
            {
                for (int j = 0; j < Profile.Length; j++)
                {
                    int a = section * ring + j;
                    triangles[triangle++] = a;
                    triangles[triangle++] = a + ring;
                    triangles[triangle++] = a + 1;
                    triangles[triangle++] = a + 1;
                    triangles[triangle++] = a + ring;
                    triangles[triangle++] = a + ring + 1;
                }
            }

            vertices[firstCap] = new Vector3(0f, 0f, -0.5f);
            vertices[firstCap + 1] = new Vector3(0f, 0f, 0.5f);
            uv[firstCap] = new Vector2(0.5f, 0f);
            uv[firstCap + 1] = new Vector2(0.5f, 1f);
            for (int j = 0; j < Profile.Length; j++)
            {
                triangles[triangle++] = firstCap;
                triangles[triangle++] = j;
                triangles[triangle++] = j + 1;
                triangles[triangle++] = firstCap + 1;
                triangles[triangle++] = Sections * ring + j + 1;
                triangles[triangle++] = Sections * ring + j;
            }

            var mesh = new Mesh { name = "Ravine crossing surface", hideFlags = HideFlags.HideAndDontSave };
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
