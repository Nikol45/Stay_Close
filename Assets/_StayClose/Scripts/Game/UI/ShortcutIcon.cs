// Nakreslí klávesy a myš podľa zápisu skratky, napríklad "Shift + MouseLeft".
using UnityEngine;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    [RequireComponent(typeof(RectTransform))]
    public class ShortcutIcon : MonoBehaviour
    {
        [SerializeField] private string shortcut;
        [SerializeField, Min(8f)] private float size = 22f;

        private void Awake()
        {
            if (string.IsNullOrEmpty(shortcut)) return;
            RectTransform keys = ControlIcons.CreateShortcut(transform, shortcut, size);
            keys.anchorMin = keys.anchorMax = keys.pivot = new Vector2(0f, 0.5f);
            keys.anchoredPosition = Vector2.zero;
            // inside a layout group the holder takes the width of its keys
            if (TryGetComponent(out LayoutElement layout))
            {
                layout.preferredWidth = keys.sizeDelta.x;
                layout.preferredHeight = size;
            }
        }
    }
}
