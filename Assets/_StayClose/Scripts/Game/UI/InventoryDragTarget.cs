using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    // Jeden slot rozsireneho okna. Hernu logiku vykonava existujuci panel.
    public class InventoryDragTarget : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler,
        IPointerExitHandler, IScrollHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private InventoryWindow window;
        private bool dragged;
        private int dragEndFrame = -1;
        public int Index { get; private set; }
        public bool InStorage { get; private set; }
        public bool Hovered { get; private set; }
        public void Initialize(InventoryWindow owner, int index, bool inStorage) { window = owner; Index = index; InStorage = inStorage; }
        public void OnPointerClick(PointerEventData data)
        {
            if (data.button == PointerEventData.InputButton.Right) { window.PlaceOne(this); return; }
            if (!dragged && dragEndFrame != Time.frameCount && data.button == PointerEventData.InputButton.Left) window.Click(this);
        }
        public void OnPointerEnter(PointerEventData data) { Hovered = true; window.Hover(this); }
        public void OnPointerExit(PointerEventData data) { Hovered = false; window.Leave(this); }
        public void OnScroll(PointerEventData data) => window.Scroll(this, data.scrollDelta.y);
        public void OnBeginDrag(PointerEventData data)
        {
            if (data.button != PointerEventData.InputButton.Left
                || (data.pointerPressRaycast.gameObject != null && data.pointerPressRaycast.gameObject.GetComponentInParent<Button>() != null)) return;
            dragged = true;
            window.BeginDrag(this);
            window.MoveDrag(data.position);
        }
        public void OnDrag(PointerEventData data) { if (dragged && data.button == PointerEventData.InputButton.Left) window.MoveDrag(data.position); }
        public void OnEndDrag(PointerEventData data)
        {
            if (!dragged || data.button != PointerEventData.InputButton.Left) return;
            window.DropDrag(data.position);
            dragged = false;
            dragEndFrame = Time.frameCount;
        }
        private void OnDisable() { Hovered = false; dragged = false; if (window != null) window.Leave(this); }
    }
}
