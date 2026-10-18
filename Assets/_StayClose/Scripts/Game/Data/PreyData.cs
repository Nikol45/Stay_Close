// Defines the properties and behavior of prey

using UnityEngine;

namespace StayClose.Game.Data
{
    [CreateAssetMenu(fileName = "PreyData", menuName = "Stay Close/Data/Prey Data")]

    public class PreyData : ScriptableObject
    {
        [Header("Movement")]
        [Min(0.1f)] public float walkSpeed = 1f;
        [Min(0.1f)] public float fleeSpeed = 3f;
        [Min(0.5f)] public float wanderRadius = 4f; // From starting position

        [Header("Pauses")]
        [Min(0.1f)] public float minPauseDuration = 1f;
        [Min(0.1f)] public float maxPauseDuration = 3f;

        [Header("Detection")]
        [Min(0.1f)] public float detectionDistance = 4f;

        private void OnValidate()
        {
            maxPauseDuration = Mathf.Max(minPauseDuration, maxPauseDuration);
        }
    }
}