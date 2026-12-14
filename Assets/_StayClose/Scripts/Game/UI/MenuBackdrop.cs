using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    // draw a solid background with a cutout that shows the scene camera
    public class MenuBackdrop : MaskableGraphic
    {
        [SerializeField] private Vector2 holeCenter = new Vector2(0.73f, 0.5f);
        [SerializeField, Range(0.05f, 0.45f)] private float holeRadius = 0.32f;
        private const float FallbackDuration = 1.6f;
        private static MenuBackdrop activeReveal;
        private Canvas menuCanvas;
        private RawImage screenshot;
        private float opening;
        private bool cameraDriven;

        internal bool IsReady { get; private set; }

        internal void RevealScene(string sceneName, Canvas canvas, RawImage preview)
        {
            menuCanvas = canvas;
            screenshot = preview;
            menuCanvas.transform.SetParent(null, false);
            DontDestroyOnLoad(menuCanvas.gameObject);
            activeReveal = this;
            StartCoroutine(LoadAndReveal(sceneName));
        }

        internal static MenuBackdrop ClaimForCamera()
        {
            if (activeReveal != null) activeReveal.cameraDriven = true;
            return activeReveal;
        }

        internal void SetProgress(float progress)
        {
            if (opening <= 0f && progress > 0f)
            {
                foreach (Transform child in menuCanvas.transform)
                    if (child != transform)
                        child.gameObject.SetActive(false);
            }

            opening = Mathf.Clamp01(progress);
            if (opening >= 1f)
                menuCanvas.enabled = false;
            SetVerticesDirty();
        }

        private IEnumerator LoadAndReveal(string sceneName)
        {
            SceneManager.sceneLoaded += ShowLiveScene;
            yield return SceneManager.LoadSceneAsync(sceneName);
            yield return null;
            IsReady = true;

            float elapsed = 0f;
            while (opening < 1f)
            {
                yield return null;
                if (cameraDriven) continue;
                elapsed += Time.unscaledDeltaTime;
                SetProgress(Mathf.SmoothStep(0f, 1f, elapsed / FallbackDuration));
            }
            Destroy(menuCanvas.gameObject);
        }

        private void ShowLiveScene(Scene scene, LoadSceneMode mode)
        {
            SceneManager.sceneLoaded -= ShowLiveScene;
            if (screenshot != null) screenshot.enabled = false;
        }

        protected override void OnPopulateMesh(VertexHelper vertices)
        {
            vertices.Clear();
            if (opening >= 1f) return;
            Rect bounds = rectTransform.rect;
            Vector2 center = new Vector2(bounds.xMin + bounds.width * holeCenter.x,
                bounds.yMin + bounds.height * holeCenter.y);
            float radius = Mathf.Min(bounds.height * holeRadius, bounds.width * 0.24f);
            // vonkajsie vrcholy sleduju obvod obdlznika, vnutorne tvoria kruh
            const int segmentsPerSide = 32;
            Vector2[] corners = { bounds.min, new Vector2(bounds.xMax, bounds.yMin),
                bounds.max, new Vector2(bounds.xMin, bounds.yMax) };
            float fullRadius = 0f;
            foreach (Vector2 corner in corners)
                fullRadius = Mathf.Max(fullRadius, Vector2.Distance(center, corner));
            radius = Mathf.Lerp(radius, fullRadius, opening);
            for (int side = 0; side < 4; side++)
            {
                for (int step = 0; step < segmentsPerSide; step++)
                {
                    Vector2 outer = Vector2.Lerp(corners[side], corners[(side + 1) % 4], (float)step / segmentsPerSide);
                    Vector2 inner = center + Vector2.ClampMagnitude(outer - center, radius);
                    vertices.AddVert(outer, color, Vector2.zero);
                    vertices.AddVert(inner, color, Vector2.zero);
                }
            }
            int count = segmentsPerSide * 4;
            for (int index = 0; index < count; index++)
            {
                int next = (index + 1) % count;
                vertices.AddTriangle(index * 2, index * 2 + 1, next * 2);
                vertices.AddTriangle(next * 2, index * 2 + 1, next * 2 + 1);
            }
        }

        protected override void OnDestroy()
        {
            SceneManager.sceneLoaded -= ShowLiveScene;
            if (activeReveal == this) activeReveal = null;
            base.OnDestroy();
        }
    }
}
