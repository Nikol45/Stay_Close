// nastavuje spustenie hlavneho menu v editore a kontroluje sceny zostavenia

using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace StayClose.Editor
{
    [InitializeOnLoad]
    public static class MenuPlaySettings
    {
        public const string MainMenuPath = "Assets/_StayClose/Scenes/Menus/MainMenu.unity";
        public const string WorldPath = "Assets/_StayClose/Scenes/SharedWorld.unity";
        private const string MenuPath = "Tools/Stay Close/Show Main Menu On Play";
        private static readonly string preferenceKey = "StayClose.ShowMainMenuOnPlay." + Hash128.Compute(Application.dataPath);

        public static bool ShowMainMenuOnPlay => EditorPrefs.GetBool(preferenceKey, true);

        static MenuPlaySettings()
        {
            EditorApplication.delayCall += ApplyPlayScene;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode)
                ApplyPlayScene();
        }

        [MenuItem(MenuPath)]
        private static void Toggle()
        {
            EditorPrefs.SetBool(preferenceKey, !ShowMainMenuOnPlay);
            ApplyPlayScene();
        }

        [MenuItem(MenuPath, true)]
        private static bool ValidateToggle()
        {
            Menu.SetChecked(MenuPath, ShowMainMenuOnPlay);
            return !EditorApplication.isPlayingOrWillChangePlaymode;
        }

        public static void ApplyPlayScene()
        {
            bool showMainMenu = ShowMainMenuOnPlay && !Application.isBatchMode;
            EditorSceneManager.playModeStartScene = showMainMenu
                ? AssetDatabase.LoadAssetAtPath<SceneAsset>(MainMenuPath) : null;
            Menu.SetChecked(MenuPath, ShowMainMenuOnPlay);
        }

        public static void EnsureBuildScenes()
        {
            // unity 6 uses either the global scene list or a build profile override
            EditorBuildSettings.globalScenes = WithMenuScenesFirst(EditorBuildSettings.globalScenes);
            foreach (string guid in AssetDatabase.FindAssets("t:BuildProfile"))
            {
                BuildProfile profile = AssetDatabase.LoadAssetAtPath<BuildProfile>(AssetDatabase.GUIDToAssetPath(guid));
                if (profile != null && profile.overrideGlobalScenes)
                {
                    profile.scenes = WithMenuScenesFirst(profile.scenes);
                    EditorUtility.SetDirty(profile);
                }
            }
            AssetDatabase.SaveAssets();
        }

        private static EditorBuildSettingsScene[] WithMenuScenesFirst(EditorBuildSettingsScene[] scenes)
        {
            List<EditorBuildSettingsScene> result = new List<EditorBuildSettingsScene>(scenes.Length + 2)
            {
                new EditorBuildSettingsScene(MainMenuPath, true),
                new EditorBuildSettingsScene(WorldPath, true)
            };
            foreach (EditorBuildSettingsScene scene in scenes)
            {
                if (scene.path != MainMenuPath && scene.path != WorldPath)
                    result.Add(scene);
            }

            return result.ToArray();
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
