using UnityEngine;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    public abstract class ActionIcon : MonoBehaviour
    {
        public const float Size = 96f;

        private const int CircleResolution = 128;
        private const float RingThickness = 4f;
        private static readonly Color DisabledColor = new Color(0.45f, 0.45f, 0.45f, 0.9f);
        private static readonly Color ShadeColor = new Color(0f, 0f, 0f, 0.45f);
        private static Sprite filledCircle;
        private static Sprite ringCircle;

        private Image background;
        private Image shade;
        private Text label;
        private CanvasGroup keycap;
        private Text caption;
        private Color backgroundColor;
        private Color textColor;
        private bool wasCoolingDown;
        private float readyPop;
        private const float ReadyPopDuration = 0.45f;

        public RectTransform Frame { get; private set; }

        protected internal abstract bool IsShown { get; }

        protected abstract void Refresh();

        protected static T Build<T>(Transform parent, Font font, InventoryPanel style, string key, string captionText) where T : ActionIcon
        {
            filledCircle ??= CreateCircleSprite(-1f);
            ringCircle ??= CreateCircleSprite(CircleResolution * 0.5f - 1f - RingThickness);

            var holder = new GameObject(typeof(T).Name, typeof(RectTransform));
            holder.transform.SetParent(parent, false);

            RectTransform frame = UIFactory.Box("Frame", holder.transform, Vector2.zero, new Vector2(Size, Size), style.BackgroundColor, false);
            RectTransform shade = UIFactory.Box("Shade", frame, Vector2.zero, new Vector2(Size, Size), ShadeColor, false);
            RectTransform ring = UIFactory.Box("Ring", frame, Vector2.zero, new Vector2(Size, Size), style.FrameColor, false);
            ring.GetComponent<Image>().sprite = ringCircle;

            var icon = holder.AddComponent<T>();
            icon.Frame = frame;
            icon.backgroundColor = style.BackgroundColor;
            icon.textColor = style.TextColor;
            icon.background = frame.GetComponent<Image>();
            icon.background.sprite = filledCircle;
            icon.shade = shade.GetComponent<Image>();
            icon.shade.sprite = filledCircle;
            icon.shade.type = Image.Type.Filled;
            icon.shade.fillMethod = Image.FillMethod.Radial360;
            icon.shade.fillOrigin = (int)Image.Origin360.Top;
            icon.label = UIFactory.Label(frame, font, string.Empty, Vector2.zero, new Vector2(Size, Size), 34, TextAnchor.MiddleCenter, FontStyle.Bold);
            icon.keycap = ControlIcons.Create(frame, key, 44f, font).gameObject.AddComponent<CanvasGroup>();
            icon.caption = UIFactory.Label(frame, font, captionText, new Vector2(0f, -Size / 2f - 22f), new Vector2(170f, 40f), 16);
            icon.caption.color = style.TextColor;
            return icon;
        }

        protected void Show(bool available, float remaining = 0f, float cooldown = 0f)
        {
            // the icon pops and glows once when the ability is ready again
            bool coolingDown = remaining > 0f;
            if (wasCoolingDown && !coolingDown && available) readyPop = ReadyPopDuration;
            wasCoolingDown = coolingDown;
            background.color = available ? backgroundColor : DisabledColor;
            keycap.alpha = available ? 1f : 0.55f;
            if (keycap.gameObject.activeSelf == coolingDown) keycap.gameObject.SetActive(!coolingDown);
            label.color = available ? textColor : Color.white;
            label.text = coolingDown ? Mathf.CeilToInt(remaining) + " s" : string.Empty;
            shade.fillAmount = cooldown > 0f ? remaining / cooldown : 0f;
        }

        internal void Place(int column, int row)
        {
            const float spacing = Size + 60f;
            var holder = (RectTransform)transform;
            holder.anchorMin = holder.anchorMax = Vector2.zero;
            holder.anchoredPosition = new Vector2(80f + column * spacing, 108f + row * spacing);
        }

        protected void SetCaption(string text) => caption.text = text;

        private void LateUpdate()
        {
            bool shown = IsShown;
            if (Frame.gameObject.activeSelf != shown)
                Frame.gameObject.SetActive(shown);
            if (shown)
                Refresh();
            AnimateReady(shown);
        }

        private void AnimateReady(bool shown)
        {
            if (readyPop <= 0f)
            {
                if (Frame.localScale.x != 1f) Frame.localScale = Vector3.one;
                return;
            }
            readyPop = shown ? readyPop - Time.unscaledDeltaTime : 0f;
            float progress = 1f - Mathf.Clamp01(readyPop / ReadyPopDuration);
            // up to 1.3 times bigger and back, with a bright flash at the start
            float scale = 1f + 0.3f * Mathf.Sin(progress * Mathf.PI);
            Frame.localScale = Vector3.one * scale;
            if (shown) background.color = Color.Lerp(background.color, Color.white, 1f - progress);
        }

        private static Sprite CreateCircleSprite(float holeRadius)
        {
            var texture = new Texture2D(CircleResolution, CircleResolution, TextureFormat.RGBA32, false);
            var pixels = new Color32[CircleResolution * CircleResolution];
            float center = (CircleResolution - 1) * 0.5f;
            float outerRadius = CircleResolution * 0.5f - 1f;
            for (int y = 0; y < CircleResolution; y++)
            {
                for (int x = 0; x < CircleResolution; x++)
                {
                    float distance = new Vector2(x - center, y - center).magnitude;
                    float alpha = Mathf.Clamp01(outerRadius - distance) * Mathf.Clamp01(distance - holeRadius);
                    pixels[y * CircleResolution + x] = new Color32(255, 255, 255, (byte)(255f * alpha));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, CircleResolution, CircleResolution), Vector2.one * 0.5f);
        }
    }
}
