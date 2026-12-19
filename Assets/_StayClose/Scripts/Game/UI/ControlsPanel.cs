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
        private Text helpLabel;
        public GameObject Root => root != null ? root.gameObject : null;
        public Button CloseButton { get; private set; }

        public void Initialize(Transform parent, UnityAction close)
        {
            root = new GameObject("ControlsPanel", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(parent, false);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.sizeDelta = Vector2.zero;
            window = new GameObject("Window", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).GetComponent<RectTransform>();
            window.SetParent(root, false);
            window.sizeDelta = new Vector2(920f, 675f);
            window.GetComponent<Image>().color = UIFactory.WindowColor;
            Label("OVLÁDANIE", new Vector2(0f, 293f), new Vector2(640f, 40f), 25, TextAnchor.MiddleCenter, UIFonts.Heading);
            CloseButton = Action("×", new Vector2(-425f, 298f), new Vector2(40f, 36f), close);

            Label("POHYB A AKCIE", new Vector2(-222f, 248f), new Vector2(406f, 30f), 18, font: UIFonts.Heading);
            Label("PAPUĽA, SKLAD A MENU", new Vector2(222f, 248f), new Vector2(406f, 30f), 18, font: UIFonts.Heading);
            AddBindings(-425f, new (string, string)[]
            {
                ("W A S D", "Pohyb"),
                ("↑ ← ↓ → / LeftStick", "Alternatívny pohyb"),
                ("MouseMove", "Rozhliadanie"),
                ("Shift", "Podrž na beh"),
                ("Ctrl", "Podrž na zakrádanie"),
                ("Space", "Skok"),
                ("V", "Prepnúť pohľad"),
                ("X / MouseMiddle", "Podrž na pohľad dozadu"),
                ("E", "Interakcia / zodvihnutie"),
                ("C", "Čuch"),
                ("R", "Privolať mláďa / nechať čakať"),
                ("F", "Kojenie / inventár mláďaťa"),
                ("Q", "Odlákať poľovníka mláďaťom"),
                ("MouseRight", "Podrž na lovecký skok"),
                ("MouseWheel", "Vzdialenosť loveckého skoku"),
                ("MouseLeft", "Zrušiť mierenie"),
            });
            AddBindings(19f, new (string, string)[]
            {
                ("Tab", "Otvoriť / zavrieť inventár"),
                ("MouseWheel / 1 2 3 4", "Vybrať slot papule"),
                ("F", "Zjesť vybraný kus"),
                ("Alt + E", "Zjesť potravu na zemi"),
                ("G", "Položiť vybraný kus"),
                ("E", "Podrž pri brlohu na spánok"),
                ("R", "Otvoriť sklad pri brlohu"),
                ("MouseLeft", "Podrž a ťahaj stoh"),
                ("MouseRight", "Rozdeliť stoh pri ťahaní"),
                ("Shift + MouseLeft", "Presunúť jeden kus"),
                ("Shift + MouseRight", "Presunúť celý stoh"),
                ("Esc", "Pauza / späť v menu"),
                ("F3", "Zobraziť údaje o výkone"),
                ("W", "Podrž na chôdzu po kmeni"),
                ("A / D", "Vyvážiť sa na kmeni"),
                ("Space", "Skočiť na výzvu pri rokline"),
                ("Enter / GamepadA", "Potvrdiť v menu"),
            });
            Button help = Action(string.Empty, new Vector2(0f, -288f), new Vector2(350f, 38f), ToggleHelp);
            helpLabel = help.GetComponentInChildren<Text>();
            RefreshHelp();
            root.gameObject.SetActive(false);
        }

        private void AddBindings(float left, (string Shortcut, string Action)[] bindings)
        {
            for (int i = 0; i < bindings.Length; i++)
            {
                float y = 215f - i * 28f;
                RectTransform shortcut = ControlIcons.CreateShortcut(window, bindings[i].Shortcut, 22f);
                shortcut.anchoredPosition = new Vector2(left + shortcut.sizeDelta.x * 0.5f, y);
                Label(bindings[i].Action, new Vector2(left + 305f, y), new Vector2(234f, 27f), 16);
            }
        }

        private Text Label(string text, Vector2 position, Vector2 size, int fontSize, TextAnchor alignment = TextAnchor.MiddleLeft, Font font = null) =>
            UIFactory.Label(window, font, text, position, size, fontSize, alignment);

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
            UIFactory.Label(rect, UIFonts.Heading, text, Vector2.zero, size - new Vector2(8, 4), 18);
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
            UIFactory.FitToCanvas(window, 40);
        }
        private void OnDestroy() { if (root != null) Destroy(root.gameObject); }
    }
}
