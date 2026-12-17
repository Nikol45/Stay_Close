using StayClose.Game.UI;
using UnityEngine;
using UnityEngine.UI;

namespace StayClose.Game.Presentation
{
    [DefaultExecutionOrder(1000)]
    public class BlurredVision : MonoBehaviour
    {
        private static readonly int RadiusProperty = Shader.PropertyToID("_Radius");

        private Camera source;
        private Camera view;
        private RenderTexture texture;
        private RawImage image;
        private Material blur;

        internal static BlurredVision Create(Camera source, Transform canvas, Material material)
        {
            var vision = new GameObject("Blurred Vision").AddComponent<BlurredVision>();
            vision.source = source;
            vision.texture = new RenderTexture(Screen.width, Screen.height, 24)
            {
                useMipMap = true,
                autoGenerateMips = false,
                filterMode = FilterMode.Trilinear
            };
            vision.blur = new Material(material);

            vision.view = vision.gameObject.AddComponent<Camera>();
            vision.view.CopyFrom(source);
            vision.view.targetTexture = vision.texture;

            vision.image = new GameObject("Blurred View", typeof(RectTransform)).AddComponent<RawImage>();
            vision.image.texture = vision.texture;
            vision.image.material = vision.blur;
            vision.image.raycastTarget = false;
            UIFactory.Stretch(vision.image.rectTransform, canvas);
            vision.image.rectTransform.SetAsFirstSibling();
            vision.SetBlur(0f);
            return vision;
        }

        internal void SetBlur(float radius) => blur.SetFloat(RadiusProperty, radius);

        private void LateUpdate()
        {
            if (source == null)
                return;

            transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
            view.fieldOfView = source.fieldOfView;
            texture.GenerateMips();
        }

        private void OnDestroy()
        {
            if (image != null)
                Destroy(image.gameObject);
            Destroy(blur);
            texture.Release();
            Destroy(texture);
        }
    }
}
