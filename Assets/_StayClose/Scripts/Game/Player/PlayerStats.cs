// spravuje zdravie a potreby hráča

using UnityEngine;
using System.Collections;
using StayClose.Game.Core;
using StayClose.Game.Save;
using StayClose.Game.UI;
using StayClose.Game.World;
using StayClose.Game.Data;
using StayClose.Game.Inventory;

namespace StayClose.Game.Player
{
    [DisallowMultipleComponent]
    public class PlayerStats : MonoBehaviour
    {
        [Header("Current Stats")]
        [SerializeField] private float health = 100f;
        [SerializeField] private float satiety = 100f;
        [SerializeField] private float hydration = 100f;
        [SerializeField] private float stamina = 100f;
        [SerializeField] private float dailyEnergy = 100f;

        [Header("Stat Limits")]
        [SerializeField] private float maxHealth = 100f;
        [SerializeField] private float maxSatiety = 100f;
        [SerializeField] private float maxHydration = 100f;
        [SerializeField, Min(1f)] private float maximumDailyEnergy = 100f;
        private float absoluteMaxStamina = 100f;

        [Header("Drain Rates & Thresholds")]
        [SerializeField] private float staminaRecoveryRate = 15f;
        [SerializeField] private float sprintRecoveryThreshold = 30f;
        [SerializeField, Min(0f)] private float energyUsePerGameHour = 8f;
        [SerializeField] private float satietyDrain = 0.26666668f;
        [SerializeField] private float hydrationDrain = 0.4f;
        [Tooltip("Pod touto hodnotou je potreba povazovana za nizku.")]
        [SerializeField, Min(0f)] private float lowStatThreshold = 20f;
        [Tooltip("Kolkokrat rychlejsie ubuda denna energia pri nulovej sytosti.")]
        [SerializeField, Min(1f)] private float starvingEnergyMultiplier = 2f;
        [Tooltip("Kolkokrat rychlejsie ubuda denna energia pri nulovej hydratacii.")]
        [SerializeField, Min(1f)] private float dehydratedEnergyMultiplier = 2.5f;

        [Header("Sleep")]
        [SerializeField, Min(0f)] private float sleepHealthRestore = 30f;
        [SerializeField, Min(0f)] private float sleepSatietyCost = 25f;
        [SerializeField, Min(0f)] private float sleepHydrationCost = 25f;

        [Header("Death")]
        [Tooltip("Nizke statistiky po restarte doplni aspon na tuto hodnotu.")]
        [SerializeField, Min(0f)] private float deathRecoveryValue = 50f;

        private GameClock clock;
        private DayProgression dayProgression;
        private SaveManager saveManager;
        private PlayerInventory inventory;
        private bool isDead = false;
        private bool isExhausted = false;
        private CursorLockMode cursorLockBeforeDeath;
        private bool cursorVisibleBeforeDeath;

        private void Awake()
        {
            inventory = GetComponent<PlayerInventory>();
            health = maxHealth;
            satiety = maxSatiety;
            hydration = maxHydration;
            stamina = absoluteMaxStamina;
            dailyEnergy = maximumDailyEnergy;
        }

        private void Start()
        {
            if (!SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out clock) ||
                !SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out dayProgression) ||
                !SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out saveManager))
            {
                enabled = false;
            }
        }

        private void Update()
        {
            if (isDead) return;

            Tick(Time.deltaTime);
            UpdateDailyEnergy(clock.GetDeltaTime() / 3600f);

        }

        public void Tick(float elapsedTime)
        {
            UpdateNeeds(elapsedTime);
            UpdateStamina(elapsedTime);
            CheckDeath();
        }

        private void UpdateNeeds(float elapsedTime)
        {
            // Standard drain
            satiety = Mathf.Max(0, satiety - satietyDrain * elapsedTime);
            hydration = Mathf.Max(0, hydration - hydrationDrain * elapsedTime);

            // One empty need causes 20% damage, both empty needs cause full damage.
            if (satiety == 0 || hydration == 0)
            {
                float damageMultiplier = satiety == 0 && hydration == 0 ? 1f : 0.2f;
                TakeDamage(2f * damageMultiplier * elapsedTime);
            }
        }

        private void UpdateDailyEnergy(float gameHours)
        {
            // Hunger and thirst accelerate daily energy loss, empty needs even more
            float energyDrainMultiplier = 1f;
            if (satiety <= lowStatThreshold) energyDrainMultiplier += 1f;
            if (hydration <= lowStatThreshold) energyDrainMultiplier += 1.5f;
            if (satiety <= 0f) energyDrainMultiplier *= starvingEnergyMultiplier;
            if (hydration <= 0f) energyDrainMultiplier *= dehydratedEnergyMultiplier;

            SpendDailyEnergy(energyUsePerGameHour * energyDrainMultiplier * gameHours);
        }

        private void UpdateStamina(float elapsedTime)
        {
            float currentMaxStamina = GetMaximumStamina();

            if (stamina < currentMaxStamina)
            {
                stamina = Mathf.Min(currentMaxStamina, stamina + staminaRecoveryRate * elapsedTime);
            }
            else if (stamina > currentMaxStamina)
            {
                stamina = currentMaxStamina;
            }

            // Remove exhaustion lock once threshold is met
            float requiredToRecover = Mathf.Min(sprintRecoveryThreshold, currentMaxStamina);
            if (isExhausted && stamina >= requiredToRecover)
                isExhausted = false;
        }

        private void CheckDeath()
        {
            if (health <= 0 && !isDead)
            {
                isDead = true;
                health = 0;
                StartCoroutine(DeathSequence());
            }
        }

        private IEnumerator DeathSequence()
        {
            // Stop all physics movement instantly
            Rigidbody rb = GetComponent<Rigidbody>();
            if (rb != null) rb.linearVelocity = Vector3.zero;

            // Fade to black over 2 seconds
            GameHUD hud = FindFirstObjectByType<GameHUD>();
            if (hud != null) yield return StartCoroutine(hud.FadeOut(2f));
            else yield return new WaitForSeconds(2f);

            // Kurzor si zapamatame, aby sa po restarte vratil do povodneho stavu.
            cursorLockBeforeDeath = Cursor.lockState;
            cursorVisibleBeforeDeath = Cursor.visible;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (hud != null) hud.ShowDeathMenu(dayProgression.GetCurrentDay(), this);
        }

        public void TriggerRespawn()
        {
            StartCoroutine(RespawnSequence());
        }

        private IEnumerator RespawnSequence()
        {
            GameHUD hud = FindFirstObjectByType<GameHUD>();
            if (hud != null) hud.HideDeathMenu();

            Cursor.lockState = cursorLockBeforeDeath;
            Cursor.visible = cursorVisibleBeforeDeath;

            // checkpoint vrati liska do brloha so stavom zo zaciatku dna
            saveManager.TryRestoreLatestCheckpoint();
            RestoreAfterDeath();

            if (hud != null) yield return StartCoroutine(hud.FadeIn(2f));
        }

        public void ApplyFood(ItemData food)
        {
            if (food == null || !food.IsEdible || !IsAlive()) return;
            satiety = Mathf.Min(maxSatiety, satiety + food.SatietyRestore);
            hydration = Mathf.Min(maxHydration, hydration + food.HydrationRestore);
            stamina = Mathf.Min(GetMaximumStamina(), stamina + food.StaminaRestore);
            if (stamina >= Mathf.Min(sprintRecoveryThreshold, GetMaximumStamina())) isExhausted = false;
        }

        public void Drink(float amount)
        {
            hydration = Mathf.Min(maxHydration, hydration + amount);
        }

        public bool CanSpendStamina(float amount)
        {
            return !isExhausted && stamina >= GetStaminaCost(amount);
        }

        private float GetStaminaCost(float amount) => Mathf.Max(0f, amount) *
            (inventory != null ? inventory.GetStaminaCostMultiplier() : 1f);

        public bool TrySpendStamina(float amount)
        {
            // Block sprinting/jumping/pouncing while exhausted
            if (!CanSpendStamina(amount))
                return false;

            stamina -= GetStaminaCost(amount);
            if (stamina <= 0.5f)
            {
                stamina = 0f;
                isExhausted = true;
            }
            return true;
        }

        public bool TrySpendCareResources(float satietyCost, float energyCost)
        {
            if (satiety >= satietyCost && dailyEnergy >= energyCost)
            {
                satiety -= satietyCost;
                dailyEnergy -= energyCost;
                return true;
            }
            return false;
        }

        public void SpendDailyEnergy(float amount)
        {
            dailyEnergy = Mathf.Clamp(dailyEnergy - Mathf.Max(0f, amount), 0f, maximumDailyEnergy);
        }

        public void TakeDamage(float amount)
        {
            health = Mathf.Max(0, health - amount);
        }

        public void RecoverWhileResting(float elapsedTime, float multiplier)
        {
            health = Mathf.Min(maxHealth, health + (5f * multiplier * elapsedTime));
        }

        public void ApplySleep()
        {
            // Spanok lieci iba ciastocne a cez noc liska vyhladne a vysmadne.
            health = Mathf.Min(maxHealth, health + sleepHealthRestore);
            satiety = Mathf.Max(0f, satiety - sleepSatietyCost);
            hydration = Mathf.Max(0f, hydration - sleepHydrationCost);
            dailyEnergy = maximumDailyEnergy;
        }

        public void RestoreAfterDeath()
        {
            isDead = false;
            isExhausted = false;
            health = RaiseIfLow(health, maxHealth);
            satiety = RaiseIfLow(satiety, maxSatiety);
            hydration = RaiseIfLow(hydration, maxHydration);
            stamina = RaiseIfLow(stamina, absoluteMaxStamina);
            dailyEnergy = RaiseIfLow(dailyEnergy, maximumDailyEnergy);
        }

        private float RaiseIfLow(float value, float maximum)
        {
            return value < lowStatThreshold ? Mathf.Min(maximum, deathRecoveryValue) : value;
        }

        public void SetDayEnergyLimit(float maximum) => maximumDailyEnergy = maximum;

        public bool IsAlive() => !isDead;
        public float GetHealth() => health;
        public float GetMaximumHealth() => maxHealth;
        public float GetSatiety() => satiety;
        public float GetMaximumSatiety() => maxSatiety;
        public float GetHydration() => hydration;
        public float GetMaximumHydration() => maxHydration;
        public float GetStamina() => stamina;
        public float GetDailyEnergy() => dailyEnergy;
        public float GetMaximumDailyEnergy() => maximumDailyEnergy;

        public float GetMaximumStamina()
        {
            // Caps max stamina to a minimum of 20%, scaling up to 100% based on daily energy
            float energyPercentage = dailyEnergy / maximumDailyEnergy;
            float capMultiplier = Mathf.Max(0.2f, energyPercentage);
            return absoluteMaxStamina * capMultiplier;
        }

        public float GetMovementMultiplier()
        {
            return dailyEnergy <= 0 ? 0.6f : 1f;
        }

        public PlayerStatsSaveData CaptureState()
        {
            return new PlayerStatsSaveData
            {
                health = health,
                satiety = satiety,
                hydration = hydration,
                stamina = stamina,
                dailyEnergy = dailyEnergy
            };
        }

        public void RestoreState(PlayerStatsSaveData data)
        {
            health = Mathf.Clamp(data.health, 0f, maxHealth);
            satiety = Mathf.Clamp(data.satiety, 0f, maxSatiety);
            hydration = Mathf.Clamp(data.hydration, 0f, maxHydration);
            stamina = Mathf.Clamp(data.stamina, 0f, absoluteMaxStamina);
            dailyEnergy = Mathf.Clamp(data.dailyEnergy, 0f, maximumDailyEnergy);
            isDead = false;
            isExhausted = false;
        }
    }

}
