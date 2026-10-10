// spracuva vstupy hraca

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

        public bool GameplayEnabled => isActiveAndEnabled && gameplayEnabled;
        public bool CameraEnabled => isActiveAndEnabled && cameraEnabled;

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
