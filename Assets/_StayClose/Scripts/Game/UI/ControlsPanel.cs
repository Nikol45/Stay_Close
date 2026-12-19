// Prehľad skutočného ovládania. Otvára ho menu pauzy, klávesy kreslí ShortcutIcon.
using StayClose.Game.Core;
using UnityEngine;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    public class ControlsPanel : MonoBehaviour
    {
        [SerializeField] private Button closeButton;
        [SerializeField] private Text helpLabel;

        public Button CloseButton => closeButton;

        private void OnEnable() => RefreshHelp();

        public void ToggleHelp()
        {
            GameSettings.ShowControlHints = !GameSettings.ShowControlHints;
            RefreshHelp();
        }

        private void RefreshHelp() => helpLabel.text = "Zobrazovať pomoc: " + (GameSettings.ShowControlHints ? "zapnuté" : "vypnuté");

        private void LateUpdate() => UIFactory.FitToCanvas((RectTransform)transform, 40);
    }
}
