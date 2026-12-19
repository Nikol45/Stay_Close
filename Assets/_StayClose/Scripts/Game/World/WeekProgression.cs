using System;
using UnityEngine;
using StayClose.Game.Save;

namespace StayClose.Game.World
{
    [DisallowMultipleComponent]
    public class WeekProgression : MonoBehaviour
    {
        public const int WeekCount = 4;

        [Tooltip("Tyzden hry od 1 po 4. Spanok posunie hru na nasledujuci tyzden.")]
        [SerializeField, Range(1, WeekCount)] private int currentWeek = 1;

        // raise this event after sleeping into a new week, never when restoring a save
        public event Action<int> WeekStarted;

        private void Awake()
        {
            currentWeek = ClampWeek(currentWeek);
        }

        public void InitializeNewGame()
        {
            currentWeek = 1;
        }

        public int GetCurrentWeek()
        {
            return currentWeek;
        }

        public static string WeekLabel(int week) => week + ". týždeň";

        public ProgressSaveData CaptureState()
        {
            return new ProgressSaveData { currentWeek = currentWeek };
        }

        public void RestoreState(ProgressSaveData data)
        {
            currentWeek = ClampWeek(data.currentWeek);
        }

        public bool CanEndWeek()
        {
            return currentWeek < WeekCount;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal bool DebugSetWeek(int week)
        {
            if (week < 1 || week > WeekCount) return false;
            currentWeek = week;
            WeekStarted?.Invoke(week);
            return true;
        }
#endif

        public bool StartNextWeek()
        {
            if (!CanEndWeek())
                return false;

            currentWeek++;
            WeekStarted?.Invoke(currentWeek);

            return true;
        }

        private static int ClampWeek(int week) => Mathf.Clamp(week, 1, WeekCount);
    }
}
