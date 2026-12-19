using UnityEngine;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    internal sealed class BridgeBalanceHUD
    {
        private readonly RectTransform panel;
        private readonly RectTransform marker, shotZone;
        private readonly RectTransform hint;
        private readonly RectTransform jumpPrompt;
        private readonly Text jumpTitle;

        internal BridgeBalanceHUD(Canvas canvas, Font font)
        {
            panel = UIFactory.Box("Bridge Balance", canvas.transform, Vector2.zero,
                new Vector2(528f, 76f), Color.clear, false);
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0f);
            panel.pivot = new Vector2(0.5f, 0f);
            panel.anchoredPosition = new Vector2(0f, 28f);
            RectTransform track = UIFactory.Box("Balance Track", panel, new Vector2(0f, 17f),
                new Vector2(470f, 3f), UIFactory.TextColor, false);
            shotZone = UIFactory.Box("Shot Hit Zone", track, Vector2.zero,
                new Vector2(0f, 14f), new Color(0.88f, 0.14f, 0.13f, 0.92f), false);
            shotZone.gameObject.SetActive(false);
            marker = UIFactory.Box("Balance Marker", track, Vector2.zero, new Vector2(10f, 24f), UIFactory.TextColor, false);
            UIFactory.Border(marker, UIFactory.WindowColor, 1f);

            // the balance keys sit at the ends of the bar, the hint below only tells how to go on
            ControlIcons.Create(panel, "A", 28f, font).anchoredPosition = new Vector2(-257f, 17f);
            ControlIcons.Create(panel, "D", 28f, font).anchoredPosition = new Vector2(257f, 17f);
            hint = new GameObject("Walk Hint", typeof(RectTransform)).GetComponent<RectTransform>();
            hint.SetParent(panel, false);
            hint.anchoredPosition = new Vector2(0f, -18f);
            ControlIcons.Create(hint, "W", 24f, font).anchoredPosition = new Vector2(-143f, 0f);
            UIFactory.Label(hint, font, "Podrž a opatrne kráčaj vpred", Vector2.zero, new Vector2(256f, 26f), 19);
            jumpPrompt = UIFactory.Box("Ravine Jump Prompt", canvas.transform, new Vector2(0f, 105f),
                new Vector2(540f, 132f), new Color(0.07f, 0.09f, 0.08f, 0.92f), false);
            UIFactory.Border(jumpPrompt, new Color(1f, 0.74f, 0.31f), 2f);
            jumpTitle = UIFactory.Label(jumpPrompt, font, "SKOČ!", new Vector2(0f, 27f),
                new Vector2(500f, 58f), 48, TextAnchor.MiddleCenter, FontStyle.Bold);
            ControlIcons.Create(jumpPrompt, "Space", 38f, font).anchoredPosition = new Vector2(0f, -30f);
            jumpPrompt.gameObject.SetActive(false);
            panel.gameObject.SetActive(false);
        }

        internal void Refresh(bool visible, float balance, bool takeoff = false, Vector2 hitZone = default)
        {
            if (panel == null) return;
            if (panel.gameObject.activeSelf != visible) panel.gameObject.SetActive(visible);
            bool showJump = visible && takeoff;
            if (jumpPrompt.gameObject.activeSelf != showJump) jumpPrompt.gameObject.SetActive(showJump);
            if (!visible) return;

            hint.gameObject.SetActive(!takeoff);
            if (showJump)
            {
                UIFactory.FitToCanvas(jumpPrompt, 56f);
                jumpTitle.color = Color.Lerp(UIFactory.TextColor, new Color(1f, 0.74f, 0.31f),
                    0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 11f));
            }

            shotZone.gameObject.SetActive(hitZone.y > hitZone.x);
            shotZone.anchorMin = new Vector2(hitZone.x, 0.5f);
            shotZone.anchorMax = new Vector2(hitZone.y, 0.5f);
            shotZone.anchoredPosition = Vector2.zero;
            UIFactory.FitToCanvas(panel, 56f);
            float x = TrackPosition(balance);
            marker.anchorMin = marker.anchorMax = new Vector2(x, 0.5f);
            marker.anchoredPosition = Vector2.zero;

        }

        private static float TrackPosition(float balance) => Mathf.InverseLerp(-1f, 1f, balance);

        internal void Destroy()
        {
            if (panel != null) Object.Destroy(panel.gameObject);
            if (jumpPrompt != null) Object.Destroy(jumpPrompt.gameObject);
        }
    }
}
