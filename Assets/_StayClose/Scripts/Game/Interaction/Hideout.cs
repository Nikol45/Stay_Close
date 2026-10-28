// spravuje skrýšu pre hráča a mláďa
using UnityEngine;
using StayClose.Game.Interaction;
using StayClose.Game.Player;

namespace StayClose.Game.Interaction
{
    public class Hideout : Interactable
    {
        public override bool CanInteract(PlayerInteraction player)
        {
            return true; // Temporary stub
        }

        public override string GetPrompt(PlayerInteraction player)
        {
            return "Interaction Pending"; // Temporary stub
        }

        public override void Interact(PlayerInteraction player)
        {
            Debug.Log($"{gameObject.name} interaction logic pending."); // Temporary stub
        }
    }
}
