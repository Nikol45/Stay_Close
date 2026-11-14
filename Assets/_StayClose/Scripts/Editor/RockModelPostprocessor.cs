using UnityEditor;
using UnityEngine;

namespace StayClose.Editor
{
    // Permanent import rule for existing and future rock models, with no runtime script.
    public class RockModelPostprocessor : AssetPostprocessor
    {
        private bool IsRock => assetPath.StartsWith("Assets/_StayClose/Art/Models/Environment/Rocks/",
            System.StringComparison.Ordinal);

        public override uint GetVersion() => 1;

        private void OnPreprocessModel()
        {
            if (IsRock)
                ((ModelImporter)assetImporter).addCollider = false;
        }

        private void OnPostprocessModel(GameObject root)
        {
            if (!IsRock) return;

            MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
            {
                Mesh source = filters[i].sharedMesh;
                if (source == null) continue;

                Bounds bounds = source.bounds;
                float size = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
                if (size <= 0f) continue;

                // Some FBXs contain million-unit vertices and tiny compensating transforms.
                // Keep the collider vertices near the origin; its child transform restores the exact shape.
                Vector3[] vertices = source.vertices;
                for (int v = 0; v < vertices.Length; v++)
                    vertices[v] = (vertices[v] - bounds.center) / size;

                Mesh collisionMesh = new Mesh
                {
                    name = source.name + "_Collision",
                    indexFormat = source.indexFormat,
                    vertices = vertices,
                    triangles = source.triangles
                };
                collisionMesh.RecalculateBounds();
                context.AddObjectToAsset("RockCollisionMesh_" + i, collisionMesh);

                GameObject collision = new GameObject("RockCollision");
                collision.layer = filters[i].gameObject.layer;
                collision.transform.SetParent(filters[i].transform, false);
                collision.transform.localPosition = bounds.center;
                collision.transform.localScale = Vector3.one * size;
                collision.AddComponent<MeshCollider>().sharedMesh = collisionMesh;
            }
        }
    }
}
