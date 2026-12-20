using StayClose.Game.Core;
using StayClose.Game.Inventory;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    public sealed class DenSupplySlot : MonoBehaviour, IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        [SerializeField, HideInInspector] private Image icon;
        [SerializeField, HideInInspector] private Text count;
        [SerializeField, HideInInspector] private Text weight;
        [SerializeField, HideInInspector] private Image freshness;

        private DenMenu menu;
        internal int Index { get; private set; }
        internal bool InStorage { get; private set; }

        internal void Initialize(DenMenu owner, int index, bool storage)
        {
            menu = owner;
            Index = index;
            InStorage = storage;
        }

        internal void Refresh(ItemContainer container)
        {
            gameObject.SetActive(Index < container.GetCapacity());
            var stack = container.GetSlot(Index);
            // Show the oldest food because that is the first piece the player can use.
            ItemInstance food = container.GetOldestFood(Index);
            ItemInstance item = food ?? (stack.Count > 0 ? stack[0] : null);
            icon.sprite = item?.GetDefinition().Icon;
            icon.enabled = icon.sprite != null;
            count.text = stack.Count > 0 ? stack.Count.ToString() : string.Empty;
            weight.text = item != null ? $"{DenMenu.Weight(item.GetDefinition().Weight * stack.Count)} kg" : string.Empty;
            freshness.transform.parent.gameObject.SetActive(food != null);
            if (food != null)
            {
                float value = food.GetFreshness01();
                freshness.rectTransform.anchorMax = new Vector2(value, 1f);
                freshness.color = Color.Lerp(new Color(0.85f, 0.32f, 0.18f), new Color(0.45f, 0.72f, 0.36f), value);
            }
        }

        // Shift and the left button moves one piece to the other side, Ctrl and the left button the whole stack.
        public void OnPointerClick(PointerEventData data)
        {
            if (data.button == PointerEventData.InputButton.Right)
            {
                if (menu.IsDragging) menu.PlaceOne(this);
                else if (GameInput.IsSprintHeld()) menu.QuickMove(this, true);
            }
            else if (data.button == PointerEventData.InputButton.Left && !menu.IsDragging)
            {
                if (GameInput.IsCrouchHeld()) menu.QuickMove(this, true);
                else if (GameInput.IsSprintHeld()) menu.QuickMove(this, false);
            }
        }

        public void OnBeginDrag(PointerEventData data)
        {
            if (data.button == PointerEventData.InputButton.Left) menu.BeginDrag(this, data.position);
        }

        public void OnDrag(PointerEventData data) => menu.MoveDrag(this, data.position);

        public void OnEndDrag(PointerEventData data)
        {
            if (menu.TryDiscard(this, data.position)) return;
            GameObject target = data.pointerCurrentRaycast.gameObject;
            menu.Drop(this, target != null ? target.GetComponentInParent<DenSupplySlot>() : null);
        }
    }
}
