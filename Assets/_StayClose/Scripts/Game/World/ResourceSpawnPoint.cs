using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Data;
using StayClose.Game.Inventory;

namespace StayClose.Game.World
{
    [DisallowMultipleComponent]
    public class ResourceSpawnPoint : MonoBehaviour
    {
        [SerializeField] private ItemData item;
        internal ItemData Item => item;

        private void Start()
        {
            if (item == null)
            {
                Debug.LogWarning("ResourceSpawnPoint: Assign an item to '" + name + "'.", this);
                return;
            }

            if (!SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out WorldController world))
                return;

            if (!world.TrySpawnLoot(new ItemInstance(item), transform, out _))
                Debug.LogWarning("ResourceSpawnPoint: No ground found under '" + name + "'.", this);
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireCube(transform.position, Vector3.one * 0.3f);
        }
    }
}
