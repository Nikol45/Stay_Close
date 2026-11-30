using UnityEngine;
using StayClose.Game.Save;

namespace StayClose.Game.Core
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-100)]
    public class GameClock : MonoBehaviour
    {
        [SerializeField, Min(1f)]
        private float dayDurationSeconds = 600f;

        [SerializeField, Range(0f, 23f)]
        private float morningHour = 6f;

        [Header("Current state")]
        [SerializeField] private float timeOfDay;
        [SerializeField] private float elapsedTime;

        private bool isRunning = true;
        private float deltaTime;

        private void Awake()
        {
            timeOfDay = morningHour;
            elapsedTime = 0f;
        }

        private void Update()
        {
            deltaTime = 0f;

            if (!isRunning)
                return;

            deltaTime = Time.deltaTime * (86400f / Mathf.Max(1f, dayDurationSeconds));

            AdvanceTime(deltaTime);
        }

        public void SetRunning(bool running)
        {
            isRunning = running;
            deltaTime = 0f;
        }

        public bool IsRunning()
        {
            return isRunning && isActiveAndEnabled;
        }

        // game seconds since the last frame, or zero while paused
        public float GetDeltaTime()
        {
            return IsRunning() ? deltaTime : 0f;
        }

        // current game hour, held at its last value while paused
        public float GetTimeOfDay()
        {
            return timeOfDay;
        }

        internal void SetTimeOfDay(float hour) => timeOfDay = Mathf.Repeat(hour, 24f);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal void DebugAdvance(float seconds) => AdvanceTime(seconds);
#endif

        // total elapsed game time since the start of the game, in seconds. Returns the last known elapsed time if the clock is paused
        public float GetElapsedTime()
        {
            return elapsedTime;
        }

        public void AdvanceToMorning()
        {
            float hours = Mathf.Repeat(morningHour - timeOfDay, 24f);
            AdvanceTime((hours > 0.0001f ? hours : 24f) * 3600f);
            // exclude skipped time from the regular needs tick
            deltaTime = 0f;
        }

        public ClockSaveData CaptureState()
        {
            return new ClockSaveData { timeOfDay = timeOfDay, elapsedTime = elapsedTime };
        }

        public void RestoreState(ClockSaveData data)
        {
            timeOfDay = Mathf.Repeat(data.timeOfDay, 24f);
            elapsedTime = Mathf.Max(0f, data.elapsedTime);
            deltaTime = 0f;
        }

        private void AdvanceTime(float gameSeconds)
        {
            elapsedTime += gameSeconds;

            timeOfDay = Mathf.Repeat(timeOfDay + gameSeconds / 3600f, 24f);
        }
    }
}
