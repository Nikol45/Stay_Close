// Defines the properties and behavior of prey

using UnityEngine;

namespace StayClose.Game.Data
{
    public enum PreyEscapeMode { Burrow = 0, RunAway = 1, Water = 2 }

    [CreateAssetMenu(fileName = "PreyData", menuName = "Stay Close/Data/Prey Data")]
    public class PreyData : ScriptableObject
    {
        [Header("Loot")]
        public ItemData lootItem;

        [Header("Movement")]
        [Min(0.1f)] public float walkSpeed = 1f;
        [Min(0.1f)] public float fleeSpeed = 3f;
        [Min(0.5f)] public float wanderRadius = 4f; // from the home position

        [Header("Pauses")]
        [Min(0.1f)] public float minPauseDuration = 1f;
        [Min(0.1f)] public float maxPauseDuration = 3f;

        [Header("Detection")]
        [Min(0.1f)] public float detectionDistance = 4f;
        [Range(1f, 360f)] public float fieldOfView = 270f;
        [Range(0f, 1f)] public float walkHearingFraction = 0.45f;
        [Tooltip("Seconds of exposure to sight or footsteps before fleeing. Zero detects immediately.")]
        [Min(0f)] public float detectionTime = 1f;
        [Tooltip("Nasobok casu odhalenia matky pri prikrceni.")]
        [Min(1f)] public float crouchDetectionTimeMultiplier = 4f;

        [Header("Escape")]
        public PreyEscapeMode escapeMode = PreyEscapeMode.Burrow;
        [Tooltip("RunAway prey can calm down once every threat is beyond this distance.")]
        [Min(0.1f)] public float safeDistance = 12f;
        [Min(0.1f)] public float calmDownDuration = 2f;

        [Header("Burrow")]
        [Tooltip("Seconds spent hiding before checking whether the burrow entrance is safe.")]
        [Min(0.1f)] public float burrowHideDuration = 10f;

        [Header("Frog Hopping")]
        [Min(0.1f)] public float frogCalmHopDistance = 0.45f;
        [Min(0.05f)] public float frogCalmHopDuration = 0.35f;
        [Min(0f)] public float frogCalmHopHeight = 0.12f;
        [Min(0.1f)] public float frogFleeHopDistance = 1.4f;
        [Min(0.05f)] public float frogFleeHopDuration = 0.28f;
        [Min(0f)] public float frogFleeHopHeight = 0.35f;
        [Min(0f)] public float frogFleeHopPause = 0.08f;
        [Tooltip("Minimum distance outside the water boundary for the final takeoff point.")]
        [Min(0.1f)] public float waterShoreOffset = 0.6f;

        [Header("Water Escape")]
        [Tooltip("Maximum distance from the frog to an active FrogWater point.")]
        [Min(0.5f)] public float waterJumpDistance = 6f;
        [Min(0.05f)] public float waterJumpDuration = 0.6f;
        [Min(0f)] public float waterJumpHeight = 0.6f;
        [Min(0.1f)] public float waterHideDuration = 8f;
        [Tooltip("The player and cub must be outside this radius at the water and shore points before the frog returns.")]
        [Min(0.1f)] public float waterReturnSafetyRadius = 5f;

        private void OnValidate()
        {
            maxPauseDuration = Mathf.Max(minPauseDuration, maxPauseDuration);
            
            burrowHideDuration = Mathf.Max(0.1f, burrowHideDuration);
            
            safeDistance = Mathf.Max(detectionDistance + 1f, safeDistance);
            
            frogCalmHopDistance = Mathf.Max(0.1f, frogCalmHopDistance);
            frogCalmHopDuration = Mathf.Max(0.05f, frogCalmHopDuration);
            frogCalmHopHeight = Mathf.Max(0f, frogCalmHopHeight);
            frogFleeHopDistance = Mathf.Max(0.1f, frogFleeHopDistance);
            frogFleeHopDuration = Mathf.Max(0.05f, frogFleeHopDuration);
            frogFleeHopHeight = Mathf.Max(0f, frogFleeHopHeight);
            frogFleeHopPause = Mathf.Max(0f, frogFleeHopPause);
            
            waterShoreOffset = Mathf.Max(0.1f, waterShoreOffset);
            waterJumpDistance = Mathf.Max(0.5f, waterJumpDistance);
            waterJumpDuration = Mathf.Max(0.05f, waterJumpDuration);
            waterJumpHeight = Mathf.Max(0f, waterJumpHeight);
            waterHideDuration = Mathf.Max(0.1f, waterHideDuration);
            waterReturnSafetyRadius = Mathf.Max(0.1f, waterReturnSafetyRadius);
        }
    }
}
