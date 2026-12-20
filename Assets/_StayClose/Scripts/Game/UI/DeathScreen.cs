// Uses the same GameplayUI screen after the mother or cub dies.
using System.Collections;
using StayClose.Game.Core;
using StayClose.Game.Player;
using StayClose.Game.Save;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    public class DeathScreen : MonoBehaviour
    {
        [SerializeField] private GameController gameController;
        [SerializeField, HideInInspector] private Text title;
        [SerializeField, HideInInspector] private Text checkpoint;
        [SerializeField, HideInInspector] private Text message;
        [SerializeField, HideInInspector] private Button restartButton;
        [SerializeField, HideInInspector] private Button menuButton;

        private PlayerStats deadPlayer;

        public bool FailureMenuReady { get; private set; }

        public void ShowDeathMenu(SaveEntry entry, PlayerStats stats, string error = "")
        {
            deadPlayer = stats;
            Show("Matka zomrela", entry, error, true);
            restartButton.interactable = entry != null;
        }

        public IEnumerator ShowCubFailureMenu(SaveEntry entry, string error)
        {
            Show("Mláďa neprežilo", entry, error, false);
            // Wait for the previous input to be released so it cannot confirm this screen.
            float readyAt = Time.unscaledTime + 0.2f;
            do
            {
                if (GameInput.IsMenuActivationHeld()) readyAt = Time.unscaledTime + 0.2f;
                yield return null;
            } while (Time.unscaledTime < readyAt || GameInput.IsMenuActivationHeld());
            restartButton.interactable = entry != null;
            menuButton.interactable = true;
            FailureMenuReady = true;
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject((entry != null ? restartButton : menuButton).gameObject);
        }

        // the mother and cub death flows share one screen
        private void Show(string heading, SaveEntry entry, string error, bool interactable)
        {
            FailureMenuReady = false;
            title.text = heading;
            checkpoint.text = entry != null ? SaveEntryText.DescribeWithDate(entry) : "Nie je dostupné platné uloženie.";
            Text restartLabel = restartButton.GetComponentInChildren<Text>(true);
            if (restartLabel != null)
                restartLabel.text = entry == null || entry.Kind == SaveKind.Morning ? "Vrátiť sa do rána" : "Načítať uloženie";
            message.text = error;
            restartButton.interactable = menuButton.interactable = interactable;
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
        }

        public void Hide()
        {
            FailureMenuReady = false;
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            gameObject.SetActive(false);
        }

        public void Respawn()
        {
            if (gameController.HasFailed) gameController.RetryAfterCubDeath();
            else if (deadPlayer != null) deadPlayer.TriggerRespawn();
        }

        public void ReturnToMenu()
        {
            if (gameController.HasFailed) gameController.ReturnToMenuAfterCubDeath();
            else gameController.ReturnToMenu();
        }
    }
}
