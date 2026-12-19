// Napojí posuvníky a prepínače v paneli Nastavenia na GameSettings.
using System.Globalization;
using StayClose.Game.Core;
using UnityEngine;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    internal sealed class SettingsMenu : MonoBehaviour
    {
        private Slider volume;
        private Slider sensitivity;
        private Toggle subtitles;
        private Toggle fullscreen;
        private Text volumeValue;
        private Text sensitivityValue;
        private Text subtitlesValue;
        private Text fullscreenValue;

        // the rows are found by name in the existing SettingsPanel
        internal static SettingsMenu Create(GameObject panel)
        {
            Transform block = panel.transform.Find("SettingsBlock");
            if (block == null) return null;
            var menu = panel.AddComponent<SettingsMenu>();
            menu.volume = Find<Slider>(block, "MasterVolume/Slider");
            menu.volumeValue = Find<Text>(block, "MasterVolume/Value");
            menu.sensitivity = Find<Slider>(block, "MouseSensitivity/Slider");
            menu.sensitivityValue = Find<Text>(block, "MouseSensitivity/Value");
            menu.subtitles = Find<Toggle>(block, "Subtitles/Toggle");
            menu.subtitlesValue = Find<Text>(block, "Subtitles/Value");
            menu.fullscreen = Find<Toggle>(block, "ScreenMode/Toggle");
            menu.fullscreenValue = Find<Text>(block, "ScreenMode/Toggle/Value");
            menu.Setup(Find<Button>(block, "Back"));
            return menu;
        }

        private static T Find<T>(Transform block, string path) where T : Component
        {
            Transform child = block.Find(path);
            return child != null ? child.GetComponent<T>() : null;
        }

        private void Setup(Button back)
        {
            if (volume != null)
            {
                volume.minValue = 0f;
                volume.maxValue = 1f;
                volume.interactable = true;
                volume.onValueChanged.AddListener(value => { GameSettings.MasterVolume = value; Refresh(); });
            }
            if (sensitivity != null)
            {
                sensitivity.minValue = 0.1f;
                sensitivity.maxValue = 3f;
                sensitivity.interactable = true;
                sensitivity.onValueChanged.AddListener(value => { GameSettings.MouseSensitivity = value; Refresh(); });
            }
            if (subtitles != null)
            {
                subtitles.interactable = true;
                subtitles.onValueChanged.AddListener(value => { GameSettings.ShowSubtitles = value; Refresh(); });
            }
            if (fullscreen != null)
            {
                fullscreen.interactable = true;
                fullscreen.onValueChanged.AddListener(value => { GameSettings.Fullscreen = value; Refresh(); });
            }

            // arrows go down the rows, left and right change the slider value
            Selectable[] order = { volume, sensitivity, subtitles, fullscreen, back };
            for (int i = 0; i < order.Length; i++)
            {
                if (order[i] == null) continue;
                Navigation navigation = new Navigation { mode = Navigation.Mode.Explicit };
                navigation.selectOnUp = FindNext(order, i, -1);
                navigation.selectOnDown = FindNext(order, i, 1);
                order[i].navigation = navigation;
            }
        }

        private static Selectable FindNext(Selectable[] order, int index, int step)
        {
            for (int i = index + step; i >= 0 && i < order.Length; i += step)
                if (order[i] != null) return order[i];
            return null;
        }

        private void OnEnable()
        {
            // show the saved values without triggering the change callbacks
            if (volume != null) volume.SetValueWithoutNotify(GameSettings.MasterVolume);
            if (sensitivity != null) sensitivity.SetValueWithoutNotify(GameSettings.MouseSensitivity);
            if (subtitles != null) subtitles.SetIsOnWithoutNotify(GameSettings.ShowSubtitles);
            if (fullscreen != null) fullscreen.SetIsOnWithoutNotify(GameSettings.Fullscreen);
            Refresh();
        }

        // settings are written to disk once when the panel closes
        private void OnDisable() => GameSettings.Save();

        private void Refresh()
        {
            if (volumeValue != null)
                volumeValue.text = Mathf.RoundToInt(GameSettings.MasterVolume * 100f) + " %";
            if (sensitivityValue != null)
                sensitivityValue.text = GameSettings.MouseSensitivity.ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',');
            if (subtitlesValue != null)
                subtitlesValue.text = GameSettings.ShowSubtitles ? "zapnuté" : "vypnuté";
            if (fullscreenValue != null)
                fullscreenValue.text = GameSettings.Fullscreen ? "Celá obrazovka" : "V okne";
        }
    }
}
