using System.Collections.Generic;
using StayClose.Game.Save;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    public sealed class PauseSavePanel : MonoBehaviour
    {
        [SerializeField, HideInInspector] private GameObject list;
        [SerializeField, HideInInspector] private GameObject confirmation;
        [SerializeField] private Button[] saveRows;
        [SerializeField, HideInInspector] private Button cancelButton;
        [SerializeField, HideInInspector] private Text question;
        [SerializeField, HideInInspector] private Text listMessage;

        private List<SaveEntry> entries;
        private SaveEntry selected;
        private SaveManager manager;
        private MenuController menu;

        internal void Initialize(MenuController controller, SaveManager saveManager)
        {
            menu = controller;
            manager = saveManager;
            Close();
        }

        internal void ShowList(string message = "")
        {
            selected = null;
            entries = manager != null ? manager.GetLoadEntries() : new List<SaveEntry>();
            for (int index = 0; index < saveRows.Length; index++)
            {
                bool visible = index < entries.Count;
                saveRows[index].gameObject.SetActive(visible);
                if (visible) saveRows[index].GetComponentInChildren<Text>(true).text = SaveEntryText.Describe(entries[index]);
            }
            listMessage.text = string.IsNullOrEmpty(message) && entries.Count == 0 ? "Žiadne dostupné uloženia." : message;
            confirmation.SetActive(false);
            list.SetActive(true);
            if (entries.Count > 0 && saveRows.Length > 0) EventSystem.current?.SetSelectedGameObject(saveRows[0].gameObject);
        }

        internal void Close()
        {
            list.SetActive(false);
            confirmation.SetActive(false);
            selected = null;
        }

        internal bool Back()
        {
            if (selected == null) return false;
            ShowList();
            return true;
        }

        public void SelectSave(int index)
        {
            if (!list.activeInHierarchy || entries == null || index < 0 || index >= entries.Count) return;
            selected = entries[index];
            question.text = SaveEntryText.Describe(selected) + "\n\n"
                + SaveEntryText.LoadWarning(selected);
            list.SetActive(false);
            confirmation.SetActive(true);
            EventSystem.current?.SetSelectedGameObject(cancelButton.gameObject);
        }

        public void ConfirmLoad()
        {
            if (!confirmation.activeInHierarchy || selected == null) return;
            if (manager.TryRestoreSelected(selected.Id)) menu.ResumeGame();
            else ShowList("Načítanie zlyhalo.");
        }
    }
}
