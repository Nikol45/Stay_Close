// spravuje zdravie a potreby mláďaťa

using UnityEngine;
using System;
using StayClose.Game.Core;
using StayClose.Game.Save;

namespace StayClose.Game.Cub
{
    [DisallowMultipleComponent]
    public class CubStats : MonoBehaviour
    {
        [Header("Initial / Current Stats")]
        [SerializeField, Min(0f)] private float health = 100f;
        [SerializeField, Min(0f)] private float satiety = 100f;
        [SerializeField, Min(0f)] private float hydration = 100f;

        [Header("Stat Limits")]
        [SerializeField, Min(1f)] private float maxHealth = 100f;
        [SerializeField, Min(1f)] private float maxSatiety = 100f;
        [SerializeField, Min(1f)] private float maxHydration = 100f;

        [Header("Drain Rates (points per game hour)")]
        [SerializeField, Min(0f)] private float healthDamagePerGameHour = 15f;

        [Header("Health Recovery")]
        [SerializeField, Range(0f, 1f)] private float healthRecoveryThreshold = 0.9f;
        [SerializeField, Min(0f)] private float healthRecoveryPerGameHour = 2f;

        [Header("Sleep")]
        [SerializeField, Min(0f)] private float sleepHealthRestore = 30f;

        [Header("Low Needs")]
        [Tooltip("Below this share of satiety or hydration the older cub is weak: it moves slower and cannot distract the hunter.")]
        [SerializeField, Range(0f, 1f)] private float lowNeedsThreshold = 0.3f;

        private GameClock clock;
        private StayClose.Game.Player.PlayerStats mother;
        private CubController cub;
        private bool isDead;
        public bool NeedsFrozen { get; private set; }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal bool DebugNeedsFrozen { get; set; }

        internal void DebugSetNeeds(string need, float value)
        {
            if (!IsAlive()) return;
            if (need == "health" && value <= 0f) { TakeDamage(health); return; }
            var state = CaptureState();
            if (need == null || need == "health") state.health = need == null ? GetMaximumHealth() : value;
            if (need == null || need == "hunger") state.satiety = need == null ? GetMaximumSatiety() : value;
            if (need == null || need == "thirst") state.hydration = need == null ? GetMaximumHydration() : value;
            RestoreState(state);
        }
#endif

        public void SetSequenceNeedsFrozen(bool frozen)
        {
            if (frozen && !NeedsFrozen)
            {
                health = GetMaximumHealth();
                satiety = GetMaximumSatiety();
                hydration = GetMaximumHydration();
            }
            NeedsFrozen = frozen;
        }

        public event Action Died;

        private void Awake()
        {
            cub = GetComponent<CubController>();
            health = Mathf.Clamp(health, 0f, GetMaximumHealth());
            satiety = Mathf.Clamp(satiety, 0f, GetMaximumSatiety());
            hydration = Mathf.Clamp(hydration, 0f, GetMaximumHydration());
        }

        private void Start()
        {
            if (!SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out clock)
                || !SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out mother))
                enabled = false;
        }

        private void Update()
        {
            // saveManager finishes restoring state before the cub starts ticking
            CheckDeath();
            Tick(clock.GetDeltaTime());
        }

        // elapsedGameSeconds are game seconds, not seconds spent playing
        public void Tick(float elapsedGameSeconds)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (DebugNeedsFrozen) return;
#endif
            if (NeedsFrozen || isDead || mother == null || mother.AreNeedsPaused || elapsedGameSeconds <= 0f)
                return;

            float gameHours = elapsedGameSeconds / 3600f;
            float satietyMultiplier = cub != null ? Mathf.Max(0f, cub.CurrentCare.satietyDrainMultiplier) : 1f;
            float hydrationMultiplier = cub != null ? Mathf.Max(0f, cub.CurrentCare.hydrationDrainMultiplier) : 1f;
            // use the mother's base drain rates and apply the multipliers for the cub's age
            satiety = Mathf.Max(0f, satiety - mother.GetSatietyDrainPerGameHour() * satietyMultiplier * gameHours);
            hydration = Mathf.Max(0f, hydration - mother.GetHydrationDrainPerGameHour() * hydrationMultiplier * gameHours);

            float damageMultiplier = NeedRules.EmptyNeedsDamage(satiety, hydration);
            if (damageMultiplier > 0f)
                TakeDamage(Mathf.Max(0f, healthDamagePerGameHour) * damageMultiplier * gameHours);
            RecoverWithFullNeeds(gameHours);
        }

        private void RecoverWithFullNeeds(float gameHours)
        {
            if (!IsAlive() || health >= GetMaximumHealth()) return;
            float threshold = Mathf.Clamp01(healthRecoveryThreshold);
            if (satiety > GetMaximumSatiety() * threshold && hydration > GetMaximumHydration() * threshold)
                health = Mathf.Min(GetMaximumHealth(), health + Mathf.Max(0f, healthRecoveryPerGameHour) * gameHours);
        }

        public void TakeDamage(float amount)
        {
            if (NeedsFrozen || isDead)
                return;
            health = Mathf.Max(0f, health - Mathf.Max(0f, amount));
            CheckDeath();
        }

        private void CheckDeath()
        {
            if (isDead || health > 0f)
                return;
            health = 0f;
            isDead = true;
            Died?.Invoke();
        }

        public bool IsAlive() => !isDead && health > 0f;
        public bool IsFull => satiety >= GetMaximumSatiety() && hydration >= GetMaximumHydration();
        public void ApplyNursing(float food, float water)
        {
            if (NeedsFrozen || !IsAlive()) return;
            satiety = Mathf.Min(GetMaximumSatiety(), satiety + Mathf.Max(0f, food));
            hydration = Mathf.Min(GetMaximumHydration(), hydration + Mathf.Max(0f, water));
        }
        public void Drink() => ApplyNursing(0f, GetMaximumHydration());
        public bool HasLowNeeds => satiety < GetMaximumSatiety() * lowNeedsThreshold
            || hydration < GetMaximumHydration() * lowNeedsThreshold;
        public void ApplyFood(StayClose.Game.Data.ItemData food)
        {
            if (cub == null || cub.GetStage() == CubStage.Newborn) return;
            if (food != null && food.IsEdible) ApplyNursing(GetFoodSatietyGain(food), food.HydrationRestore);
        }
        public float GetFoodSatietyGain(StayClose.Game.Data.ItemData food)
        {
            if (food == null || !food.IsEdible || mother == null || cub == null || cub.GetStage() == CubStage.Newborn) return 0f;
            float motherGain = food.SatietyRestore / Mathf.Max(1f, mother.GetMaximumSatiety());
            return motherGain / Mathf.Clamp(cub.CurrentCare.motherSatietyForFullMeal, 0.01f, 1f) * GetMaximumSatiety();
        }
        internal bool CanSurviveSleep => mother == null
            || (satiety > mother.GetSleepSatietyCost() && hydration > mother.GetSleepHydrationCost());

        public void ApplySleep(float portion = 1f)
        {
            if (NeedsFrozen || !IsAlive() || mother == null) return;
            portion = Mathf.Clamp01(portion);
            RestoreSleepHealth(portion);
            satiety = Mathf.Max(0f, satiety - mother.GetSleepSatietyCost() * portion);
            hydration = Mathf.Max(0f, hydration - mother.GetSleepHydrationCost() * portion);
        }
        internal void RestoreSleepHealth(float portion) =>
            health = Mathf.Min(GetMaximumHealth(), health + Mathf.Max(0f, sleepHealthRestore) * portion);

        public float GetHealth() => health;
        public float GetSatiety() => satiety;
        public float GetHydration() => hydration;
        public float GetMaximumHealth() => Mathf.Max(1f, maxHealth);
        public float GetMaximumSatiety() => Mathf.Max(1f, maxSatiety);
        public float GetMaximumHydration() => Mathf.Max(1f, maxHydration);

        public CubStatsSaveData CaptureState() => new CubStatsSaveData
        {
            health = health,
            satiety = satiety,
            hydration = hydration
        };

        public void RestoreState(CubStatsSaveData data)
        {
            // restoring the full state suppresses Died events caused by intermediate values
            health = Mathf.Clamp(data.health, 0f, GetMaximumHealth());
            satiety = Mathf.Clamp(data.satiety, 0f, GetMaximumSatiety());
            hydration = Mathf.Clamp(data.hydration, 0f, GetMaximumHydration());
            isDead = health <= 0f;
        }
    }
}
