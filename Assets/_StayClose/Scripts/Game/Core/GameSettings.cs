// spravuje nastavenia hlasitosti, myši, titulkov a pomoci

using UnityEngine;

namespace StayClose.Game.Core
{
    public class GameSettings : MonoBehaviour
    {
        private const string ControlHintsKey = "StayClose.ShowControlHints";
        private const string MasterVolumeKey = "StayClose.MasterVolume";
        private const string MouseSensitivityKey = "StayClose.MouseSensitivity";
        private const string SubtitlesKey = "StayClose.ShowSubtitles";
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

        public static void Save() => PlayerPrefs.Save();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ApplyVolume() => AudioListener.volume = MasterVolume;
    }
}
