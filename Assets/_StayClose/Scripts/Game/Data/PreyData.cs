// Defines the properties and behavior of prey

using UnityEngine;

namespace StayClose.Game.Data
{
    public enum PreyEscapeMode { Burrow = 0, RunAway = 1, Water = 2 }

    [CreateAssetMenu(fileName = "PreyData", menuName = "Stay Close/Data/Prey Data")]
    public class PreyData : ScriptableObject
    {
        [Header("Loot")]
        [SerializeField] private ItemData lootItem;

        [Header("Spawning")]
        [Tooltip("How many animals of this kind live in weeks 1, 2 and 3. Empty uses the week range of each spawn point.")]
        [SerializeField] private int[] spawnCountPerWeek = System.Array.Empty<int>();

        [Header("Movement")]
        [SerializeField, Min(0.01f)] private float wanderingSpeed = 1f;
        [SerializeField, Min(0.1f)] private float walkSpeed = 1f;
        [UnityEngine.Serialization.FormerlySerializedAs("fleeSpeed")]
        [SerializeField, Min(0.1f)] private float runSpeed = 3f;
        [SerializeField, Min(0.5f)] private float wanderRadius = 4f;

        [Header("Hopping")]
        [Tooltip("The animal hops a few times, rests and hops again while it wanders. Zero means it walks.")]
        [SerializeField, Min(0f)] private float hopSpeed;
        [SerializeField] private Vector2 hopTime = new Vector2(0.4f, 1.2f);
        [SerializeField] private Vector2 hopRest = new Vector2(0.6f, 2f);

        [Header("Pauses")]
        [SerializeField, Min(0.1f)] private float minPauseDuration = 1f;
        [SerializeField, Min(0.1f)] private float maxPauseDuration = 3f;

        [Header("Sight")]
        [SerializeField, InspectorName("Outer Range (m)"), Min(0.1f)] private float detectionDistance = 4f;
        [Tooltip("Walking is heard in this range. Running here is detected immediately and is audible halfway to the outer range.")]
        [SerializeField, InspectorName("Close Range (m)"), Min(0f)] private float closeSightRange = 1.5f;
        [SerializeField, InspectorName("Outer Detection Time (s)"), Min(0f)] private float detectionTime = 1f;
        [SerializeField, Range(1f, 360f)] private float fieldOfView = 300f;
        [Tooltip("Slows visual detection while the fox sneaks outside the close range.")]
        [SerializeField, Min(1f)] private float crouchDetectionTimeMultiplier = 4f;

        [Header("Escape")]
        [SerializeField] private PreyEscapeMode escapeMode = PreyEscapeMode.Burrow;
        [Tooltip("Prey escaping in the open can calm down once every threat is beyond this distance.")]
        [SerializeField, Min(0.1f)] private float safeDistance = 12f;
        [Tooltip("Seconds to keep running once safe, and then seconds to keep walking.")]
        [SerializeField, Min(0.1f)] private float calmDownDuration = 2f;

        [Header("Burrow")]
        [Tooltip("Seconds spent hiding before checking whether the burrow entrance is safe.")]
        [SerializeField, Min(0.1f)] private float burrowHideDuration = 10f;

        [Header("Frog Hopping")]
        [SerializeField, Min(0.1f)] private float frogCalmHopDistance = 0.45f;
        [SerializeField, Min(0.05f)] private float frogCalmHopDuration = 0.35f;
        [SerializeField, Min(0f)] private float frogCalmHopHeight = 0.12f;
        [SerializeField, Min(0.1f)] private float frogFleeHopDistance = 1.4f;
        [SerializeField, Min(0f)] private float frogFleeHopHeight = 0.35f;
        [SerializeField, Min(0f)] private float frogFleeHopPause = 0.08f;
        [Tooltip("Minimum distance outside the water boundary for the final takeoff point.")]
        [SerializeField, Min(0.1f)] private float waterShoreOffset = 0.6f;

        [Header("Water Escape")]
        [Tooltip("Maximum distance from the frog to an active FrogWater point.")]
        [SerializeField, Min(0.5f)] private float waterJumpDistance = 6f;
        [SerializeField, Min(0.05f)] private float waterJumpDuration = 0.6f;
        [SerializeField, Min(0f)] private float waterJumpHeight = 0.6f;
        [SerializeField, Min(0.1f)] private float waterHideDuration = 8f;
        [Tooltip("The player and cub must be outside this radius at the water and shore points before the frog returns.")]
        [SerializeField, Min(0.1f)] private float waterReturnSafetyRadius = 5f;

        internal ItemData LootItem => lootItem;
        // -1 when no count is set for this week
        internal int GetSpawnCount(int week) =>
            week >= 1 && week <= spawnCountPerWeek.Length ? Mathf.Max(0, spawnCountPerWeek[week - 1]) : -1;
        internal float WanderingSpeed => wanderingSpeed;
        internal float WalkSpeed => walkSpeed;
        internal float RunSpeed => runSpeed;
        internal bool Hops => hopSpeed > 0f;
        internal float HopSpeed => hopSpeed;
        internal Vector2 HopTime => hopTime;
        internal Vector2 HopRest => hopRest;
        internal float WanderRadius => wanderRadius;
        internal float MinPauseDuration => minPauseDuration;
        internal float MaxPauseDuration => maxPauseDuration;
        internal float DetectionDistance => detectionDistance;
        internal float CloseSightRange => closeSightRange;
        internal float DetectionTime => detectionTime;
        internal float FieldOfView => fieldOfView;
        internal float CrouchDetectionTimeMultiplier => crouchDetectionTimeMultiplier;
        internal PreyEscapeMode EscapeMode => escapeMode;
        internal float SafeDistance => safeDistance;
        internal float CalmDownDuration => calmDownDuration;
        internal float BurrowHideDuration => burrowHideDuration;
        internal float FrogCalmHopDistance => frogCalmHopDistance;
        internal float FrogCalmHopDuration => frogCalmHopDuration;
        internal float FrogCalmHopHeight => frogCalmHopHeight;
        internal float FrogFleeHopDistance => frogFleeHopDistance;
        internal float FrogFleeHopHeight => frogFleeHopHeight;
        internal float FrogFleeHopPause => frogFleeHopPause;
        internal float WaterShoreOffset => waterShoreOffset;
        internal float WaterJumpDistance => waterJumpDistance;
        internal float WaterJumpDuration => waterJumpDuration;
        internal float WaterJumpHeight => waterJumpHeight;
        internal float WaterHideDuration => waterHideDuration;
        internal float WaterReturnSafetyRadius => waterReturnSafetyRadius;

        private void OnValidate()
        {
            maxPauseDuration = Mathf.Max(minPauseDuration, maxPauseDuration);
            closeSightRange = Mathf.Clamp(closeSightRange, 0f, detectionDistance);
            
            burrowHideDuration = Mathf.Max(0.1f, burrowHideDuration);
            
            safeDistance = Mathf.Max(detectionDistance + 1f, safeDistance);
            
            frogCalmHopDistance = Mathf.Max(0.1f, frogCalmHopDistance);
            frogCalmHopDuration = Mathf.Max(0.05f, frogCalmHopDuration);
            frogCalmHopHeight = Mathf.Max(0f, frogCalmHopHeight);
            frogFleeHopDistance = Mathf.Max(0.1f, frogFleeHopDistance);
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
