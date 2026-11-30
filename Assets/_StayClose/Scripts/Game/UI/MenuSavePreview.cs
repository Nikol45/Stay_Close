using System.IO;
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
        [SerializeField] private GameObject[] fallbackBackdrop;
        private RawImage image;
        private Texture2D texture;
        private string shownPath;

        private void Start()
        {
            image = new GameObject("SavePreview", typeof(RectTransform), typeof(CanvasRenderer),
                typeof(RawImage), typeof(AspectRatioFitter)).GetComponent<RawImage>();
            image.transform.SetParent(canvas.transform, false);
            image.transform.SetAsFirstSibling();
            image.raycastTarget = false;
            image.GetComponent<AspectRatioFitter>().aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            ShowDefault();
        }

        internal bool TryGetCheckpoint(out SaveData data) =>
            SaveManager.TryReadCheckpoint(out data) && data.scenePath == scenePath;

        internal void ShowDefault()
        {
            if (TryGetCheckpoint(out SaveData data) && data.ravineCheckpoint != RavineCheckpoint.None)
                ShowCheckpoint();
            else ShowDen();
        }

        internal void ShowCheckpoint() => Show(SavePreview.ImagePath("checkpoint.json"));
        internal void ShowDen() => Show(SavePreview.DenImagePath);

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

        private void Show(string path)
        {
            if (image == null || (shownPath == path && texture != null)) return;
            shownPath = path;
            if (texture != null) Destroy(texture);
            texture = null;
            if (File.Exists(path))
            {
                try
                {
                    texture = new Texture2D(2, 2);
                    if (!texture.LoadImage(File.ReadAllBytes(path)))
                    {
                        Destroy(texture);
                        texture = null;
                    }
                }
                catch (System.Exception error)
                {
                    if (texture != null) Destroy(texture);
                    texture = null;
                    Debug.LogWarning("Save preview could not be loaded: " + error.Message, this);
                }
            }
            image.texture = texture != null ? texture : defaultPreview;
            image.enabled = image.texture != null;
            if (image.texture != null)
                image.GetComponent<AspectRatioFitter>().aspectRatio = (float)image.texture.width / image.texture.height;
            foreach (GameObject backdrop in fallbackBackdrop)
                if (backdrop != null) backdrop.SetActive(false);
        }

        private void OnDestroy()
        {
            if (texture != null) Destroy(texture);
        }
    }
}
