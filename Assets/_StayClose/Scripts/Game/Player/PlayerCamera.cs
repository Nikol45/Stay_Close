// volne obzeranie, pohlad prvej a tretej osoby a ochrana kamery pred stenami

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
using UnityEngine.Rendering;
using UnityEngine.Serialization;
using StayClose.Game.Presentation;

namespace StayClose.Game.Player
{
    [DefaultExecutionOrder(-100), RequireComponent(typeof(Camera))]
    public class PlayerCamera : MonoBehaviour
    {
        [Header("Target")]
        [SerializeField, Min(0f)] private float focusHeight = 0.3f;
        [SerializeField, Min(0f)] private float lookAhead = 0.35f;
        [SerializeField, Min(0f)] private float cameraHeight = 0.8f;

        [Header("Vertical Look")]
        [SerializeField, Min(0f)] private float verticalSensitivity = 2f;
        [SerializeField, Range(-80f, 80f)] private float minPitch = 0f;
        [SerializeField, Range(-80f, 89f)] private float maxPitch = 89f;

        [Header("Horizontal Look")]
        [SerializeField, Min(0f)] private float horizontalSensitivity = 1f;

        [Header("First Person")]
        [SerializeField] private bool firstPerson;
        [SerializeField, Min(0.05f)] private float firstPersonHeight = 0.38f;
        [SerializeField, Min(0f)] private float firstPersonForward = 0.13f;

        [SerializeField, Range(-85f, 0f)] private float firstPersonMinPitch = -65f;
        [SerializeField, Range(0f, 89f)] private float firstPersonMaxPitch = 85f;
        [SerializeField, Min(0.01f)] private float viewSwitchDuration = 0.15f;
        [SerializeField, Range(40f, 100f)] private float firstPersonFieldOfView = 70f;
        private float originalFieldOfView;
        private float viewSwitchFieldOfView;
        private float firstPersonPitch = 0f;
        private float thirdPersonPitch;
        private float viewSwitchElapsed;
        private bool switchingView;
        private Vector3 viewSwitchPosition;
        private Quaternion viewSwitchRotation;

        [Header("Third Person Framing")]
        [SerializeField, Min(0.1f)] private float distance = 1f;
        [FormerlySerializedAs("movingDistance")]
        [SerializeField, Min(0.1f)] private float closeDistance = 0.65f;
        [FormerlySerializedAs("movingFocusHeight")]
        [SerializeField, Min(0f)] private float closeFocusHeight = 0.45f;
        [FormerlySerializedAs("movingLookAhead")]
        [SerializeField, Min(0f)] private float closeLookAhead = 0.45f;
        [FormerlySerializedAs("movingCameraHeight")]
        [SerializeField, Min(0f)] private float closeCameraHeight = 0.6f;
        [SerializeField, Min(0f)] private float farHeightOffset = 0.1f;
        [SerializeField, Min(0f)] private float logExtraDistance = 1.5f;
        [SerializeField, Min(0.1f)] private float centeredLookDownDistance = 1.15f;
        [SerializeField, Min(0f)] private float centeredLookDownHeight = 0.25f;
        [SerializeField, Range(0f, 88f)] private float closeFramingStartPitch = 16f;
        [SerializeField, Range(1f, 89f)] private float closeFramingFullPitch = 30f;
        [SerializeField, Min(0f)] private float framingChangeDelay = 0.5f;
        [SerializeField, Min(0.01f)] private float framingTransitionTime = 0.48f;

        [Tooltip("Slope grade in percent before the third-person camera starts tilting.")]
        [SerializeField, Min(0f)] private float terrainTiltStartGrade = 15f;
        [Tooltip("Slope grade in percent at which the camera reaches the configured tilt strength.")]
        [SerializeField, Min(1f)] private float terrainTiltFullGrade = 35f;
        [Tooltip("Fraction of the terrain pitch applied to the camera.")]
        [SerializeField, Range(0f, 1f)] private float terrainTiltStrength = 0.5f;

        [Header("Obstacles")]
        [SerializeField] private LayerMask obstacleMask = ~0;
        [SerializeField, Min(0.01f)] private float cameraRadius = 0.2f;
        [SerializeField, Min(0f)] private float collisionPadding = 0.05f;
        [SerializeField, Min(0.01f)] private float collisionReturnTime = 0.1f;

        private Transform target;
        private GroundTilt groundTilt;
        private PlayerController followedPlayer;
        private GameInput gameInput;
        private InventoryPanel inventoryPanel;
        private CubCare cubCare;
        private bool restoreFirstPersonAfterNursing;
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
            RestoreBody();
            firstPerson = false;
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
            RestoreBody();
            transform.SetPositionAndRotation(position, rotation);
        }

        internal void ClearStoryView()
        {
            if (!storyView) return;
            storyView = false;
            RefreshAfterRestore();
        }
        private Transform bodyTarget;
        private Renderer[] bodyRenderers;
        private bool[] previousRendering;
        private bool bodyHidden;
        private FirstPersonLegs frontLegs;
        [FormerlySerializedAs("showFirstPersonBody")]
        [SerializeField] private bool showFirstPersonLegs = true;
        private float originalNearClip;

        public bool IsFirstPerson => firstPerson;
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
            originalNearClip = viewCamera.nearClipPlane;
            originalFieldOfView = viewCamera.fieldOfView;
            RenderPipelineManager.beginCameraRendering += BeginCameraRendering;
            RenderPipelineManager.endCameraRendering += EndCameraRendering;
            ResetFollow();
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= BeginCameraRendering;
            RenderPipelineManager.endCameraRendering -= EndCameraRendering;
            introView = false;
            RestoreBody();
            viewCamera.nearClipPlane = originalNearClip;
            viewCamera.fieldOfView = originalFieldOfView;
        }

        private void Update()
        {
            if (storyView || introView || target == null || Time.deltaTime <= 0f)
                return;

            lookingBack = false;
            bool nursing = IsNursing;
            if (nursing && firstPerson)
            {
                restoreFirstPersonAfterNursing = true;
                SwitchView(false);
            }
            else if (!nursing && restoreFirstPersonAfterNursing)
            {
                restoreFirstPersonAfterNursing = false;
                SwitchView(true);
            }

            if (followedPlayer != null && followedPlayer.IsGuidedMovement)
            {
                if (firstPerson) SwitchView(false);
                float blend = 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime);
                yaw = Mathf.LerpAngle(yaw, target.eulerAngles.y, blend);
                pitch = Mathf.Lerp(pitch, DefaultThirdPersonPitch(), blend);
            }
            else if (gameInput == null || gameInput.CameraEnabled)
            {
                if (!nursing && GameInput.WasToggleViewPressed())
                {
                    SwitchView(!firstPerson);
                }

                Vector2 look = GameInput.ReadCameraLook();
                UpdateVerticalLook(look.y);
                yaw = Mathf.Repeat(yaw + look.x * horizontalSensitivity * GameSettings.MouseSensitivity, 360f);
                lookingBack = !firstPerson && GameInput.IsLookBackHeld();
            }

            if (firstPerson && animationState != null && animationState.IsSleeping)
                SwitchView(false);
        }

        private void SwitchView(bool useFirstPerson)
        {
            if (firstPerson)
                firstPersonPitch = pitch;
            else
                thirdPersonPitch = pitch;
            firstPerson = useFirstPerson;
            pitch = firstPerson ? firstPersonPitch : thirdPersonPitch;
            viewSwitchPosition = transform.position;
            viewSwitchRotation = transform.rotation;
            viewSwitchFieldOfView = viewCamera.fieldOfView;
            viewSwitchElapsed = 0f;
            switchingView = true;
            initialized = false;
            RestoreBody();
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
            LateUpdateFollow();
            ApplyShake();
        }

        private void LateUpdateFollow()
        {
            viewCamera.fieldOfView = firstPerson ? firstPersonFieldOfView : originalFieldOfView;
            viewCamera.nearClipPlane = firstPerson ? Mathf.Min(originalNearClip, 0.03f) : originalNearClip;
            if (firstPerson)
                FollowFirstPerson();
            else
                FollowTarget(Time.deltaTime);

            if (switchingView)
            {
                viewSwitchElapsed += Time.deltaTime;
                float progress = Mathf.Clamp01(viewSwitchElapsed / viewSwitchDuration);
                float blend = progress * progress * (3f - 2f * progress);
                viewCamera.fieldOfView = Mathf.Lerp(viewSwitchFieldOfView, viewCamera.fieldOfView, blend);
                Vector3 position = Vector3.Lerp(viewSwitchPosition, transform.position, blend);
                Vector3 pivot = target.position + Vector3.up * firstPersonHeight;
                Vector3 direction = position - pivot;
                position = pivot + direction.normalized * FindClearDistance(pivot, direction);
                transform.SetPositionAndRotation(position, Quaternion.Slerp(viewSwitchRotation, transform.rotation, blend));
                switchingView = progress < 1f;
            }
        }

        private void UpdateVerticalLook(float mouseInput)
        {
            float lower = firstPerson ? firstPersonMinPitch : minPitch;
            float upper = firstPerson ? firstPersonMaxPitch : maxPitch;
            pitch = Mathf.Clamp(pitch - mouseInput * verticalSensitivity * GameSettings.MouseSensitivity, lower, upper);
        }

        private void FollowFirstPerson()
        {
            Vector3 eye = target.position + Vector3.up * firstPersonHeight;
            // the eye follows the body without orbiting with the view or following head sway
            Vector3 direction = target.forward * firstPersonForward;
            float clearDistance = FindClearDistance(eye, direction);
            transform.SetPositionAndRotation(eye + direction.normalized * clearDistance,
                Quaternion.Euler(pitch, yaw, 0f));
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
            if (inventoryOpen || (!switchingView && watchingLoot))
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
            RestoreBody();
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
                firstPerson = false;
                yaw = preview.rotation.eulerAngles.y;
                pitch = Mathf.Clamp(Mathf.DeltaAngle(0f, preview.rotation.eulerAngles.x), minPitch, maxPitch);
                transform.SetPositionAndRotation(preview.position, preview.rotation);
                viewCamera.fieldOfView = preview.fieldOfView;
                return;
            }
            if (firstPerson) FollowFirstPerson();
            else FollowTarget(0f);
        }

        private float DefaultThirdPersonPitch() =>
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
            frontLegs = target != null ? target.GetComponentInParent<FirstPersonLegs>() : null;
            yaw = target != null ? target.eulerAngles.y : transform.eulerAngles.y;
            // restore the configured framing height and distance
            thirdPersonPitch = DefaultThirdPersonPitch();
            pitch = firstPerson ? Mathf.Clamp(firstPersonPitch, firstPersonMinPitch, firstPersonMaxPitch) : thirdPersonPitch;
            switchingView = false;
            initialized = false;
        }

        private void BeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (camera != viewCamera || storyView || introView || !firstPerson || target == null)
                return;

            if (bodyTarget != target)
            {
                RestoreBody();
                bodyTarget = target;
                bodyRenderers = target.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                previousRendering = new bool[bodyRenderers.Length];
            }

            for (int i = 0; i < bodyRenderers.Length; i++)
            {
                if (bodyRenderers[i] == null)
                    continue;
                previousRendering[i] = bodyRenderers[i].forceRenderingOff;
                bodyRenderers[i].forceRenderingOff = true;
            }
            if (showFirstPersonLegs && frontLegs != null && frontLegs.isActiveAndEnabled && frontLegs.Renderer != null)
                frontLegs.Renderer.forceRenderingOff = false;
            bodyHidden = true;
        }

        private void EndCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (camera == viewCamera)
                RestoreBody();
        }

        private void RestoreBody()
        {
            if (!bodyHidden || bodyRenderers == null)
                return;

            for (int i = 0; i < bodyRenderers.Length; i++)
                if (bodyRenderers[i] != null)
                    bodyRenderers[i].forceRenderingOff = previousRendering[i];
            bodyHidden = false;
        }

        private void OnValidate()
        {
            maxPitch = Mathf.Max(minPitch, maxPitch);
            terrainTiltFullGrade = Mathf.Max(terrainTiltStartGrade + 1f, terrainTiltFullGrade);
            closeFramingFullPitch = Mathf.Max(closeFramingStartPitch + 1f, closeFramingFullPitch);
            pitch = Mathf.Clamp(pitch, firstPerson ? firstPersonMinPitch : minPitch,
                firstPerson ? firstPersonMaxPitch : maxPitch);
        }
    }
}
