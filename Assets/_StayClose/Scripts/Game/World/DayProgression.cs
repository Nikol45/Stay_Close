using System;
using UnityEngine;
using StayClose.Game.Save;

namespace StayClose.Game.World
{
    [DisallowMultipleComponent]
    public class DayProgression : MonoBehaviour
    {
        [Tooltip("Hratelne dni podla GDD vo vzostupnom poradi. Spanok posunie hru na nasledujuci z nich.")]
        [SerializeField] private int[] playableDays = { 1, 4, 7, 10 };
        [SerializeField, Min(1)] private int currentDay = 1;

        // Vyvola sa iba pri novom dni po spanku, nie pri obnove ulozenia.
        public event Action<int> DayStarted;

        private void Awake()
        {
            currentDay = ToPlayableDay(currentDay);
        }

        public void InitializeNewGame()
        {
            currentDay = playableDays[0];
        }

        public int GetCurrentDay()
        {
            return currentDay;
        }

        public ProgressSaveData CaptureState()
        {
            return new ProgressSaveData { currentDay = currentDay };
        }

        public void RestoreState(ProgressSaveData data)
        {
            currentDay = ToPlayableDay(data.currentDay);
        }

        public bool CanEndDay()
        {
            return Array.IndexOf(playableDays, currentDay) < playableDays.Length - 1;
        }

        public bool StartNextDay()
        {
            if (!CanEndDay())
                return false;

            currentDay = playableDays[Array.IndexOf(playableDays, currentDay) + 1];
            DayStarted?.Invoke(currentDay);

            return true;
        }

        // Den mimo zoznamu (napr. zo starsieho ulozenia) zaokruhli na posledny hratelny den pred nim.
        private int ToPlayableDay(int day)
        {
            int playable = playableDays[0];
            foreach (int candidate in playableDays)
            {
                if (candidate <= day)
                    playable = candidate;
            }

            return playable;
        }

        private void OnValidate()
        {
            if (playableDays == null || playableDays.Length == 0)
                playableDays = new[] { 1 };

            Array.Sort(playableDays);
        }
    }
}
