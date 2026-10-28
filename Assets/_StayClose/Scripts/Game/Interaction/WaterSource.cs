// predstavuje zdroj vody pre hráča a mláďa
using UnityEngine;
using StayClose.Game.Player;

namespace StayClose.Game.Interaction
{
    public class WaterSource : Interactable
    {
        [SerializeField]
        private float drinkAmount = 25f;
        [SerializeField]
        private string sourceId = "Pond_01";

        public override bool CanInteract(PlayerInteraction player) => true;

        public override string GetPrompt(PlayerInteraction player) => "Press E to Drink";

        public override void Interact(PlayerInteraction player) {
            player.GetPlayerStats().Drink(drinkAmount);
            Debug.Log($"Drank water from {sourceId}");
        }
        
        public string GetSourceId() => sourceId;
    }
}
