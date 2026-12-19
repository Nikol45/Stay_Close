#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace StayClose.Game.UI
{
    internal sealed class DebugConsoleInputField : InputField
    {
        public Func<Event, bool> HandleKey;
        private readonly Event key = new Event();
        private bool moveToEnd;
        private float blinkStart;
        public bool EmptyCaretVisible => isFocused && Mathf.Repeat(Time.unscaledTime - blinkStart, 1f) < 0.5f;

        public override void OnPointerDown(PointerEventData eventData)
        {
            blinkStart = Time.unscaledTime;
            base.OnPointerDown(eventData);
        }

        public void SetCaret(int position)
        {
            caretPosition = position;
            UpdateLabel();
        }

        public void FocusAtEnd()
        {
            EventSystem events = EventSystem.current;
            if (events != null && events.currentSelectedGameObject != gameObject)
                events.SetSelectedGameObject(gameObject);

            if (isFocused)
            {
                MoveTextEnd(false);
                return;
            }

            moveToEnd = true;
            blinkStart = Time.unscaledTime;
            ActivateInputField();
        }

        protected override void LateUpdate()
        {
            base.LateUpdate();
            if (!moveToEnd || !isFocused) return;
            moveToEnd = false;
            MoveTextEnd(false);
        }

        public override void OnUpdateSelected(BaseEventData eventData)
        {
            if (!isFocused) return;

            while (isFocused && Event.PopEvent(key))
            {
                if (key.rawType == EventType.KeyDown)
                {
                    if (!HandleKey(key))
                    {
                        KeyPressed(key);
                        UpdateLabel();
                    }
                }
                else if ((key.type == EventType.ValidateCommand || key.type == EventType.ExecuteCommand)
                    && key.commandName == "SelectAll")
                {
                    SelectAll();
                    UpdateLabel();
                }
            }

            eventData.Use();
        }
    }
}
#endif
