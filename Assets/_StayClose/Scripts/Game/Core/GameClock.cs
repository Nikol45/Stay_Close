using UnityEngine;
using StayClose.Game.Save;

namespace StayClose.Game.Core
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-100)]
    public class GameClock : MonoBehaviour
    {
        private const float LastHourAwake = 23f;

        [SerializeField, Min(1f)]
        private float dayDurationSeconds = 600f;

        [SerializeField, Range(0f, 23f)]
        private float morningHour = 6f;

        [Header("Current state")]
        [SerializeField] private float timeOfDay;
        [SerializeField] private float elapsedTime;

        private bool isRunning = true;
        private float deltaTime;

        // Time.time of the last loaded save
        internal float RestoredAt { get; private set; } = float.NegativeInfinity;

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

        // from 0:00 until the forced sleep
        internal bool IsAfterMidnight => GetHoursSinceMorning() >= 24f - morningHour;

        // how many times the clock passed 0:00 since the game started, also through sleep
        internal int MidnightsPassed => Mathf.FloorToInt((elapsedTime / 3600f - (24f - morningHour)) / 24f);

        internal float GetHoursSinceMorning() => Mathf.Repeat(timeOfDay - morningHour, 24f);

        // seconds of play since the mother woke up this morning
        internal float GetPlaySecondsSinceMorning() => GetHoursSinceMorning() * dayDurationSeconds / 24f;

        internal void SetTimeOfDay(float hour) => timeOfDay = Mathf.Repeat(hour, 24f);
        internal void DebugAdvance(float seconds) => AdvanceTime(seconds);

        // total elapsed game time since the start of the game, in seconds. Returns the last known elapsed time if the clock is paused
        public float GetElapsedTime()
        {
            return elapsedTime;
        }

        public void AdvanceToMorning()
        {
            elapsedTime += (24f - GetHoursSinceMorning()) * 3600f;
            timeOfDay = morningHour;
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
            RestoredAt = Time.time;
        }

        private void AdvanceTime(float gameSeconds)
        {
            elapsedTime += gameSeconds;

            float hoursAwake = Mathf.Min(GetHoursSinceMorning() + gameSeconds / 3600f, LastHourAwake);
            timeOfDay = Mathf.Repeat(morningHour + hoursAwake, 24f);
        }
    }
}
