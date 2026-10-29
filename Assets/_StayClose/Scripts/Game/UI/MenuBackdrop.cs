using UnityEngine;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    // Jednofarebne pozadie s otvorom, cez ktory priamo vidiet kameru sceny.
    public class MenuBackdrop : MaskableGraphic
    {
        [SerializeField] private Vector2 holeCenter = new Vector2(0.73f, 0.5f);
        [SerializeField, Range(0.05f, 0.45f)] private float holeRadius = 0.32f;

        protected override void OnPopulateMesh(VertexHelper vertices)
        {
            vertices.Clear();
            Rect bounds = rectTransform.rect;
            Vector2 center = new Vector2(bounds.xMin + bounds.width * holeCenter.x,
                bounds.yMin + bounds.height * holeCenter.y);
            float radius = Mathf.Min(bounds.height * holeRadius, bounds.width * 0.24f);
            // Vonkajsie vrcholy sleduju obvod obdlznika, vnutorne tvoria kruh.
            const int segmentsPerSide = 32;
            Vector2[] corners = { bounds.min, new Vector2(bounds.xMax, bounds.yMin),
                bounds.max, new Vector2(bounds.xMin, bounds.yMax) };
            for (int side = 0; side < 4; side++)
            {
                for (int step = 0; step < segmentsPerSide; step++)
                {
                    Vector2 outer = Vector2.Lerp(corners[side], corners[(side + 1) % 4], (float)step / segmentsPerSide);
                    Vector2 inner = center + (outer - center).normalized * radius;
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
    }
}
