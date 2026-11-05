using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Data;
using StayClose.Game.Den;
using StayClose.Game.Inventory;
using StayClose.Game.Interaction;
using StayClose.Game.Player;
using StayClose.Game.UI;

namespace StayClose.Game.Cub
{
    [DisallowMultipleComponent, RequireComponent(typeof(CubController))]
    public class CubCare : Interactable
    {
        [SerializeField, Min(0.1f)] private float careDistance = 2f;
        private CubController cub;
        private CubStats stats;
        private PlayerStats mother;
        private PlayerController movement;
        private PlayerInventory inventory;
        private InventoryPanel panel;
        private DenController den;
        private FoodDecay decay;
        private GameClock clock;
        private GameInput input;
        private int startedFrame;
        private int stoppedFrame = -1;
        private float messageUntil;
        private string message;
        public bool IsNursing { get; private set; }
        public string Message => Time.unscaledTime < messageUntil ? message : string.Empty;
        public bool NursingAvailable => cub != null && cub.CanNurse;
        public float NursingProgress => Mathf.Min(stats.GetSatiety() / stats.GetMaximumSatiety(),
            stats.GetHydration() / stats.GetMaximumHydration());

        private void Awake()
        {
            cub = GetComponent<CubController>();
            stats = GetComponent<CubStats>();
        }
        private void Start()
        {
            SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out mother);
            if (mother != null)
            {
                movement = mother.GetComponent<PlayerController>();
                inventory = mother.GetComponent<PlayerInventory>();
            }
            SceneReferences.TryFindUnique(SceneReferences.InventoryPanelTag, this, out panel, false);
            SceneReferences.TryFindUnique(SceneReferences.DenTag, this, out den, false);
            SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out decay, false);
            SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out clock);
            SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out input, false);
        }
        public bool IsInReach() => mother != null && Vector3.Distance(mother.transform.position, transform.position) <= careDistance;
        private bool CanCare() => isActiveAndEnabled && stats.IsAlive() && mother != null && mother.IsAlive()
            && IsInReach() && Time.timeScale > 0f && clock != null && clock.IsRunning();
        public override bool CanInteract(PlayerInteraction player) => player != null && player.GetPlayerStats() == mother
            && CanCare() && !IsNursing && Time.frameCount != stoppedFrame && inventory != null && inventory.CanUseItems();
        public override string GetPrompt(PlayerInteraction player) => cub.GetStage() == CubStage.Newborn
            ? "E - Kojiť mláďa" : "E - Starostlivosť o mláďa";
        public override void Interact(PlayerInteraction player)
        {
            if (!CanInteract(player)) return;
            if (cub.GetStage() == CubStage.Newborn) TryNurse();
            else if (panel != null) panel.OpenCare(this, den != null && den.CanAccessStorage() ? den : null);
        }
        private bool Reject(string reason)
        {
            message = reason;
            messageUntil = Time.unscaledTime + 3f;
            return false;
        }
        public bool TryNurse()
        {
            if (!CanCare() || IsNursing || movement == null || inventory == null || !inventory.CanUseItems()) return Reject("Starostlivosť teraz nie je dostupná.");
            if (!cub.CanNurse) return Reject("Toto mláďa už neprijíma mlieko.");
            if (stats.IsFull) return Reject("Mláďa je sýte aj napité.");
            var settings = cub.CurrentCare;
            if (mother.GetSatiety() <= 0f || mother.GetRest() <= 0f)
                return Reject("Matka nemá dosť sýtosti alebo odpočinku.");
            if (settings.satietyPerGameHour <= 0f || settings.hydrationPerGameHour <= 0f)
                return Reject("Rýchlosť kojenia musí byť kladná.");
            if (panel != null) panel.Close();
            IsNursing = true;
            startedFrame = Time.frameCount;
            movement.SetMovementLocked(true);
            return true;
        }
        private void LateUpdate()
        {
            if (!IsNursing) return;
            if (!isActiveAndEnabled || !stats.IsAlive() || mother == null || !mother.IsAlive() || !IsInReach() || !cub.CanNurse)
            { StopNursing(); return; }
            // Pauza nepouziva vstup ani cas. Pocitame iba aktualny delta krok hodin.
            if (Time.timeScale <= 0f || clock == null || !clock.IsRunning() || (input != null && !input.GameplayEnabled)) return;
            if (Time.frameCount == startedFrame) return;
            if (GameInput.WasInteractPressed() || GameInput.ReadMovement().sqrMagnitude > 0.01f)
            { StopNursing(); return; }
            if (mother.GetSatiety() <= 0f || mother.GetRest() <= 0f)
            { Reject("Matka nemá dosť sýtosti alebo odpočinku."); StopNursing(); return; }
            var settings = cub.CurrentCare;
            float hours = clock.GetDeltaTime() / 3600f;
            float food = Mathf.Min(stats.GetMaximumSatiety() - stats.GetSatiety(), Mathf.Max(0f, settings.satietyPerGameHour) * hours);
            float water = Mathf.Min(stats.GetMaximumHydration() - stats.GetHydration(), Mathf.Max(0f, settings.hydrationPerGameHour) * hours);
            // Platime iba skutocne doplnene potreby. Pri rovnakej rychlosti tvori kazda polovicu ceny:
            // ked je jedna plna, jej prirastok je 0 a matka plati iba 50 % za druhu.
            float points = food + water;
            float foodCost = points * Mathf.Max(0f, settings.motherSatietyPerPoint);
            float energyCost = points * Mathf.Max(0f, settings.motherEnergyPerPoint);
            if (!mother.TrySpendCareResources(foodCost, energyCost))
            { Reject("Matka nemá dosť sýtosti alebo odpočinku."); StopNursing(); return; }
            stats.ApplyNursing(food, water);
            // Jedna plna potreba kojenie neukonci, plne musia byt obe.
            if (stats.IsFull) StopNursing();
        }
        public void StopNursing()
        {
            if (!IsNursing) return;
            IsNursing = false;
            stoppedFrame = Time.frameCount;
            if (movement != null) movement.SetMovementLocked(false);
        }
        private void OnDisable() => StopNursing();
        public bool TryFeed(ItemContainer source, int slotIndex)
        {
            if (!CanCare() || IsNursing || inventory == null || !inventory.CanUseItems()) return Reject("Príď bližšie k mláďaťu.");
            if (cub.GetStage() == CubStage.Newborn) return Reject("Novorodenec prijíma iba mlieko.");
            bool mouth = source != null && source == inventory.GetContainer();
            bool storage = den != null && source != null && source == den.GetStorage() && den.CanAccessStorage();
            if (!mouth && !storage) return Reject("Zdroj potravy nie je dostupný.");
            if (decay == null) return Reject("Čerstvosť potravy nie je dostupná.");
            decay.UpdateFreshness();
            var item = source.GetOldestFood(slotIndex);
            if (item == null || item.IsSpoiled()) return Reject("Vyber platný kus potravy.");
            var food = item.GetDefinition();
            if (!((stats.GetFoodSatietyGain(food) > 0f && stats.GetSatiety() < stats.GetMaximumSatiety())
                || (food.HydrationRestore > 0f && stats.GetHydration() < stats.GetMaximumHydration())))
                return Reject("Táto potrava teraz nič nedoplní.");
            if (!source.TryRemove(item)) return Reject("Potrava už nie je dostupná.");
            stats.ApplyFood(food);
            return true;
        }
    }
}
