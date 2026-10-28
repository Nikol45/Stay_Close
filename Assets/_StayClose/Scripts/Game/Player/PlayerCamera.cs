// sleduje lisku zozadu, mys ovlada obzeranie a koliesko priblizenie

using StayClose.Game.Core;
using UnityEngine;

namespace StayClose.Game.Player
{
    [RequireComponent(typeof(Camera))]
    public class PlayerCamera : MonoBehaviour
    {
        [Header("Target")]
        [SerializeField, Min(0f)] private float focusHeight = 0.3f;
        [SerializeField, Min(0f)] private float lookAhead = 0.35f;
        [SerializeField, Min(0f)] private float cameraHeight = 0.8f;

        [Header("Vertical Look")]
        [SerializeField, Min(0f)] private float verticalSensitivity = 2f;
        [SerializeField, Range(-80f, 80f)] private float minPitch = 10f;
        [SerializeField, Range(-80f, 80f)] private float maxPitch = 30f;

        [Header("Horizontal Look")]
        [SerializeField, Min(0f)] private float horizontalSensitivity = 1f;
        [SerializeField, Range(0f, 80f)] private float maxYawOffset = 25f;
        [SerializeField, Min(1f)] private float yawReturnSpeed = 120f;

        [Header("Zoom")]
        [SerializeField, Min(0.1f)] private float distance = 1f;
        [SerializeField, Min(0.1f)] private float minZoomDistance = 0.5f;
        [SerializeField, Min(0.1f)] private float maxZoomDistance = 2f;
        [SerializeField, Min(0f)] private float zoomSpeed = 2f;
        [SerializeField, Min(0.01f)] private float zoomSmoothTime = 0.1f;

        [Header("Obstacles")]
        [SerializeField] private LayerMask obstacleMask = ~0;
        [SerializeField, Min(0.01f)] private float cameraRadius = 0.2f;
        [SerializeField, Min(0f)] private float collisionPadding = 0.05f;
        [SerializeField, Min(0.01f)] private float collisionReturnTime = 0.1f;

        private Transform target;
        private GameInput gameInput;
        private PlayerHunt playerHunt;
        private float pitch;
        private float yawOffset;
        private float currentDistance;
        private float zoomVelocity;
        private float collisionOffset;
        private float collisionVelocity;
        private bool initialized;

        private void Awake()
        {
            gameInput = FindFirstObjectByType<GameInput>();
            SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out target);
        }

        private void OnEnable()
        {
            ResetFollow();
        }

        private void LateUpdate()
        {
            if (target == null || Time.deltaTime <= 0f)
                return;

            if (gameInput == null || gameInput.CameraEnabled)
            {
                // Koliesko pocas nabijania patri dopadu, aj v snimke pustenia tlacidla.
                if (playerHunt == null || !playerHunt.UsesPounceScroll)
                    distance -= GameInput.ReadCameraZoom() * zoomSpeed;
                Vector2 look = GameInput.ReadCameraLook();
                UpdateVerticalLook(look.y);
                bool moving = Mathf.Abs(GameInput.ReadMovement().y) > 0.01f;
                UpdateHorizontalLook(look.x, moving, GameInput.IsFreeLookHeld(), Time.deltaTime);
            }

            distance = Mathf.Clamp(distance, minZoomDistance, maxZoomDistance);
            FollowTarget(Time.deltaTime);
        }

        private void UpdateVerticalLook(float mouseInput)
        {
            pitch = Mathf.Clamp(pitch - mouseInput * verticalSensitivity, minPitch, maxPitch);
        }

        private void UpdateHorizontalLook(float mouseInput, bool moving, bool freeLookHeld, float deltaTime)
        {
            if (!moving || freeLookHeld)
            {
                yawOffset = Mathf.Clamp(yawOffset + mouseInput * horizontalSensitivity,
                    -maxYawOffset, maxYawOffset);
            }
            else
            {
                // Pri pohybe bez laveho tlacidla mysi vratime pohlad za lisku.
                yawOffset = Mathf.MoveTowards(yawOffset, 0f, yawReturnSpeed * deltaTime);
            }
        }

        private void FollowTarget(float deltaTime)
        {
            if (!initialized)
            {
                currentDistance = distance;
                zoomVelocity = collisionVelocity = 0f;
            }

            currentDistance = Mathf.SmoothDamp(currentDistance, distance, ref zoomVelocity,
                zoomSmoothTime, Mathf.Infinity, deltaTime);

            // Poloha aj smer idu priamo za liskou, aby kamera nezaostavala pri behu.
            Vector3 forward = Quaternion.Euler(0f, target.eulerAngles.y, 0f) * Vector3.forward;
            Vector3 pivot = target.position + Vector3.up * focusHeight;
            Vector3 lookPoint = pivot + forward * lookAhead;
            float orbitDistance = new Vector2(currentDistance + lookAhead, cameraHeight - focusHeight).magnitude;
            Quaternion rotation = Quaternion.Euler(pitch, target.eulerAngles.y + yawOffset, 0f);
            Vector3 desiredPosition = lookPoint - rotation * Vector3.forward * orbitDistance;
            Vector3 direction = desiredPosition - pivot;
            float availableDistance = FindClearDistance(pivot, direction);
            float blockedDistance = direction.magnitude - availableDistance;

            // Pred stenou kameru priblizime hned, naspat ju vraciame plynulo.
            if (!initialized || blockedDistance > collisionOffset)
            {
                collisionOffset = blockedDistance;
                collisionVelocity = 0f;
            }
            else
            {
                collisionOffset = Mathf.SmoothDamp(collisionOffset, blockedDistance,
                    ref collisionVelocity, collisionReturnTime, Mathf.Infinity, deltaTime);
            }

            float clearDistance = Mathf.Max(0f, direction.magnitude - collisionOffset);
            transform.position = pivot + direction.normalized * clearDistance;
            Vector3 lookDirection = lookPoint - transform.position;
            if (lookDirection.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.LookRotation(lookDirection, Vector3.up);

            initialized = true;
        }

        private float FindClearDistance(Vector3 pivot, Vector3 direction)
        {
            float clearDistance = direction.magnitude;
            RaycastHit[] hits = Physics.SphereCastAll(pivot, cameraRadius, direction.normalized,
                clearDistance, obstacleMask, QueryTriggerInteraction.Ignore);

            foreach (RaycastHit hit in hits)
            {
                // Vlastny collider lisky nesmie odtlacat kameru.
                if (hit.collider.transform.IsChildOf(target))
                    continue;

                clearDistance = Mathf.Min(clearDistance, Mathf.Max(0f, hit.distance - collisionPadding));
            }

            return clearDistance;
        }

        public void SetTarget(Transform newTarget)
        {
            target = newTarget;
            ResetFollow();
        }

        private void ResetFollow()
        {
            playerHunt = target != null ? target.GetComponentInParent<PlayerHunt>() : null;
            yawOffset = 0f;
            // Zacneme v rovnakom zabere ako pred pridanim pohybu mysi.
            pitch = Mathf.Clamp(Mathf.Atan2(cameraHeight - focusHeight, distance + lookAhead)
                * Mathf.Rad2Deg, minPitch, maxPitch);
            initialized = false;
        }

        private void OnValidate()
        {
            maxZoomDistance = Mathf.Max(minZoomDistance, maxZoomDistance);
            distance = Mathf.Clamp(distance, minZoomDistance, maxZoomDistance);
            maxPitch = Mathf.Max(minPitch, maxPitch);
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
            yawOffset = Mathf.Clamp(yawOffset, -maxYawOffset, maxYawOffset);
        }
    }
}
