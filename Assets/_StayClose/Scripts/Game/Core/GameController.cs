// riadi priebeh hry, pauzu a navrat do menu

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

        private GameInput gameInput;
        private MenuController menuController;
        private bool paused;
        private float previousTimeScale;
        private bool previousCursorVisible;
        private CursorLockMode previousCursorLock;

        public bool IsPaused => paused;

        private void Awake()
        {
            gameInput = GetComponent<GameInput>();
            menuController = GetComponent<MenuController>();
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
            if (menuController.isActiveAndEnabled && gameInput.WasPausePressed())
                menuController.Back();
        }

        public void StartNewGame()
        {
            LoadScene(worldScene, false);
        }

        public void PauseGame()
        {
            if (paused || !menuController.isActiveAndEnabled || menuController.Mode != MenuController.MenuMode.PauseMenu)
                return;

            previousTimeScale = Time.timeScale;
            previousCursorVisible = Cursor.visible;
            previousCursorLock = Cursor.lockState;
            paused = true;
            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            menuController.ShowPauseMenu();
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

            paused = false;
            Time.timeScale = 1f;
            Cursor.lockState = mainMenu ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = mainMenu;
            SceneManager.LoadScene(sceneName);
        }

        private void OnDisable()
        {
            // vypnutie ovladaca nesmie ponechat zastaveny cas
            ResumeGame();
        }
    }
}
