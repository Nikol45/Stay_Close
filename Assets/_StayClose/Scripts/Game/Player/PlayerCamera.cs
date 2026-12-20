using System.Collections;
using StayClose.Game.Save;
using StayClose.Game.Animals;
using StayClose.Game.Core;
using StayClose.Game.Cub;
using StayClose.Game.Hunter;
using StayClose.Game.Interaction;
using StayClose.Game.Inventory;
using StayClose.Game.UI;
using UnityEngine;
using UnityEngine.Serialization;
using StayClose.Game.Presentation;

namespace StayClose.Game.Player
{
    [DefaultExecutionOrder(-100), RequireComponent(typeof(Camera))]
    public class PlayerCamera : MonoBehaviour
    {
        [Header("Target")]
        [SerializeField, Min(0f)] private float focusHeight = 0.3f;
        [SerializeField, HideInInspector, Min(0f)] private float lookAhead = 0.35f;
        [SerializeField, Min(0f)] private float cameraHeight = 0.8f;

        [Header("Vertical Look")]
        [SerializeField, HideInInspector, Min(0f)] private float verticalSensitivity = 2f;
        [SerializeField, Range(-80f, 80f)] private float minPitch = -10f;
        [SerializeField, Range(-80f, 89f)] private float maxPitch = 89f;

        [Header("Horizontal Look")]
        [SerializeField, HideInInspector, Min(0f)] private float horizontalSensitivity = 2f;

        [Header("Third Person Framing")]
        [SerializeField, Min(0.1f)] private float distance = 1f;
        [FormerlySerializedAs("movingDistance")]
        [SerializeField, Min(0.1f)] private float closeDistance = 0.65f;
        [FormerlySerializedAs("movingFocusHeight")]
        [SerializeField, HideInInspector, Min(0f)] private float closeFocusHeight = 0.45f;
        [FormerlySerializedAs("movingLookAhead")]
        [SerializeField, HideInInspector, Min(0f)] private float closeLookAhead = 0.45f;
        [FormerlySerializedAs("movingCameraHeight")]
        [SerializeField, HideInInspector, Min(0f)] private float closeCameraHeight = 0.6f;
        [SerializeField, HideInInspector, Min(0f)] private float farHeightOffset = 0.1f;
        [SerializeField, HideInInspector, Min(0f)] private float logExtraDistance = 1.5f;
        [SerializeField, HideInInspector, Min(0.1f)] private float centeredLookDownDistance = 1.15f;
        [SerializeField, HideInInspector, Min(0f)] private float centeredLookDownHeight = 0.25f;
        [SerializeField, HideInInspector, Range(0f, 88f)] private float closeFramingStartPitch = 16f;
        [SerializeField, HideInInspector, Range(1f, 89f)] private float closeFramingFullPitch = 30f;
        [SerializeField, HideInInspector, Min(0f)] private float framingChangeDelay = 0.5f;
        [SerializeField, HideInInspector, Min(0.01f)] private float framingTransitionTime = 0.48f;

        [Tooltip("Slope grade in percent before the third-person camera starts tilting.")]
        [SerializeField, HideInInspector, Min(0f)] private float terrainTiltStartGrade = 15f;
        [Tooltip("Slope grade in percent at which the camera reaches the configured tilt strength.")]
        [SerializeField, HideInInspector, Min(1f)] private float terrainTiltFullGrade = 35f;
        [Tooltip("Fraction of the terrain pitch applied to the camera.")]
        [SerializeField, HideInInspector, Range(0f, 1f)] private float terrainTiltStrength = 0.5f;

        [Header("Obstacles")]
        [SerializeField] private LayerMask obstacleMask = ~0;
        [SerializeField, HideInInspector, Min(0.01f)] private float cameraRadius = 0.2f;
        [SerializeField, HideInInspector, Min(0f)] private float collisionPadding = 0.05f;
        [SerializeField, HideInInspector, Min(0.01f)] private float collisionReturnTime = 0.1f;

        private Transform target;
        private GroundTilt groundTilt;
        private PlayerController followedPlayer;
        private GameInput gameInput;
        private InventoryPanel inventoryPanel;
        private CubCare cubCare;
        private PlayerInteraction interaction;
        private ActorAnimation animationState;
        private float pitch;
        private float yaw;
        private bool lookingBack;
        private float logBlend;
        private float framingBlend;
        private float framingVelocity;
        private float centeredFramingBlend;
        private float centeredFramingVelocity;
        private float framingDelayRemaining;
        private bool framingHeld;
        private float collisionOffset;
        private float collisionVelocity;
        private readonly RaycastHit[] obstacleHits = new RaycastHit[16];
        private bool initialized;
        private Camera viewCamera;
        private float originalFieldOfView;
        private bool storyView;
        private bool introView;
        private Vector3 authoredPosition;
        private Quaternion authoredRotation;
        private float authoredFieldOfView;
        private Vector3 introPosition;
        private Quaternion introRotation;
        private float introFieldOfView;

        internal void BeginIntro()
        {
            introPosition = authoredPosition;
            introRotation = authoredRotation;
            introFieldOfView = authoredFieldOfView;
            introView = true;
            ResetFollow();
            transform.SetPositionAndRotation(introPosition, introRotation);
            viewCamera.fieldOfView = introFieldOfView;
        }

        internal IEnumerator ApproachSleepingPlayer(float duration)
        {
            if (!introView) BeginIntro();
            MenuBackdrop reveal = MenuBackdrop.ClaimForCamera();
            try
            {
                while (reveal != null && !reveal.IsReady)
                    yield return null;

                float elapsed = 0f;
                while (elapsed < duration)
                {
                    if (Time.deltaTime <= 0f) { yield return null; continue; }
                    elapsed = Mathf.Min(duration, elapsed + Time.deltaTime);
                    FollowTarget(Time.deltaTime);
                    float blend = Mathf.SmoothStep(0f, 1f, elapsed / duration);
                    transform.SetPositionAndRotation(Vector3.Lerp(introPosition, transform.position, blend),
                        Quaternion.Slerp(introRotation, transform.rotation, blend));
                    viewCamera.fieldOfView = Mathf.Lerp(introFieldOfView, originalFieldOfView, blend);
                    if (elapsed < duration)
                    {
                        if (reveal != null) reveal.SetProgress(blend);
                        yield return null;
                    }
                }
                viewCamera.fieldOfView = originalFieldOfView;
            }
            finally
            {
                introView = false;
                if (reveal != null) reveal.SetProgress(1f);
            }
        }

        internal void ShowStoryView(Vector3 position, Quaternion rotation)
        {
            storyView = true;
            transform.SetPositionAndRotation(position, rotation);
        }

        internal void ClearStoryView()
        {
            if (!storyView) return;
            storyView = false;
            RefreshAfterRestore();
        }

        public Quaternion PlanarRotation => Quaternion.Euler(0f, yaw, 0f);
        private float ViewYaw => lookingBack ? yaw + 180f : yaw;
        private bool IsNursing => cubCare != null && cubCare.IsNursing;

        private void Awake()
        {
            authoredPosition = transform.position;
            authoredRotation = transform.rotation;
            authoredFieldOfView = GetComponent<Camera>().fieldOfView;
            gameInput = FindFirstObjectByType<GameInput>();
            SceneReferences.TryFindUnique(SceneReferences.InventoryPanelTag, this, out inventoryPanel, false);
            SceneReferences.TryFindUnique(SceneReferences.CubTag, this, out cubCare, false);
            SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out target);
        }

        private void OnEnable()
        {
            viewCamera = GetComponent<Camera>();
            originalFieldOfView = viewCamera.fieldOfView;
            ResetFollow();
        }

        private void OnDisable()
        {
            introView = false;
            viewCamera.fieldOfView = originalFieldOfView;
        }

        private void Update()
        {
            if (storyView || introView || target == null || Time.deltaTime <= 0f)
                return;

            lookingBack = false;
            if (followedPlayer != null && followedPlayer.IsGuidedMovement)
            {
                float blend = 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime);
                yaw = Mathf.LerpAngle(yaw, target.eulerAngles.y, blend);
                pitch = Mathf.Lerp(pitch, DefaultPitch(), blend);
            }
            else if (gameInput == null || gameInput.CameraEnabled)
            {
                Vector2 look = GameInput.ReadCameraLook();
                UpdateVerticalLook(look.y);
                yaw = Mathf.Repeat(yaw + look.x * horizontalSensitivity * GameSettings.MouseSensitivity, 360f);
                lookingBack = GameInput.IsLookBackHeld();
            }
        }

        private float shakeStrength, shakeTime, shakeDuration;

        // Short jolt of the view, for example after a hit.
        internal void Shake(float strength, float duration)
        {
            float remaining = shakeDuration > 0f ? shakeStrength * shakeTime / shakeDuration : 0f;
            if (strength < remaining) return;
            shakeStrength = strength;
            shakeDuration = shakeTime = Mathf.Max(0.05f, duration);
        }

        private void ApplyShake()
        {
            if (shakeTime <= 0f) return;
            shakeTime -= Time.deltaTime;
            float fade = Mathf.Clamp01(shakeTime / shakeDuration);
            float amount = shakeStrength * fade * fade;
            transform.position += Random.insideUnitSphere * amount;
            transform.rotation = Quaternion.Euler(Random.Range(-1f, 1f) * amount * 12f,
                Random.Range(-1f, 1f) * amount * 12f, 0f) * transform.rotation;
        }

        private void LateUpdate()
        {
            if (storyView || introView || target == null || Time.deltaTime <= 0f)
                return;
            viewCamera.fieldOfView = originalFieldOfView;
            FollowTarget(Time.deltaTime);
            ApplyShake();
        }

        private void UpdateVerticalLook(float mouseInput)
        {
            pitch = Mathf.Clamp(pitch - mouseInput * verticalSensitivity * GameSettings.MouseSensitivity, minPitch, maxPitch);
        }

        private void FollowTarget(float deltaTime)
        {
            if (!initialized)
            {
                collisionVelocity = 0f;
            }

            UpdateFraming(deltaTime);
            float frameFocus = Mathf.Lerp(focusHeight, closeFocusHeight, framingBlend);
            float frameAhead = Mathf.Lerp(lookAhead, closeLookAhead, framingBlend);
            float frameHeight = Mathf.Lerp(cameraHeight, closeCameraHeight, framingBlend);
            bool onLog = followedPlayer != null && followedPlayer.IsGuidedMovement;
            logBlend = Mathf.MoveTowards(logBlend, onLog ? 1f : 0f, deltaTime);
            float frameDistance = Mathf.Lerp(distance, closeDistance, framingBlend) + logExtraDistance * Mathf.SmoothStep(0f, 1f, logBlend);
            Quaternion viewRotation = Quaternion.Euler(pitch, ViewYaw, 0f);
            Vector3 pivot = target.position + Vector3.up * frameFocus;
            Vector3 lookPoint = pivot + Quaternion.Euler(0f, ViewYaw, 0f) * Vector3.forward * frameAhead;
            float orbitDistance = new Vector2(frameDistance + frameAhead, frameHeight - frameFocus).magnitude;
            Vector3 desiredPosition = lookPoint - viewRotation * Vector3.forward * orbitDistance;
            desiredPosition.y += farHeightOffset * (1f - framingBlend);
            float centeredWeight = framingBlend * centeredFramingBlend;
            Vector3 centeredPivot = target.position + Vector3.up * centeredLookDownHeight;
            Vector3 centeredPosition = centeredPivot - viewRotation * Vector3.forward * centeredLookDownDistance;
            desiredPosition = Vector3.Lerp(desiredPosition, centeredPosition, centeredWeight);
            pivot = Vector3.Lerp(pivot, centeredPivot, centeredWeight);
            Quaternion terrainTilt = GetCameraTerrainTilt();
            Vector3 direction = terrainTilt * (desiredPosition - pivot);
            pivot = target.position + terrainTilt * (pivot - target.position);
            viewRotation = terrainTilt * viewRotation;
            float availableDistance = FindClearDistance(pivot, direction);
            float blockedDistance = direction.magnitude - availableDistance;

            // pull the camera in immediately at a wall and ease it back out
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
            transform.SetPositionAndRotation(pivot + direction.normalized * clearDistance, viewRotation);

            initialized = true;
        }

        private Quaternion GetCameraTerrainTilt()
        {
            if (groundTilt == null || (followedPlayer != null && (followedPlayer.IsGuidedMovement || followedPlayer.IsRavineFalling)))
                return Quaternion.identity;

            Quaternion planarRotation = Quaternion.Euler(0f, ViewYaw, 0f);
            Vector3 up = groundTilt.WorldTilt * Vector3.up;
            float pitchTangent = Vector3.Dot(up, planarRotation * Vector3.forward) / Mathf.Max(up.y, 0.01f);
            float grade = Mathf.Abs(pitchTangent) * 100f;
            float blend = Mathf.InverseLerp(terrainTiltStartGrade, terrainTiltFullGrade, grade);
            float pitchOffset = Mathf.Atan(pitchTangent) * Mathf.Rad2Deg * terrainTiltStrength * Mathf.SmoothStep(0f, 1f, blend);
            pitchOffset = Mathf.Clamp(pitch + pitchOffset, -89f, 89f) - pitch;
            return Quaternion.AngleAxis(pitchOffset, planarRotation * Vector3.right);
        }

        private void UpdateFraming(float deltaTime)
        {
            bool nursing = IsNursing;
            // reuse the highlighted target from the previous interaction update
            bool watchingLoot = !nursing && interaction != null && interaction.isActiveAndEnabled
                && (gameInput == null || gameInput.GameplayEnabled)
                && (animationState == null || !animationState.IsBusy)
                && interaction.GetTarget() is WorldItem loot && loot != null
                && loot.isActiveAndEnabled && loot.CanInteract(interaction);
            bool inventoryOpen = !nursing && inventoryPanel != null && inventoryPanel.IsOpen();
            if (inventoryOpen || watchingLoot)
            {
                framingHeld = true;
                framingVelocity = centeredFramingVelocity = 0f;
                framingDelayRemaining = framingChangeDelay;
                return;
            }

            if (nursing)
                framingDelayRemaining = 0f;
            else if (framingHeld)
                framingDelayRemaining = framingChangeDelay;
            framingHeld = false;

            float blendDelta = Mathf.Max(0f, deltaTime - framingDelayRemaining);
            framingDelayRemaining = Mathf.Max(0f, framingDelayRemaining - deltaTime);
            if (blendDelta <= 0f)
                return;

            float closeBlend = nursing ? 0f : Mathf.SmoothStep(0f, 1f,
                Mathf.InverseLerp(closeFramingStartPitch, closeFramingFullPitch, pitch));
            framingBlend = Mathf.Clamp01(Mathf.SmoothDamp(framingBlend, closeBlend, ref framingVelocity,
                framingTransitionTime, Mathf.Infinity, blendDelta));

            float centeredBlend = nursing ? 0f : GetCenteredFraming();
            centeredFramingBlend = Mathf.SmoothDamp(centeredFramingBlend, centeredBlend,
                ref centeredFramingVelocity, framingTransitionTime, Mathf.Infinity, blendDelta);
        }

        private float GetCenteredFraming()
        {
            Vector2 movement = gameInput == null || gameInput.GameplayEnabled
                ? GameInput.ReadMovement() : Vector2.zero;
            if (movement.sqrMagnitude > 0.01f)
                return movement.y > 0f ? 0f : 1f;

            Vector3 bodyForward = Vector3.ProjectOnPlane(target.forward, Vector3.up).normalized;
            float alignment = Vector3.Dot(bodyForward, PlanarRotation * Vector3.forward);
            return 1f - Mathf.InverseLerp(0.35f, 0.7f, alignment);
        }

        private float FindClearDistance(Vector3 pivot, Vector3 direction)
        {
            float clearDistance = direction.magnitude;
            if (clearDistance <= 0.0001f)
                return 0f;

            var path = new Ray(pivot, direction / clearDistance);
            RaycastHit[] hits = PhysicsQueries.SphereCast(path, cameraRadius, clearDistance, obstacleHits, out int count,
                obstacleMask, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hits[i];
                Collider collider = hit.collider;
                if (!IsCameraObstacle(collider))
                    continue;

                // A contact around the pivot only blocks the camera if the path crosses it
                if (hit.distance == 0f && !collider.Raycast(path, out _, clearDistance))
                    continue;

                clearDistance = Mathf.Min(clearDistance, Mathf.Max(0f, hit.distance - collisionPadding));
            }

            return clearDistance;
        }

        private bool IsCameraObstacle(Collider collider)
        {
            return collider != null && !collider.transform.IsChildOf(target)
                && (collider.excludeLayers.value & (1 << target.gameObject.layer)) == 0
                && collider.GetComponentInParent<WorldItem>() == null
                && collider.GetComponentInParent<CubController>() == null
                && collider.GetComponentInParent<PreyController>() == null
                && collider.GetComponentInParent<ChickenController>() == null
                && collider.GetComponentInParent<HunterController>() == null;
        }

        public void SetTarget(Transform newTarget)
        {
            target = newTarget;
            ResetFollow();
        }

        internal SavePreviewData GetCheckpointView() => new SavePreviewData
        {
            position = transform.position,
            rotation = transform.rotation,
            fieldOfView = viewCamera.fieldOfView
        };

        internal void CancelIntro() => introView = false;

        public void RefreshAfterRestore(SavePreviewData preview = null)
        {
            if (introView) return;
            ResetFollow();
            if (target == null) return;
            if (preview != null)
            {
                yaw = preview.rotation.eulerAngles.y;
                pitch = Mathf.Clamp(Mathf.DeltaAngle(0f, preview.rotation.eulerAngles.x), minPitch, maxPitch);
                transform.SetPositionAndRotation(preview.position, preview.rotation);
                viewCamera.fieldOfView = preview.fieldOfView;
                return;
            }
            FollowTarget(0f);
        }

        private float DefaultPitch() =>
            Mathf.Clamp(Mathf.Atan2(cameraHeight - focusHeight, distance + lookAhead)
                * Mathf.Rad2Deg, minPitch, maxPitch);

        private void ResetFollow()
        {
            groundTilt = target != null ? target.GetComponentInParent<GroundTilt>() : null;
            followedPlayer = target != null ? target.GetComponentInParent<PlayerController>() : null;
            interaction = target != null ? target.GetComponentInParent<PlayerInteraction>() : null;
            animationState = target != null ? target.GetComponentInParent<ActorAnimation>() : null;
            framingBlend = framingVelocity = 0f;
            centeredFramingBlend = centeredFramingVelocity = 0f;
            framingDelayRemaining = 0f;
            framingHeld = false;
            yaw = target != null ? target.eulerAngles.y : transform.eulerAngles.y;
            // restore the configured framing height and distance
            pitch = DefaultPitch();
            initialized = false;
        }

        private void OnValidate()
        {
            maxPitch = Mathf.Max(minPitch, maxPitch);
            terrainTiltFullGrade = Mathf.Max(terrainTiltStartGrade + 1f, terrainTiltFullGrade);
            closeFramingFullPitch = Mathf.Max(closeFramingStartPitch + 1f, closeFramingFullPitch);
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        }
    }
}
