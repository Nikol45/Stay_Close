// Zoznam uložení v hlavnom menu. Výber uloženia spustí hru z neho.
using System.Collections.Generic;
using StayClose.Game.Save;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    public class MenuLoadPanel : MonoBehaviour
    {
        private const int MaxRows = 2;

        private RectTransform root, window;
        private readonly Button[] rows = new Button[MaxRows];
        private Text message;
        private List<SaveEntry> entries = new();
        private UnityAction<string> load;

        public GameObject Root => root != null ? root.gameObject : null;
        public Button CloseButton { get; private set; }
        public Button FirstButton => entries.Count > 0 ? rows[0] : CloseButton;

        public void Initialize(Transform parent, UnityAction<string> loadSave, UnityAction close)
        {
            load = loadSave;
            root = new GameObject("LoadPanel", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(parent, false);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.sizeDelta = Vector2.zero;
            window = UIFactory.Box("Window", root, Vector2.zero, new Vector2(640, 360), UIFactory.WindowColor);
            UIFactory.Label(window, UIFonts.Heading, "NAČÍTAŤ HRU", new Vector2(0, 140), new Vector2(560, 40), 25);
            for (int i = 0; i < MaxRows; i++)
            {
                int index = i;
                rows[i] = Action(string.Empty, new Vector2(0, 62 - i * 92), new Vector2(560, 78), () => Load(index), 17);
            }
            message = UIFactory.Label(window, UIFonts.Regular, string.Empty, new Vector2(0, 20), new Vector2(560, 40), 18);
            message.color = UIFactory.MutedTextColor;
            CloseButton = Action("Späť", new Vector2(0, -140), new Vector2(220, 42), close, 19);
            root.gameObject.SetActive(false);
        }

        public void Refresh()
        {
            entries = SaveManager.ReadMenuEntries();
            for (int i = 0; i < rows.Length; i++)
            {
                bool visible = i < entries.Count;
                rows[i].gameObject.SetActive(visible);
                if (visible) rows[i].GetComponentInChildren<Text>(true).text = SaveEntryText.Describe(entries[i]);
            }
            message.text = entries.Count == 0 ? "Žiadne dostupné uloženia." : string.Empty;
        }

        public bool HasSaves => SaveManager.ReadMenuEntries().Count > 0;

        private void Load(int index)
        {
            if (index < entries.Count) load(entries[index].Id);
        }

        private Button Action(string text, Vector2 position, Vector2 size, UnityAction callback, int fontSize)
        {
            RectTransform rect = UIFactory.Box("Button", window, position, size, Color.white);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = rect.GetComponent<Image>();
            ColorBlock colors = button.colors;
            colors.normalColor = UIFactory.ButtonColor;
            colors.highlightedColor = colors.selectedColor = UIFactory.PrimaryButtonColor;
            colors.pressedColor = UIFactory.AccentColor;
            button.colors = colors;
            button.onClick.AddListener(callback);
            UIFactory.Label(rect, UIFonts.Heading, text, Vector2.zero, size - new Vector2(12, 4), fontSize);
            return button;
        }

        private void Update()
        {
            if (root != null && root.gameObject.activeInHierarchy) UIFactory.FitToCanvas(window, 40);
        }

        private void OnDestroy() { if (root != null) Destroy(root.gameObject); }
    }
}
