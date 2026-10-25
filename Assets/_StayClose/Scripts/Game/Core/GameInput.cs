// spracuva vstupy hraca

using UnityEngine;
using UnityEngine.InputSystem;

namespace StayClose.Game.Core
{
    public class GameInput : MonoBehaviour
    {
        // Pravy klik lovi, lavy zrusi nabijanie a dovoluje obzeranie pri pohybe.
        private const int PounceMouseButton = 1;
        private const int FreeLookMouseButton = 0;

        [SerializeField] private InputActionAsset inputActions;

        private InputActionAsset activeActions;
        private InputAction pauseAction;
        private InputAction inventoryAction;
        private bool gameplayEnabled = true;
        private bool cameraEnabled = true;

        public bool GameplayEnabled => isActiveAndEnabled && gameplayEnabled;
        public bool CameraEnabled => isActiveAndEnabled && cameraEnabled;

        public static Vector2 ReadMovement()
        {
            return new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
        }

        public static Vector2 ReadCameraLook()
        {
            return new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y"));
        }

        public static float ReadCameraZoom() => Input.GetAxis("Mouse ScrollWheel");
        public static float ReadPounceDistanceScroll() => ReadCameraZoom();
        public static bool WasJumpPressed() => Input.GetKeyDown(KeyCode.Space);
        public static bool WasInteractPressed() => Input.GetKeyDown(KeyCode.E);
        public static bool IsSprintHeld() => Input.GetKey(KeyCode.LeftShift);
        public static bool IsCrouchHeld() => Input.GetKey(KeyCode.LeftControl);
        public static bool WasPouncePressed() => Input.GetMouseButtonDown(PounceMouseButton);
        public static bool WasPounceReleased() => Input.GetMouseButtonUp(PounceMouseButton);
        public static bool WasPounceCancelPressed() => Input.GetMouseButtonDown(FreeLookMouseButton);
        public static bool IsFreeLookHeld() => Input.GetMouseButton(FreeLookMouseButton);

        private void Awake()
        {
            if (inputActions == null)
            {
                Debug.LogError("GameInput nema priradeny Input Actions asset.", this);
                return;
            }

            activeActions = Instantiate(inputActions);
            pauseAction = activeActions.FindAction("Menu/Pause");
            inventoryAction = activeActions.FindAction("Menu/Inventory");
            if (pauseAction == null || inventoryAction == null)
                Debug.LogError("Input Actions asset nema akcie Menu/Pause a Menu/Inventory.", this);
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

        public void SetGameplayEnabled(bool enabled)
        {
            gameplayEnabled = enabled;
        }

        public void SetCameraEnabled(bool enabled)
        {
            cameraEnabled = enabled;
        }
    }
}
