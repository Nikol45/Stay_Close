// Kratke vysvetlenia ikon v inventari, bez zmeny hernych udajov.
using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace StayClose.Game.UI
{
    public class InventoryHoverTip : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private InventoryWindow window;
        private Func<string> text;
        public void Initialize(InventoryWindow owner, Func<string> description) { window = owner; text = description; }
        public void OnPointerEnter(PointerEventData data) => window.ShowTooltip(text);
        public void OnPointerExit(PointerEventData data) => window.HideTooltip();
        private void OnDisable() { if (window != null) window.HideTooltip(); }
    }
}
