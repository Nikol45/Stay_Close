// Processes the player's input.

using UnityEngine;
using UnityEngine.InputSystem;

namespace StayClose.Game.Core
{
    public class GameInput : MonoBehaviour
    {
        // the camera looks freely, right click aims and left click cancels charging
        private const int PounceMouseButton = 1;
        private const int PounceCancelMouseButton = 0;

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

        public static Vector2 ReadMovement()
        {
            return Vector2.ClampMagnitude(new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical")), 1f);
        }

        public static Vector2 ReadCameraLook()
        {
            return new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y"));
        }

        public static float ReadInventoryScroll() => Input.GetAxis("Mouse ScrollWheel");
        public static float ReadPounceDistanceScroll() => ReadInventoryScroll();
        public static bool WasJumpPressed() => Input.GetKeyDown(KeyCode.Space);
        public static bool IsJumpHeld() => Input.GetKey(KeyCode.Space);
        public static bool IsTraversalForwardHeld() => Input.GetKey(KeyCode.W);
        public static int ReadTraversalBalanceDirection()
        {
            return (Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0);
        }
        public static bool AreBothTraversalBalanceKeysHeld() => Input.GetKey(KeyCode.A) && Input.GetKey(KeyCode.D);
        public static int ReadTraversalBalanceTap()
        {
            if (AreBothTraversalBalanceKeysHeld()) return 0;
            return (Input.GetKeyDown(KeyCode.D) ? 1 : 0) - (Input.GetKeyDown(KeyCode.A) ? 1 : 0);
        }
        public static bool WasToggleViewPressed() => Input.GetKeyDown(KeyCode.V);
        public static bool WasInteractPressed() => Input.GetKeyDown(KeyCode.E);
        public static bool IsInteractHeld() => Input.GetKey(KeyCode.E);
        public static bool IsEatModifierHeld() => Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
        public static bool WasEatPressed() => Input.GetKeyDown(KeyCode.F);
        public static bool WasDropPressed() => Input.GetKeyDown(KeyCode.G);
        public static bool WasSlotPressed(int index) => index >= 0 && index < 4 && Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1 + index));
        public static bool WasScentPressed() => Input.GetKeyDown(KeyCode.C);
        public static bool WasFollowPressed() => Input.GetKeyDown(KeyCode.R);
        public static bool WasPerformanceOverlayPressed() => Input.GetKeyDown(KeyCode.F3);
        public static bool IsMenuActivationHeld() => Input.anyKey
            || (Gamepad.current != null && Gamepad.current.buttonSouth.isPressed);
        public static bool IsSprintHeld() => Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        public static bool IsCrouchHeld() => Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
        public static bool WasPouncePressed() => Input.GetMouseButtonDown(PounceMouseButton);
        public static bool WasPounceReleased() => Input.GetMouseButtonUp(PounceMouseButton);
        public static bool WasPounceCancelPressed() => Input.GetMouseButtonDown(PounceCancelMouseButton);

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
