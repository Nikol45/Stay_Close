using UnityEngine;

namespace StayClose.Game.World
{
    [DisallowMultipleComponent]
    public class DayProgression : MonoBehaviour
    {
        [SerializeField, Min(1)] private int totalDays = 10;
        [SerializeField, Min(1)] private int currentDay = 1;

        private void Awake()
        {
            currentDay = Mathf.Clamp(currentDay, 1, Mathf.Max(1, totalDays));
        }

        public void InitializeNewGame()
        {
            currentDay = 1;
        }

        public int GetCurrentDay()
        {
            return currentDay;
        }

        public bool CanEndDay()
        {
            return currentDay < totalDays;
        }

        public bool StartNextDay()
        {
            if (!CanEndDay())
                return false;

            currentDay++;

            Debug.Log("Day " + currentDay + " has started.", this);

            return true;
        }
    }
}