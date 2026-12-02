using StayClose.Game.Save;
using UnityEngine;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    [DisallowMultipleComponent]
    public sealed class MenuSavePreview : MonoBehaviour
    {
        [SerializeField] private string scenePath = "Assets/_StayClose/Scenes/SharedWorld.unity";
        [SerializeField] private Canvas canvas;
        [SerializeField] private Texture2D defaultPreview;
        [SerializeField] private Texture2D stormPreview;
        [SerializeField] private GameObject[] fallbackBackdrop;
        private RawImage image;

        private void Start()
        {
            image = new GameObject("SavePreview", typeof(RectTransform), typeof(CanvasRenderer),
                typeof(RawImage), typeof(AspectRatioFitter)).GetComponent<RawImage>();
            image.transform.SetParent(canvas.transform, false);
            image.transform.SetAsFirstSibling();
            image.raycastTarget = false;
            image.GetComponent<AspectRatioFitter>().aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            image.texture = defaultPreview;
            image.enabled = defaultPreview != null;
            if (defaultPreview != null)
                image.GetComponent<AspectRatioFitter>().aspectRatio = (float)defaultPreview.width / defaultPreview.height;
            foreach (GameObject backdrop in fallbackBackdrop)
                if (backdrop != null) backdrop.SetActive(false);
            ShowPreview(false);
        }

        internal void ShowPreview(bool checkpoint)
        {
            if (image == null) return;
            bool storm = checkpoint && TryGetCheckpoint(out SaveData data)
                && data.progress != null && data.progress.currentDay == 10
                && data.story?.completedEvents?.Contains("StormNight") == true;
            image.texture = storm && stormPreview != null ? stormPreview : defaultPreview;
            image.enabled = image.texture != null;
            if (image.texture != null)
                image.GetComponent<AspectRatioFitter>().aspectRatio = (float)image.texture.width / image.texture.height;
        }

        internal bool TryGetCheckpoint(out SaveData data) =>
            SaveManager.TryReadCheckpoint(out data) && data.scenePath == scenePath;

        internal void RevealScene(string sceneName)
        {
            if (UnityEngine.EventSystems.EventSystem.current != null)
                UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
            if (canvas.TryGetComponent<GraphicRaycaster>(out var raycaster))
                raycaster.enabled = false;

            var backdrop = canvas.GetComponentInChildren<MenuBackdrop>();
            if (backdrop != null)
                backdrop.RevealScene(sceneName, canvas, image);
            else
                UnityEngine.SceneManagement.SceneManager.LoadSceneAsync(sceneName);
        }
    }
}
