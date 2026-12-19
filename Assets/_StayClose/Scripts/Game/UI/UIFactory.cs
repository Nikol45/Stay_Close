// spolocne prvky menu, ktore sa vytvaraju v kode
using StayClose.Game.Core;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    public static class UIFactory
    {
        public static readonly Color WindowColor = new Color(0.055f, 0.08f, 0.065f, 1f);
        public static readonly Color PanelColor = new Color(0.085f, 0.115f, 0.095f, 1f);
        public static readonly Color ButtonColor = new Color(0.16f, 0.23f, 0.18f, 1f);
        public static readonly Color PrimaryButtonColor = new Color(0.27f, 0.4f, 0.3f, 1f);
        public static readonly Color TextColor = new Color(0.94f, 0.91f, 0.8f, 1f);
        public static readonly Color MutedTextColor = new Color(0.66f, 0.64f, 0.56f, 1f);
        public static readonly Color AccentColor = new Color(0.86f, 0.45f, 0.18f, 1f);

        public static Font FindFont(Object context)
        {
            if (SceneReferences.TryFindUnique(SceneReferences.InventoryPanelTag, context, out InventoryPanel inventory)
                && inventory.UIFont != null)
                return inventory.UIFont;
            return UIFonts.Regular;
        }

        internal static readonly Color TrashIdleColor = new Color(1f, 1f, 1f, 0.55f);
        internal static readonly Color TrashReadyColor = new Color(1f, 1f, 1f, 0.95f);
        internal static readonly Color TrashHoverColor = new Color(0.95f, 0.45f, 0.35f, 1f);

        // a bin in the bottom right corner of an inventory window, dragged items dropped on it are thrown away
        internal static RectTransform TrashBin(Transform parent, Color frame)
        {
            RectTransform bin = Box("Trash", parent, Vector2.zero, new Vector2(44f, 44f), frame);
            bin.anchorMin = bin.anchorMax = bin.pivot = new Vector2(1f, 0f);
            bin.anchoredPosition = new Vector2(-10f, 10f);
            Image icon = Box("Icon", bin, Vector2.zero, new Vector2(30f, 30f), TrashIdleColor, false).GetComponent<Image>();
            icon.sprite = Resources.Load<Sprite>("UI/Trash");
            icon.preserveAspect = true;
            return bin;
        }

        internal static void SetTrashState(RectTransform bin, bool dragging, bool hovered)
        {
            if (bin == null) return;
            Image icon = bin.Find("Icon")?.GetComponent<Image>();
            if (icon != null) icon.color = hovered ? TrashHoverColor : dragging ? TrashReadyColor : TrashIdleColor;
        }

        public static RectTransform Box(string name, Transform parent, Vector2 position, Vector2 size, Color color, bool raycastTarget = true)
        {
            var root = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            root.transform.SetParent(parent, false);
            var rect = (RectTransform)root.transform;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            Image image = root.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = raycastTarget;
            return rect;
        }

        public static Canvas FindScreenCanvas(Object context)
        {
            return SceneReferences.TryFindUnique(SceneReferences.InventoryPanelTag, context, out InventoryPanel inventory)
                ? inventory.GetComponentInParent<Canvas>() : null;
        }

        public static RectTransform Overlay(string name, Transform canvas, Color color)
        {
            RectTransform overlay = Box(name, canvas, Vector2.zero, Vector2.zero, color);
            Stretch(overlay, canvas);
            return overlay;
        }

        public static void Stretch(RectTransform rect, Transform parent)
        {
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        public static void Border(RectTransform rect, Color color, float thickness)
        {
            var outline = rect.gameObject.AddComponent<Outline>();
            outline.effectColor = color;
            outline.effectDistance = new Vector2(thickness, -thickness);
        }

        public static Text Label(Transform parent, Font font, string text, Vector2 position, Vector2 size, int fontSize,
            TextAnchor alignment = TextAnchor.MiddleCenter, FontStyle style = FontStyle.Normal)
        {
            var root = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            root.transform.SetParent(parent, false);
            var label = root.GetComponent<Text>();
            Font styledFont = style switch
            {
                FontStyle.Bold => UIFonts.Bold,
                FontStyle.Italic => UIFonts.Italic,
                _ => null
            };
            label.font = styledFont != null ? styledFont : (font != null ? font : UIFonts.Regular);
            label.fontStyle = styledFont != null ? FontStyle.Normal : style;
            label.fontSize = fontSize;
            label.alignment = alignment;
            label.color = TextColor;
            label.raycastTarget = false;
            label.text = text;
            label.rectTransform.anchoredPosition = position;
            label.rectTransform.sizeDelta = size;
            return label;
        }

        public static Button Button(Transform parent, Font font, string text, Vector2 position, Vector2 size,
            UnityAction onClick, int fontSize = 19, Color? color = null)
        {
            RectTransform rect = Box(text, parent, position, size, color ?? ButtonColor);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = rect.GetComponent<Image>();
            Label(rect, UIFonts.Heading != null ? UIFonts.Heading : font, text, Vector2.zero, size - new Vector2(10, 2), fontSize);
            button.onClick.AddListener(onClick);
            return button;
        }

        public static void FitToCanvas(RectTransform window, float margin)
        {
            var canvas = (RectTransform)window.parent;
            float scale = Mathf.Min(canvas.rect.width / (window.sizeDelta.x + margin), canvas.rect.height / (window.sizeDelta.y + margin));
            window.localScale = Vector3.one * Mathf.Min(1f, scale);
        }
    }
}
