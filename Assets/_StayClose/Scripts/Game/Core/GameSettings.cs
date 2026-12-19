// spravuje nastavenia hlasitosti, myši, titulkov, pomoci a obrazovky

using UnityEngine;

namespace StayClose.Game.Core
{
    public class GameSettings : MonoBehaviour
    {
        private const string ControlHintsKey = "StayClose.ShowControlHints";
        private const string MasterVolumeKey = "StayClose.MasterVolume";
        private const string MouseSensitivityKey = "StayClose.MouseSensitivity";
        private const string SubtitlesKey = "StayClose.ShowSubtitles";
        private const string FullscreenKey = "StayClose.Fullscreen";
        private static bool? showControlHints;

        public static bool ShowControlHints
        {
            get
            {
                if (!showControlHints.HasValue)
                    showControlHints = PlayerPrefs.GetInt(ControlHintsKey, 1) != 0;
                return showControlHints.Value;
            }
            set
            {
                showControlHints = value;
                PlayerPrefs.SetInt(ControlHintsKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        // 0 to 1, applied to every sound through the AudioListener
        public static float MasterVolume
        {
            get => PlayerPrefs.GetFloat(MasterVolumeKey, 1f);
            set
            {
                PlayerPrefs.SetFloat(MasterVolumeKey, Mathf.Clamp01(value));
                AudioListener.volume = MasterVolume;
            }
        }

        // multiplies the camera look speed, 1 is the default
        public static float MouseSensitivity
        {
            get => PlayerPrefs.GetFloat(MouseSensitivityKey, 1f);
            set => PlayerPrefs.SetFloat(MouseSensitivityKey, Mathf.Clamp(value, 0.1f, 3f));
        }

        // story texts at the bottom of the screen, game messages and refusals stay visible
        public static bool ShowSubtitles
        {
            get => PlayerPrefs.GetInt(SubtitlesKey, 1) != 0;
            set => PlayerPrefs.SetInt(SubtitlesKey, value ? 1 : 0);
        }

        public static bool Fullscreen
        {
            get => PlayerPrefs.GetInt(FullscreenKey, Screen.fullScreenMode == FullScreenMode.Windowed ? 0 : 1) != 0;
            set
            {
                PlayerPrefs.SetInt(FullscreenKey, value ? 1 : 0);
                ApplyScreenMode(value);
                PlayerPrefs.Save();
            }
        }

        public static void Save() => PlayerPrefs.Save();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ApplySavedSettings()
        {
            AudioListener.volume = MasterVolume;
            if (PlayerPrefs.HasKey(FullscreenKey)) ApplyScreenMode(Fullscreen);
        }

        private static void ApplyScreenMode(bool fullscreen)
        {
#if UNITY_STANDALONE && !UNITY_EDITOR
            DisplayInfo display = Screen.mainWindowDisplayInfo;
            if (fullscreen)
            {
                Screen.SetResolution(display.width, display.height, FullScreenMode.FullScreenWindow);
                return;
            }

            const int windowWidth = 1280;
            const int windowHeight = 720;
            RectInt workArea = display.workArea;
            float scale = Mathf.Min(1f, 0.8f * workArea.width / windowWidth, 0.8f * workArea.height / windowHeight);
            if (scale <= 0f) scale = 1f;
            Screen.SetResolution(Mathf.RoundToInt(windowWidth * scale), Mathf.RoundToInt(windowHeight * scale),
                FullScreenMode.Windowed);
#endif
        }
    }
}
