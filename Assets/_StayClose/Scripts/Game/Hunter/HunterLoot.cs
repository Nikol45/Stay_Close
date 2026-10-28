// riadi krádež poľovníkovej visiacej koristi
using UnityEngine;
using StayClose.Game.Player;

using StayClose.Game.Interaction;

namespace StayClose.Game.Hunter
{
    public class HunterLoot : Interactable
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
