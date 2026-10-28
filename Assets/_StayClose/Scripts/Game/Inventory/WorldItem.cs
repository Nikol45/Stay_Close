// predstavuje interaktívny predmet na zemi

using UnityEngine;
using StayClose.Game.Interaction;
using StayClose.Game.Player;

namespace StayClose.Game.Inventory
{
    public class WorldItem : Interactable
    {
        public override bool CanInteract(PlayerInteraction player)
        {
            // Temporary stub until the inventory task is finished
            return true; 
        }

        public override string GetPrompt(PlayerInteraction player)
        {
            return "Press E to Pick Up"; 
        }

        public override void Interact(PlayerInteraction player)
        {
            Debug.Log("WorldItem interaction triggered! (Inventory logic pending)");
        }
    }
}
