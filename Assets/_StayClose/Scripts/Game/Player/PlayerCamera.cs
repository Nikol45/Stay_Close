// riadi kameru hráča

using UnityEngine;

namespace StayClose.Game.Player
{
    public class PlayerCamera : MonoBehaviour
    {
        [Header("Target Settings")]
        public Transform target;
        public Vector3 offset = new Vector3(0f, 1.5f, -4f);
        public float mouseSensitivity = 2f;

        [Header("Obstacle Collision Settings")]
        public LayerMask obstacleMask = ~0;
        public float minDistance = 0.8f;
        public float cameraRadius = 0.2f;

        private float pitch = 0f;
        private float yaw = 0f;

        private void LateUpdate() {
            if (target == null)
                return;

            UpdateRotation();
            AvoidObstacles();
        }

        private void UpdateRotation() {
            yaw += Input.GetAxis("Mouse X") * mouseSensitivity;
            pitch -= Input.GetAxis("Mouse Y") * mouseSensitivity;
            pitch = Mathf.Clamp(pitch, -15f, 60f);
        }

        private void AvoidObstacles() {
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 focusPoint = target.position + Vector3.up * offset.y;
            Vector3 desiredPosition = focusPoint + rotation * new Vector3(0f, 0f, offset.z);

            Vector3 direction = desiredPosition - focusPoint;
            float maxDistance = direction.magnitude;

            if (Physics.SphereCast(focusPoint, cameraRadius, direction.normalized, out RaycastHit hit, maxDistance, obstacleMask)) {
                float clampedDistance = Mathf.Max(hit.distance, minDistance);
                transform.position = focusPoint + direction.normalized * clampedDistance;
            }
            else {
                transform.position = desiredPosition;
            }

            transform.rotation = rotation;
        }

        public void SetTarget(Transform newTarget) {
            target = newTarget;
        }
    }
}
