// Processes the player's input.

using UnityEngine;
using UnityEngine.InputSystem;

namespace StayClose.Game.Core
{
    public class GameInput : MonoBehaviour
    {
        [SerializeField] private InputActionAsset inputActions;

        private InputActionAsset activeActions;
        private InputAction pauseAction;
        private InputAction inventoryAction;
        private bool gameplayEnabled = true;
        private bool cameraEnabled = true;
        private bool traversalActive;

        public bool GameplayEnabled => isActiveAndEnabled && gameplayEnabled && !traversalActive;
        public bool CameraEnabled => isActiveAndEnabled && cameraEnabled;
        public bool TraversalEnabled => isActiveAndEnabled && gameplayEnabled && traversalActive;

        private static bool Held(Key key) => Keyboard.current?[key].isPressed == true;
        private static bool Pressed(Key key) => Keyboard.current?[key].wasPressedThisFrame == true;

        public static Vector2 ReadMovement()
        {
            int horizontal = (Held(Key.D) || Held(Key.RightArrow) ? 1 : 0) - (Held(Key.A) || Held(Key.LeftArrow) ? 1 : 0);
            int vertical = (Held(Key.W) || Held(Key.UpArrow) ? 1 : 0) - (Held(Key.S) || Held(Key.DownArrow) ? 1 : 0);
            Vector2 stick = Gamepad.current?.leftStick.ReadUnprocessedValue() ?? Vector2.zero;
            if (Mathf.Abs(stick.x) < 0.19f) stick.x = 0f;
            if (Mathf.Abs(stick.y) < 0.19f) stick.y = 0f;
            return Vector2.ClampMagnitude(new Vector2(horizontal != 0 ? horizontal : stick.x,
                vertical != 0 ? vertical : stick.y), 1f);
        }

        public static bool IsLookBackHeld() => Held(Key.X) || Mouse.current?.middleButton.isPressed == true;
        public static Vector2 ReadCameraLook() => (Mouse.current?.delta.ReadValue() ?? Vector2.zero) * 0.1f;
        public static float ReadInventoryScroll() => (Mouse.current?.scroll.ReadValue().y ?? 0f) * 0.1f;
        public static float ReadPounceDistanceScroll() => ReadInventoryScroll();

        internal static bool TryReadPointerPosition(out Vector2 position)
        {
            Mouse mouse = Mouse.current;
            position = mouse?.position.ReadValue() ?? Vector2.zero;
            return mouse != null;
        }

        public static bool WasJumpPressed() => Pressed(Key.Space);
        public static bool IsJumpHeld() => Held(Key.Space);
        public static bool IsTraversalForwardHeld() => Held(Key.W);
        public static int ReadTraversalBalanceDirection() => (Held(Key.D) ? 1 : 0) - (Held(Key.A) ? 1 : 0);
        public static bool AreBothTraversalBalanceKeysHeld() => Held(Key.A) && Held(Key.D);
        public static int ReadTraversalBalanceTap()
        {
            if (AreBothTraversalBalanceKeysHeld()) return 0;
            return (Pressed(Key.D) ? 1 : 0) - (Pressed(Key.A) ? 1 : 0);
        }

        public static bool WasToggleViewPressed() => Pressed(Key.V);
        public static bool WasInteractPressed() => Pressed(Key.E);
        public static bool IsInteractHeld() => Held(Key.E);
        public static bool IsEatModifierHeld() => Held(Key.LeftAlt) || Held(Key.RightAlt);
        public static bool WasEatPressed() => Pressed(Key.F);
        public static bool WasDropPressed() => Pressed(Key.G);
        public static bool WasEatClickPressed() => Mouse.current?.leftButton.wasPressedThisFrame == true;
        public static bool WasSlotPressed(int index) => index >= 0 && index < 4 && Pressed((Key)((int)Key.Digit1 + index));
        public static bool WasScentPressed() => Pressed(Key.C);
        public static bool WasFollowPressed() => Pressed(Key.R);
        public static bool WasDistractPressed() => Pressed(Key.Q);
        public static bool WasPerformanceOverlayPressed() => Pressed(Key.F3);
        internal static bool WasEscapePressed() => Pressed(Key.Escape);
        internal static bool IsEscapeHeld() => Held(Key.Escape);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // The debug console opens when "help" is typed. Nothing is tracked until "h";
        // a wrong letter or a long pause starts over.
        private const string DebugConsoleWord = "help";
        private const float DebugConsoleLetterTimeout = 1f;
        private static int debugWordLength;
        private static float debugWordTime;
        private static int debugWordFrame = -10;
        private static Keyboard debugWordKeyboard;

        // While the console is open its own typing is never tracked.
        internal static bool DebugConsoleOpen { get; set; }

        private static void TrackDebugWord(char character)
        {
            if (DebugConsoleOpen)
            {
                debugWordLength = 0;
                return;
            }
            character = char.ToLowerInvariant(character);
            if (debugWordLength > 0 && Time.unscaledTime - debugWordTime > DebugConsoleLetterTimeout)
                debugWordLength = 0;
            if (debugWordLength > 0 && character == DebugConsoleWord[debugWordLength]) debugWordLength++;
            else debugWordLength = character == DebugConsoleWord[0] ? 1 : 0;
            debugWordTime = Time.unscaledTime;
            if (debugWordLength < DebugConsoleWord.Length) return;

            debugWordLength = 0;
            debugWordFrame = Time.frameCount;
        }

        private static void WatchDebugWord()
        {
            if (debugWordKeyboard == Keyboard.current) return;
            if (debugWordKeyboard != null) debugWordKeyboard.onTextInput -= TrackDebugWord;
            debugWordKeyboard = Keyboard.current;
            if (debugWordKeyboard != null) debugWordKeyboard.onTextInput += TrackDebugWord;
        }

        // Text events can arrive a frame before the check, so the word stays valid for two frames and is used once.
        internal static bool WasDebugConsoleTyped()
        {
            WatchDebugWord();
            if (Time.frameCount - debugWordFrame > 1) return false;
            debugWordFrame = -10;
            return true;
        }

        internal static void ForgetDebugConsoleWord()
        {
            WatchDebugWord();
            debugWordLength = 0;
            debugWordFrame = -10;
        }
#endif
        public static bool IsMenuActivationHeld() => Keyboard.current?.anyKey.isPressed == true
            || Mouse.current?.leftButton.isPressed == true || Mouse.current?.rightButton.isPressed == true
            || Mouse.current?.middleButton.isPressed == true || Mouse.current?.forwardButton.isPressed == true
            || Mouse.current?.backButton.isPressed == true || Gamepad.current?.buttonSouth.isPressed == true;
        public static bool IsSprintHeld() => Held(Key.LeftShift) || Held(Key.RightShift);
        public static bool IsCrouchHeld() => Held(Key.LeftCtrl) || Held(Key.RightCtrl);
        public static bool WasPouncePressed() => Mouse.current?.rightButton.wasPressedThisFrame == true;
        internal static bool IsPounceHeld() => Mouse.current?.rightButton.isPressed == true;
        public static bool WasPounceReleased() => Mouse.current?.rightButton.wasReleasedThisFrame == true;
        public static bool WasPounceCancelPressed() => Mouse.current?.leftButton.wasPressedThisFrame == true;

        private void Awake()
        {
            if (inputActions == null)
            {
                Debug.LogError("GameInput: Assign the Input Actions asset.", this);
                return;
            }

            activeActions = Instantiate(inputActions);
            pauseAction = activeActions.FindAction("Menu/Pause");
            inventoryAction = activeActions.FindAction("Menu/Inventory");
            
            if (pauseAction == null || inventoryAction == null)
                Debug.LogError("GameInput: The Input Actions asset needs Menu/Pause and Menu/Inventory actions.", this);
        }

        private void OnEnable()
        {
            if (activeActions != null)
                activeActions.Enable();
        }

        private void OnDisable()
        {
            if (activeActions != null)
                activeActions.Disable();
        }

        private void OnDestroy()
        {
            if (activeActions != null)
                Destroy(activeActions);
        }

        public bool WasPausePressed()
        {
            return isActiveAndEnabled && pauseAction != null && pauseAction.WasPressedThisFrame();
        }

        public bool WasInventoryPressed()
        {
            return isActiveAndEnabled && inventoryAction != null && inventoryAction.WasPressedThisFrame();
        }

        public void SetGameplayEnabled(bool enabled) { gameplayEnabled = enabled; }
        public void SetCameraEnabled(bool enabled) { cameraEnabled = enabled; }
        public void SetTraversalActive(bool active) { traversalActive = active; }
    }
}
