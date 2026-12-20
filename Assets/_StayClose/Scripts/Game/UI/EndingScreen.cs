// Shows the farewell and credits while EndingSequence controls their timing.
using UnityEngine;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    public class EndingScreen : MonoBehaviour
    {
        [SerializeField, HideInInspector] private Image eyelids;
        [SerializeField, HideInInspector] private GameObject farewell;
        [SerializeField, HideInInspector] private RectTransform viewport;
        [SerializeField, HideInInspector] private RectTransform credits;
        [SerializeField, HideInInspector] private RectTransform endTitle;
        [SerializeField, HideInInspector] private CanvasGroup endTitleFade;
        [SerializeField, HideInInspector] private GameObject skip;
        [SerializeField, HideInInspector] private Image skipTrack;
        [SerializeField, HideInInspector] private Image skipFill;

        private float travel;
        private Sprite ring;

        public Image Eyelids => eyelids;

        public void Show()
        {
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
        }

        public void ShowFarewell(bool visible) => farewell.SetActive(visible);

        // Once the last credit leaves the top, bring the title up to the center.
        public void StartCredits()
        {
            float scale = Mathf.Min(1f, ((RectTransform)transform).rect.width / 1020f);
            float height = viewport.rect.height;
            credits.localScale = endTitle.localScale = Vector3.one * scale;
            credits.anchoredPosition = new Vector2(0f, -height);
            travel = credits.sizeDelta.y * scale;
            endTitle.anchoredPosition = new Vector2(0f, -(height * 0.5f + 60f));
            ring = CreateSkipRing();
            skipTrack.sprite = skipFill.sprite = ring;
            skipFill.fillAmount = 0f;
            viewport.gameObject.SetActive(true);
            skip.SetActive(true);
        }

        // returns true when the title reached the middle
        public bool ScrollCredits(float step)
        {
            if (credits.anchoredPosition.y < travel)
            {
                credits.anchoredPosition = Vector2.MoveTowards(credits.anchoredPosition, Vector2.up * travel, step);
                return false;
            }
            endTitle.anchoredPosition = Vector2.MoveTowards(endTitle.anchoredPosition, Vector2.zero, step);
            return endTitle.anchoredPosition.y >= 0f;
        }

        public void SetSkipProgress(float progress) => skipFill.fillAmount = progress;

        public void FadeTitle(float alpha) => endTitleFade.alpha = alpha;

        private static Sprite CreateSkipRing()
        {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float distance = new Vector2(x - 31.5f, y - 31.5f).magnitude;
                float alpha = Mathf.Clamp01(31f - distance) * Mathf.Clamp01(distance - 26f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255f * alpha));
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * 0.5f);
        }

        private void OnDestroy()
        {
            if (ring == null) return;
            Destroy(ring.texture);
            Destroy(ring);
        }
    }
}
