// spravuje hlavne menu, pauzu a nastavenia

using System.Collections.Generic;
using StayClose.Game.Core;
using StayClose.Game.Presentation;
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
            Saves,
            Load
        }

        [Header("Menu")]
        [SerializeField] private MenuMode mode;
        [SerializeField] private GameObject menuRoot;
        [SerializeField] private GameObject homePanel;
        [SerializeField] private GameObject settingsPanel;
        [SerializeField] private PauseSavePanel pauseSaves;
        [SerializeField] private Button continueButton;

        [Header("Zvuky rozhrania")]
        [SerializeField] private AudioClip buttonHover;
        [SerializeField] private AudioClip buttonClick;
        [SerializeField] private AudioClip questComplete;
        [SerializeField] private AudioClip inventoryMove;

        [Header("Výber klávesnicou")]
        [SerializeField] private Button homeSelection;
        [SerializeField] private Button settingsSelection;

        private EventSystem eventSystem;
        private readonly Dictionary<Panel, GameObject> selections = new Dictionary<Panel, GameObject>();
        private GameController gameController;
        private Panel currentPanel;
        private GameObject previousSelection;
        private ControlsPanel controls;
        private MenuLoadPanel loadPanel;
        private Button loadButton;
        private MenuSavePreview savePreview;

        public MenuMode Mode => mode;

        private void Awake()
        {
            InterfaceAudio.Configure(buttonHover, buttonClick, questComplete, inventoryMove);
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
            SettingsMenu.Create(settingsPanel);
            if (mode == MenuMode.MainMenu)
                CreateLoadMenu();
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
            controls.Initialize(menuRoot.transform, Back);
            InsertButtonAfter(homeSelection, "Controls", "Ovládanie", ShowControls);
        }

        // the main menu gets a "Načítať hru" button under New Game with a list of saves
        private void CreateLoadMenu()
        {
            if (continueButton == null) return;
            Text template = continueButton.GetComponentInChildren<Text>(true);
            if (template == null || template.font == null) return;
            loadPanel = gameObject.AddComponent<MenuLoadPanel>();
            loadPanel.Initialize(menuRoot.transform, gameController.LoadSave, Back);
            Transform newGame = continueButton.transform.parent.Find("NewGame");
            Button above = newGame != null && newGame.TryGetComponent(out Button button) ? button : continueButton;
            loadButton = InsertButtonAfter(above, "LoadGame", "Načítať hru", ShowLoadMenu);
            // a larger gap separates starting a game from the settings
            var gap = new GameObject("LoadGap", typeof(RectTransform)).GetComponent<RectTransform>();
            gap.SetParent(loadButton.transform.parent, false);
            gap.SetSiblingIndex(loadButton.transform.GetSiblingIndex() + 1);
            gap.sizeDelta = new Vector2(1f, 24f);
        }

        private static Button InsertButtonAfter(Button source, string buttonName, string text,
            UnityEngine.Events.UnityAction action)
        {
            Button button = Instantiate(source, source.transform.parent);
            button.name = buttonName;
            button.transform.SetSiblingIndex(source.transform.GetSiblingIndex() + 1);
            button.GetComponentInChildren<Text>(true).text = text;
            // remove the inherited serialized callback from the clone
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(action);
            Navigation original = source.navigation;
            Navigation navigation = original;
            navigation.selectOnUp = source;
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
                source.navigation = original;
            }
            return button;
        }

        public void ShowLoadMenu()
        {
            if (mode == MenuMode.MainMenu && currentPanel == Panel.Home && loadPanel != null && loadPanel.HasSaves)
                ShowPanel(Panel.Load);
        }

        public void ShowMainMenu()
        {
            if (mode != MenuMode.MainMenu)
                return;

            if (continueButton != null)
                continueButton.interactable = HasCheckpoint;
            if (loadButton != null)
                loadButton.interactable = loadPanel.HasSaves;
            // the main menu always starts on Continue when there is a saved game, otherwise on New Game
            selections.Remove(Panel.Home);
            if (eventSystem != null) eventSystem.SetSelectedGameObject(null);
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

        private bool HasCheckpoint => savePreview != null && savePreview.TryGetCheckpoint(out SaveData data)
            && !SaveManager.IsCheckpointCompleted(data);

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
                case Panel.Load:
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
            if (loadPanel != null && loadPanel.Root != null)
            {
                if (panel == Panel.Load) loadPanel.Refresh();
                loadPanel.Root.SetActive(panel == Panel.Load);
            }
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

        private bool? previewShowsCheckpoint;

        // Continue shows the saved checkpoint picture, New Game the picture of a new game.
        // The picture follows the mouse and the keyboard selection, other buttons keep it.
        private void UpdateSavePreview()
        {
            if (mode != MenuMode.MainMenu || savePreview == null || currentPanel != Panel.Home) return;
            bool? wanted = null;
            if (IsHighlighted(continueButton) && continueButton.IsInteractable()) wanted = true;
            else if (IsHighlighted(homeSelection)) wanted = false;
            if (wanted == null || wanted == previewShowsCheckpoint) return;
            previewShowsCheckpoint = wanted;
            savePreview.ShowPreview(wanted.Value);
        }

        private static bool IsHighlighted(Button button) => button != null
            && button.TryGetComponent(out MenuButtonEffect effect) && effect.IsHighlighted;

        private void LateUpdate()
        {
            UpdateSavePreview();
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
                    if (mode == MenuMode.MainMenu && continueButton != null && continueButton.IsActive()
                        && continueButton.IsInteractable())
                        return continueButton;
                    return homeSelection;
                case Panel.Settings:
                    return settingsSelection;
                case Panel.Controls:
                    return controls != null ? controls.CloseButton : null;
                case Panel.Load:
                    return loadPanel != null ? loadPanel.FirstButton : null;
                default:
                    return null;
            }
        }

    }
}
