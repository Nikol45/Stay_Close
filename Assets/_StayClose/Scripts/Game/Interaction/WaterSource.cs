// predstavuje zdroj vody pre hráča a mláďa
using UnityEngine;
using StayClose.Game.Player;

namespace StayClose.Game.Interaction
{
    public class WaterSource : Interactable
    {
        [SerializeField, Min(0.1f)]
        private float drinkDistance = 1f;
        [SerializeField]
        private string sourceId = "Pond_01";

        private readonly Collider[] nearbyColliders = new Collider[32];

        public override bool CanInteract(PlayerInteraction player) {
            return player != null && IsWithinDrinkDistance(player.transform.position);
        }

        public override string GetPrompt(PlayerInteraction player) => "Press E to Drink";

        public override void Interact(PlayerInteraction player) {
            PlayerStats stats = player.GetPlayerStats();
            stats.Drink(stats.GetMaximumHydration());
        }

        public string GetSourceId() => sourceId;

        public float SurfaceHeight => transform.position.y;

        private bool IsWithinDrinkDistance(Vector3 position) {
            int count = Physics.OverlapSphereNonAlloc(position, drinkDistance, nearbyColliders,
                Physics.AllLayers, QueryTriggerInteraction.Collide);

            for (int i = 0; i < count; i++) {
                if (nearbyColliders[i].GetComponentInParent<WaterSource>() == this)
                    return true;
            }

            return false;
        }
    }
}
