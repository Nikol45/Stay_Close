using System.Collections.Generic;
using UnityEngine;

namespace StayClose.Game.Core
{
    // finds unique objects in the scene by tag and retrieves their components
    public static class SceneReferences
    {
        public const string PlayerTag = "Player";
        public const string CubTag = "Cub";
        public const string DenTag = "Den";
        public const string MouseBurrowTag = "MouseBurrow";
        public const string SystemsTag = "GameSystems";
        public const string GameControllerTag = "GameController";
        public const string InventoryPanelTag = "InventoryPanel";
        public const string SpawnPointTag = "SpawnPoint";
        public const string PreySpawnPointTag = "PreySpawnPoint";
        public const string PreySpawnerTag = "PreySpawner";
        public const string FrogWaterTag = "FrogWater";
        public const string HunterTag = "Hunter";
        public const string StoryControllerTag = "StoryController";
        public const string HunterRouteTag = "HunterRoute";
        public const string CoopTag = "Coop";

        private static readonly Dictionary<string, GameObject[]> frameLookups = new();
        private static int lookupFrame = -1;

        // Share one tag lookup per frame when several animals ask for the same objects.
        internal static GameObject[] FindTaggedThisFrame(string tag)
        {
            if (lookupFrame != Time.frameCount)
            {
                frameLookups.Clear();
                lookupFrame = Time.frameCount;
            }
            if (!frameLookups.TryGetValue(tag, out GameObject[] matches))
                frameLookups[tag] = matches = GameObject.FindGameObjectsWithTag(tag);
            return matches;
        }

        public static GameObject[] FindAllTagged(string tag)
        {
            try
            {
                return GameObject.FindGameObjectsWithTag(tag);
            }
            catch (UnityException)
            {
                Debug.LogError("SceneReferences: Tag '" + tag + "' is not defined. Create it in Tags and Layers.");
                return new GameObject[0];
            }
        }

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

            GameObject match = matches[0];
            if (match.TryGetComponent(out component)) return true;

            if (required) Debug.LogError("SceneReferences: Object '" + match.name + "' tagged '" + tag + "' needs a " + typeof(T).Name + " component on the same object.", context);
            return false;
        }
    }
}
