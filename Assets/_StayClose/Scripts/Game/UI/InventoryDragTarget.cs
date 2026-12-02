using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    // jeden slot rozsireneho okna. Hernu logiku vykonava existujuci panel
    public class InventoryDragTarget : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler,
        IPointerExitHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private InventoryWindow window;
        private bool dragged;
        private int dragEndFrame = -1;
        public int Index { get; private set; }
        public void Initialize(InventoryWindow owner, int index) { window = owner; Index = index; }
        public void OnPointerClick(PointerEventData data)
        {
            if (data.button == PointerEventData.InputButton.Right) { window.PlaceOne(this); return; }
            if (!dragged && dragEndFrame != Time.frameCount && data.button == PointerEventData.InputButton.Left) window.Click(this);
        }
        public void OnPointerEnter(PointerEventData data) { window.Hover(this); }
        public void OnPointerExit(PointerEventData data) { window.Leave(this); }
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
        private void OnDisable() { dragged = false; if (window != null) window.Leave(this); }
    }
}
