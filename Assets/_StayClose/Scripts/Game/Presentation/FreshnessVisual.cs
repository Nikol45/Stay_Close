// Swaps the food's appearance when its freshness falls below the set limit.
using UnityEngine;
using StayClose.Game.Inventory;

namespace StayClose.Game.Presentation
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(WorldItem))]
    public class FreshnessVisual : MonoBehaviour
    {
        [SerializeField] private Renderer[] freshRenderers = new Renderer[0];
        [SerializeField] private Renderer[] spoiledRenderers = new Renderer[0];
        [Tooltip("Pri tejto alebo nizsej cerstvosti (0-1) sa zobrazi pokazeny model.")]
        [SerializeField, Range(0f, 1f)] private float spoiledThreshold = 0.2f;

        private WorldItem item;
        private int shownState = -1;

        private void Awake() => item = GetComponent<WorldItem>();

        private void OnEnable() => shownState = -1;

        private void LateUpdate()
        {
            ItemInstance instance = item != null ? item.GetItem() : null;
            if (instance == null || !instance.IsFood())
                return;

            int state = instance.GetFreshness01() <= spoiledThreshold ? 1 : 0;
            if (state == shownState)
                return;

            shownState = state;
            foreach (Renderer fresh in freshRenderers)
                if (fresh != null) fresh.enabled = state == 0;
            foreach (Renderer spoiled in spoiledRenderers)
                if (spoiled != null) spoiled.enabled = state == 1;
        }
    }
}
