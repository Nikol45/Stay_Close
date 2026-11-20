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
            return true; // temporary stub
        }

        public override string GetPrompt(PlayerInteraction player)
        {
            return "Interaction Pending"; // temporary stub
        }

        public override void Interact(PlayerInteraction player)
        {
            Debug.Log($"{gameObject.name} interaction logic pending."); // temporary stub
        }
    }
}
