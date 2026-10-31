// Prehlad skutocneho ovladania. Otvara ho existujuce menu pauzy.
using StayClose.Game.Core;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    public class ControlsPanel : MonoBehaviour
    {
        private RectTransform root, window;
        private Font font;
        private Text helpLabel;
        public GameObject Root => root != null ? root.gameObject : null;
        public Button CloseButton { get; private set; }

        public void Initialize(Transform parent, Font textFont, UnityAction close)
        {
            font = textFont;
            root = new GameObject("ControlsPanel", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(parent, false);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.sizeDelta = Vector2.zero;
            window = new GameObject("Window", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).GetComponent<RectTransform>();
            window.SetParent(root, false);
            window.sizeDelta = new Vector2(820, 600);
            window.GetComponent<Image>().color = new Color(0.055f, 0.08f, 0.065f, 1);
            Label("OVLÁDANIE", new Vector2(0, 253), new Vector2(640, 40), 25, TextAnchor.MiddleCenter);
            CloseButton = Action("×", new Vector2(-372, 265), new Vector2(40, 36), close);

            Label("POHYB A SVET", new Vector2(-195, 202), new Vector2(360, 30), 18);
            Label("PAPUĽA A SKLAD", new Vector2(195, 202), new Vector2(360, 30), 18);
            string[] movement = {
                "W A S D   Pohyb", "Myš   Rozhliadanie", "Shift (držať)   Beh", "Ctrl (držať)   Prikrčenie",
                "Medzerník   Skok", "V   Prvá / tretia osoba", "C   Čuchanie", "E   Interakcia / zdvihnutie",
                "Alt + E   Zjesť zo zeme", "MB2   Pounce", "MB1 pri mierení   Zrušiť pounce"
            };
            string[] items = {
                "Tab   Otvoriť / zavrieť inventár", "Koliesko / 1-4   Vybrať slot papule", "F   Zjesť",
                "G   Položiť", "Klik / E nad slotom   Presun v sklade", "Koliesko nad slotom   Počet na presun",
                "Ťahanie MB1   Premiestniť stoh", "MB2 pri ťahaní   Rozdeliť stoh", "Ikona papule   Zjesť",
                "Esc   Zavrieť okno / späť / pauza"
            };
            for (int i = 0; i < movement.Length; i++)
                Label(movement[i], new Vector2(-195, 164 - i * 32), new Vector2(360, 32), 16);
            for (int i = 0; i < items.Length; i++)
                Label(items[i], new Vector2(195, 164 - i * 32), new Vector2(360, 32), 16);
            Label("Pri pounce koliesko mení vzdialenosť. MB1 / MB2 = ľavé / pravé tlačidlo myši.",
                new Vector2(0, -200), new Vector2(760, 32), 15, TextAnchor.MiddleCenter);
            Button help = Action(string.Empty, new Vector2(0, -253), new Vector2(350, 38), ToggleHelp);
            helpLabel = help.GetComponentInChildren<Text>();
            RefreshHelp();
            root.gameObject.SetActive(false);
        }

        private Text Label(string text, Vector2 position, Vector2 size, int fontSize, TextAnchor alignment = TextAnchor.MiddleLeft, Transform parent = null)
        {
            var label = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text)).GetComponent<Text>();
            label.transform.SetParent(parent != null ? parent : window, false);
            label.font = font;
            label.fontSize = fontSize;
            label.color = new Color(0.94f, 0.91f, 0.8f);
            label.alignment = alignment;
            label.raycastTarget = false;
            label.text = text;
            label.rectTransform.anchoredPosition = position;
            label.rectTransform.sizeDelta = size;
            return label;
        }

        private Button Action(string text, Vector2 position, Vector2 size, UnityAction callback)
        {
            var button = new GameObject("Button", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button)).GetComponent<Button>();
            button.transform.SetParent(window, false);
            var rect = (RectTransform)button.transform;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            button.targetGraphic = button.GetComponent<Image>();
            button.image.color = new Color(0.16f, 0.23f, 0.18f);
            button.onClick.AddListener(callback);
            Label(text, Vector2.zero, size - new Vector2(8, 4), 18, TextAnchor.MiddleCenter, rect);
            return button;
        }

        private void ToggleHelp()
        {
            GameSettings.ShowControlHints = !GameSettings.ShowControlHints;
            RefreshHelp();
        }
        private void RefreshHelp() => helpLabel.text = "Zobrazovať pomoc: " + (GameSettings.ShowControlHints ? "zapnuté" : "vypnuté");

        private void Update()
        {
            if (root == null || !root.gameObject.activeInHierarchy) return;
            var area = root.rect;
            window.localScale = Vector3.one * Mathf.Min(1f, Mathf.Min(area.width / 860f, area.height / 640f));
        }
        private void OnDestroy() { if (root != null) Destroy(root.gameObject); }
    }
}
