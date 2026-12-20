// Shows the available shortcuts at the den entrance and the gap in the fence.
using StayClose.Game.Hunter;
using StayClose.Game.Interaction;
using UnityEngine;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    internal sealed class DenActionHints : MonoBehaviour
    {
        private const float IconSize = 40f;
        private const float KeySize = 32f;
        private const float Spacing = 92f;
        private static Sprite ringSprite;

        private sealed class Hint
        {
            public RectTransform root;
            public CanvasGroup group;
            public Image ring;
            public Text caption;
        }

        private PlayerInteraction interaction;
        private RectTransform holder;
        private Hint sleep, storage, cub, steal;
        private bool sleepRefused;
        private float nextRefusalCheck;

        internal static DenActionHints Create(RectTransform prompt, PlayerInteraction interaction, Font font)
        {
            var rect = new GameObject("DenActionHints", typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(prompt.parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = prompt.anchoredPosition;
            rect.sizeDelta = new Vector2(Spacing * 3f, IconSize + KeySize + 34f);

            ringSprite ??= ControlIcons.CreateRoundedSquare(16f, 5f);

            var hints = rect.gameObject.AddComponent<DenActionHints>();
            hints.interaction = interaction;
            hints.holder = rect;
            hints.sleep = hints.CreateHint("E", "DenSleep", font);
            hints.storage = hints.CreateHint("R", "DenStorage", font);
            hints.cub = hints.CreateHint("F", "DenCub", font);
            hints.steal = hints.CreateHint("E", "CoopHole", font);
            // Leave room under the coop shortcut for the extra hint line.
            RectTransform stealCaption = hints.steal.caption.rectTransform;
            stealCaption.sizeDelta = new Vector2(320f, 66f);
            stealCaption.anchoredPosition += new Vector2(0f, -22f);
            hints.steal.caption.alignment = TextAnchor.UpperCenter;
            hints.storage.caption.text = "Sklad";
            hints.cub.caption.text = "Mláďa";
            rect.gameObject.SetActive(false);
            return hints;
        }

        private Hint CreateHint(string key, string icon, Font font)
        {
            var root = new GameObject("Hint " + key, typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
            root.SetParent(holder, false);
            root.anchorMin = root.anchorMax = new Vector2(0.5f, 1f);
            root.pivot = new Vector2(0.5f, 1f);
            root.sizeDelta = new Vector2(Spacing, holder.sizeDelta.y);

            Image picture = AtTop(UIFactory.Box("Icon", root, new Vector2(0f, -IconSize * 0.5f), Vector2.one * IconSize, Color.white, false))
                .GetComponent<Image>();
            picture.sprite = Resources.Load<Sprite>("UI/" + icon);
            picture.preserveAspect = true;
            picture.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1.5f, -1.5f);

            float keyY = -IconSize - 7f - KeySize * 0.5f;
            Image ring = AtTop(UIFactory.Box("Hold", root, new Vector2(0f, keyY), Vector2.one * (KeySize + 10f), ControlIcons.Highlight, false))
                .GetComponent<Image>();
            ring.sprite = ringSprite;
            ring.type = Image.Type.Filled;
            ring.fillMethod = Image.FillMethod.Radial360;
            ring.fillOrigin = (int)Image.Origin360.Top;
            ring.fillAmount = 0f;

            AtTop(ControlIcons.Create(root, key, KeySize, font)).anchoredPosition = new Vector2(0f, keyY);

            Text caption = UIFactory.Label(root, font, string.Empty, new Vector2(0f, keyY - KeySize * 0.5f - 13f),
                new Vector2(Spacing, 22f), 15, TextAnchor.MiddleCenter);
            AtTop(caption.rectTransform);
            caption.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1f, -1f);

            return new Hint { root = root, group = root.GetComponent<CanvasGroup>(), ring = ring, caption = caption };
        }

        // Called from InteractionPromptUI every frame.
        internal void Refresh()
        {
            bool active = interaction != null && interaction.isActiveAndEnabled;
            bool atDen = active && interaction.IsAtDen && interaction.Den != null;
            CoopHole hole = active && !atDen ? interaction.GetTarget() as CoopHole : null;
            bool shown = atDen || hole != null;
            if (holder.gameObject.activeSelf != shown) holder.gameObject.SetActive(shown);
            if (!shown)
            {
                nextRefusalCheck = 0f;
                return;
            }

            sleep.root.gameObject.SetActive(atDen);
            storage.root.gameObject.SetActive(atDen);
            steal.root.gameObject.SetActive(hole != null);
            if (hole != null)
            {
                // when the cub cannot go the hint is grey with the reason, during the cooldown also with the timer
                steal.caption.text = hole.GetHintCaption(interaction, out bool ready);
                steal.group.alpha = ready ? 1f : 0.45f;
                cub.root.gameObject.SetActive(false);
                Place(steal, 0, 1);
                return;
            }

            // a refused sleep is greyed out, the reason appears after pressing E
            if (Time.unscaledTime >= nextRefusalCheck)
            {
                sleepRefused = interaction.Den.GetSleepRefusal().Length > 0;
                nextRefusalCheck = Time.unscaledTime + 0.3f;
            }
            sleep.caption.text = interaction.Den.CanShelter ? "Úkryt" : "Spánok";
            sleep.group.alpha = sleepRefused ? 0.45f : 1f;
            sleep.ring.fillAmount = interaction.SleepHoldProgress;

            bool nurse = interaction.CanNurseAtDen;
            cub.root.gameObject.SetActive(nurse);
            int count = nurse ? 3 : 2;
            Place(sleep, 0, count);
            Place(storage, 1, count);
            Place(cub, 2, count);
        }

        // positions inside a hint are measured from its top edge
        private static RectTransform AtTop(RectTransform rect)
        {
            Vector2 position = rect.anchoredPosition;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.anchoredPosition = position;
            return rect;
        }

        private static void Place(Hint hint, int index, int count) =>
            hint.root.anchoredPosition = new Vector2((index - (count - 1) * 0.5f) * Spacing, 0f);
    }
}
