using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    [RequireComponent(typeof(Canvas))]
    internal sealed class DetectionIndicator : Graphic
    {
        private const float Diameter = 32f;
        private const int CircleSegments = 40;
        private static readonly Color32 Outline = new Color32(51, 32, 20, 255);
        private static readonly Color32 Yellow = new Color32(255, 210, 46, 255);
        private static readonly Color32 Red = new Color32(234, 45, 45, 255);

        private Transform actor;
        private Collider body;
        private Renderer[] modelRenderers;
        private Canvas worldCanvas;
        private float progress;
        private float spotted;
        private const float SpottedDuration = 0.35f;
        private static Material throughWallsMaterial;

        internal static DetectionIndicator Create(Transform actor, Collider body, bool throughWalls = false)
        {
            var visual = new GameObject("Detection indicator", typeof(RectTransform), typeof(Canvas), typeof(CanvasRenderer));
            SceneManager.MoveGameObjectToScene(visual, actor.gameObject.scene);
            visual.layer = actor.gameObject.layer;
            Canvas canvas = visual.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var indicator = visual.AddComponent<DetectionIndicator>();
            indicator.actor = actor;
            indicator.body = body;
            indicator.modelRenderers = actor.GetComponentsInChildren<Renderer>();
            indicator.worldCanvas = canvas;
            indicator.raycastTarget = false;
            indicator.rectTransform.sizeDelta = Vector2.one * Diameter;
            if (throughWalls)
            {
                // the default UI material with the depth test turned off, walls do not hide the circle
                if (throughWallsMaterial == null)
                {
                    throughWallsMaterial = new Material(Canvas.GetDefaultCanvasMaterial());
                    throughWallsMaterial.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);
                }
                indicator.material = throughWallsMaterial;
            }
            return indicator;
        }

        internal void Show(float value)
        {
            if (progress != value)
            {
                // the full circle snaps big for a moment, the hunter has seen the mother
                if (value >= 1f && progress < 1f) spotted = SpottedDuration;
                progress = value;
                SetVerticesDirty();
            }
            if (!gameObject.activeSelf)
                gameObject.SetActive(true);
        }

        internal void Hide() => gameObject.SetActive(false);

        private void LateUpdate()
        {
            Camera camera = Camera.main;
            if (camera == null || actor == null)
            {
                worldCanvas.enabled = false;
                return;
            }

            Vector3 position = actor.position;
            float modelTop = float.NegativeInfinity;
            foreach (Renderer model in modelRenderers)
            {
                if ((model is MeshRenderer or SkinnedMeshRenderer)
                    && model != null && model.enabled && model.gameObject.activeInHierarchy)
                    modelTop = Mathf.Max(modelTop, model.bounds.max.y);
            }
            if (!float.IsNegativeInfinity(modelTop))
                position.y = modelTop;
            else if (body != null && body.enabled)
                position.y = body.bounds.max.y;

            Transform view = camera.transform;
            float depth = Vector3.Dot(position - view.position, view.forward);
            worldCanvas.enabled = depth > camera.nearClipPlane;
            if (!worldCanvas.enabled)
                return;

            float viewHeight = camera.orthographic ? 2f * camera.orthographicSize
                : 2f * depth * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float worldSize = Mathf.Clamp(viewHeight * 0.028f, 0.12f, 0.7f);
            position.y += worldSize * 0.7f;
            rectTransform.SetPositionAndRotation(position, view.rotation);
            float pop = 1f;
            if (spotted > 0f)
            {
                spotted = Mathf.Max(0f, spotted - Time.unscaledDeltaTime);
                pop += 0.9f * spotted / SpottedDuration;
            }
            rectTransform.localScale = Vector3.one * (worldSize * pop / Diameter);
        }

        protected override void OnPopulateMesh(VertexHelper vertices)
        {
            vertices.Clear();
            AddArc(vertices, 0f, 16f, 1f, Outline);
            AddArc(vertices, 0f, 14f, 1f, progress >= 1f ? Red : Yellow);
            if (progress > 0f && progress < 1f)
                AddArc(vertices, 8f, 14f, progress, Red);
        }

        private static void AddArc(VertexHelper vertices, float innerRadius, float outerRadius, float fraction, Color32 color)
        {
            int start = vertices.currentVertCount;
            int segments = Mathf.CeilToInt(fraction * CircleSegments);
            for (int i = 0; i <= segments; i++)
            {
                float angle = 2f * Mathf.PI * Mathf.Min(fraction, i / (float)CircleSegments);
                var direction = new Vector3(Mathf.Sin(angle), Mathf.Cos(angle), 0f);
                vertices.AddVert(direction * innerRadius, color, Vector2.zero);
                vertices.AddVert(direction * outerRadius, color, Vector2.zero);

                if (i == 0)
                    continue;
                int previous = start + (i - 1) * 2;
                vertices.AddTriangle(previous, previous + 1, previous + 3);
                if (innerRadius > 0f)
                    vertices.AddTriangle(previous, previous + 3, previous + 2);
            }
        }
    }
}
