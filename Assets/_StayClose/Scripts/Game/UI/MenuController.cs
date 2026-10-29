// spravuje hlavne menu, pauzu a nastavenia

using System.Collections.Generic;
using StayClose.Game.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    public sealed class MenuController : MonoBehaviour
    {
        public enum MenuMode
        {
            MainMenu,
            PauseMenu
        }

        private enum Panel
        {
            Hidden,
            Home,
            Continue,
            Settings
        }

        [Header("Menu")]
        [SerializeField] private MenuMode mode;
        [SerializeField] private GameObject menuRoot;
        [SerializeField] private GameObject homePanel;
        [SerializeField] private GameObject continuePanel;
        [SerializeField] private GameObject settingsPanel;

        [Header("Výber klávesnicou")]
        [SerializeField] private Button homeSelection;
        [SerializeField] private Button continueSelection;
        [SerializeField] private Button settingsSelection;

        private EventSystem eventSystem;
        private readonly Dictionary<Panel, GameObject> selections = new Dictionary<Panel, GameObject>();
        private GameController gameController;
        private Panel currentPanel;
        private GameObject previousSelection;

        public MenuMode Mode => mode;

        private void Awake()
        {
            gameController = GetComponent<GameController>();
            // scena ma jeden EventSystem, netreba ho prepajat rucne
            eventSystem = FindFirstObjectByType<EventSystem>();

            if (gameController == null || menuRoot == null || homePanel == null || settingsPanel == null)
            {
                Debug.LogError("Menu nema priradeny GameController alebo povinne panely.", this);
                enabled = false;
            }
        }

        public void ShowMainMenu()
        {
            if (mode == MenuMode.MainMenu)
                ShowPanel(Panel.Home);
        }

        public void ShowPauseMenu()
        {
            if (mode != MenuMode.PauseMenu)
                return;

            previousSelection = eventSystem != null ? eventSystem.currentSelectedGameObject : null;
            ShowPanel(Panel.Home);
        }

        public void HideMenu()
        {
            ShowPanel(Panel.Hidden);
            if (eventSystem != null)
                eventSystem.SetSelectedGameObject(previousSelection);
            previousSelection = null;
        }

        public void StartNewGame()
        {
            if (mode == MenuMode.MainMenu && currentPanel == Panel.Home)
                gameController.StartNewGame();
        }

        // vyber ulozenych hier bude napojeny na SaveManager
        public void ShowCheckpointSelection()
        {
            if (mode == MenuMode.MainMenu && currentPanel == Panel.Home && continuePanel != null)
                ShowPanel(Panel.Continue);
        }

        public void ShowSettings()
        {
            if (currentPanel == Panel.Home)
                ShowPanel(Panel.Settings);
        }

        public void ResumeGame()
        {
            gameController.ResumeGame();
        }

        public void BackToMainMenu()
        {
            if (mode == MenuMode.PauseMenu && gameController.IsPaused)
                gameController.ReturnToMenu();
        }

        public void QuitGame()
        {
            if (currentPanel == Panel.Hidden)
                return;

#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public void Back()
        {
            switch (currentPanel)
            {
                case Panel.Hidden:
                    gameController.PauseGame();
                    break;
                case Panel.Home:
                    if (mode == MenuMode.PauseMenu)
                        ResumeGame();
                    break;
                case Panel.Continue:
                case Panel.Settings:
                    ShowPanel(Panel.Home);
                    break;
            }
        }

        private void ShowPanel(Panel panel)
        {
            if (eventSystem != null)
            {
                GameObject selected = eventSystem.currentSelectedGameObject;
                if (selected != null && selected.transform.IsChildOf(menuRoot.transform))
                    selections[currentPanel] = selected;

                eventSystem.SetSelectedGameObject(null);
            }

            currentPanel = panel;
            homePanel.SetActive(panel == Panel.Home);
            if (continuePanel != null)
                continuePanel.SetActive(panel == Panel.Continue);
            settingsPanel.SetActive(panel == Panel.Settings);
            menuRoot.SetActive(panel != Panel.Hidden);

            if (panel == Panel.Hidden || eventSystem == null)
                return;

            selections.TryGetValue(panel, out GameObject selection);
            Selectable selectable = selection != null ? selection.GetComponent<Selectable>() : null;
            if (selectable == null || !selectable.IsActive() || !selectable.IsInteractable())
            {
                Button firstButton = GetFirstButton(panel);
                selection = firstButton != null && firstButton.IsActive() && firstButton.IsInteractable()
                    ? firstButton.gameObject : null;
            }

            eventSystem.SetSelectedGameObject(selection);
        }

        private Button GetFirstButton(Panel panel)
        {
            switch (panel)
            {
                case Panel.Home:
                    return homeSelection;
                case Panel.Continue:
                    return continueSelection;
                case Panel.Settings:
                    return settingsSelection;
                default:
                    return null;
            }
        }

        private void OnDisable()
        {
            if (gameController != null && gameController.IsPaused)
                gameController.ResumeGame();
        }
    }
}
