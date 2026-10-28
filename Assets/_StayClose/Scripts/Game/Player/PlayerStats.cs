// spravuje zdravie a potreby hráča

using UnityEngine;
using System.Collections;
using StayClose.Game.Core;
using StayClose.Game.UI;
using StayClose.Game.World;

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
        [SerializeField] private float staminaRecoveryRate = 20f;
        [SerializeField] private float sprintRecoveryThreshold = 30f;
        [SerializeField, Min(0f)] private float energyUsePerGameHour = 8f;
        [SerializeField] private float satietyDrain = 0.3f;
        [SerializeField] private float hydrationDrain = 0.4f;

        private GameClock clock;
        private DayProgression dayProgression;
        private bool isDead = false;
        private bool isExhausted = false;
        private PlayerStatsSaveData checkpointState;

        private void Awake()
        {
            health = maxHealth;
            satiety = maxSatiety;
            hydration = maxHydration;
            stamina = absoluteMaxStamina;
            dailyEnergy = maximumDailyEnergy;
            checkpointState = CaptureState();
        }

        private void Start()
        {
            if (!SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out clock) ||
                !SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out dayProgression))
            {
                enabled = false;
            }
        }

        private void Update()
        {
            if (isDead) return;

            Tick(Time.deltaTime);
            UpdateDailyEnergy(clock.GetDeltaTime() / 3600f);

            if (Input.GetKeyDown(KeyCode.F))
            {
                // Temporarily creates fake food to test the ApplyFood method
                ApplyFood(ScriptableObject.CreateInstance<ItemData>());
                Debug.Log("Simulated eating! Satiety and Hydration increased.");
            }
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

            // Severe starvation/dehydration damages health
            if (satiety == 0 || hydration == 0)
            {
                TakeDamage(2f * elapsedTime);
            }
        }

        private void UpdateDailyEnergy(float gameHours)
        {
            // Hunger and thirst accelerate daily energy loss
            float energyDrainMultiplier = 1f;
            if (satiety <= 20f) energyDrainMultiplier += 1f;
            if (hydration <= 20f) energyDrainMultiplier += 1.5f;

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
                Debug.Log("Mother Fox has died. Awaiting GameController respawn.");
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

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;

            Rigidbody rb = GetComponent<Rigidbody>();
            if (SceneReferences.TryFindUnique(SceneReferences.DenTag, this, out Transform den))
            {
                if (rb != null)
                {
                    rb.isKinematic = true;
                    rb.position = den.position + den.forward * 2f;
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                    rb.isKinematic = false;
                }
                else transform.position = den.position + den.forward * 2f;
            }

            RestoreState(checkpointState);
            isDead = false;
            isExhausted = false;

            if (hud != null) yield return StartCoroutine(hud.FadeIn(2f));
        }

        public void ApplyFood(ItemData food)
        {
            satiety = Mathf.Min(maxSatiety, satiety + food.satietyRestore);
            hydration = Mathf.Min(maxHydration, hydration + food.hydrationRestore);
        }

        public void Drink(float amount)
        {
            hydration = Mathf.Min(maxHydration, hydration + amount);
        }

        public bool CanSpendStamina(float amount)
        {
            return !isExhausted && stamina >= amount;
        }

        public bool TrySpendStamina(float amount)
        {
            // Block sprinting/jumping/pouncing while exhausted
            if (!CanSpendStamina(amount))
                return false;

            stamina -= amount;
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
            dailyEnergy = maximumDailyEnergy;
        }

        public void RestoreAfterDeath()
        {
            isDead = false;
            health = maxHealth * 0.5f;
            stamina = absoluteMaxStamina;
            isExhausted = false;
        }

        public void SetDayEnergyLimit(float maximum) => maximumDailyEnergy = maximum;

        public bool IsAlive() => !isDead;
        public float GetHealth() => health;
        public float GetSatiety() => satiety;
        public float GetHydration() => hydration;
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
            return new PlayerStatsSaveData { h = health, s = satiety, hy = hydration, e = dailyEnergy };
        }

        public void RestoreState(PlayerStatsSaveData data)
        {
            health = data.h;
            satiety = data.s;
            hydration = data.hy;
            dailyEnergy = data.e;
        }
    }

    // --- TEMPORARY DATA ---
    public class ItemData : ScriptableObject
    {
        public float satietyRestore = 25f;
        public float hydrationRestore = 5f;
    }

    public struct PlayerStatsSaveData
    {
        public float h, s, hy, e;
    }
}
