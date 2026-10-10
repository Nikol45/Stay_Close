// spracuva vstupy hraca

using UnityEngine;
using UnityEngine.InputSystem;

namespace StayClose.Game.Core
{
    public class GameInput : MonoBehaviour
    {
        public bool WasPausePressed()
        {
            Keyboard keyboard = Keyboard.current;
            return isActiveAndEnabled && keyboard != null && keyboard.escapeKey.wasPressedThisFrame;
        }
    }
}
