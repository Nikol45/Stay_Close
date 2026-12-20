using System.Collections.Generic;
using UnityEngine;
using StayClose.Game.Animals;
using StayClose.Game.Core;
using StayClose.Game.Interaction;

namespace StayClose.Game.Player
{
    internal sealed class SwimmingWater
    {
        private const float SurfaceSearchHeight = 1f;
        private const float FlatColliderHeight = 0.05f;

        private readonly List<FrogWaterArea> areas = new List<FrogWaterArea>();
        private readonly List<float> surfaces = new List<float>();
        private readonly HashSet<Collider> surfaceColliders = new HashSet<Collider>();

        public SwimmingWater(Collider[] swimmerColliders)
        {
            foreach (GameObject candidate in SceneReferences.FindAllTagged(SceneReferences.FrogWaterTag))
            {
                WaterSource source = candidate.GetComponentInParent<WaterSource>();
                if (source == null || !candidate.TryGetComponent(out FrogWaterArea area))
                    continue;

                areas.Add(area);
                surfaces.Add(source.SurfaceHeight);
                CollectSurfaceColliders(area.transform.position, source.SurfaceHeight, surfaceColliders);
            }

            // Let the swimmer pass through the water surface while keeping other collisions.
            foreach (Collider surface in surfaceColliders)
            {
                foreach (Collider swimmer in swimmerColliders)
                {
                    if (!swimmer.isTrigger)
                        Physics.IgnoreCollision(swimmer, surface);
                }
            }
        }

        public bool IsSurface(Collider collider) => surfaceColliders.Contains(collider);

        public bool TryGetSurface(Vector3 point, out float surface)
        {
            for (int i = 0; i < areas.Count; i++)
            {
                if (areas[i] != null && areas[i].ContainsXZ(point))
                {
                    surface = surfaces[i];
                    return true;
                }
            }

            surface = 0f;
            return false;
        }

        private static void CollectSurfaceColliders(Vector3 point, float surface, HashSet<Collider> result)
        {
            point.y = surface + SurfaceSearchHeight;
            RaycastHit[] hits = Physics.RaycastAll(point, Vector3.down, SurfaceSearchHeight * 2f, ~0, QueryTriggerInteraction.Ignore);

            foreach (RaycastHit hit in hits)
            {
                if (!(hit.collider is TerrainCollider) && hit.collider.bounds.size.y < FlatColliderHeight)
                    result.Add(hit.collider);
            }
        }
    }
}
