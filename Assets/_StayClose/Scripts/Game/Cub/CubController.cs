// riadi rast, pohyb a správanie mláďaťa

using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Save;
using StayClose.Game.World;

namespace StayClose.Game.Cub
{
    [DisallowMultipleComponent, RequireComponent(typeof(CubStats))]
    public class CubController : MonoBehaviour
    {
        [Tooltip("Pred tymto dnom je mlada novorodenec a prijima iba mlieko. Od neho je starsie a je pevnu potravu.")]
        [SerializeField, Min(1)] private int olderFromDay = 4;
        [Tooltip("Od tohto dna mlada chodi s matkou aj na vypravy.")]
        [SerializeField, Min(1)] private int companionFromDay = 7;
        private CubStats stats;
        private DayProgression dayProgression;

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

        public CareSettings CurrentCare => GetStage() switch { CubStage.Newborn => newborn, CubStage.Weaning => weaning, _ => older };
        public bool CanNurse => GetStage() is CubStage.Newborn or CubStage.Weaning;

        private void Awake()
        {
            stats = GetComponent<CubStats>();
            SceneReferences.TryFindUnique(SceneReferences.SystemsTag, this, out dayProgression, false);
            var animator = GetComponent<Animator>();
            if (animator != null) animator.SetBool("Idle", true);
        }

        // stadium mladata vyplyva z hratelneho dna
        public CubStage GetStage()
        {
            int day = dayProgression != null ? dayProgression.GetCurrentDay() : 1;
            return day >= companionFromDay ? CubStage.Companion : day >= olderFromDay ? CubStage.WaterTrips : CubStage.Newborn;
        }

        public CubStats GetStats() => stats;

        public CubMovementSaveData CaptureState() => new CubMovementSaveData
        {
            stage = GetStage(),
            position = transform.position,
            rotation = transform.rotation
        };

        public void RestoreState(CubMovementSaveData data)
        {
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
