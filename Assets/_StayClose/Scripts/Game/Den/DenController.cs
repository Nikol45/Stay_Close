using UnityEngine;
using StayClose.Game.Interaction;
using StayClose.Game.Core;
using StayClose.Game.Player;
using StayClose.Game.World;
using StayClose.Game.Presentation;
using StayClose.Game.Save;
using System.Collections;
using StayClose.Game.Inventory;
using StayClose.Game.UI;
using StayClose.Game.Cub;

namespace StayClose.Game.Den
{
    [DisallowMultipleComponent]
    public class DenController : Interactable
    {
        private const float SleepGameHours = 10f;
        // Reference to the BoxCollider that defines the sleep zone within the den.
        [SerializeField] private BoxCollider sleepZone;
        [SerializeField, Min(0.1f)] private float sleepStatsDuration = 2.5f;
        private ItemContainer storage;
        private FoodDecay decay;
        private PlayerInventory inventory;
        private DenStorageInteractable storageAccess;
        private DenPanel denPanel;
        private DenUpgrades upgrades;
        private float appliedDecayRate = -1f;
        public DenUpgrades Upgrades => upgrades != null ? upgrades : (upgrades = GetComponent<DenUpgrades>());

        public ItemContainer GetStorage()
        {
            if (storage == null) storage = new ItemContainer(Upgrades != null ? Upgrades.Capacity : 4);
            return storage;
        }
        public void UpdateFreshness() { if (decay != null) decay.UpdateFreshness(); }
        public void SetStorageDecayRate(float rate)
        {
            if (decay == null || rate == appliedDecayRate) return;
            decay.SetContainerDecayRate(GetStorage(), rate);
            appliedDecayRate = rate;
        }
        public bool CanAccessStorage() => isActiveAndEnabled && !isSleeping && Time.timeScale > 0f
            && inventory != null && inventory.CanUseItems() && storageAccess != null && storageAccess.IsInReach(inventory);

        public bool CanSaveManually() => isActiveAndEnabled && !HasFailed && !isSleeping && inventory != null
            && playerStats != null && playerStats.IsAlive()
            && (playerController == null || (!playerController.IsMovementLocked && !playerController.IsPouncing()))
            && (playerAnimation == null || !playerAnimation.IsBusy)
            && (IsPlayerInside() || (storageAccess != null && storageAccess.IsInReach(inventory)));

        public void BindStorage(DenStorageInteractable access)
        {
            if (storageAccess != null && storageAccess != access)
                Debug.LogError("Brloh uz ma priradeny samostatny sklad.", this);
            else storageAccess = access;
        }

        public bool TryTransfer(PlayerInventory caller, bool toStorage, int slot, int quantity)
        {
            if (caller != inventory || !CanAccessStorage()) return false;
            UpdateFreshness();
            ItemContainer source = toStorage ? inventory.GetContainer() : GetStorage();
            ItemContainer target = toStorage ? GetStorage() : inventory.GetContainer();
            return source.TryTransferTo(target, slot, quantity);
        }
        public bool TryTransferAll(PlayerInventory caller, bool toStorage)
        {
            if (caller != inventory || !CanAccessStorage())
                return false;

            UpdateFreshness();
            ItemContainer source = toStorage ? inventory.GetContainer() : GetStorage();
            ItemContainer target = toStorage ? GetStorage() : inventory.GetContainer();
            var selection = new System.Collections.Generic.List<ItemInstance>();
            for (int slot = 0; slot < source.GetCapacity(); slot++)
            {
                foreach (ItemInstance item in source.GetSlot(slot))
                {
                    selection.Add(item);
                }
            }
            return source.TryTransferItemsTo(target, selection);
        }

        public Transform DropOrigin => storageAccess != null ? storageAccess.transform : transform;
        public bool TryEatFromStorage(int slot)
        {
            if (!CanAccessStorage()) return false;
            UpdateFreshness();
            var item = GetStorage().GetOldestFood(slot);
            if (item == null || !storage.TryRemove(item)) return false;
            playerStats.ApplyFood(item.GetDefinition());
            return true;
        }
        public bool TryMoveToSlot(PlayerInventory caller, bool fromStorage, bool toStorage,
            System.Collections.Generic.IReadOnlyList<ItemInstance> pieces, int index)
        {
            if (caller != inventory || !CanAccessStorage()) return false;
            UpdateFreshness();
            return (fromStorage ? GetStorage() : inventory.GetContainer()).TryTransferItemsToSlot(
                toStorage ? GetStorage() : inventory.GetContainer(), index, pieces);
        }
        private void OnDestroy() { if (decay != null) decay.UnregisterContainer(storage); }

        private PlayerStats playerStats;
        private CubStats cubStats;
        private GameClock clock;
        private DayProgression dayProgression;
        private SaveManager saveManager;
        private Collider playerBody;
        private PlayerController playerController;
        private ActorAnimation playerAnimation;
        private GameInput gameInput;
        private GameController gameController;
        private bool isSleeping;
        private bool clockWasRunning;
        public bool IsSleeping => isSleeping;
        private bool HasFailed => gameController != null && gameController.HasFailed;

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
            SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out gameInput, false);
            SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out gameController, false);
            SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out decay, false);
            SceneReferences.TryFindUnique(SceneReferences.CubTag, this, out cubStats, false);
            inventory = playerStats.GetComponent<PlayerInventory>();
            denPanel = GetComponent<DenPanel>();
            SetStorageDecayRate(Upgrades != null ? Upgrades.DecayRate : 1f);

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
                CanOpenMenu();
        }

        public override string GetPrompt(PlayerInteraction player)
        {
            return CanInteract(player) ? "E - Otvoriť brloh" : string.Empty;
        }

        public override void Interact(PlayerInteraction player)
        {
            if (!CanInteract(player)) return;
            if (denPanel != null) denPanel.Open();
        }

        public bool CanOpenMenu() => isActiveAndEnabled && !isSleeping && Time.timeScale > 0f
            && inventory != null && inventory.CanUseItems() && IsPlayerInside();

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

        public bool CanSleep(bool fromMenu = false)
        {
            return isActiveAndEnabled && !HasFailed && !isSleeping && Time.timeScale > 0f &&
                (gameInput == null || gameInput.GameplayEnabled || (fromMenu && denPanel != null && denPanel.IsOpen())) &&
                (playerController == null || (!playerController.IsMovementLocked && !playerController.IsPouncing())) &&
                (playerAnimation == null || !playerAnimation.IsBusy) &&
                playerStats != null && playerStats.isActiveAndEnabled && playerStats.IsAlive() &&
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

            }

            isSleeping = true;
            clockWasRunning = clock.IsRunning();
            clock.SetRunning(false);
            if (playerController != null) playerController.SetMovementLocked(true);
            StartCoroutine(SleepRoutine());

            return true;
        }

        private IEnumerator SleepRoutine()
        {
            if (playerAnimation != null && playerAnimation.isActiveAndEnabled)
                yield return new WaitUntil(() => !CanContinueSleep() || playerAnimation == null || !playerAnimation.isActiveAndEnabled || playerAnimation.IsResting);

            float progress = 0f;
            float restRestore = Mathf.Max(0f, playerStats.GetMaximumRest() - playerStats.GetRest());
            while (progress < 1f)
            {
                if (!CanContinueSleep()) { CancelSleep(!HasFailed); yield break; }
                float next = Mathf.Min(1f, progress + Time.deltaTime / Mathf.Max(0.1f, sleepStatsDuration));
                float portion = next - progress;
                playerStats.ApplySleep(portion, restRestore);
                if (cubStats != null) cubStats.ApplySleep(portion);
                if (!CanContinueSleep()) { CancelSleep(!HasFailed); yield break; }
                progress = next;
                if (progress < 1f) yield return null;
            }

            if (!CanContinueSleep()) { CancelSleep(!HasFailed); yield break; }
            CompleteSleep();
            if (playerAnimation != null && playerAnimation.isActiveAndEnabled)
            {
                playerAnimation.WakeUp();
                yield return new WaitUntil(() => !CanContinueSleep() || playerAnimation == null || !playerAnimation.isActiveAndEnabled || !playerAnimation.IsBusy);
            }
            FinishSleep();
        }

        private void CompleteSleep()
        {
            if (!CanContinueSleep()) return;
            clock.AdvanceHours(SleepGameHours);
            UpdateFreshness();
            dayProgression.StartNextDay();
            // Checkpoint vznika az po dokonceni vsetkych zmien spanku.
            saveManager.TryCreateCheckpoint();
        }

        private bool CanContinueSleep() => isSleeping && !HasFailed && playerStats != null && playerStats.IsAlive()
            && (cubStats == null || cubStats.IsAlive());

        private void FinishSleep(bool restoreClock = true)
        {
            if (isSleeping && restoreClock && !HasFailed && clock != null)
                clock.SetRunning(clockWasRunning);
            if (isSleeping && playerController != null)
                playerController.SetMovementLocked(false);
            isSleeping = false;
        }

        public void CancelSleep(bool restoreClock = true)
        {
            if (!isSleeping) return;
            StopAllCoroutines();
            if (playerAnimation != null) playerAnimation.CancelAction();
            FinishSleep(restoreClock);
        }

        private void OnDisable() => CancelSleep();
    }
}
