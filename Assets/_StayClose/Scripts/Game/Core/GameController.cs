// riadi priebeh hry, pauzu a navrat do menu

using StayClose.Game.Save;
using StayClose.Game.UI;
using StayClose.Game.Player;
using StayClose.Game.Cub;
using StayClose.Game.Den;
using StayClose.Game.Presentation;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace StayClose.Game.Core
{
    [RequireComponent(typeof(GameInput), typeof(MenuController))]
    public class GameController : MonoBehaviour
    {
        [Header("Scény")]
        [SerializeField] private string mainMenuScene = "MainMenu";
        [SerializeField] private string worldScene = "MainWorld";
        [SerializeField] private DenMenu denMenu;
        [SerializeField] private WeekTransitionScreen weekTransition;
        [SerializeField] private DeathScreen deathScreen;
        [SerializeField] private EndingScreen endingScreen;

        internal DenMenu DenMenu => denMenu;
        internal WeekTransitionScreen WeekTransition => weekTransition;
        internal DeathScreen DeathScreen => deathScreen;
        internal EndingScreen EndingScreen => endingScreen;

        private InventoryPanel inventoryPanel;
        private DenPanel denPanel;
        private GameInput gameInput;
        private MenuController menuController;
        private bool paused;
        private float previousTimeScale;
        internal bool IsHuntGuidePaused { get; private set; }

        private PlayerStats playerStats;
        private bool playerWasAlive;
        private CubStats cubStats;
        private CubCare cubCare;
        private DenController den;
        private GameClock clock;
        private SaveManager saveManager;
        private GameHUD hud;
        private bool failureTransition;
        private bool loadingFromMenu;
        private bool clockBeforeFailure;
        private float timeScaleBeforeFailure;

        public bool HasFailed { get; private set; }
        public bool IsTraversalActive { get; private set; }
        private bool demoEnding;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private DebugConsole debugConsole;
#endif

        internal bool IsDebugConsoleOpen
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                return debugConsole != null && debugConsole.IsOpen;
#else
                return false;
#endif
            }
        }

        internal bool CanUseInventoryShortcuts => IsInventoryOpen && !IsDebugConsoleOpen;

        internal void BeginDemoEnding()
        {
            demoEnding = true;
            if (clock != null) clock.SetRunning(false);
            RefreshInputState();
        }

        public void SetTraversalActive(bool active)
        {
            IsTraversalActive = active;
            if (active && inventoryPanel != null) inventoryPanel.Close();
            if (active && denPanel != null) denPanel.Close();
            RefreshInputState();
        }

        public bool IsDenMenuOpen => denPanel != null && denPanel.IsOpen();
        public bool IsPaused => paused;
        internal void RestorePausedTimeScale(float scale)
        {
            if (paused) previousTimeScale = scale;
        }
        public bool IsInventoryOpen => inventoryPanel != null && inventoryPanel.IsOpen();
        public bool IsWeekTransitionOpen => weekTransition != null && weekTransition.IsOpen;

        private void Awake()
        {
            gameInput = GetComponent<GameInput>();
            menuController = GetComponent<MenuController>();

            // inventory exists only in gameplay scenes
            if (menuController.Mode == MenuController.MenuMode.PauseMenu)
            {
                SceneReferences.TryFindUnique(SceneReferences.InventoryPanelTag, this, out inventoryPanel);
                SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out playerStats, false);
                SceneReferences.TryFindUnique(SceneReferences.DenTag, this, out denPanel, false);
                SceneReferences.TryFindUnique(SceneReferences.DenTag, this, out den, false);
                SceneReferences.TryFindUnique(SceneReferences.CubTag, this, out cubStats, false);
                if (cubStats != null) cubCare = cubStats.GetComponent<CubCare>();
                SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out clock, false);
                SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out saveManager, false);
                hud = FindFirstObjectByType<GameHUD>();
            }
        }

        private void OnEnable()
        {
            if (cubStats != null) cubStats.Died += HandleCubDeath;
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

        internal void PauseForHuntGuide()
        {
            if (Time.timeScale != 1f || gameInput == null || !gameInput.GameplayEnabled) return;
            IsHuntGuidePaused = true;
            Time.timeScale = 0f;
        }

        internal void ResumeFromHuntGuide()
        {
            if (!IsHuntGuidePaused) return;
            IsHuntGuidePaused = false;
            if (Time.timeScale == 0f) Time.timeScale = 1f;
        }

        private void Update()
        {
            if (IsHuntGuidePaused && (gameInput == null || !gameInput.GameplayEnabled))
                ResumeFromHuntGuide();

            // pause, death and failure menus stop the time and with it all world sounds
            AudioListener.pause = Time.timeScale <= 0f;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (IsDebugConsoleOpen)
            {
                // letters typed into the console must not reopen it later
                GameInput.ForgetDebugConsoleWord();
                if (GameInput.WasEscapePressed())
                    debugConsole.Close();
                return;
            }

            if (GameInput.WasDebugConsoleTyped()
                && !HasFailed && !demoEnding && !loadingFromMenu && !IsWeekTransitionOpen
                && menuController.isActiveAndEnabled && menuController.Mode == MenuController.MenuMode.PauseMenu
                && UnityEngine.EventSystems.EventSystem.current != null)
            {
                ResumeFromHuntGuide();
                if (debugConsole == null) debugConsole = gameObject.AddComponent<DebugConsole>();
                debugConsole.Open(playerStats != null && playerStats.TryGetComponent(out Inventory.PlayerInventory inventory)
                    ? inventory.Config : null);
                return;
            }
#endif
            if (HasFailed || demoEnding || loadingFromMenu) return;
            if (cubStats != null && !cubStats.IsAlive()) { HandleCubDeath(); return; }
            if (!menuController.isActiveAndEnabled)
                return;

            bool alive = playerStats == null || playerStats.IsAlive();
            if (alive != playerWasAlive)
            {
                playerWasAlive = alive;
                RefreshInputState();
            }

            if (IsWeekTransitionOpen)
                return;

            if (gameInput.WasPausePressed())
            {
                if (!paused && IsDenMenuOpen)
                    denPanel.Back();
                else if (!paused && IsInventoryOpen)
                    inventoryPanel.Close();
                else if (alive || paused)
                    menuController.Back();
                return;
            }

            if (gameInput.WasInventoryPressed())
                ToggleInventory();
        }

        public void StartNewGame()
        {
            if (loadingFromMenu || !Application.CanStreamedLevelBeLoaded(worldScene))
                return;

            // start a new game without the previous checkpoint
            SaveManager.DeleteSavedCheckpoint();
            LoadScene(worldScene, false);
        }

        public void ContinueGame()
        {
            if (loadingFromMenu || !SaveManager.TryReadCheckpoint(out SaveData data)
                || !Application.CanStreamedLevelBeLoaded(data.scenePath))
                return;
            SaveManager.RequestCheckpointLoad();
            LoadScene(data.scenePath, false);
        }

        // the main menu can load the last checkpoint or the state before the last load
        public void LoadSave(string id)
        {
            if (loadingFromMenu || !SaveManager.TryReadMenuSave(id, out SaveData data)
                || !Application.CanStreamedLevelBeLoaded(data.scenePath))
                return;
            SaveManager.RequestLoad(id);
            LoadScene(data.scenePath, false);
        }

        public void PauseGame()
        {
            if (HasFailed || paused || !menuController.isActiveAndEnabled || menuController.Mode != MenuController.MenuMode.PauseMenu)
                return;

            ResumeFromHuntGuide();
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
            if (HasFailed || !paused)
                return;

            paused = false;
            Time.timeScale = previousTimeScale;
            if (menuController != null && menuController.isActiveAndEnabled) menuController.HideMenu();
            RefreshInputState();
        }

        private void ToggleInventory()
        {
            if (IsTraversalActive) return;
            if (HasFailed || paused || menuController.Mode != MenuController.MenuMode.PauseMenu || inventoryPanel == null || IsDenMenuOpen)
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

            bool inventoryOpen = isActiveAndEnabled && !HasFailed && !paused && !IsDebugConsoleOpen
                && inventoryPanel != null && inventoryPanel.IsOpen();
            if (inventoryPanel != null)
                inventoryPanel.SetInteractionEnabled(inventoryOpen);

            bool gameplayEnabled = isActiveAndEnabled && menuController.Mode == MenuController.MenuMode.PauseMenu
                && !HasFailed && !demoEnding && !paused && !inventoryOpen && !IsDenMenuOpen && !IsWeekTransitionOpen && !IsDebugConsoleOpen
                && (den == null || !den.IsSleeping) && (playerStats == null || playerStats.IsAlive());
            foreach (GameInput sceneInput in FindObjectsByType<GameInput>(FindObjectsSortMode.None))
            {
                sceneInput.SetTraversalActive(IsTraversalActive);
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

        private void HandleCubDeath()
        {
            if (HasFailed) return;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (IsDebugConsoleOpen) debugConsole.Close();
#endif
            ResumeFromHuntGuide();
            HasFailed = true;
            failureTransition = true;
            timeScaleBeforeFailure = paused ? previousTimeScale : Time.timeScale;
            if (timeScaleBeforeFailure <= 0f) timeScaleBeforeFailure = 1f;
            clockBeforeFailure = clock != null && (clock.IsRunning() || (den != null && den.IsSleeping));
            if (cubCare != null) cubCare.StopNursing();
            if (den != null) den.CancelSleep(false);
            if (playerStats != null)
            {
                playerStats.CancelDeathPresentation();
                var animation = playerStats.GetComponent<ActorAnimation>();
                if (animation != null) animation.CancelAction();
                var hunt = playerStats.GetComponent<PlayerHunt>();
                if (hunt != null) hunt.CancelHunt();
                var scent = playerStats.GetComponent<PlayerScent>();
                if (scent != null) scent.StopScent();
                var movement = playerStats.GetComponent<PlayerController>();
                if (movement != null) movement.SetMovementLocked(true);
            }
            if (inventoryPanel != null) { inventoryPanel.Close(); inventoryPanel.SetVisible(false); }
            if (denPanel != null) denPanel.Close();
            menuController.HideMenu();
            paused = false;
            if (clock != null) clock.SetRunning(false);
            Time.timeScale = 0f;
            RefreshInputState();
            StartCoroutine(CubFailureSequence());
        }

        private IEnumerator CubFailureSequence()
        {
            if (hud != null)
            {
                hud.PrepareCubFailure();
                deathScreen.Hide();
                hud.SetVisible(false);
                yield return hud.FadeOut(0.75f, true);
                yield return ShowCubFailureMenu();
            }
            else Debug.LogError("Obrazovka zlyhania potrebuje GameHUD.", this);
            failureTransition = false;
        }

        private IEnumerator ShowCubFailureMenu(string error = "")
        {
            yield return deathScreen.ShowCubFailureMenu(saveManager != null ? saveManager.GetCheckpointEntry() : null, error);
        }

        public void RetryAfterCubDeath()
        {
            if (!HasFailed || failureTransition || hud == null || !deathScreen.FailureMenuReady) return;
            failureTransition = true;
            deathScreen.Hide();
            StartCoroutine(RestoreAfterCubFailure());
        }

        private IEnumerator RestoreAfterCubFailure()
        {
            // let the overlay render before restoring the world
            yield return null;
            bool restored = false;
            try { restored = saveManager != null && saveManager.TryRestoreFailureCheckpoint(); }
            catch (System.Exception exception) { Debug.LogError("Checkpoint sa nepodarilo obnovit: " + exception.Message, this); }
            if (!restored)
            {
                yield return ShowCubFailureMenu("Uloženie sa nepodarilo načítať.");
                failureTransition = false;
                yield break;
            }
            hud.SetVisible(!IsTraversalActive);
            if (inventoryPanel != null) inventoryPanel.SetVisible(!IsTraversalActive);
            yield return hud.FadeIn(0.75f, true);
            HasFailed = false;
            failureTransition = false;
            Time.timeScale = timeScaleBeforeFailure;
            if (clock != null) clock.SetRunning(clockBeforeFailure);
            if (!IsTraversalActive && den != null && saveManager.WakesInDen) den.WakeAtCheckpoint();
            playerWasAlive = playerStats == null || playerStats.IsAlive();
            RefreshInputState();
        }

        public void ReturnToMenuAfterCubDeath()
        {
            if (HasFailed && !failureTransition && hud != null && deathScreen.FailureMenuReady)
                ReturnToMenu();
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

            if (!mainMenu && menuController.Mode == MenuController.MenuMode.MainMenu)
            {
                loadingFromMenu = true;
                Time.timeScale = 1f;
                if (TryGetComponent(out MenuSavePreview preview))
                    preview.RevealScene(sceneName);
                else
                    SceneManager.LoadSceneAsync(sceneName);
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
            ResumeFromHuntGuide();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (IsDebugConsoleOpen) debugConsole.Close();
#endif
            if (cubStats != null) cubStats.Died -= HandleCubDeath;
            StopAllCoroutines();
            // restore time when disabling the controller
            if (inventoryPanel != null)
                inventoryPanel.Close();

            ResumeGame();
            if (HasFailed) Time.timeScale = timeScaleBeforeFailure;
            RefreshInputState();
        }
    }
}
