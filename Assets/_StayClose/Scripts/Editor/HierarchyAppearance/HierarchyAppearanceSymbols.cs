using UnityEngine;

namespace StayClose.EditorTools.HierarchyAppearance
{
    // Small original symbols on a shared 32-unit grid, rasterised at 4x for clean 16–20 px edges.
    // No fonts, packages or external image assets are required.
    internal static class HierarchyAppearanceSymbols
    {
        internal static Texture2D Create(string name)
        {
            var c = new Canvas();
            switch (name)
            {
                case "Forest": Pine(c, 9, 9, 13); Pine(c, 23, 8, 15); Pine(c, 16, 4, 20); break;
                case "Tree": Pine(c, 16, 3, 23); break;
                case "Leaf":
                    c.Polygon(true, 5, 26, 7, 13, 15, 6, 27, 4, 25, 17, 18, 24);
                    c.Stroke(false, 2, 7, 25, 23, 9); c.Stroke(false, 1.5f, 12, 20, 11, 13); c.Stroke(false, 1.5f, 17, 15, 23, 16); break;
                case "Rock":
                    c.Closed(3, 25, 5, 14, 13, 7, 24, 9, 29, 22, 24, 26);
                    c.Line(5, 14, 16, 16, 13, 7); c.Line(16, 16, 24, 9); c.Line(16, 16, 20, 26); break;
                case "Water":
                    for (var y = 9; y <= 25; y += 8) c.Line(3, y, 7, y - 2, 12, y + 2, 17, y - 2, 22, y + 2, 28, y - 1); break;
                case "Building":
                    c.Closed(5, 15, 16, 5, 27, 15); c.Line(8, 14, 8, 27, 24, 27, 24, 14);
                    c.Line(14, 27, 14, 19, 19, 19, 19, 27); c.Line(22, 10, 22, 5, 25, 5, 25, 13); break;
                case "Weather":
                    c.Circle(10, 11, 5); c.Circle(17, 8, 6); c.Circle(24, 12, 5); c.Polygon(true, 6, 11, 28, 11, 28, 17, 6, 17);
                    c.Line(10, 22, 8, 26); c.Line(18, 22, 16, 26); c.Line(26, 22, 24, 26); break;
                case "Fox": Fox(c, false); break;
                case "Cub": Fox(c, true); break;
                case "Hunter":
                    c.Polygon(true, 6, 13, 9, 6, 21, 6, 24, 13); c.Line(3, 14, 28, 14);
                    c.Line(11, 17, 11, 22, 16, 25, 22, 21, 22, 17); c.Line(6, 28, 10, 25, 22, 25, 27, 28);
                    c.Stroke(false, 2, 10, 11, 21, 11); break;
                case "Paw":
                    c.Circle(7, 13, 3); c.Circle(12, 7, 3); c.Circle(21, 7, 3); c.Circle(26, 13, 3);
                    c.Polygon(true, 8, 24, 10, 18, 16, 14, 22, 18, 24, 24, 20, 27, 16, 25, 12, 27); break;
                case "Den":
                    c.Closed(3, 27, 6, 15, 12, 7, 21, 5, 28, 16, 29, 27);
                    c.Line(10, 26, 10, 21, 13, 16, 19, 16, 23, 22, 23, 26); c.Line(4, 27, 28, 27); break;
                case "Food":
                    c.Circle(8, 7, 3); c.Circle(5, 11, 3); c.Circle(24, 25, 3); c.Circle(27, 21, 3);
                    c.Stroke(true, 6, 8, 11, 24, 22); break;
                case "Inventory":
                    c.Closed(7, 10, 25, 10, 27, 27, 5, 27); c.Line(11, 10, 11, 5, 21, 5, 21, 10);
                    c.Line(7, 16, 25, 16); c.Line(14, 15, 14, 20, 18, 20, 18, 15); break;
                case "Materials":
                    c.Stroke(true, 5, 6, 24, 24, 6); c.Stroke(true, 4, 8, 27, 26, 12);
                    c.Stroke(false, 1, 5, 24, 24, 5); c.Line(11, 20, 5, 17); c.Line(18, 13, 25, 17); break;
                case "Upgrade":
                    c.Polygon(true, 16, 4, 26, 14, 20, 14, 20, 27, 12, 27, 12, 14, 6, 14); break;
                case "Stealth":
                    c.Line(3, 16, 9, 10, 16, 8, 23, 10, 29, 16, 23, 22, 16, 24, 9, 22, 3, 16);
                    c.Circle(16, 16, 4); c.Stroke(false, 4, 6, 27, 26, 5); c.Line(5, 27, 26, 5); break;
                case "Scent":
                    c.Polygon(true, 4, 12, 13, 12, 9, 20); c.Line(9, 20, 9, 24, 14, 24);
                    c.Line(18, 8, 21, 12, 18, 16, 21, 20, 18, 24); c.Line(25, 5, 28, 10, 25, 15, 28, 20, 25, 26); break;
                case "Trap":
                    c.Line(3, 12, 6, 22, 26, 22, 29, 12); c.Line(4, 12, 28, 12);
                    for (var x = 7; x <= 25; x += 6) c.Polygon(true, x - 2, 12, x, 18, x + 2, 12);
                    c.Circle(16, 23, 3); c.Line(19, 26, 23, 28, 28, 26); break;
                case "Checkpoint":
                    c.Line(7, 28, 7, 4); c.Polygon(true, 9, 5, 27, 5, 23, 11, 27, 17, 9, 17); c.Line(3, 28, 12, 28); break;
                case "Quest":
                    c.Closed(8, 5, 24, 5, 24, 28, 8, 28); c.Line(12, 5, 12, 3, 20, 3, 20, 5);
                    c.Line(12, 13, 14, 15, 18, 10); c.Line(12, 20, 20, 20); c.Line(12, 24, 19, 24); break;
                case "Interact":
                    c.Closed(9, 27, 4, 19, 7, 16, 11, 20, 11, 7, 15, 7, 15, 16, 18, 11, 21, 13, 24, 14, 27, 17, 24, 27);
                    c.Line(15, 16, 15, 21); c.Line(20, 15, 19, 21); break;
                case "Save":
                    c.Closed(5, 5, 24, 5, 28, 9, 28, 27, 5, 27); c.Closed(10, 5, 21, 5, 21, 13, 10, 13);
                    c.Closed(10, 19, 23, 19, 23, 27, 10, 27); c.Line(18, 7, 18, 11); break;
                case "Time":
                    c.Ring(16, 16, 12); c.Line(16, 7, 16, 16, 22, 19); break;
                case "Health":
                    c.Polygon(true, 16, 27, 4, 15, 3, 10, 6, 5, 11, 4, 16, 9, 21, 4, 26, 5, 29, 10, 28, 15); break;
                case "Stamina":
                    c.Polygon(true, 18, 3, 7, 18, 15, 18, 12, 29, 26, 12, 18, 12); break;
                case "Story":
                    c.Closed(3, 6, 10, 5, 16, 8, 22, 5, 29, 6, 29, 26, 22, 25, 16, 28, 10, 25, 3, 26);
                    c.Line(16, 8, 16, 27); c.Line(7, 11, 12, 12); c.Line(7, 16, 12, 17); c.Line(21, 12, 25, 11); c.Line(21, 17, 25, 16); break;
                default: return null;
            }
            return c.Texture(name);
        }

        private static void Pine(Canvas c, float x, float top, float height)
        {
            var bottom = top + height;
            var half = height * .35f;
            c.Polygon(true, x, top, x - half * .65f, top + height * .4f, x - half * .35f, top + height * .4f,
                x - half, bottom - 4, x + half, bottom - 4, x + half * .35f, top + height * .4f, x + half * .65f, top + height * .4f);
            c.Stroke(true, 2, x, bottom - 4, x, bottom + 1);
        }

        private static void Fox(Canvas c, bool cub)
        {
            if (cub)
            {
                c.Polygon(true, 6, 5, 13, 9, 19, 9, 26, 5, 26, 18, 23, 24, 16, 28, 9, 24, 6, 18);
                c.Circle(10, 16, 1.7f, false); c.Circle(22, 16, 1.7f, false);
                c.Polygon(false, 12, 21, 20, 21, 16, 25); c.Stroke(false, 1.5f, 8, 9, 9, 12); c.Stroke(false, 1.5f, 24, 9, 23, 12);
            }
            else
            {
                c.Polygon(true, 3, 3, 12, 9, 20, 9, 29, 3, 27, 17, 29, 19, 16, 29, 3, 19, 5, 17);
                c.Stroke(false, 2, 8, 15, 12, 17); c.Stroke(false, 2, 20, 17, 24, 15);
                c.Polygon(false, 13, 23, 19, 23, 16, 26); c.Polygon(false, 6, 7, 8, 12, 10, 10); c.Polygon(false, 26, 7, 24, 12, 22, 10);
            }
        }

        private sealed class Canvas
        {
            private const int Size = 32;
            private const int Scale = 4;
            private const int Resolution = Size * Scale;
            private readonly bool[] coverage = new bool[Resolution * Resolution];

            internal void Line(params float[] xy) => Stroke(true, 1.8f, xy);

            internal void Closed(params float[] xy)
            {
                Line(xy);
                Stroke(true, 1.8f, xy[xy.Length - 2], xy[xy.Length - 1], xy[0], xy[1]);
            }

            internal void Stroke(bool ink, float width, params float[] xy)
            {
                for (var i = 0; i + 3 < xy.Length; i += 2)
                {
                    var a = new Vector2(xy[i], xy[i + 1]); var b = new Vector2(xy[i + 2], xy[i + 3]);
                    var delta = b - a; var radius = width * .5f;
                    Paint(Mathf.Min(a.x, b.x) - radius, Mathf.Min(a.y, b.y) - radius,
                        Mathf.Max(a.x, b.x) + radius, Mathf.Max(a.y, b.y) + radius, ink, point =>
                        {
                            var t = delta.sqrMagnitude > 0 ? Mathf.Clamp01(Vector2.Dot(point - a, delta) / delta.sqrMagnitude) : 0;
                            return (point - (a + delta * t)).sqrMagnitude <= radius * radius;
                        });
                }
            }

            internal void Circle(float x, float y, float radius, bool ink = true) =>
                Paint(x - radius, y - radius, x + radius, y + radius, ink, p => (p - new Vector2(x, y)).sqrMagnitude <= radius * radius);

            internal void Ring(float x, float y, float radius)
            {
                Circle(x, y, radius); Circle(x, y, radius - 1.8f, false);
            }

            internal void Polygon(bool ink, params float[] xy)
            {
                Paint(0, 0, Size, Size, ink, point =>
                {
                    var inside = false;
                    for (int i = 0, j = xy.Length - 2; i < xy.Length; j = i, i += 2)
                        if ((xy[i + 1] > point.y) != (xy[j + 1] > point.y) &&
                            point.x < (xy[j] - xy[i]) * (point.y - xy[i + 1]) / (xy[j + 1] - xy[i + 1]) + xy[i]) inside = !inside;
                    return inside;
                });
            }

            private void Paint(float left, float top, float right, float bottom, bool ink, System.Func<Vector2, bool> contains)
            {
                var x0 = Mathf.Clamp(Mathf.FloorToInt(left * Scale), 0, Resolution);
                var y0 = Mathf.Clamp(Mathf.FloorToInt(top * Scale), 0, Resolution);
                var x1 = Mathf.Clamp(Mathf.CeilToInt(right * Scale), 0, Resolution);
                var y1 = Mathf.Clamp(Mathf.CeilToInt(bottom * Scale), 0, Resolution);
                for (var y = y0; y < y1; y++)
                    for (var x = x0; x < x1; x++)
                        if (contains(new Vector2((x + .5f) / Scale, (y + .5f) / Scale))) coverage[y * Resolution + x] = ink;
            }

            internal Texture2D Texture(string name)
            {
                var pixels = new Color[Size * Size];
                for (var y = 0; y < Size; y++)
                    for (var x = 0; x < Size; x++)
                    {
                        var covered = 0;
                        for (var sy = 0; sy < Scale; sy++)
                            for (var sx = 0; sx < Scale; sx++)
                                if (coverage[(y * Scale + sy) * Resolution + x * Scale + sx]) covered++;
                        pixels[(Size - 1 - y) * Size + x] = new Color(1, 1, 1, covered / (float)(Scale * Scale));
                    }
                var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true)
                { name = "StayClose " + name, hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                texture.SetPixels(pixels); texture.Apply(false, false);
                return texture;
            }
        }
    }
}
