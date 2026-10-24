using UnityEngine;
using StayClose.Game.Core;

namespace StayClose.Game.Player
{
    [DisallowMultipleComponent]
    public class PlayerStats : MonoBehaviour
    {
        [Header("Daily energy")]
        [SerializeField, Min(1f)]
        private float maximumDailyEnergy = 100f;

        [SerializeField, Min(0f)]
        private float energyUsePerGameHour = 8f;

        [Header("Current state")]
        [SerializeField] private float dailyEnergy;

        private GameClock clock;

        private void Awake()
        {
            dailyEnergy = maximumDailyEnergy;
        }

        private void Start()
        {
            if (!SceneReferences.TryFindUnique<GameClock>(SceneReferences.SystemsTag, this, out clock))
            {
                enabled = false;
            }
        }

        private void Update()
        {
            if (clock == null)
                return;

            float gameHours = clock.GetDeltaTime() / 3600f;
            SpendDailyEnergy(energyUsePerGameHour * gameHours);
        }

        public void SpendDailyEnergy(float amount)
        {
            dailyEnergy = Mathf.Clamp(dailyEnergy - Mathf.Max(0f, amount), 0f, maximumDailyEnergy);
        }

        public void ApplySleep()
        {
            dailyEnergy = maximumDailyEnergy;
        }

        public float GetDailyEnergy()
        {
            return dailyEnergy;
        }

        public float GetMaximumDailyEnergy()
        {
            return maximumDailyEnergy;
        }
    }
}