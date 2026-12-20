using System;
using UnityEngine;
using System.Collections;
using StayClose.Game.Core;
using StayClose.Game.Hunter;
using StayClose.Game.Save;
using StayClose.Game.Story;
using StayClose.Game.UI;
using StayClose.Game.World;
using StayClose.Game.Data;
using StayClose.Game.Inventory;
using StayClose.Game.Presentation;

namespace StayClose.Game.Player
{
    [DisallowMultipleComponent]
    public class PlayerStats : MonoBehaviour
    {
        [Header("Current Stats")]
        [SerializeField, HideInInspector] private float health = 100f;
        [SerializeField, HideInInspector] private float satiety = 100f;
        [SerializeField, HideInInspector] private float hydration = 100f;
        [SerializeField, HideInInspector] private float stamina = 100f;
        // Keep this field name so existing prefabs and saves still load it.
        [SerializeField, HideInInspector, InspectorName("Rest")] private float dailyEnergy = 100f;

        [Header("Stat Limits")]
        [SerializeField] private float maxHealth = 100f;
        [SerializeField] private float maxSatiety = 100f;
        [SerializeField] private float maxHydration = 100f;
        [SerializeField, Min(1f), InspectorName("Maximum Rest")] private float maximumDailyEnergy = 100f;
        private float absoluteMaxStamina = 100f;

        [Header("Drain Rates & Thresholds")]
        [SerializeField, Min(0f)] private float staminaRecoveryRate = 27f;
        [SerializeField, HideInInspector] private float sprintRecoveryThreshold = 30f;
        [SerializeField, HideInInspector, Min(0.1f)] private float staminaLimitFallPerSecond = 30f;
        [Header("Exhaustion and Rest")]
        [SerializeField, HideInInspector, Range(0f, 1f)] private float tiredThreshold = 0.4f;
        [Tooltip("Dolna hranica plynuleho poklesu maxima staminy, pod nou sa postih uz nezvacsuje.")]
        [SerializeField, HideInInspector, Range(0f, 1f)] private float fullStaminaPenaltyThreshold = 0.26f;
        [SerializeField, HideInInspector, Range(0f, 1f)] private float exhaustedThreshold = 0.25f;
        [SerializeField, HideInInspector, Range(0f, 1f)] private float tiredMaximumStaminaMultiplier = 0.8f;
        [SerializeField, HideInInspector, Min(0f)] private float tiredStaminaRecoveryRate = 9f;
        [SerializeField, HideInInspector, Min(0f)] private float exhaustedStaminaRecoveryRate = 4.5f;
        [SerializeField, HideInInspector, Range(0.01f, 1f)] private float minimumMaximumStaminaMultiplier = 0.2f;
        [SerializeField, HideInInspector, Min(0f)] private float restCostPerStaminaPoint = 0.02f;
        [Tooltip("Zaklad pre matku aj mlada, v bodoch za hernu hodinu.")]
        [SerializeField, Min(0f)] private float satietyDrainPerGameHour = 2f;
        [SerializeField, Min(0f)] private float hydrationDrainPerGameHour = 5.625f;
        [SerializeField, HideInInspector, Min(0f)] private float healthDamagePerGameHour = 50f;

        [Header("Health Recovery")]
        [SerializeField, HideInInspector, Range(0f, 1f)] private float healthRecoveryThreshold = 0.8f;
        [SerializeField, HideInInspector, Min(0f)] private float healthRecoveryPerSecond = 0.2f;

        [Header("Sleep")]
        [SerializeField, Min(0f)] private float sleepHealthRestore = 30f;
        [SerializeField, Min(0f)] private float sleepSatietyCost = 12.5f;
        [SerializeField, Min(0f)] private float sleepHydrationCost = 15f;

        [Header("Death")]
        [Tooltip("Pod touto vyskou matka vypadla zo sveta a zomrie.")]
        [SerializeField, HideInInspector] private float fallOutHeight = -30f;
        [Tooltip("Sekundy animacie smrti, kym obrazovka zacne tmavnut.")]
        [SerializeField, HideInInspector, Min(0f)] private float deathAnimationDelay = 1.2f;

        private GameClock clock;
        private WeekProgression weekProgression;
        private SaveManager saveManager;
        private GameController gameController;
        private PlayerInventory inventory;
        private PlayerController movement;
        private int staminaSpentFrame = -1;
        private float staminaCapacityMultiplier = 1f;
        private float staminaRecoveryMultiplier = 1f;
        private bool isDead = false;
        // a fall into the ravine or out of the world has no death animation, other deaths play it before the fade
        private bool skipDeathAnimation;
        private bool isExhausted = false;
        private bool sequenceNeedsFrozen;
        public bool NeedsFrozen => sequenceNeedsFrozen || IsStormNight;
        internal bool IsStormNight => storm != null && storm.IsStormNight;

        internal bool DebugNeedsFrozen { get; set; }

        internal void DebugSetNeeds(string need, float value)
        {
            if (!IsAlive()) return;
            var state = CaptureState();
            if (need == null || need == "health") state.health = need == null ? GetMaximumHealth() : value;
            if (need == null || need == "hunger") state.satiety = need == null ? GetMaximumSatiety() : value;
            if (need == null || need == "thirst") state.hydration = need == null ? GetMaximumHydration() : value;
            if (need == null || need == "rest") state.dailyEnergy = need == null ? GetMaximumRest() : value;
            if (need == null || need == "stamina") state.stamina = need == null ? GetMaximumStamina() : value;
            RestoreState(state);
            CheckDeath();
        }

        public void SetSequenceNeedsFrozen(bool frozen, bool refill = true)
        {
            if (frozen && !sequenceNeedsFrozen && refill) RefillStats();
            sequenceNeedsFrozen = frozen;
        }

        internal void RefillStats()
        {
            health = maxHealth;
            satiety = maxSatiety;
            hydration = maxHydration;
            dailyEnergy = maximumDailyEnergy;
            stamina = GetMaximumStamina();
            isExhausted = false;
        }

        internal void ApplyRavineInjury(bool lethalEnding = false)
        {
            health = Mathf.Max(1f, lethalEnding ? maxHealth * 0.015f : health - maxHealth * 0.35f);
        }
        private CursorLockMode cursorLockBeforeDeath;
        private bool cursorVisibleBeforeDeath;
        private bool respawning;
        private float timeScaleBeforeDeath;

        private StormJourney storm;

        public event Action Drank;
        // amount of health lost in one hit, also tiny ticks from empty needs
        public event Action<float> Damaged;
        // short warnings above the inventory, such as too little stamina
        public event Action<string> WarningShown;
        private float nextStaminaWarning;

        internal void Warn(string text) => WarningShown?.Invoke(text);

        internal void WarnLowStamina()
        {
            if (Time.unscaledTime < nextStaminaWarning) return;
            nextStaminaWarning = Time.unscaledTime + 2f;
            Warn("Máš málo staminy.");
        }

        private void Awake()
        {
            inventory = GetComponent<PlayerInventory>();
            movement = GetComponent<PlayerController>();
            health = maxHealth;
            satiety = maxSatiety;
            hydration = maxHydration;
            stamina = StaminaCapacity;
            dailyEnergy = maximumDailyEnergy;
        }

        // base stamina capacity before applying the rest limit
        private float StaminaCapacity => absoluteMaxStamina * staminaCapacityMultiplier;
        internal bool AreNeedsPaused => HunterLoot.IsTheftUnderway || (storm != null && storm.IsUnderway);
        private bool IsCreativeMode => movement != null && movement.IsCreativeMode;

        private void Start()
        {
            storm = FindFirstObjectByType<StormJourney>();
            SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out gameController, false);
            if (!SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out clock) ||
                !SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out weekProgression) ||
                !SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out saveManager))
            {
                enabled = false;
            }
        }

        private void Update()
        {
            if (isDead || IsCreativeMode) return;

            if (transform.position.y < fallOutHeight)
            {
                health = 0f;
                skipDeathAnimation = true;
            }

            Tick(clock.GetDeltaTime());
        }

        private void LateUpdate()
        {
            if (DebugNeedsFrozen) return;
            if (NeedsFrozen) return;
            if (!IsAlive() || Time.timeScale <= 0f) return;
            float staminaLimit = GetMaximumStamina();
            if (!IsCreativeMode && stamina > staminaLimit)
                stamina = Mathf.MoveTowards(stamina, staminaLimit, Mathf.Max(0.1f, staminaLimitFallPerSecond) * Time.deltaTime);
            if (clock == null || !clock.IsRunning()) return;
            // check after physics and input so this frame's action costs are known
            UpdateStamina(Time.deltaTime);
            RecoverWithFullNeeds(Time.deltaTime);
        }

        // Needs use the game clock, while stamina and normal healing use the time spent playing.
        public void Tick(float elapsedGameSeconds)
        {
            if (DebugNeedsFrozen) { CheckDeath(); return; }
            if (NeedsFrozen) { CheckDeath(); return; }
            if (isDead || IsCreativeMode) return;
            float gameHours = Mathf.Max(0f, elapsedGameSeconds) / 3600f;
            if (gameHours > 0f && !AreNeedsPaused)
            {
                UpdateNeeds(gameHours);
            }
            CheckDeath();
        }

        private void UpdateNeeds(float gameHours)
        {
            satiety = Mathf.Max(0, satiety - GetSatietyDrainPerGameHour() * gameHours);
            hydration = Mathf.Max(0, hydration - GetHydrationDrainPerGameHour() * gameHours);

            // one empty need causes 20% damage and two empty needs cause full damage
            float damageMultiplier = NeedRules.EmptyNeedsDamage(satiety, hydration);
            if (damageMultiplier > 0f)
                TakeDamage(Mathf.Max(0f, healthDamagePerGameHour) * damageMultiplier * gameHours);
        }

        private void RecoverWithFullNeeds(float elapsedSeconds)
        {
            if (health <= 0f || health >= maxHealth) return;
            float threshold = Mathf.Clamp01(healthRecoveryThreshold);
            // all three needs must be strictly above the threshold, excluding stamina
            if (satiety > maxSatiety * threshold && hydration > maxHydration * threshold
                && dailyEnergy > maximumDailyEnergy * threshold)
                health = Mathf.Min(maxHealth, health + Mathf.Max(0f, healthRecoveryPerSecond) * elapsedSeconds);
        }

        public float GetLowestNeedPercentage()
        {
            return Mathf.Clamp01(Mathf.Min(satiety / Mathf.Max(1f, maxSatiety),
                hydration / Mathf.Max(1f, maxHydration), dailyEnergy / Mathf.Max(1f, maximumDailyEnergy)));
        }

        public float GetStaminaRecoveryRate()
        {
            float lowestNeed = GetLowestNeedPercentage();
            // Recovery drops from 9 to 4.5 points per second between 25 percent and zero.
            if (lowestNeed <= exhaustedThreshold)
                return Mathf.Lerp(exhaustedStaminaRecoveryRate, tiredStaminaRecoveryRate,
                    Mathf.InverseLerp(0f, exhaustedThreshold, lowestNeed));

            // use the same 40-26% transition as capacity and hold recovery at 9 points per second between 26% and 25%
            return Mathf.Lerp(staminaRecoveryRate, tiredStaminaRecoveryRate,
                Mathf.InverseLerp(tiredThreshold, fullStaminaPenaltyThreshold, lowestNeed));
        }

        private void UpdateStamina(float elapsedTime)
        {
            float currentMaxStamina = GetMaximumStamina();

            if (stamina < currentMaxStamina && staminaSpentFrame != Time.frameCount
                && (movement == null || (movement.IsGrounded && !movement.IsSprinting() && !movement.IsPouncing())))
            {
                stamina = Mathf.Min(currentMaxStamina, stamina + Mathf.Max(0f, GetStaminaRecoveryRate()) * staminaRecoveryMultiplier * elapsedTime);
            }

            // remove exhaustion lock once threshold is met
            float requiredToRecover = Mathf.Min(sprintRecoveryThreshold, currentMaxStamina);
            if (isExhausted && stamina >= requiredToRecover)
                isExhausted = false;
        }

        private void CheckDeath()
        {
            if (gameController != null && gameController.HasFailed) return;
            if (health <= 0 && !isDead)
            {
                isDead = true;
                health = 0;
                StartCoroutine(DeathSequence());
            }
        }

        private IEnumerator DeathSequence()
        {
            // stop all physics movement instantly
            Rigidbody rb = GetComponent<Rigidbody>();
            if (rb != null) rb.linearVelocity = Vector3.zero;

            // after a deadly shot the fox first falls, the screen fades while she lies down
            ActorAnimation actor = !skipDeathAnimation ? GetComponent<ActorAnimation>() : null;
            skipDeathAnimation = false;
            if (actor != null && actor.PlayDeath())
                yield return new WaitForSeconds(deathAnimationDelay);

            GameHUD hud = FindFirstObjectByType<GameHUD>(FindObjectsInactive.Include);
            if (hud != null) yield return StartCoroutine(hud.FadeOut(2f));
            else yield return new WaitForSeconds(2f);

            // save the cursor state so it can be restored after retrying
            cursorLockBeforeDeath = Cursor.lockState;
            cursorVisibleBeforeDeath = Cursor.visible;
            DeathScreen deathScreen = gameController != null ? gameController.DeathScreen : null;
            if (deathScreen == null) yield break;

            timeScaleBeforeDeath = Time.timeScale > 0f ? Time.timeScale : 1f;
            Time.timeScale = 0f;
            SaveEntry checkpoint = saveManager != null ? saveManager.GetCheckpointEntry() : null;
            // only the morning checkpoint in the den asks, the later ones (cabin, theft, ravine) load right away
            if (checkpoint != null && checkpoint.Kind != SaveKind.Morning)
            {
                TriggerRespawn();
                yield break;
            }

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            deathScreen.ShowDeathMenu(checkpoint, this);
        }

        internal void DieInRavine()
        {
            health = 0f;
            skipDeathAnimation = true;
            CheckDeath();
        }

        public void TriggerRespawn()
        {
            if (respawning || !isDead || (gameController != null && gameController.HasFailed)) return;
            respawning = true;
            StartCoroutine(RespawnSequence());
        }

        // cub death takes priority over an ongoing mother death screen
        public void CancelDeathPresentation()
        {
            StopAllCoroutines();
            respawning = false;
        }

        private IEnumerator RespawnSequence()
        {
            GameHUD hud = FindFirstObjectByType<GameHUD>(FindObjectsInactive.Include);
            DeathScreen deathScreen = gameController != null ? gameController.DeathScreen : null;
            bool restored = false;
            try { restored = saveManager != null && saveManager.TryRestoreLatestCheckpoint(); }
            catch (Exception exception) { Debug.LogError("Checkpoint sa nepodarilo obnoviť: " + exception.Message, this); }
            if (!restored)
            {
                if (deathScreen != null) deathScreen.ShowDeathMenu(saveManager != null ? saveManager.GetCheckpointEntry() : null, this,
                    "Uloženie sa nepodarilo načítať.");
                respawning = false;
                yield break;
            }

            if (deathScreen != null) deathScreen.Hide();
            Cursor.lockState = cursorLockBeforeDeath;
            Cursor.visible = cursorVisibleBeforeDeath;

            if (hud != null) yield return StartCoroutine(hud.FadeIn(2f, true));
            Time.timeScale = timeScaleBeforeDeath;
            gameController?.RefreshInputState();
            respawning = false;
        }

        public void ApplyFood(ItemData food)
        {
            if (NeedsFrozen) return;
            if (food == null || !food.IsEdible || !IsAlive()) return;
            satiety = Mathf.Min(maxSatiety, satiety + food.SatietyRestore);
            hydration = Mathf.Min(maxHydration, hydration + food.HydrationRestore);
            // food must preserve excess stamina that is already decaying toward the new limit
            stamina = Mathf.Min(Mathf.Max(stamina, GetMaximumStamina()), stamina + food.StaminaRestore);
            if (stamina >= Mathf.Min(sprintRecoveryThreshold, GetMaximumStamina())) isExhausted = false;
        }

        public void Drink(float amount)
        {
            if (NeedsFrozen) return;
            hydration = Mathf.Min(maxHydration, hydration + amount);
            Drank?.Invoke();
        }

        public bool CanSpendStamina(float amount) => CanUseStamina() && (IsCreativeMode || HasStamina(GetStaminaCost(amount)));

        private bool HasStamina(float cost) => !isExhausted && Mathf.Min(stamina, GetMaximumStamina()) >= cost;

        private bool CanUseStamina() => IsAlive() && Time.timeScale > 0f && clock != null && clock.IsRunning();

        // any positive stamina is enough to charge a pounce during exhaustion
        public bool CanChargePounce() => CanUseStamina() && (IsCreativeMode || Mathf.Min(stamina, GetMaximumStamina()) > 0f);

        private float GetStaminaCost(float amount) => Mathf.Max(0f, amount) *
            (inventory != null ? inventory.GetStaminaCostMultiplier() : 1f);

        public bool TrySpendStamina(float amount)
        {
            // sprinting and regular jumps respect the exhaustion lock
            if (!CanUseStamina()) return false;
            float cost = GetStaminaCost(amount);
            if (!IsCreativeMode && !HasStamina(cost))
            {
                WarnLowStamina();
                return false;
            }

            SpendStamina(cost);
            return true;
        }

        // charge only after accepting the pounce, since the charged amount already includes the actual cost
        public void SpendPounceStamina(float chargedStamina)
        {
            if (!IsAlive()) return;
            SpendStamina(chargedStamina);
        }

        private void SpendStamina(float amount)
        {
            if (IsCreativeMode || NeedsFrozen) return;
            float available = Mathf.Max(0f, Mathf.Min(stamina, GetMaximumStamina()));
            // spend only the remaining stamina if it changed during charging
            float cost = Mathf.Clamp(amount, 0f, available);
            stamina = available - cost;
            if (cost > 0f)
            {
                staminaSpentFrame = Time.frameCount;
                SpendDailyEnergy(cost * Mathf.Max(0f, restCostPerStaminaPoint));
            }
            if (stamina <= 0.5f)
                isExhausted = true;
        }

        public bool TrySpendCareResources(float satietyCost, float energyCost)
        {
            if (NeedsFrozen) return false;
            if (!IsAlive() || satietyCost < 0f || energyCost < 0f) return false;
            if (IsCreativeMode) return true;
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
            if (IsCreativeMode || NeedsFrozen || AreNeedsPaused) return;
            dailyEnergy = Mathf.Clamp(dailyEnergy - Mathf.Max(0f, amount), 0f, maximumDailyEnergy);
        }

        public void TakeDamage(float amount)
        {
            if (IsCreativeMode || NeedsFrozen) return;
            health = Mathf.Max(0, health - amount);
            if (amount > 0f) Damaged?.Invoke(amount);
        }

        internal bool CanSurviveSleep => satiety > GetSleepSatietyCost() && hydration > GetSleepHydrationCost();
        internal bool IsTooHungryToSleep => satiety <= GetSleepSatietyCost();

        public void ApplySleep() => ApplySleep(1f, maximumDailyEnergy - dailyEnergy);

        // healthMultiplier increases healing during sleep, for example with soft bedding
        public void ApplySleep(float portion, float restRestore, float healthMultiplier = 1f)
        {
            if (NeedsFrozen) return;
            if (!IsAlive()) return;
            portion = Mathf.Clamp01(portion);
            RestoreSleepHealth(portion, healthMultiplier);
            if (!IsCreativeMode)
            {
                satiety = Mathf.Max(0f, satiety - GetSleepSatietyCost() * portion);
                hydration = Mathf.Max(0f, hydration - GetSleepHydrationCost() * portion);
            }
            dailyEnergy = Mathf.Min(maximumDailyEnergy, dailyEnergy + Mathf.Max(0f, restRestore) * portion);
        }

        internal void RestoreSleepHealth(float portion, float multiplier) =>
            health = Mathf.Min(maxHealth, health + Mathf.Max(0f, sleepHealthRestore * multiplier) * portion);

        public void SetDayEnergyLimit(float maximum) => maximumDailyEnergy = maximum;

        public void SetStaminaMultipliers(float capacity, float recovery)
        {
            staminaCapacityMultiplier = Mathf.Max(0f, capacity);
            staminaRecoveryMultiplier = Mathf.Max(0f, recovery);
        }

        public bool IsAlive() => !isDead;
        public float GetHealth() => health;
        public float GetMaximumHealth() => maxHealth;
        public float GetSatiety() => satiety;
        // after midnight the fox and the cub get hungry half as fast
        public float GetSatietyDrainPerGameHour() => Mathf.Max(0f, satietyDrainPerGameHour)
            * (clock != null && clock.IsAfterMidnight ? 0.5f : 1f);
        public float GetHydrationDrainPerGameHour() => Mathf.Max(0f, hydrationDrainPerGameHour);
        public float GetSleepSatietyCost() => Mathf.Max(0f, sleepSatietyCost);
        public float GetSleepHydrationCost() => Mathf.Max(0f, sleepHydrationCost);
        public float GetMaximumSatiety() => maxSatiety;
        // the last week starts with a full stomach, there is almost nothing left to hunt
        internal void FillSatiety() => satiety = GetMaximumSatiety();
        public float GetHydration() => hydration;
        public float GetMaximumHydration() => maxHydration;
        public float GetStamina() => stamina;
        public float GetDailyEnergy() => dailyEnergy;
        public float GetMaximumDailyEnergy() => maximumDailyEnergy;
        public float GetRest() => dailyEnergy;
        public float GetMaximumRest() => maximumDailyEnergy;
        public float GetBaseMaximumStamina() => absoluteMaxStamina;

        public float GetMaximumStamina()
        {
            // capacity starts dropping at 40% needs and reaches the full 20% penalty at 26%
            float penaltyProgress = Mathf.InverseLerp(tiredThreshold, fullStaminaPenaltyThreshold, GetLowestNeedPercentage());
            float needsMultiplier = Mathf.Lerp(1f, tiredMaximumStaminaMultiplier, penaltyProgress);
            float loadMultiplier = inventory != null ? inventory.GetStaminaCapacityMultiplier() : 1f;
            return StaminaCapacity * Mathf.Clamp(needsMultiplier * loadMultiplier,
                minimumMaximumStaminaMultiplier, 1f);
        }

        public float GetMovementMultiplier()
        {
            // exhaustion affects stamina thresholds without an additional movement speed penalty
            return 1f;
        }

        public PlayerStatsSaveData CaptureState()
        {
            return new PlayerStatsSaveData
            {
                health = health,
                satiety = satiety,
                hydration = hydration,
                stamina = stamina,
                dailyEnergy = dailyEnergy,
                isExhausted = isExhausted
            };
        }

        public void RestoreState(PlayerStatsSaveData data)
        {
            health = Mathf.Clamp(data.health, 0f, maxHealth);
            satiety = Mathf.Clamp(data.satiety, 0f, maxSatiety);
            hydration = Mathf.Clamp(data.hydration, 0f, maxHydration);
            stamina = Mathf.Clamp(data.stamina, 0f, StaminaCapacity);
            dailyEnergy = Mathf.Clamp(data.dailyEnergy, 0f, maximumDailyEnergy);
            isDead = false;
            isExhausted = stamina <= 0.5f || (data.isExhausted
                && stamina < Mathf.Min(sprintRecoveryThreshold, GetMaximumStamina()));
            staminaSpentFrame = -1;
        }
    }

}
