// spravuje hlavne menu, pauzu a nastavenia

using System.Collections.Generic;
using StayClose.Game.Core;
using StayClose.Game.Save;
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
            Settings,
            Controls,
            Saves
        }

        [Header("Menu")]
        [SerializeField] private MenuMode mode;
        [SerializeField] private GameObject menuRoot;
        [SerializeField] private GameObject homePanel;
        [SerializeField] private GameObject settingsPanel;
        [SerializeField] private PauseSavePanel pauseSaves;
        [SerializeField] private Button continueButton;

        [Header("Výber klávesnicou")]
        [SerializeField] private Button homeSelection;
        [SerializeField] private Button settingsSelection;

        private EventSystem eventSystem;
        private readonly Dictionary<Panel, GameObject> selections = new Dictionary<Panel, GameObject>();
        private GameController gameController;
        private Panel currentPanel;
        private GameObject previousSelection;
        private ControlsPanel controls;
        private MenuSavePreview savePreview;

        public MenuMode Mode => mode;

        private void Awake()
        {
            gameController = GetComponent<GameController>();
            savePreview = GetComponent<MenuSavePreview>();
            // scena ma jeden EventSystem, netreba ho prepajat rucne
            eventSystem = FindFirstObjectByType<EventSystem>();

            if (gameController == null || menuRoot == null || homePanel == null || settingsPanel == null)
            {
                Debug.LogError("Menu nema priradeny GameController alebo povinne panely.", this);
                enabled = false;
                return;
            }
            if (mode == MenuMode.PauseMenu)
            {
                CreateControlsMenu();
                if (pauseSaves != null)
                {
                    SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out SaveManager manager, false);
                    pauseSaves.Initialize(this, manager);
                }
            }
        }

        private void CreateControlsMenu()
        {
            if (homeSelection == null) return;
            Text template = homeSelection.GetComponentInChildren<Text>(true);
            if (template == null || template.font == null) return;
            controls = gameObject.AddComponent<ControlsPanel>();
            controls.Initialize(menuRoot.transform, template.font, Back);
            Button button = Instantiate(homeSelection, homeSelection.transform.parent);
            button.name = "Controls";
            button.transform.SetSiblingIndex(homeSelection.transform.GetSiblingIndex() + 1);
            button.GetComponentInChildren<Text>(true).text = "Ovládanie";
            // remove the inherited serialized Continue callback from the clone
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(ShowControls);
            Navigation original = homeSelection.navigation;
            Navigation navigation = original;
            navigation.selectOnUp = homeSelection;
            button.navigation = navigation;
            if (original.mode == Navigation.Mode.Explicit)
            {
                if (original.selectOnDown != null)
                {
                    Navigation next = original.selectOnDown.navigation;
                    next.selectOnUp = button;
                    original.selectOnDown.navigation = next;
                }
                original.selectOnDown = button;
                homeSelection.navigation = original;
            }
        }

        public void ShowMainMenu()
        {
            if (mode != MenuMode.MainMenu)
                return;

            if (continueButton != null)
                continueButton.interactable = HasCheckpoint;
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

        public void ContinueGame()
        {
            if (mode != MenuMode.MainMenu || currentPanel != Panel.Home || !HasCheckpoint)
                return;

            savePreview.ShowPreview(true);
            gameController.ContinueGame();
        }

        private bool HasCheckpoint => savePreview != null && savePreview.TryGetCheckpoint(out _);

        public void ShowSettings()
        {
            if (currentPanel == Panel.Home)
                ShowPanel(Panel.Settings);
        }

        public void ShowControls()
        {
            if (currentPanel == Panel.Home && controls != null)
                ShowPanel(Panel.Controls);
        }

        public void ResumeGame()
        {
            gameController.ResumeGame();
        }

        public void ShowLoadGame()
        {
            if (mode == MenuMode.PauseMenu && currentPanel == Panel.Home && gameController.IsPaused && pauseSaves != null)
                ShowPanel(Panel.Saves);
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
                case Panel.Settings:
                case Panel.Controls:
                    ShowPanel(Panel.Home);
                    break;
                case Panel.Saves:
                    if (!pauseSaves.Back()) ShowPanel(Panel.Home);
                    break;
            }
        }

        private void ShowPanel(Panel panel)
        {
            if (menuRoot == null || homePanel == null || settingsPanel == null) return;
            if (eventSystem != null)
            {
                GameObject selected = eventSystem.currentSelectedGameObject;
                if (selected != null && selected.transform.IsChildOf(menuRoot.transform))
                    selections[currentPanel] = selected;

                eventSystem.SetSelectedGameObject(null);
            }

            currentPanel = panel;
            homePanel.SetActive(panel == Panel.Home);
            settingsPanel.SetActive(panel == Panel.Settings);
            if (controls != null && controls.Root != null)
                controls.Root.SetActive(panel == Panel.Controls);
            menuRoot.SetActive(panel != Panel.Hidden);
            if (pauseSaves != null)
            {
                if (panel == Panel.Saves)
                {
                    pauseSaves.ShowList();
                    return;
                }
                pauseSaves.Close();
            }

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

        private void LateUpdate()
        {
            GameObject panel = currentPanel == Panel.Home ? homePanel
                : currentPanel == Panel.Settings ? settingsPanel : null;
            if (panel == null) return;
            foreach (Transform block in panel.transform)
                UIFactory.FitToCanvas((RectTransform)block, 40);
        }

        private Button GetFirstButton(Panel panel)
        {
            switch (panel)
            {
                case Panel.Home:
                    return homeSelection;
                case Panel.Settings:
                    return settingsSelection;
                case Panel.Controls:
                    return controls != null ? controls.CloseButton : null;
                default:
                    return null;
            }
        }

    }
}
