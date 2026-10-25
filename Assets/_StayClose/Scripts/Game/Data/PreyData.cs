using UnityEngine;

namespace StayClose.Game.Data
{
    public enum PreyEscapeMode { Burrow = 0, RunAway = 1 }

    [CreateAssetMenu(fileName = "PreyData", menuName = "Stay Close/Data/Prey Data")]
    public class PreyData : ScriptableObject
    {
        [Header("Movement")]
        [Min(0.1f)] public float walkSpeed = 2f;
        [Min(0.1f)] public float fleeSpeed = 2f;
        [Min(0.5f)] public float wanderRadius = 4f; // From starting position

        [Header("Pauses")]
        [Min(0.1f)] public float minPauseDuration = 1f;
        [Min(0.1f)] public float maxPauseDuration = 3f;

        [Header("Detection")]
        [Min(0.1f)] public float detectionDistance = 0.8f;

        [Tooltip("Seconds of visible exposure before fleeing. Zero preserves immediate detection.")]
        [Min(0f)] public float detectionTime = 0f;

        [Header("Escape")]
        public PreyEscapeMode escapeMode = PreyEscapeMode.Burrow;

        [Tooltip("RunAway prey can calm down once every threat is beyond this distance.")]
        [Min(0.1f)] public float safeDistance = 12f;

        [Min(0.1f)] public float calmDownDuration = 2f;

        private void OnValidate()
        {
            maxPauseDuration = Mathf.Max(minPauseDuration, maxPauseDuration);
            safeDistance = Mathf.Max(detectionDistance + 1f, safeDistance);
        }
    }
}
