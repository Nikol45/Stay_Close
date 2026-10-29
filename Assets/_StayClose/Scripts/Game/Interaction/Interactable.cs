using UnityEngine;

namespace StayClose.Game.Interaction
{
    // Defines an abstract base class for interactable objects in the game.
    public abstract class Interactable : MonoBehaviour
    {
        public virtual bool CanInteract(PlayerInteraction player)
        {
            return false;
        }

        public virtual string GetPrompt(PlayerInteraction player)
        {
            return string.Empty;
        }

        public virtual void Interact(PlayerInteraction player)
        {
        }

        public virtual void EndInteraction(PlayerInteraction player)
        {
        }

        public virtual void SetInteractionHighlight(bool highlighted)
        {
        }
    }
}
