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

        // Game time passed since the last frame, in seconds. Returns 0 if the clock is paused.
        public float GetDeltaTime()
        {
            return IsRunning() ? deltaTime : 0f;
        }

        // Current game time of day, in hours (0-24). Returns the last known time if the clock is paused.
        public float GetTimeOfDay()
        {
            return timeOfDay;
        }

        // Total elapsed game time since the start of the game, in seconds. Returns the last known elapsed time if the clock is paused.
        public float GetElapsedTime()
        {
            return elapsedTime;
        }

        public float AdvanceToMorning()
        {
            float hoursToMorning = Mathf.Repeat(morningHour - timeOfDay, 24f);

            if (hoursToMorning < 0.0001f)
                hoursToMorning = 24f;

            float skippedSeconds = hoursToMorning * 3600f;

            AdvanceTime(skippedSeconds);

            timeOfDay = morningHour;
            
            deltaTime = 0f;

            return skippedSeconds;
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