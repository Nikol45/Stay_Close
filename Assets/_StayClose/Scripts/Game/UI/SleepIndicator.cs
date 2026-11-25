using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    [RequireComponent(typeof(Canvas))]
    internal sealed class SleepIndicator : MonoBehaviour
    {
        private const float HeightAboveBody = 0.5f;
        private const float SideOffset = 0.4f;
        private const float WorldScale = 0.01f;
        private const float FrameDuration = 0.5f;
        private static readonly string[] Frames = { "z", "z Z", "z Z z" };

        private Transform actor;
        private Collider body;
        private Text label;
        private float frameTimer;
        private int frame;

        internal static SleepIndicator Create(Transform actor, Collider body, Font font)
        {
            var visual = new GameObject("Sleep indicator", typeof(RectTransform), typeof(Canvas));
            SceneManager.MoveGameObjectToScene(visual, actor.gameObject.scene);
            visual.layer = actor.gameObject.layer;
            visual.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            visual.transform.localScale = Vector3.one * WorldScale;

            var indicator = visual.AddComponent<SleepIndicator>();
            indicator.actor = actor;
            indicator.body = body;
            indicator.label = UIFactory.Label(visual.transform, font, Frames[0], Vector2.zero,
                new Vector2(160f, 60f), 40, TextAnchor.MiddleLeft, FontStyle.Bold);
            return indicator;
        }

        internal void SetVisible(bool visible)
        {
            if (visible == gameObject.activeSelf)
                return;

            if (visible)
                Show();
            else
                Hide();
        }

        private void Show()
        {
            frame = 0;
            frameTimer = 0f;
            label.text = Frames[frame];
            gameObject.SetActive(true);
        }

        internal void Hide() => gameObject.SetActive(false);

        private void LateUpdate()
        {
            Camera camera = Camera.main;
            if (camera == null || actor == null)
                return;

            frameTimer += Time.deltaTime;
            if (frameTimer >= FrameDuration)
            {
                frameTimer = 0f;
                frame = (frame + 1) % Frames.Length;
                label.text = Frames[frame];
            }

            float top = body != null ? body.bounds.max.y : actor.position.y;
            Vector3 position = new Vector3(actor.position.x, top + HeightAboveBody, actor.position.z)
                + camera.transform.right * SideOffset;
            transform.SetPositionAndRotation(position, camera.transform.rotation);
        }
    }
}
