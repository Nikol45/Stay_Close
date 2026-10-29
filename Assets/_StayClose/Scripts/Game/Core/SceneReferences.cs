using UnityEngine;

namespace StayClose.Game.Core
{
    // Finds unique objects in the scene by tag and retrieves their components.
    public static class SceneReferences
    {
        public const string PlayerTag = "Player";
        public const string CubTag = "Cub";
        public const string DenTag = "Den";
        public const string MouseBurrowTag = "MouseBurrow";
        public const string SystemsTag = "GameSystems";
        public const string HuntChargeBarTag = "HuntChargeBar";
        public const string GameControllerTag = "GameController";
        public const string InventoryPanelTag = "InventoryPanel";

        public static bool TryFindUnique<T>(string tag, Object context, out T component, bool required = true) where T : Component
        {
            component = null;
            GameObject[] matches;

            try
            {
                matches = GameObject.FindGameObjectsWithTag(tag);
            }
            catch (UnityException)
            {
                if (required) Debug.LogError("SceneReferences: Tag '" + tag + "' is not defined. Create it in Tags and Layers.", context);

                return false;
            }

            if (matches.Length != 1)
            {
                if (required || matches.Length > 1) Debug.LogError("SceneReferences: Expected exactly one active object tagged '" + tag + "', but found " + matches.Length + ".", context);

                return false;
            }

            component = matches[0].GetComponent<T>();

            if (component == null)
            {
                if (required) Debug.LogError("SceneReferences: Object '" + matches[0].name + "' tagged '" + tag + "' needs a " + typeof(T).Name + " component on the same object.", context);

                return false;
            }

            return true;
        }
    }
}
