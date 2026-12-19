using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    // One keyboard and mouse style for the den, objectives and controls.
    internal static class ControlIcons
    {
        private enum MousePart { Move, Left, Right, Middle, Wheel }

        private const int SpriteSize = 64;
        private const float ShortcutSpacing = 3f;
        private static readonly Color Ink = new Color(0.12f, 0.12f, 0.1f);
        private static readonly Color MouseBody = new Color(0.85f, 0.83f, 0.77f);
        private static readonly Color KeyColor = new Color(1f, 1f, 1f, 0.8f);
        internal static readonly Color Highlight = new Color(1f, 0.74f, 0.31f);
        private static readonly Color MouseHighlight = new Color(1f, 0.42f, 0.04f);
        private static readonly Color MouseWheel = new Color(0.62f, 0.6f, 0.55f);
        private const float MouseScale = 1.6f;
        private static readonly Dictionary<MousePart, Sprite> mouseSprites = new Dictionary<MousePart, Sprite>();
        private static Sprite keySprite;
        private static Sprite gamepadButtonSprite;

        internal static RectTransform Create(Transform parent, string input, float size, Font font = null)
        {
            MousePart? mouse = input switch
            {
                "MouseMove" => MousePart.Move,
                "MouseLeft" => MousePart.Left,
                "MouseRight" => MousePart.Right,
                "MouseMiddle" => MousePart.Middle,
                "MouseWheel" => MousePart.Wheel,
                _ => null
            };
            string key = input switch
            {
                "Space" => "Medzerník",
                "LeftStick" => "Ľ. páčka",
                "GamepadA" => "A",
                _ => input
            };
            bool arrow = key is "↑" or "←" or "↓" or "→";
            if (arrow) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (mouse.HasValue) size *= MouseScale;
            RectTransform cap = UIFactory.Box(input, parent, Vector2.zero, Vector2.one * size,
                mouse.HasValue ? Color.clear : KeyColor, false);
            Image background = cap.GetComponent<Image>();
            keySprite ??= CreateRoundedSquare(12f);
            if (input == "GamepadA")
            {
                gamepadButtonSprite ??= CreateRoundedSquare(31f);
                background.sprite = gamepadButtonSprite;
            }
            else
            {
                background.sprite = keySprite;
                background.type = Image.Type.Sliced;
            }
            cap.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1.5f, -1.5f);

            if (mouse.HasValue)
            {
                if (!mouseSprites.TryGetValue(mouse.Value, out Sprite sprite))
                {
                    sprite = CreateMouseSprite(mouse.Value);
                    mouseSprites.Add(mouse.Value, sprite);
                }
                Image glyph = UIFactory.Box("Mouse", cap, Vector2.zero, Vector2.one * size, Color.white, false)
                    .GetComponent<Image>();
                glyph.sprite = sprite;
                glyph.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1.5f, -1.5f);
            }
            else
            {
                Text label = UIFactory.Label(cap, font, key, Vector2.zero, cap.sizeDelta, Mathf.RoundToInt(size * 0.59f),
                    TextAnchor.MiddleCenter, arrow ? FontStyle.Normal : FontStyle.Bold);
                label.color = Ink;
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.verticalOverflow = VerticalWrapMode.Overflow;
                if (key.Length > 1)
                {
                    float width = Mathf.Max(size, Mathf.Ceil(label.preferredWidth) + size * 0.36f);
                    cap.sizeDelta = label.rectTransform.sizeDelta = new Vector2(width, size);
                }
            }
            return cap;
        }

        // A wide key in the same style with the action on it and the key's name below, for big prompts.
        internal static RectTransform CreateActionKey(Transform parent, string action, string keyName, Vector2 size,
            Font font = null)
        {
            RectTransform cap = UIFactory.Box(action, parent, Vector2.zero, size, KeyColor, false);
            Image background = cap.GetComponent<Image>();
            keySprite ??= CreateRoundedSquare(12f);
            background.sprite = keySprite;
            background.type = Image.Type.Sliced;
            cap.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(2.5f, -2.5f);

            Text title = UIFactory.Label(cap, font, action, new Vector2(0f, size.y * 0.1f), new Vector2(size.x, size.y * 0.6f),
                Mathf.RoundToInt(size.y * 0.46f), TextAnchor.MiddleCenter, FontStyle.Bold);
            title.color = Ink;
            Text name = UIFactory.Label(cap, font, keyName, new Vector2(0f, -size.y * 0.29f), new Vector2(size.x, size.y * 0.3f),
                Mathf.RoundToInt(size.y * 0.19f));
            name.color = new Color(Ink.r, Ink.g, Ink.b, 0.6f);
            title.horizontalOverflow = name.horizontalOverflow = HorizontalWrapMode.Overflow;
            title.verticalOverflow = name.verticalOverflow = VerticalWrapMode.Overflow;
            return cap;
        }

        // A space separates inputs. Plus, slash and hyphen can join inputs without a keycap.
        internal static RectTransform CreateShortcut(Transform parent, string shortcut, float size, Font font = null)
        {
            var root = new GameObject("Shortcut", typeof(RectTransform), typeof(LayoutElement)).GetComponent<RectTransform>();
            root.SetParent(parent, false);
            float width = 0f;
            foreach (string input in shortcut.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                RectTransform part = input is "+" or "/" or "-"
                    ? UIFactory.Label(root, font, input, Vector2.zero, new Vector2(size * 0.45f, size),
                        Mathf.RoundToInt(size * 0.7f)).rectTransform
                    : Create(root, input, size, font);
                part.anchorMin = part.anchorMax = new Vector2(0f, 0.5f);
                part.pivot = new Vector2(0f, 0.5f);
                part.anchoredPosition = new Vector2(width, 0f);
                width += part.sizeDelta.x + ShortcutSpacing;
            }
            root.sizeDelta = new Vector2(Mathf.Max(0f, width - ShortcutSpacing), size);
            var layout = root.GetComponent<LayoutElement>();
            layout.preferredWidth = root.sizeDelta.x;
            layout.preferredHeight = size;
            return root;
        }

        // Instructions may begin with [shortcut], followed by the player-facing text.
        internal static string ExtractShortcut(ref string instruction)
        {
            if (string.IsNullOrEmpty(instruction) || instruction[0] != '[') return null;
            int end = instruction.IndexOf(']');
            if (end <= 1) return null;

            string shortcut = instruction.Substring(1, end - 1);
            instruction = instruction.Substring(end + 1).TrimStart();
            return shortcut;
        }

        // White rounded square. A positive thickness gives the den its hold ring.
        internal static Sprite CreateRoundedSquare(float radius, float thickness = 0f)
        {
            var pixels = new Color32[SpriteSize * SpriteSize];
            for (int y = 0; y < SpriteSize; y++)
            for (int x = 0; x < SpriteSize; x++)
            {
                float distance = RoundedDistance(PixelPoint(x, y), new Vector2(31f, 31f), radius);
                float alpha = Mathf.Clamp01(0.5f - distance);
                if (thickness > 0f) alpha *= Mathf.Clamp01(distance + thickness + 0.5f);
                pixels[y * SpriteSize + x] = new Color(1f, 1f, 1f, alpha);
            }
            return CreateSprite(pixels, new Vector4(14f, 14f, 14f, 14f));
        }

        private static Sprite CreateMouseSprite(MousePart part)
        {
            var pixels = new Color32[SpriteSize * SpriteSize];
            bool wheelSelected = part is MousePart.Middle or MousePart.Wheel;
            Vector2 wheelSize = wheelSelected ? new Vector2(7f, 10f) : new Vector2(5f, 8f);
            for (int y = 0; y < SpriteSize; y++)
            for (int x = 0; x < SpriteSize; x++)
            {
                Vector2 point = PixelPoint(x, y);
                float body = RoundedDistance(point, new Vector2(18f, 26f), 14f);
                float wheel = RoundedDistance(point - new Vector2(0f, 13f), wheelSize, 4f);
                bool selectedButton = point.y > 4f
                    && ((part == MousePart.Left && point.x < 0f) || (part == MousePart.Right && point.x > 0f));
                bool seam = Mathf.Abs(point.y - 4f) < 1.6f || (point.y > 4f && Mathf.Abs(point.x) < 1.5f);
                Color fill = Color.Lerp(selectedButton ? MouseHighlight : MouseBody, Ink, Mathf.Clamp01(body + 4f));
                if (seam) fill = Ink;
                if (wheel <= 0f)
                    fill = wheel > -1.5f ? Ink : wheelSelected ? MouseHighlight : MouseWheel;
                fill.a = Mathf.Clamp01(0.5f - body);

                if (part == MousePart.Wheel && InScrollArrows(point))
                    fill = Ink;
                pixels[y * SpriteSize + x] = fill;
            }
            return CreateSprite(pixels);
        }

        // Up and down chevrons distinguish scrolling from a middle click.
        private static bool InScrollArrows(Vector2 point)
        {
            float x = Mathf.Abs(point.x - 25f);
            float y = Mathf.Abs(point.y);
            return x < 5f && Mathf.Abs(y - (12f - x)) < 1.7f;
        }

        private static Vector2 PixelPoint(int x, int y) => new Vector2(x + 0.5f, y + 0.5f) - Vector2.one * (SpriteSize / 2f);

        private static float RoundedDistance(Vector2 point, Vector2 halfSize, float radius)
        {
            Vector2 corner = new Vector2(Mathf.Abs(point.x), Mathf.Abs(point.y)) - halfSize + Vector2.one * radius;
            var outside = new Vector2(Mathf.Max(corner.x, 0f), Mathf.Max(corner.y, 0f));
            return outside.magnitude + Mathf.Min(Mathf.Max(corner.x, corner.y), 0f) - radius;
        }

        private static Sprite CreateSprite(Color32[] pixels, Vector4 border = default)
        {
            var texture = new Texture2D(SpriteSize, SpriteSize, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0f, 0f, SpriteSize, SpriteSize), Vector2.one * 0.5f,
                200f, 0, SpriteMeshType.FullRect, border);
        }
    }
}
