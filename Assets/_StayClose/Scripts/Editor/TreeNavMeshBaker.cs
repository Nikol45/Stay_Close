using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace StayClose.Editor
{
    public static class TreeNavMeshBaker
    {
        private const string MenuPath = "Tools/Bake NavMesh With Trees";
        private const float TrunkCheckDistance = 0.3f;

        [MenuItem(MenuPath)]
        private static void BakeOpenScene()
        {
            NavMeshSurface[] surfaces = Object.FindObjectsByType<NavMeshSurface>(FindObjectsSortMode.None);
            if (surfaces.Length == 0)
            {
                Debug.LogWarning("TreeNavMeshBaker: The open scene has no NavMeshSurface.");
                return;
            }

            LogTreesOnNavMesh("before bake");

            foreach (NavMeshSurface surface in surfaces)
                BakeWithTrees(surface);

            AssetDatabase.SaveAssets();
            LogTreesOnNavMesh("after bake");
        }

        private static void BakeWithTrees(NavMeshSurface surface)
        {
            NavMeshData savedData = surface.navMeshData;
            var treeColliders = new GameObject("Tree NavMesh Colliders");
            treeColliders.transform.SetParent(surface.transform, false);

            // Add temporary tree colliders for baking and remove them before saving the scene data.
            try
            {
                foreach (Terrain terrain in Terrain.activeTerrains)
                    AddTreeColliders(terrain, treeColliders.transform);

                surface.BuildNavMesh();
            }
            finally
            {
                Object.DestroyImmediate(treeColliders);
            }

            SaveIntoAsset(surface, savedData);
        }

        private static void AddTreeColliders(Terrain terrain, Transform parent)
        {
            TerrainData data = terrain.terrainData;
            foreach (TreeInstance tree in data.treeInstances)
            {
                GameObject prefab = data.treePrototypes[tree.prototypeIndex].prefab;
                if (prefab == null || !prefab.TryGetComponent(out CapsuleCollider trunk))
                    continue;

                var obstacle = new GameObject("Tree", typeof(CapsuleCollider));
                obstacle.layer = terrain.gameObject.layer;
                obstacle.transform.SetParent(parent, false);
                obstacle.transform.SetPositionAndRotation(GetTreePosition(terrain, tree),
                    Quaternion.Euler(0f, tree.rotation * Mathf.Rad2Deg, 0f));
                obstacle.transform.localScale = new Vector3(tree.widthScale, tree.heightScale, tree.widthScale);

                var copy = obstacle.GetComponent<CapsuleCollider>();
                copy.center = trunk.center;
                copy.radius = trunk.radius;
                copy.height = trunk.height;
                copy.direction = trunk.direction;
            }
        }

        private static void SaveIntoAsset(NavMeshSurface surface, NavMeshData savedData)
        {
            if (savedData == null || !AssetDatabase.Contains(savedData))
            {
                Debug.LogWarning("TreeNavMeshBaker: Bake '" + surface.name + "' once with its Bake button so it has a NavMesh asset.", surface);
                return;
            }

            NavMeshData bakedData = surface.navMeshData;
            string assetName = savedData.name;
            EditorUtility.CopySerialized(bakedData, savedData);
            savedData.name = assetName;

            surface.RemoveData();
            surface.navMeshData = savedData;
            surface.AddData();
            Object.DestroyImmediate(bakedData);
            EditorUtility.SetDirty(savedData);
        }

        private static void LogTreesOnNavMesh(string moment)
        {
            int total = 0;
            int onNavMesh = 0;

            foreach (Terrain terrain in Terrain.activeTerrains)
            {
                foreach (TreeInstance tree in terrain.terrainData.treeInstances)
                {
                    total++;
                    if (NavMesh.SamplePosition(GetTreePosition(terrain, tree), out _, TrunkCheckDistance, NavMesh.AllAreas))
                        onNavMesh++;
                }
            }

            Debug.Log("TreeNavMeshBaker: " + onNavMesh + " of " + total + " trees stand on walkable NavMesh " + moment + ".");
        }

        private static Vector3 GetTreePosition(Terrain terrain, TreeInstance tree)
        {
            return terrain.GetPosition() + Vector3.Scale(tree.position, terrain.terrainData.size);
        }
    }
}
