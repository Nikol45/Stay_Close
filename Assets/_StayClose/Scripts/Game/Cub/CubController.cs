// riadi rast, pohyb a správanie mláďaťa

using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Save;

namespace StayClose.Game.Cub
{
    [DisallowMultipleComponent, RequireComponent(typeof(CubStats))]
    public class CubController : MonoBehaviour
    {
        [Tooltip("Newborn: day 1; Weaning: days 2-3; Water Trips: days 4-5; Companion: day 6 onward. Set manually for now.")]
        [SerializeField] private CubStage stage = CubStage.Newborn;
        private CubStats stats;

        [System.Serializable]
        public class CareSettings
        {
            [Min(0f)] public float satietyDrainMultiplier = 1f;
            [Min(0f)] public float hydrationDrainMultiplier = 1f;
            [Min(0f)] public float satietyPerGameHour = 300f;
            [Min(0f)] public float hydrationPerGameHour = 300f;
            [Min(0f)] public float motherSatietyPerPoint = 0.05f;
            [Min(0f), InspectorName("Mother Rest Per Point")] public float motherEnergyPerPoint = 0.025f;
            [Tooltip("Aku cast maxima sytosti matky musi jedlo doplnit, aby naplnilo celu sytost mladata.")]
            [Range(0.01f, 1f)] public float motherSatietyForFullMeal = 0.6f;
        }

        [Header("Stage needs and nursing (game hours, costs per restored point)")]
        [SerializeField] private CareSettings newborn = new CareSettings { satietyDrainMultiplier = 3f };
        [SerializeField] private CareSettings weaning = new CareSettings {
            satietyDrainMultiplier = 2f, motherSatietyPerPoint = 0.1f, motherEnergyPerPoint = 0.05f,
            motherSatietyForFullMeal = 0.3f
        };
        [SerializeField] private CareSettings older = new CareSettings();

        public CareSettings CurrentCare => stage == CubStage.Newborn ? newborn : stage == CubStage.Weaning ? weaning : older;
        public bool CanNurse => stage == CubStage.Newborn || stage == CubStage.Weaning;

        private void Awake()
        {
            stats = GetComponent<CubStats>();
            var animator = GetComponent<Animator>();
            if (animator != null) animator.SetBool("Idle", true);
        }

        public CubStage GetStage() => stage;
        public CubStats GetStats() => stats;

        public CubMovementSaveData CaptureState() => new CubMovementSaveData
        {
            stage = stage,
            position = transform.position,
            rotation = transform.rotation
        };

        public void RestoreState(CubMovementSaveData data)
        {
            stage = data.stage;
            transform.SetPositionAndRotation(data.position, data.rotation);
            var body = GetComponent<Rigidbody>();
            if (body == null) return;
            body.position = data.position;
            body.rotation = data.rotation;
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }
    }
}
