// Vyrez prednych noh v povodnej poze. Zachovava kostru, vahy aj animacie modelu.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace StayClose.Game.Presentation
{
    [DisallowMultipleComponent]
    public class FirstPersonLegs : MonoBehaviour
    {
        [SerializeField] private SkinnedMeshRenderer sourceRenderer;
        [Tooltip("Horna hranica pri napojeni noh na hrud, ako podiel vysky povodneho modelu.")]
        [SerializeField, Range(0f, 1f)] private float legTopCutoff = 0.765f;
        [Tooltip("Vnutorna hranica lavej nohy. Prava je zrkadlena; stred tela sa vynecha.")]
        [SerializeField, Range(0f, 0.49f)] private float innerLegCutoff = 0.3f;
        [Tooltip("Predna cast modelu obsahujuca nohy, od chvosta (0) k cumaku (1).")]
        [SerializeField] private Vector2 forwardRange = new Vector2(0.655f, 0.775f);

        private SkinnedMeshRenderer legsRenderer;
        private Mesh legsMesh;
        public SkinnedMeshRenderer Renderer => legsRenderer;

        private void Awake()
        {
            legsMesh = CreateLegsMesh(out string error);
            if (legsMesh == null)
            {
                Debug.LogError(error, this);
                return;
            }

            var visual = new GameObject("FirstPersonFrontLegs");
            visual.layer = sourceRenderer.gameObject.layer;
            visual.transform.SetParent(sourceRenderer.transform.parent, false);
            visual.transform.localPosition = sourceRenderer.transform.localPosition;
            visual.transform.localRotation = sourceRenderer.transform.localRotation;
            visual.transform.localScale = sourceRenderer.transform.localScale;
            legsRenderer = visual.AddComponent<SkinnedMeshRenderer>();
            legsRenderer.sharedMesh = legsMesh;
            legsRenderer.sharedMaterials = sourceRenderer.sharedMaterials;
            legsRenderer.bones = sourceRenderer.bones;
            legsRenderer.rootBone = sourceRenderer.rootBone;
            legsRenderer.localBounds = sourceRenderer.localBounds;
            legsRenderer.updateWhenOffscreen = true;
            legsRenderer.shadowCastingMode = ShadowCastingMode.Off;
            legsRenderer.forceRenderingOff = true;
        }

        private Mesh CreateLegsMesh(out string error)
        {
            error = null;
            Mesh source = sourceRenderer != null ? sourceRenderer.sharedMesh : null;
            if (source == null || !source.isReadable || source.vertexCount == 0)
            {
                error = "FirstPersonLegs: Prirad model lisky s povolenym Read/Write.";
                return null;
            }

            // Vyber je geometricky, preto zachova aj casti noh vazene na hrud.
            // Pocita sa iba raz z povodneho meshu, pocas animacie sa uz nohy nerezu.
            Vector3[] vertices = source.vertices;
            Matrix4x4 meshToPlayer = transform.worldToLocalMatrix * sourceRenderer.transform.localToWorldMatrix;
            var bounds = new Bounds(meshToPlayer.MultiplyPoint3x4(vertices[0]), Vector3.zero);
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = meshToPlayer.MultiplyPoint3x4(vertices[i]);
                bounds.Encapsulate(vertices[i]);
            }
            Vector3 size = bounds.size;
            size.x = Mathf.Max(size.x, 0.00001f);
            size.y = Mathf.Max(size.y, 0.00001f);
            size.z = Mathf.Max(size.z, 0.00001f);
            int[] vertexLeg = new int[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 point = vertices[i] - bounds.min;
                point = new Vector3(point.x / size.x, point.y / size.y, point.z / size.z);
                if (point.y > legTopCutoff || point.z < forwardRange.x || point.z > forwardRange.y) continue;
                if (point.x <= innerLegCutoff) vertexLeg[i] = 1;
                else if (point.x >= 1f - innerLegCutoff) vertexLeg[i] = 2;
            }

            Mesh mesh = Instantiate(source);
            mesh.name = "Fox first person forelegs";
            int triangleCount = 0;
            for (int submesh = 0; submesh < source.subMeshCount; submesh++)
            {
                int[] original = source.GetTriangles(submesh);
                var triangles = new List<int>();
                for (int i = 0; i < original.Length; i += 3)
                {
                    int leg = vertexLeg[original[i]];
                    if (leg == 0 || vertexLeg[original[i + 1]] != leg || vertexLeg[original[i + 2]] != leg) continue;
                    triangles.Add(original[i]);
                    triangles.Add(original[i + 1]);
                    triangles.Add(original[i + 2]);
                }
                triangleCount += triangles.Count / 3;
                mesh.SetTriangles(triangles, submesh, false);
            }
            if (triangleCount > 0) return mesh;
            error = "FirstPersonLegs: Vyrez neobsahuje nohy. Skontroluj jeho hranice a priradeny model.";
            Destroy(mesh);
            return null;
        }

        private void OnValidate()
        {
            forwardRange.x = Mathf.Clamp01(forwardRange.x);
            forwardRange.y = Mathf.Clamp(forwardRange.y, forwardRange.x, 1f);
        }

        private void OnDestroy()
        {
            if (legsRenderer != null) Destroy(legsRenderer.gameObject);
            if (legsMesh != null) Destroy(legsMesh);
        }
    }
}
