// riadi priebeh hry, pauzu a navrat do menu

using StayClose.Game.Save;
using StayClose.Game.UI;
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
        private GameInput gameInput;
        private MenuController menuController;
        private bool paused;
        private float previousTimeScale;
        private bool previousCursorVisible;
        private CursorLockMode previousCursorLock;
        private bool inventoryCursorActive;
        private bool inventoryCursorVisible;
        private CursorLockMode inventoryCursorLock;

        public bool IsPaused => paused;
        public bool IsInventoryOpen => inventoryPanel != null && inventoryPanel.IsOpen();

        private void Awake()
        {
            gameInput = GetComponent<GameInput>();
            menuController = GetComponent<MenuController>();

            // inventar existuje iba v hernej scene, hlavne menu ho nema
            if (menuController.Mode == MenuController.MenuMode.PauseMenu)
                SceneReferences.TryFindUnique(SceneReferences.InventoryPanelTag, this, out inventoryPanel);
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
        }

        private void Update()
        {
            if (!menuController.isActiveAndEnabled)
                return;

            if (gameInput.WasPausePressed())
            {
                if (!paused && inventoryPanel != null && inventoryPanel.IsOpen())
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

            previousTimeScale = Time.timeScale;
            previousCursorVisible = Cursor.visible;
            previousCursorLock = Cursor.lockState;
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
            Cursor.lockState = previousCursorLock;
            Cursor.visible = previousCursorVisible;
            menuController.HideMenu();
            RefreshInputState();
        }

        private void ToggleInventory()
        {
            if (paused || menuController.Mode != MenuController.MenuMode.PauseMenu || inventoryPanel == null)
                return;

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
            if (inventoryOpen && !inventoryCursorActive)
            {
                inventoryCursorVisible = Cursor.visible;
                inventoryCursorLock = Cursor.lockState;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else if (!inventoryOpen && inventoryCursorActive)
            {
                Cursor.lockState = inventoryCursorLock;
                Cursor.visible = inventoryCursorVisible;
            }

            inventoryCursorActive = inventoryOpen;
            if (inventoryPanel != null)
                inventoryPanel.SetInteractionEnabled(inventoryOpen);

            bool gameplayEnabled = isActiveAndEnabled && menuController.Mode == MenuController.MenuMode.PauseMenu
                && !paused && !inventoryOpen;
            gameInput.SetGameplayEnabled(gameplayEnabled);
            gameInput.SetCameraEnabled(gameplayEnabled);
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
            SceneManager.LoadScene(sceneName);
        }

        private void OnDisable()
        {
            // vypnutie ovladaca nesmie ponechat zastaveny cas
            if (inventoryPanel != null)
                inventoryPanel.Close();

            ResumeGame();
            RefreshInputState();
        }
    }
}
