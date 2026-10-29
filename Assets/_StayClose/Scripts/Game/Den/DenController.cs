using UnityEngine;
using StayClose.Game.Interaction;
using StayClose.Game.Core;
using StayClose.Game.Player;
using StayClose.Game.World;
using StayClose.Game.Presentation;
using StayClose.Game.Save;
using System.Collections;

namespace StayClose.Game.Den
{
    [DisallowMultipleComponent]
    public class DenController : Interactable
    {
        // Reference to the BoxCollider that defines the sleep zone within the den.
        [SerializeField] private BoxCollider sleepZone;

        private PlayerStats playerStats;
        private GameClock clock;
        private DayProgression dayProgression;
        private SaveManager saveManager;
        private Collider playerBody;
        private PlayerController playerController;
        private ActorAnimation playerAnimation;
        private GameInput gameInput;
        private bool isSleeping;
        private bool clockWasRunning;

        private int lastSleepFrame = -1;

        private void Start()
        {
            if (sleepZone == null)
            {
                Debug.LogError("DenController: Assign the den's Sleep Zone collider.", this);

                enabled = false;
                return;
            }

            if (!sleepZone.isTrigger)
            {
                Debug.LogError("DenController: Enable Is Trigger on Sleep Zone.", this);

                enabled = false;
                return;
            }

            if (!SceneReferences.TryFindUnique<PlayerStats>(SceneReferences.PlayerTag, this, out playerStats) ||
                !SceneReferences.TryFindUnique<GameClock>(SceneReferences.SystemsTag, this, out clock) ||
                !SceneReferences.TryFindUnique<DayProgression>(SceneReferences.SystemsTag, this, out dayProgression) ||
                !SceneReferences.TryFindUnique<SaveManager>(SceneReferences.SystemsTag, this, out saveManager))
            {
                enabled = false;
                return;
            }

            // Assign the player tag to the player object in the scene.
            playerBody = playerStats.GetComponent<CapsuleCollider>();
            playerController = playerStats.GetComponent<PlayerController>();
            playerAnimation = playerStats.GetComponent<ActorAnimation>();
            gameInput = FindFirstObjectByType<GameInput>();

            if (playerBody == null || playerBody.isTrigger)
            {
                Debug.LogError("DenController: The object tagged 'Player' needs a " + "non-trigger CapsuleCollider on the same object.", this);

                enabled = false;
            }
        }

        public override bool CanInteract(PlayerInteraction player)
        {
            return isActiveAndEnabled &&
                player != null &&
                player.isActiveAndEnabled &&
                player.GetPlayerStats() == playerStats &&
                CanSleep();
        }

        public override string GetPrompt(PlayerInteraction player)
        {
            return CanInteract(player) ? "Press E to sleep" : string.Empty;
        }

        public override void Interact(PlayerInteraction player)
        {
            if (CanInteract(player))
                TrySleep();
        }

        public bool IsPlayerInside()
        {
            if (sleepZone == null || playerBody == null ||
                !sleepZone.enabled || !playerBody.enabled ||
                !sleepZone.gameObject.activeInHierarchy ||
                !playerBody.gameObject.activeInHierarchy)
                return false;

            Bounds bodyBounds = playerBody.bounds;

            Vector3 min = bodyBounds.min;
            Vector3 max = bodyBounds.max;

            // Check all 8 corners of the player's bounding box to see if they are inside the sleep zone.
            for (int x = 0; x < 2; x++)
                for (int y = 0; y < 2; y++)
                    for (int z = 0; z < 2; z++)
                    {
                        Vector3 corner = new Vector3(
                            x == 0 ? min.x : max.x,
                            y == 0 ? min.y : max.y,
                            z == 0 ? min.z : max.z);

                        Vector3 closestPoint = sleepZone.ClosestPoint(corner);

                        // Allow a small tolerance for floating-point inaccuracies when checking if the corner is inside the sleep zone.
                        if ((closestPoint - corner).sqrMagnitude > 0.000001f)
                            return false;
                    }

            return true;
        }

        public bool CanSleep()
        {
            return isActiveAndEnabled && !isSleeping && Time.timeScale > 0f &&
                (gameInput == null || gameInput.GameplayEnabled) &&
                (playerController == null || (!playerController.IsMovementLocked && !playerController.IsPouncing())) &&
                (playerAnimation == null || !playerAnimation.IsBusy) &&
                playerStats != null && playerStats.isActiveAndEnabled &&
                clock != null && clock.IsRunning() &&
                dayProgression != null && dayProgression.isActiveAndEnabled &&
                sleepZone != null && sleepZone.isTrigger &&
                lastSleepFrame != Time.frameCount &&
                IsPlayerInside() && dayProgression.CanEndDay();
        }

        public bool TrySleep()
        {
            if (!CanSleep())
                return false;

            lastSleepFrame = Time.frameCount;

            if (playerAnimation != null && playerAnimation.isActiveAndEnabled)
            {
                playerAnimation.Sleep();
                if (!playerAnimation.IsSleeping)
                    return false;

                isSleeping = true;
                clockWasRunning = clock.IsRunning();
                clock.SetRunning(false);
                StartCoroutine(SleepRoutine());
            }
            else
                CompleteSleep();

            return true;
        }

        private IEnumerator SleepRoutine()
        {
            // Najprv si liska lahne, potom posunieme cas a nechame ju vstat.
            yield return new WaitUntil(() => !playerAnimation.isActiveAndEnabled || playerAnimation.IsResting);
            if (playerAnimation.isActiveAndEnabled)
            {
                CompleteSleep();
                playerAnimation.WakeUp();
                yield return new WaitUntil(() => !playerAnimation.isActiveAndEnabled || !playerAnimation.IsBusy);
            }
            FinishSleep();
        }

        private void CompleteSleep()
        {
            clock.AdvanceToMorning();
            playerStats.ApplySleep();
            dayProgression.StartNextDay();
            // Ranny checkpoint vznika az po dokonceni vsetkych zmien spanku.
            saveManager.TryCreateCheckpoint();

            Debug.Log("Sleep completed. Health and daily energy have been restored.", this);

        }

        private void FinishSleep()
        {
            if (isSleeping && clock != null)
                clock.SetRunning(clockWasRunning);
            isSleeping = false;
        }

        private void OnDisable()
        {
            StopAllCoroutines();
            if (isSleeping && playerAnimation != null)
                playerAnimation.WakeUp();
            FinishSleep();
        }
    }
}
