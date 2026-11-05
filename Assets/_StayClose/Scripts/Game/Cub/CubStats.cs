// spravuje zdravie a potreby mláďaťa

using UnityEngine;
using System;
using StayClose.Game.Core;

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
        [SerializeField, Min(0f)] private float satietyDrainPerGameHour = 5.3333335f;
        [SerializeField, Min(0f)] private float hydrationDrainPerGameHour = 8f;
        [SerializeField, Min(0f)] private float healthDamagePerGameHour = 15f;

        private GameClock clock;
        private bool isDead;

        public event Action Died;

        private void Awake()
        {
            health = Mathf.Clamp(health, 0f, GetMaximumHealth());
            satiety = Mathf.Clamp(satiety, 0f, GetMaximumSatiety());
            hydration = Mathf.Clamp(hydration, 0f, GetMaximumHydration());
        }

        private void Start()
        {
            if (!SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out clock))
                enabled = false;
            CheckDeath();
        }

        private void Update()
        {
            Tick(clock.GetDeltaTime());
        }

        // elapsedGameSeconds are game seconds, not seconds spent playing.
        public void Tick(float elapsedGameSeconds)
        {
            if (isDead || elapsedGameSeconds <= 0f)
                return;

            float gameHours = elapsedGameSeconds / 3600f;
            satiety = Mathf.Max(0f, satiety - Mathf.Max(0f, satietyDrainPerGameHour) * gameHours);
            hydration = Mathf.Max(0f, hydration - Mathf.Max(0f, hydrationDrainPerGameHour) * gameHours);

            if (satiety <= 0f || hydration <= 0f)
            {
                float damageMultiplier = satiety <= 0f && hydration <= 0f ? 1f : 0.2f;
                TakeDamage(Mathf.Max(0f, healthDamagePerGameHour) * damageMultiplier * gameHours);
            }
        }

        public void TakeDamage(float amount)
        {
            if (isDead)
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
        public float GetHealth() => health;
        public float GetSatiety() => satiety;
        public float GetHydration() => hydration;
        public float GetMaximumHealth() => Mathf.Max(1f, maxHealth);
        public float GetMaximumSatiety() => Mathf.Max(1f, maxSatiety);
        public float GetMaximumHydration() => Mathf.Max(1f, maxHydration);
    }
}
