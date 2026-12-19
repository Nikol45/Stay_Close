using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    // Krúžok nad korisťou a poľovníkom v štýle herných ikon: tmavý kruh, krémový okraj a znak v strede.
    [RequireComponent(typeof(Canvas))]
    internal sealed class DetectionIndicator : Graphic
    {
        private enum Mode { Suspicion, Alarm, Search, CallCheck }

        private const float Diameter = 32f;
        private const int CircleSegments = 48;
        private const float GlyphResolution = 3f;
        private const float SpottedDuration = 0.35f;

        private static readonly Color32 Background = new Color32(20, 18, 15, 215);
        private static readonly Color32 Rim = new Color32(235, 225, 200, 160);
        private static readonly Color32 Track = new Color32(255, 255, 255, 40);
        private static readonly Color32 Cream = new Color32(245, 238, 220, 255);
        private static readonly Color32 Amber = new Color32(255, 200, 70, 255);
        private static readonly Color32 Orange = new Color32(242, 128, 40, 255);
        private static readonly Color32 Red = new Color32(222, 62, 50, 255);

        private Transform actor;
        private Collider body;
        private Renderer[] modelRenderers;
        private Canvas worldCanvas;
        private Text glyph;
        private Mode mode;
        private float progress;
        private float spotted;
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
            indicator.glyph = CreateGlyph(visual.transform);
            indicator.UpdateGlyph();
            if (throughWalls)
            {
                // the default UI material with the depth test turned off, walls do not hide the circle
                if (throughWallsMaterial == null)
                {
                    throughWallsMaterial = new Material(Canvas.GetDefaultCanvasMaterial());
                    throughWallsMaterial.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);
                }
                indicator.material = throughWallsMaterial;
                indicator.glyph.material = throughWallsMaterial;
            }
            return indicator;
        }

        // the font is drawn larger and scaled down, so the sign stays sharp
        private static Text CreateGlyph(Transform parent)
        {
            var holder = new GameObject("Glyph", typeof(RectTransform));
            holder.layer = parent.gameObject.layer;
            holder.transform.SetParent(parent, false);
            var text = holder.AddComponent<Text>();
            text.font = UIFonts.Heading != null ? UIFonts.Heading : UIFonts.Bold;
            text.fontSize = Mathf.RoundToInt(22f * GlyphResolution);
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            text.rectTransform.sizeDelta = Vector2.one * Diameter * GlyphResolution;
            text.rectTransform.anchoredPosition = new Vector2(0f, 1f);
            text.rectTransform.localScale = Vector3.one / GlyphResolution;
            return text;
        }

        // suspicion of prey or the hunter, a full value means the prey flees or the hunter saw the mother
        internal void Show(float value) => Show(value >= 1f ? Mode.Alarm : Mode.Suspicion, Mathf.Clamp01(value));

        // the hunter lost the mother and looks for her, the ring empties as the search runs out
        internal void ShowSearch(float remaining) => Show(Mode.Search, Mathf.Clamp01(remaining));

        // the hunter checks a sound made by the cub, not the mother
        internal void ShowCallCheck(float value) => Show(Mode.CallCheck, Mathf.Clamp01(value));

        private void Show(Mode next, float value)
        {
            if (next == Mode.Alarm && mode != Mode.Alarm) spotted = SpottedDuration;
            if (mode != next || !Mathf.Approximately(progress, value))
            {
                mode = next;
                progress = value;
                SetVerticesDirty();
                UpdateGlyph();
            }
            if (!gameObject.activeSelf)
                gameObject.SetActive(true);
        }

        internal void Hide() => gameObject.SetActive(false);

        private Color32 SuspicionColor => progress < 0.5f
            ? Color32.Lerp(Amber, Orange, progress * 2f)
            : Color32.Lerp(Orange, Red, (progress - 0.5f) * 2f);

        private void UpdateGlyph()
        {
            glyph.enabled = mode != Mode.CallCheck;
            switch (mode)
            {
                case Mode.Alarm:
                    glyph.text = "!";
                    glyph.color = Cream;
                    break;
                case Mode.Search:
                    glyph.text = "?";
                    glyph.color = Red;
                    break;
                case Mode.Suspicion:
                    glyph.text = "?";
                    glyph.color = SuspicionColor;
                    break;
            }
        }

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
            switch (mode)
            {
                case Mode.Alarm:
                    AddArc(vertices, Vector2.zero, 0f, 16f, 0f, 1f, Rim);
                    AddArc(vertices, Vector2.zero, 0f, 14.8f, 0f, 1f, Red);
                    break;
                case Mode.Search:
                    AddBase(vertices, Red);
                    AddArc(vertices, Vector2.zero, 11f, 14f, 0f, progress, Red);
                    break;
                case Mode.CallCheck:
                    AddBase(vertices, Orange);
                    AddArc(vertices, Vector2.zero, 11f, 14f, 0f, progress, Orange);
                    AddSoundWaves(vertices, Orange);
                    break;
                default:
                    AddBase(vertices, Rim);
                    AddArc(vertices, Vector2.zero, 11f, 14f, 0f, progress, SuspicionColor);
                    break;
            }
        }

        // dark circle with a thin rim and an empty track for the progress ring
        private static void AddBase(VertexHelper vertices, Color32 rim)
        {
            AddArc(vertices, Vector2.zero, 0f, 16f, 0f, 1f, rim);
            AddArc(vertices, Vector2.zero, 0f, 14.8f, 0f, 1f, Background);
            AddArc(vertices, Vector2.zero, 11f, 14f, 0f, 1f, Track);
        }

        // a dot with three short arcs, the sign of a sound
        private static void AddSoundWaves(VertexHelper vertices, Color32 color)
        {
            var source = new Vector2(-3.5f, 0f);
            AddArc(vertices, source, 0f, 1.8f, 0f, 1f, color);
            for (int i = 0; i < 3; i++)
            {
                float radius = 4f + i * 2.6f;
                AddArc(vertices, source, radius, radius + 1.3f, 0.15f, 0.2f, color);
            }
        }

        // start and fraction are parts of a full turn, measured clockwise from the top
        private static void AddArc(VertexHelper vertices, Vector2 center, float innerRadius, float outerRadius,
            float start, float fraction, Color32 color)
        {
            if (fraction <= 0f)
                return;

            int first = vertices.currentVertCount;
            int segments = Mathf.Max(2, Mathf.CeilToInt(fraction * CircleSegments));
            for (int i = 0; i <= segments; i++)
            {
                float angle = 2f * Mathf.PI * (start + fraction * i / segments);
                var direction = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
                vertices.AddVert(center + direction * innerRadius, color, Vector2.zero);
                vertices.AddVert(center + direction * outerRadius, color, Vector2.zero);

                if (i == 0)
                    continue;
                int previous = first + (i - 1) * 2;
                vertices.AddTriangle(previous, previous + 1, previous + 3);
                if (innerRadius > 0f)
                    vertices.AddTriangle(previous, previous + 3, previous + 2);
            }
        }
    }
}
