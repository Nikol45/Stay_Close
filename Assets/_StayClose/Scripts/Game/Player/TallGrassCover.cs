// Finds tall grass painted on the terrain, which slows enemy detection.

using UnityEngine;

namespace StayClose.Game.Player
{
    public class TallGrassCover : MonoBehaviour
    {
        [SerializeField, Tooltip("Prefaby z Paint Details, ktoré líšku skrývajú.")]
        private GameObject[] grassPrefabs;
        [SerializeField, Min(1f)] private float detectionTimeMultiplier = 2f;
        [SerializeField, HideInInspector, Min(1), Tooltip("Súčet hustoty trávy v 3 x 3 bunkách okolo líšky (asi 1 x 1 m, bunka má 0 až 255).")]
        private int minimumGrassAmount = 250;

        private Terrain cachedTerrain;
        private int[] grassLayers = new int[0];
        private int checkedFrame = -1;
        private bool inGrass;

        public bool IsInGrass
        {
            get
            {
                if (checkedFrame != Time.frameCount)
                {
                    checkedFrame = Time.frameCount;
                    inGrass = CheckGrass();
                }
                return inGrass;
            }
        }

        public float DetectionTimeMultiplier => IsInGrass ? detectionTimeMultiplier : 1f;

        private bool CheckGrass()
        {
            Vector3 position = transform.position;
            Terrain terrain = FindTerrain(position);
            if (terrain == null) return false;
            if (terrain != cachedTerrain) CacheGrassLayers(terrain);
            if (grassLayers.Length == 0) return false;

            TerrainData data = terrain.terrainData;
            Vector3 local = position - terrain.transform.position;
            int width = data.detailWidth;
            int height = data.detailHeight;
            int x = Mathf.Clamp(Mathf.FloorToInt(local.x / data.size.x * width) - 1, 0, width - 3);
            int y = Mathf.Clamp(Mathf.FloorToInt(local.z / data.size.z * height) - 1, 0, height - 3);

            int amount = 0;
            foreach (int layer in grassLayers)
            {
                int[,] cells = data.GetDetailLayer(x, y, 3, 3, layer);
                foreach (int cell in cells) amount += cell;
                if (amount >= minimumGrassAmount) return true;
            }
            return false;
        }

        private void CacheGrassLayers(Terrain terrain)
        {
            cachedTerrain = terrain;
            DetailPrototype[] prototypes = terrain.terrainData.detailPrototypes;
            System.Collections.Generic.List<int> layers = new();
            for (int i = 0; i < prototypes.Length; i++)
            {
                if (grassPrefabs != null && System.Array.IndexOf(grassPrefabs, prototypes[i].prototype) >= 0)
                    layers.Add(i);
            }
            grassLayers = layers.ToArray();
        }

        private static Terrain FindTerrain(Vector3 position)
        {
            foreach (Terrain terrain in Terrain.activeTerrains)
            {
                if (terrain == null || terrain.terrainData == null) continue;
                Vector3 local = position - terrain.transform.position;
                Vector3 size = terrain.terrainData.size;
                if (local.x >= 0f && local.z >= 0f && local.x <= size.x && local.z <= size.z)
                    return terrain;
            }
            return null;
        }
    }
}
