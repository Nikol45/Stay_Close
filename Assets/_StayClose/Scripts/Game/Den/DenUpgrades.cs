// Ucinky vylepseni su oddelene od zakladnych vlastnosti ItemData.
using StayClose.Game.Save;
using UnityEngine;

namespace StayClose.Game.Den
{
    [DisallowMultipleComponent, RequireComponent(typeof(DenController))]
    public class DenUpgrades : MonoBehaviour
    {
        [SerializeField] private bool expandedStorage;
        [SerializeField] private bool cooledStorage;
        [Tooltip("Nasobok kazenia v sklade. 0.25 = stvrtinova rychlost.")]
        [SerializeField, Range(0f, 1f)] private float cooledDecayRate = 0.25f;
        private DenController den;
        public int Capacity => expandedStorage ? 8 : 4;
        public float DecayRate => cooledStorage ? Mathf.Clamp01(cooledDecayRate) : 1f;
        private void Awake() => den = GetComponent<DenController>();
        private void Update()
        {
            // Podporuje aj skusanie hodnot priamo cez Inspector pocas Play Mode.
            if (!den.GetStorage().SetCapacity(Capacity)) expandedStorage = true;
            den.SetStorageDecayRate(DecayRate);
        }
        public bool SetStorageExpanded(bool value)
        {
            if (den == null) den = GetComponent<DenController>();
            if (!den.GetStorage().SetCapacity(value ? 8 : 4)) return false;
            expandedStorage = value;
            return true;
        }
        public void SetCoolingEnabled(bool value)
        {
            if (den == null) den = GetComponent<DenController>();
            den.UpdateFreshness();
            cooledStorage = value;
            den.SetStorageDecayRate(DecayRate);
        }
        public DenUpgradesSaveData CaptureState() => new DenUpgradesSaveData { expandedStorage = expandedStorage, cooledStorage = cooledStorage };
        public void RestoreState(DenUpgradesSaveData data)
        {
            SetStorageExpanded(data.expandedStorage);
            SetCoolingEnabled(data.cooledStorage);
        }
        [ContextMenu("Test/Expand storage to 8 slots")]
        private void Expand() { if (Application.isPlaying) SetStorageExpanded(true); }
        [ContextMenu("Test/Enable cooling")]
        private void Cool() { if (Application.isPlaying) SetCoolingEnabled(true); }
        [ContextMenu("Test/Disable cooling")]
        private void Warm() { if (Application.isPlaying) SetCoolingEnabled(false); }
    }
}
