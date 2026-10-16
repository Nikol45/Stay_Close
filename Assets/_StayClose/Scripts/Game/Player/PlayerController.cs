// ovláda pohyb hráča

using UnityEngine;
using System.Collections;

namespace StayClose.Game.Player
{
    [RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider))]
    public class PlayerController : MonoBehaviour
    {
        [Header("Movement Settings")]
        [SerializeField]
        private float walkSpeed = 5f;
        [SerializeField]
        private float sprintSpeed = 8f;
        [SerializeField]
        private float crouchSpeed = 2.5f;
        [SerializeField]
        private float jumpForce = 5f;

        [Header("Ground Check")]
        [SerializeField]
        private float groundRayDistance = 1.1f;
        [SerializeField]
        private LayerMask groundMask = ~0;

        private Rigidbody rb;
        private PlayerHunt playerHunt;
        private Vector2 currentInput;
        private bool isGrounded;
        private bool isPouncing;

        private void Awake() {
            rb = GetComponent<Rigidbody>();
            rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            playerHunt = GetComponent<PlayerHunt>();
        }

        void Update() {
            float horizontal = Input.GetAxis("Horizontal");
            float vertical = Input.GetAxis("Vertical");

            currentInput = new Vector2(horizontal, vertical);

            isGrounded = Physics.Raycast(transform.position, Vector3.down, groundRayDistance, groundMask);

            if (Input.GetKeyDown(KeyCode.Space)) {
                TryJump();
            }

            ApplyGravity();
        }

        private void FixedUpdate() {
            Move(currentInput);
        }

        private void Move(Vector2 input) {
            if (Camera.main == null) return;

            Vector3 camForward = Camera.main.transform.forward;
            Vector3 camRight = Camera.main.transform.right;
            camForward.y = 0f;
            camRight.y = 0f;
            camForward.Normalize();
            camRight.Normalize();

            Vector3 moveDirection = (camForward * input.y + camRight * input.x).normalized;

            float currentSpeed = walkSpeed;
            if (playerHunt != null && playerHunt.IsAiming()) {
                currentSpeed = crouchSpeed;
            }
            else if (IsSprinting()) {
                currentSpeed = sprintSpeed;
            }
            else if (IsCrouching()) {
                currentSpeed = crouchSpeed;
            }

            Vector3 targetVelocity = moveDirection * currentSpeed;
            rb.linearVelocity = new Vector3(targetVelocity.x, rb.linearVelocity.y, targetVelocity.z);

            if (moveDirection.sqrMagnitude > 0.001f)
            {
                Quaternion targetRotation = Quaternion.LookRotation(moveDirection);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, Time.fixedDeltaTime * 10f);
            }
        }

        private void ApplyGravity() {

        }

        public bool IsSprinting() {
            return Input.GetKey(KeyCode.LeftShift);
        }

        public bool IsCrouching() {
            return Input.GetKey(KeyCode.LeftControl);
        }

        public bool TryJump() {
            if (isGrounded && (playerHunt == null || !playerHunt.IsAiming())) {
                rb.AddForce(Vector3.up * jumpForce, ForceMode.Impulse);
                return true;
            }
            return false;
        }

        public bool IsMoving() {
            return currentInput.sqrMagnitude > 0.01f;
        }

        public bool IsPouncing() {
            return isPouncing;
        }

        public bool TryPounce(Vector3 targetPosition, float range) {
            if (isPouncing)
                return false;
            StartCoroutine(PerformPounce(targetPosition, range));
            return true;
        }

        private IEnumerator PerformPounce(Vector3 targetPosition, float range) {
            isPouncing = true;
            Vector3 startPos = transform.position;
            float duration = 0.5f;
            float elapsed = 0f;

            while (elapsed < duration) {
                elapsed += Time.deltaTime;
                float t = elapsed / duration;

                Vector3 currentPos = Vector3.Lerp(startPos, targetPosition, t);
                currentPos.y += Mathf.Sin(t * Mathf.PI) * 1.5f;

                rb.MovePosition(currentPos);
                yield return null;
            }

            isPouncing = false;
        }
    }
}
