// riadi priebeh hry, pauzu a navrat do menu

using StayClose.Game.Save;
using StayClose.Game.UI;
using StayClose.Game.Player;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace StayClose.Game.Core
{
    [RequireComponent(typeof(GameInput), typeof(MenuController))]
    public class GameController : MonoBehaviour
    {
        [Header("Scény")]
        [SerializeField] private string mainMenuScene = "MainMenu";
        [SerializeField] private string worldScene = "World";

        private InventoryPanel inventoryPanel;
        private DenPanel denPanel;
        private GameInput gameInput;
        private MenuController menuController;
        private bool paused;
        private float previousTimeScale;

        private PlayerStats playerStats;
        private bool playerWasAlive;

        public bool IsDenMenuOpen => denPanel != null && denPanel.IsOpen();
        public bool IsPaused => paused;
        public bool IsInventoryOpen => inventoryPanel != null && inventoryPanel.IsOpen();

        private void Awake()
        {
            gameInput = GetComponent<GameInput>();
            menuController = GetComponent<MenuController>();

            // inventar existuje iba v hernej scene, hlavne menu ho nema
            if (menuController.Mode == MenuController.MenuMode.PauseMenu)
            {
                SceneReferences.TryFindUnique(SceneReferences.InventoryPanelTag, this, out inventoryPanel);
                SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out playerStats, false);
                SceneReferences.TryFindUnique(SceneReferences.DenTag, this, out denPanel, false);
            }
        }

        private void OnEnable()
        {
            RefreshInputState();
        }

        private void Start()
        {
            if (!menuController.isActiveAndEnabled)
                return;

            if (menuController.Mode == MenuController.MenuMode.MainMenu)
            {
                Time.timeScale = 1f;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                menuController.ShowMainMenu();
            }
            else
            {
                menuController.HideMenu();
            }
            RefreshInputState();
        }

        private void Update()
        {
            if (!menuController.isActiveAndEnabled)
                return;

            bool alive = playerStats == null || playerStats.IsAlive();
            if (alive != playerWasAlive)
            {
                playerWasAlive = alive;
                RefreshInputState();
            }

            if (gameInput.WasPausePressed())
            {
                if (!paused && IsDenMenuOpen)
                    denPanel.Back();
                else if (!paused && inventoryPanel != null && inventoryPanel.IsOpen())
                    inventoryPanel.Close();
                else
                    menuController.Back();

                return;
            }

            if (gameInput.WasInventoryPressed())
                ToggleInventory();
        }

        public void StartNewGame()
        {
            // nova hra nesmie pokracovat zo stareho checkpointu
            SaveManager.DeleteSavedCheckpoint();
            LoadScene(worldScene, false);
        }

        public void PauseGame()
        {
            if (paused || !menuController.isActiveAndEnabled || menuController.Mode != MenuController.MenuMode.PauseMenu)
                return;

            if (inventoryPanel != null)
                inventoryPanel.Close();

            if (denPanel != null) denPanel.Close();
            previousTimeScale = Time.timeScale;
            paused = true;
            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            menuController.ShowPauseMenu();
            RefreshInputState();
        }

        public void ResumeGame()
        {
            if (!paused)
                return;

            paused = false;
            Time.timeScale = previousTimeScale;
            if (menuController != null && menuController.isActiveAndEnabled) menuController.HideMenu();
            RefreshInputState();
        }

        private void ToggleInventory()
        {
            if (paused || menuController.Mode != MenuController.MenuMode.PauseMenu || inventoryPanel == null)
                return;

            if (IsDenMenuOpen) { denPanel.Close(); return; }
            if (inventoryPanel.IsOpen())
                inventoryPanel.Close();
            else
                inventoryPanel.Open();
        }

        public void RefreshInputState()
        {
            if (gameInput == null || menuController == null)
                return;

            bool inventoryOpen = isActiveAndEnabled && !paused && inventoryPanel != null && inventoryPanel.IsOpen();
            if (inventoryPanel != null)
                inventoryPanel.SetInteractionEnabled(inventoryOpen);

            bool gameplayEnabled = isActiveAndEnabled && menuController.Mode == MenuController.MenuMode.PauseMenu
                && !paused && !inventoryOpen && !IsDenMenuOpen && (playerStats == null || playerStats.IsAlive());
            foreach (GameInput sceneInput in FindObjectsByType<GameInput>(FindObjectsSortMode.None))
            {
                sceneInput.SetGameplayEnabled(gameplayEnabled);
                sceneInput.SetCameraEnabled(gameplayEnabled);
            }
            Cursor.lockState = gameplayEnabled ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !gameplayEnabled;
        }

        private void OnApplicationFocus(bool focused)
        {
            if (focused)
                RefreshInputState();
        }

        public void ReturnToMenu()
        {
            LoadScene(mainMenuScene, true);
        }

        private void LoadScene(string sceneName, bool mainMenu)
        {
            if (!Application.CanStreamedLevelBeLoaded(sceneName))
            {
                Debug.LogError($"Scéna {sceneName} nie je dostupná v zostavení.", this);
                return;
            }

            if (inventoryPanel != null)
                inventoryPanel.Close();

            paused = false;
            Time.timeScale = 1f;
            Cursor.lockState = mainMenu ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = mainMenu;
            if (denPanel != null) denPanel.Close();
            SceneManager.LoadScene(sceneName);
        }

        private void OnDisable()
        {
            // vypnutie ovladaca nesmie ponechat zastaveny cas
            if (inventoryPanel != null)
                inventoryPanel.Close();

            if (denPanel != null) denPanel.Close();
            ResumeGame();
            RefreshInputState();
        }
    }
}
