// v editore vždy spúšťa hru z hlavného menu a kontroluje scény zostavenia

using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;

namespace StayClose.Editor
{
    [InitializeOnLoad]
    public static class MenuPlaySettings
    {
        public const string MainMenuPath = "Assets/_StayClose/Scenes/Menus/MainMenu.unity";
        public const string WorldPath = "Assets/_StayClose/Scenes/SharedWorld.unity";

        static MenuPlaySettings()
        {
            EditorApplication.delayCall += ApplyPlayScene;
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingEditMode) ApplyPlayScene();
            };
        }

        private static void ApplyPlayScene()
        {
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MainMenuPath);
        }
    }

    // builds always start at MainMenu regardless of the Play Mode setting
    public sealed class MenuBuildCheck : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            BuildProfile profile = BuildProfile.GetActiveBuildProfile();
            EditorBuildSettingsScene[] scenes = profile != null
                ? profile.GetScenesForBuild() : EditorBuildSettings.globalScenes;
            string firstScene = null;
            bool hasWorldScene = false;
            foreach (EditorBuildSettingsScene scene in scenes)
            {
                if (!scene.enabled)
                    continue;

                if (firstScene == null)
                    firstScene = scene.path;
                if (scene.path == MenuPlaySettings.WorldPath)
                    hasWorldScene = true;
            }

            if (firstScene != MenuPlaySettings.MainMenuPath || !hasWorldScene
                || AssetDatabase.LoadAssetAtPath<SceneAsset>(MenuPlaySettings.MainMenuPath) == null
                || AssetDatabase.LoadAssetAtPath<SceneAsset>(MenuPlaySettings.WorldPath) == null)
                throw new BuildFailedException("Zoznam scén musí začínať MainMenu a obsahovať SharedWorld. Uprav Scene List v Build Profiles.");
        }
    }
}
