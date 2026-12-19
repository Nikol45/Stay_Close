using StayClose.Game.Save;
using UnityEngine;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    [DisallowMultipleComponent]
    public sealed class MenuSavePreview : MonoBehaviour
    {
        [SerializeField] private string scenePath = "Assets/_StayClose/Scenes/MainWorld.unity";
        [SerializeField] private Canvas canvas;
        [SerializeField] private Texture2D defaultPreview;
        [SerializeField] private Texture2D stormPreview;
        [SerializeField] private Texture2D bridgePreview;
        [Tooltip("Checkpoints at the hunter's cabin and during the loot theft.")]
        [SerializeField] private Texture2D hunterPreview;
        [SerializeField] private GameObject[] fallbackBackdrop;
        private RawImage image;
        private AspectRatioFitter fitter;
        private bool showsCheckpoint;

        private void Start()
        {
            image = new GameObject("SavePreview", typeof(RectTransform), typeof(CanvasRenderer),
                typeof(RawImage), typeof(AspectRatioFitter)).GetComponent<RawImage>();
            image.transform.SetParent(canvas.transform, false);
            image.transform.SetAsFirstSibling();
            image.raycastTarget = false;
            fitter = image.GetComponent<AspectRatioFitter>();
            foreach (GameObject backdrop in fallbackBackdrop)
                if (backdrop != null) backdrop.SetActive(false);
            // the menu may have chosen the picture before the image existed
            ShowPreview(showsCheckpoint);
        }

        private void LateUpdate()
        {
            // pri zmene veľkosti okna drž fotku zarovnanú s hernou kamerou
            if (image != null && image.texture != null) FitImage();
        }

        internal void ShowPreview(bool checkpoint)
        {
            showsCheckpoint = checkpoint;
            if (image == null) return;
            SaveData data = null;
            bool hasCheckpoint = checkpoint && TryGetCheckpoint(out data);
            // checkpoint na kmeni (vstup alebo stred) nemá plynulý prechod, iba fotku do kruhu
            bool bridge = hasCheckpoint && (data.ravineCheckpoint == RavineCheckpoint.Entrance
                || data.ravineCheckpoint == RavineCheckpoint.Midpoint);
            bool storm = hasCheckpoint && data.progress != null && data.progress.currentWeek == StayClose.Game.World.WeekProgression.WeekCount
                && data.story?.completedEvents?.Contains("StormNight") == true;
            SaveKind kind = hasCheckpoint ? SaveManager.DescribeCheckpoint(data).Kind : SaveKind.Morning;
            bool hunter = kind == SaveKind.HunterCabin || kind == SaveKind.LootTheft
                || kind == SaveKind.LootFirstPortion || kind == SaveKind.LootStolen;
            image.texture = bridge && bridgePreview != null ? bridgePreview
                : hunter && hunterPreview != null ? hunterPreview
                : storm && stormPreview != null ? stormPreview : defaultPreview;
            image.enabled = image.texture != null;
            if (image.texture != null) FitImage();
        }

        // Herná kamera má pevný zvislý uhol, širšia obrazovka ukáže viac do strán.
        // Fotka preto vždy vyplní výšku a je vycentrovaná, ako stred širšieho záberu kamery.
        private void FitImage()
        {
            float photoAspect = (float)image.texture.width / image.texture.height;
            Rect screen = ((RectTransform)canvas.transform).rect;
            bool fillHeight = screen.height > 0f && screen.width / screen.height <= photoAspect;
            var mode = fillHeight ? AspectRatioFitter.AspectMode.HeightControlsWidth
                : AspectRatioFitter.AspectMode.EnvelopeParent;
            if (fitter.aspectMode == mode && Mathf.Approximately(fitter.aspectRatio, photoAspect)) return;

            fitter.aspectMode = mode;
            fitter.aspectRatio = photoAspect;
            if (!fillHeight) return;
            var rect = image.rectTransform;
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(rect.sizeDelta.x, 0f);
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
