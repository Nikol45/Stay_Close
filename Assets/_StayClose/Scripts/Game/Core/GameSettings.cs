// spravuje nastavenia zvuku, myši a titulkov

using UnityEngine;

namespace StayClose.Game.Core
{
    public class GameSettings : MonoBehaviour
    {
        private const string ControlHintsKey = "StayClose.ShowControlHints";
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
    }
}
