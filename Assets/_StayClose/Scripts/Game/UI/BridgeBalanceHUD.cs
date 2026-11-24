using UnityEngine;

namespace StayClose.Game.UI
{
    internal sealed class BridgeBalanceHUD
    {
        private readonly RectTransform panel;
        private readonly RectTransform marker;

        internal BridgeBalanceHUD(Canvas canvas, Font font)
        {
            panel = UIFactory.Box("Bridge Balance", canvas.transform, Vector2.zero,
                new Vector2(528f, 76f), Color.clear, false);
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0f);
            panel.pivot = new Vector2(0.5f, 0f);
            panel.anchoredPosition = new Vector2(0f, 28f);
            RectTransform track = UIFactory.Box("Balance Track", panel, new Vector2(0f, 17f),
                new Vector2(470f, 3f), UIFactory.TextColor, false);
            marker = UIFactory.Box("Balance Marker", track, Vector2.zero, new Vector2(10f, 24f), UIFactory.TextColor, false);
            UIFactory.Border(marker, UIFactory.WindowColor, 1f);

            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            UIFactory.Label(panel, font, "A / D - rovnováha    W - zakrádanie",
                new Vector2(0f, -18f), new Vector2(504f, 26f), 19);
            panel.gameObject.SetActive(false);
        }

        internal void Refresh(bool visible, float balance)
        {
            if (panel == null) return;
            if (panel.gameObject.activeSelf != visible) panel.gameObject.SetActive(visible);
            if (!visible) return;

            UIFactory.FitToCanvas(panel, 56f);
            float x = TrackPosition(balance);
            marker.anchorMin = marker.anchorMax = new Vector2(x, 0.5f);
            marker.anchoredPosition = Vector2.zero;
        }

        private static float TrackPosition(float balance) => Mathf.InverseLerp(-1f, 1f, balance);

        internal void Destroy()
        {
            if (panel != null) Object.Destroy(panel.gameObject);
        }
    }
}
