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
        private readonly RectTransform jumpKey;
        private readonly Image jumpGlow;
        private const float JumpTilt = 4f;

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
            // one big slightly tilted space bar with the action on it, an amber glow pulses behind it
            jumpPrompt = UIFactory.Box("Ravine Jump Prompt", canvas.transform, new Vector2(0f, 105f),
                new Vector2(300f, 120f), Color.clear, false);
            Vector2 keySize = new Vector2(250f, 86f);
            jumpGlow = UIFactory.Box("Jump Glow", jumpPrompt, Vector2.zero, keySize + Vector2.one * 14f,
                ControlIcons.Highlight, false).GetComponent<Image>();
            jumpGlow.sprite = ControlIcons.CreateRoundedSquare(16f);
            jumpGlow.type = Image.Type.Sliced;
            jumpKey = ControlIcons.CreateActionKey(jumpPrompt, "SKOČ!", "Medzerník", keySize, font);
            jumpGlow.rectTransform.localRotation = jumpKey.localRotation = Quaternion.Euler(0f, 0f, JumpTilt);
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
                // a soft beat: the key grows a little and the glow brightens with it
                float beat = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 7f);
                jumpKey.localScale = Vector3.one * (1f + 0.05f * beat);
                jumpGlow.rectTransform.localScale = Vector3.one * (1f + 0.09f * beat);
                Color glow = ControlIcons.Highlight;
                glow.a = 0.25f + 0.5f * beat;
                jumpGlow.color = glow;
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
            if (jumpGlow != null && jumpGlow.sprite != null)
            {
                Object.Destroy(jumpGlow.sprite.texture);
                Object.Destroy(jumpGlow.sprite);
            }
            if (jumpPrompt != null) Object.Destroy(jumpPrompt.gameObject);
        }
    }
}
