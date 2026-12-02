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

        // raise this event after sleeping into a new day, never when restoring a save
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

        public static string WeekLabel(int day) => (Mathf.Clamp((day - 1) / 3, 0, 3) + 1) + ". týždeň";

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

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal bool DebugSetDay(int day)
        {
            if (Array.IndexOf(playableDays, day) < 0) return false;
            currentDay = day;
            DayStarted?.Invoke(day);
            return true;
        }
#endif

        public bool StartNextDay()
        {
            if (!CanEndDay())
                return false;

            currentDay = playableDays[Array.IndexOf(playableDays, currentDay) + 1];
            DayStarted?.Invoke(currentDay);

            return true;
        }

        // round an unsupported day from an older save down to the preceding playable day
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
