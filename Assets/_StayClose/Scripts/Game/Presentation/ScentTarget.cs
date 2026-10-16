// umožňuje zvýrazniť objekt pomocou čuchu

using UnityEngine;
using StayClose.Game.Core;

namespace StayClose.Game.Presentation
{
    public class ScentTarget : MonoBehaviour
    {
        [SerializeField]
        private Renderer targetRenderer;
        [SerializeField]
        private Color highlightColor = Color.green;

        private Color originalColor;
        private bool isHighlighted;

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
            if (targetRenderer != null && targetRenderer.material.HasProperty("_Color")) {
                targetRenderer.material.color = highlightColor;
            }
        }

        public void HideHighlight() {
            if (!isHighlighted)
                return;
            isHighlighted = false;
            if (targetRenderer != null && targetRenderer.material.HasProperty("_Color")) {
                targetRenderer.material.color = originalColor;
            }
        }
    }
}
