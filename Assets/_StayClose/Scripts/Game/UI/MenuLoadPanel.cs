// Zoznam uložení v hlavnom menu. Výber uloženia spustí hru z neho.
using System.Collections.Generic;
using StayClose.Game.Core;
using StayClose.Game.Save;
using UnityEngine;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    public class MenuLoadPanel : MonoBehaviour
    {
        [SerializeField] private GameController gameController;
        [SerializeField] private Button[] rows;
        [SerializeField] private Text message;
        [SerializeField] private Button closeButton;

        private List<SaveEntry> entries = new();

        public Button FirstButton => entries.Count > 0 ? rows[0] : closeButton;
        public bool HasSaves => SaveManager.ReadMenuEntries().Count > 0;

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

        public void Load(int index)
        {
            if (index < entries.Count) gameController.LoadSave(entries[index].Id);
        }

        private void LateUpdate() => UIFactory.FitToCanvas((RectTransform)transform, 40);
    }
}
