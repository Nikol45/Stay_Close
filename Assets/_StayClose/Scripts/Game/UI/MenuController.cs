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
            Continue,
            Settings,
            Controls,
            Saves
        }

        [Header("Menu")]
        [SerializeField] private MenuMode mode;
        [SerializeField] private GameObject menuRoot;
        [SerializeField] private GameObject homePanel;
        [SerializeField] private GameObject continuePanel;
        [SerializeField] private GameObject settingsPanel;
        [SerializeField] private RectTransform checkpointSlot;
        [SerializeField] private PauseSavePanel pauseSaves;
        private Button checkpointButton;
        private RectTransform checkpointConfirmation;

        [Header("Výber klávesnicou")]
        [SerializeField] private Button homeSelection;
        [SerializeField] private Button continueSelection;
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

        public void ShowCheckpointSelection()
        {
            if (mode == MenuMode.MainMenu && currentPanel == Panel.Home && continuePanel != null)
            {
                RefreshCheckpointButton();
                ShowPanel(Panel.Continue);
                if (checkpointButton != null && checkpointButton.interactable && eventSystem != null)
                    eventSystem.SetSelectedGameObject(checkpointButton.gameObject);
            }
        }

        private void RefreshCheckpointButton()
        {
            if (checkpointSlot == null) return;
            if (checkpointButton == null)
            {
                Font font = homeSelection != null ? homeSelection.GetComponentInChildren<Text>().font
                    : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                checkpointButton = UIFactory.Button(checkpointSlot, font, "", Vector2.zero,
                    checkpointSlot.sizeDelta, ContinueFromCheckpoint, 18);
            }
            SaveData data = null;
            bool available = savePreview != null && savePreview.TryGetCheckpoint(out data);
            checkpointButton.interactable = available;
            checkpointButton.GetComponentInChildren<Text>().text =
                available
                    ? SaveEntryText.Describe(SaveManager.DescribeCheckpoint(data), 0)
                    : "Checkpoint nie je dostupný.";
        }

        private void ContinueFromCheckpoint()
        {
            if (mode != MenuMode.MainMenu || currentPanel != Panel.Continue
                || !savePreview.TryGetCheckpoint(out SaveData data)) return;
            if (checkpointConfirmation != null) return;

            Font font = checkpointButton.GetComponentInChildren<Text>().font;
            checkpointConfirmation = UIFactory.Box("CheckpointConfirmation", continuePanel.transform,
                Vector2.zero, new Vector2(560, 300), UIFactory.WindowColor);
            UIFactory.Label(checkpointConfirmation, font,
                SaveEntryText.Describe(SaveManager.DescribeCheckpoint(data), 0) + "\n\n"
                + SaveEntryText.LoadWarning(SaveManager.DescribeCheckpoint(data)),
                new Vector2(0, 40), new Vector2(520, 200), 20);
            Button cancel = UIFactory.Button(checkpointConfirmation, font, "Späť",
                new Vector2(-125, -105), new Vector2(220, 48), CloseCheckpointConfirmation);
            UIFactory.Button(checkpointConfirmation, font, "Načítať",
                new Vector2(125, -105), new Vector2(220, 48), gameController.ContinueGame);
            eventSystem?.SetSelectedGameObject(cancel.gameObject);
        }

        private void CloseCheckpointConfirmation()
        {
            if (checkpointConfirmation == null) return;
            Destroy(checkpointConfirmation.gameObject);
            checkpointConfirmation = null;
            eventSystem?.SetSelectedGameObject(checkpointButton.gameObject);
        }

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
            if (checkpointConfirmation != null)
            {
                CloseCheckpointConfirmation();
                return;
            }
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
            if (mode == MenuMode.MainMenu) savePreview?.ShowPreview(panel == Panel.Continue);
            homePanel.SetActive(panel == Panel.Home);
            if (continuePanel != null)
                continuePanel.SetActive(panel == Panel.Continue);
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
                : currentPanel == Panel.Continue ? continuePanel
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
                case Panel.Continue:
                    return continueSelection;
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
