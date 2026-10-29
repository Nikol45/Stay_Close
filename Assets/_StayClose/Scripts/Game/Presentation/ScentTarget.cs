// umožňuje zvýrazniť objekt pomocou čuchu

using UnityEngine;
using UnityEngine.Rendering;

namespace StayClose.Game.Presentation
{
    public class ScentTarget : MonoBehaviour
    {
        [SerializeField]
        private Renderer targetRenderer;
        [SerializeField]
        private Color highlightColor = Color.green;

        [Header("Obrys predmetu")]
        [SerializeField] private BoxCollider outlineBounds;
        [SerializeField] private Material outlineMaterial;
        [SerializeField] private Color interactionColor = new Color(1f, 0.95f, 0.7f, 1f);
        [SerializeField, Min(0.001f)] private float outlineWidth = 0.006f;

        private Color originalColor;
        private bool isHighlighted;
        private bool interactionHighlighted;
        private LineRenderer outline;
        private readonly Vector3[] outlinePoints = new Vector3[16];
        // Hrany kvadra v jednom tahu; opakovane zvisle hrany spajaju jednotlive steny.
        private static readonly int[] EdgePath = { 0, 1, 3, 2, 0, 4, 5, 1, 5, 7, 3, 7, 6, 2, 6, 4 };

        public bool IsHighlighted() {
            return isHighlighted;
        }

        private void Awake() {
            if (targetRenderer == null) {
                targetRenderer = GetComponent<Renderer>();
            }

            if (targetRenderer != null && targetRenderer.material.HasProperty("_Color")) {
                originalColor = targetRenderer.material.color;
            }
        }

        public void ShowHighlight() {
            if (isHighlighted)
                return;
            isHighlighted = true;
            if (outlineBounds != null) {
                RefreshOutline();
                return;
            }
            if (targetRenderer != null && targetRenderer.material.HasProperty("_Color")) {
                targetRenderer.material.color = highlightColor;
            }
        }

        public void HideHighlight() {
            if (!isHighlighted)
                return;
            isHighlighted = false;
            if (outlineBounds != null) {
                RefreshOutline();
                return;
            }
            if (targetRenderer != null && targetRenderer.material.HasProperty("_Color")) {
                targetRenderer.material.color = originalColor;
            }
        }

        public void SetInteractionHighlight(bool highlighted) {
            interactionHighlighted = highlighted;
            RefreshOutline();
        }

        private void RefreshOutline() {
            if (outlineBounds == null)
                return;

            bool visible = isActiveAndEnabled && (interactionHighlighted || isHighlighted);
            if (visible && outline == null) {
                if (outlineMaterial == null) {
                    Debug.LogError("ScentTarget nema priradeny material obrysu.", this);
                    return;
                }

                GameObject visual = new GameObject("Loot Outline");
                visual.transform.SetParent(transform, false);
                visual.layer = 2; // Ignore Raycast; obrys nie je dalsim cielom interakcie.
                outline = visual.AddComponent<LineRenderer>();
                outline.sharedMaterial = outlineMaterial;
                outline.useWorldSpace = true;
                outline.positionCount = outlinePoints.Length;
                outline.shadowCastingMode = ShadowCastingMode.Off;
                outline.receiveShadows = false;
                outline.lightProbeUsage = LightProbeUsage.Off;
                outline.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }

            if (outline == null)
                return;

            outline.enabled = visible;
            if (!visible)
                return;

            Color color = interactionHighlighted ? interactionColor : highlightColor;
            outline.startColor = outline.endColor = color;
            outline.startWidth = outline.endWidth = outlineWidth;
            Vector3 half = outlineBounds.size * 0.5f + Vector3.one * 0.002f;
            for (int i = 0; i < EdgePath.Length; i++) {
                int corner = EdgePath[i];
                Vector3 offset = new Vector3((corner & 1) == 0 ? -half.x : half.x,
                    (corner & 4) == 0 ? -half.y : half.y,
                    (corner & 2) == 0 ? -half.z : half.z);
                outlinePoints[i] = outlineBounds.transform.TransformPoint(outlineBounds.center + offset);
            }
            outline.SetPositions(outlinePoints);
        }

        private void LateUpdate() {
            if (outline != null && outline.enabled)
                RefreshOutline();
        }

        private void OnDisable() {
            interactionHighlighted = false;
            HideHighlight();
            if (outline != null)
                outline.enabled = false;
        }
    }
}
