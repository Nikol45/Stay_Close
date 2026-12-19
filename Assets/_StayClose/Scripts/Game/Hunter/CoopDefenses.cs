// časti domu poľovníka, ktoré zabezpečujú dvor so sliepkami: sieť zhora a opravený vchod do plota

using UnityEngine;

namespace StayClose.Game.Hunter
{
    [DisallowMultipleComponent]
    public class CoopDefenses : MonoBehaviour
    {
        [Tooltip("Net over the whole chicken yard.")]
        [SerializeField] private GameObject roofNet;
        [Tooltip("Repaired fence opening, the fox cannot get through it.")]
        [SerializeField] private GameObject repairedOpening;
        [Tooltip("Broken fence opening, the fox can slip into the yard through it.")]
        [SerializeField] private GameObject brokenOpening;
        [SerializeField] private BoxCollider escapeGate;
        [SerializeField] private CoopHole hole;

        // under the net the cub can only pounce low
        internal bool IsNetCovered => roofNet != null && roofNet.activeSelf;
        internal bool IsOpeningRepaired => repairedOpening != null && repairedOpening.activeSelf;
        internal bool HasEscapeGate => escapeGate != null;

        internal bool IsInsideYard(Vector3 point, float edgeInset = 0f)
        {
            if (roofNet == null || !roofNet.TryGetComponent(out BoxCollider footprint))
                return false;

            Vector3 local = footprint.transform.InverseTransformPoint(point) - footprint.center;
            Vector3 half = footprint.size * 0.5f;
            return Mathf.Abs(local.x) <= half.x - edgeInset && Mathf.Abs(local.z) <= half.z - edgeInset
                && local.y <= 0f && local.y >= -2f;
        }

        internal void SetEscapeOpen(bool open)
        {
            if (escapeGate != null) escapeGate.enabled = !open;
        }

        public void Apply(bool netCovered, bool openingRepaired)
        {
            if (roofNet != null) roofNet.SetActive(netCovered);
            if (repairedOpening != null) repairedOpening.SetActive(openingRepaired);
            if (brokenOpening != null) brokenOpening.SetActive(!openingRepaired);
            if (hole != null) hole.SetOpeningRepaired(openingRepaired);
        }
    }
}
