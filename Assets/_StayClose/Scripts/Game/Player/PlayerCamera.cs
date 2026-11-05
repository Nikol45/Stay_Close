// volne obzeranie, pohlad prvej a tretej osoby a ochrana kamery pred stenami

using StayClose.Game.Core;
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
        [SerializeField, Min(0.1f)] private float movingDistance = 0.65f;
        [SerializeField, Min(0f)] private float movingFocusHeight = 0.45f;
        [SerializeField, Min(0f)] private float movingLookAhead = 0.45f;
        [SerializeField, Min(0f)] private float movingCameraHeight = 0.6f;
        [SerializeField, Min(0f)] private float framingChangeDelay = 0.5f;
        [SerializeField, Min(0.01f)] private float framingTransitionTime = 1.2f;

        [Header("Obstacles")]
        [SerializeField] private LayerMask obstacleMask = ~0;
        [SerializeField, Min(0.01f)] private float cameraRadius = 0.2f;
        [SerializeField, Min(0f)] private float collisionPadding = 0.05f;
        [SerializeField, Min(0.01f)] private float collisionReturnTime = 0.1f;

        private Transform target;
        private GameInput gameInput;
        private GameController gameController;
        private InventoryPanel inventoryPanel;
        private PlayerController movement;
        private PlayerInteraction interaction;
        private ActorAnimation animationState;
        private float pitch;
        private float yaw;
        private float movementBlend;
        private bool framingMoving;
        private float framingDelayRemaining;
        private bool framingHeld;
        private float collisionOffset;
        private float collisionVelocity;
        private bool initialized;
        private Camera viewCamera;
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

        private void Awake()
        {
            gameInput = FindFirstObjectByType<GameInput>();
            gameController = gameInput != null ? gameInput.GetComponent<GameController>() : null;
            SceneReferences.TryFindUnique(SceneReferences.InventoryPanelTag, this, out inventoryPanel, false);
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
            RestoreBody();
            viewCamera.nearClipPlane = originalNearClip;
            viewCamera.fieldOfView = originalFieldOfView;
        }

        private void Update()
        {
            if (target == null || Time.deltaTime <= 0f)
                return;

            if (gameInput == null || gameInput.CameraEnabled)
            {
                if (GameInput.WasToggleViewPressed())
                {
                    SwitchView(!firstPerson);
                }

                Vector2 look = GameInput.ReadCameraLook();
                UpdateVerticalLook(look.y);
                yaw = Mathf.Repeat(yaw + look.x * horizontalSensitivity, 360f);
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

        private void LateUpdate()
        {
            if (target == null || Time.deltaTime <= 0f)
                return;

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
            float offset = firstPerson ? 0f : GetFramingPitchOffset();
            float lower = firstPerson ? firstPersonMinPitch : minPitch - offset;
            float upper = firstPerson ? firstPersonMaxPitch : maxPitch - offset;
            pitch = Mathf.Clamp(pitch - mouseInput * verticalSensitivity, lower, upper);
        }

        private float GetFramingPitchOffset()
        {
            float idlePitch = Mathf.Atan2(cameraHeight - focusHeight, distance + lookAhead) * Mathf.Rad2Deg;
            float movingPitch = Mathf.Atan2(movingCameraHeight - movingFocusHeight,
                movingDistance + movingLookAhead) * Mathf.Rad2Deg;
            return (movingPitch - idlePitch) * Mathf.SmoothStep(0f, 1f, movementBlend);
        }

        private void FollowFirstPerson()
        {
            Vector3 eye = target.position + Vector3.up * firstPersonHeight;
            // Poloha oka nasleduje telo, nie obluk natacania pohladu ani trasenie hlavy.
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

            bool canMove = movement != null && movement.isActiveAndEnabled && !movement.IsMovementLocked
                && (animationState == null || !animationState.IsBusy);
            bool moving = canMove
                && (movement.GetHorizontalSpeed() > 0.1f || movement.IsPouncing());
            UpdateFraming(moving, deltaTime);
            float blend = Mathf.SmoothStep(0f, 1f, movementBlend);
            float frameFocus = Mathf.Lerp(focusHeight, movingFocusHeight, blend);
            float frameAhead = Mathf.Lerp(lookAhead, movingLookAhead, blend);
            float frameHeight = Mathf.Lerp(cameraHeight, movingCameraHeight, blend);
            float frameDistance = Mathf.Lerp(distance, movingDistance, blend);

            // Otocenie lisky nesmie menit smer, ktory si hracka nastavila mysou.
            Vector3 forward = PlanarRotation * Vector3.forward;
            Vector3 pivot = target.position + Vector3.up * frameFocus;
            Vector3 lookPoint = pivot + forward * frameAhead;
            float orbitDistance = new Vector2(frameDistance + frameAhead, frameHeight - frameFocus).magnitude;
            Quaternion rotation = Quaternion.Euler(Mathf.Clamp(pitch + GetFramingPitchOffset(), minPitch, maxPitch), yaw, 0f);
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

        private void UpdateFraming(bool moving, float deltaTime)
        {
            if (moving != framingMoving)
            {
                framingMoving = moving;
                framingDelayRemaining = framingChangeDelay;
            }

            // Kamera cita existujuci zvyrazneny ciel z posledneho vyberu interakcie.
            bool watchingLoot = interaction != null && interaction.isActiveAndEnabled
                && (gameInput == null || gameInput.GameplayEnabled)
                && (animationState == null || !animationState.IsBusy)
                && interaction.GetTarget() is WorldItem loot && loot != null
                && loot.isActiveAndEnabled && loot.CanInteract(interaction);
            bool inventoryOpen = (inventoryPanel != null && inventoryPanel.IsOpen())
                || (gameController != null && gameController.IsDenMenuOpen);
            if (inventoryOpen || (!switchingView && watchingLoot))
            {
                framingHeld = true;
                framingDelayRemaining = framingChangeDelay;
                return;
            }

            if (framingHeld)
            {
                framingHeld = false;
                framingDelayRemaining = framingChangeDelay;
            }

            float blendDelta = Mathf.Max(0f, deltaTime - framingDelayRemaining);
            framingDelayRemaining = Mathf.Max(0f, framingDelayRemaining - deltaTime);
            float destination = moving ? 1f : 0f;
            movementBlend = Mathf.MoveTowards(movementBlend, destination,
                blendDelta / framingTransitionTime);
        }

        private float FindClearDistance(Vector3 pivot, Vector3 direction)
        {
            float clearDistance = direction.magnitude;
            if (clearDistance <= 0.0001f)
                return 0f;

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
            RestoreBody();
            target = newTarget;
            ResetFollow();
        }

        public void RefreshAfterRestore()
        {
            ResetFollow();
            if (target == null) return;
            if (firstPerson) FollowFirstPerson();
            else FollowTarget(0f);
        }

        private void ResetFollow()
        {
            movement = target != null ? target.GetComponentInParent<PlayerController>() : null;
            interaction = target != null ? target.GetComponentInParent<PlayerInteraction>() : null;
            animationState = target != null ? target.GetComponentInParent<ActorAnimation>() : null;
            movementBlend = 0f;
            framingMoving = false;
            framingDelayRemaining = 0f;
            framingHeld = false;
            frontLegs = target != null ? target.GetComponentInParent<FirstPersonLegs>() : null;
            yaw = target != null ? target.eulerAngles.y : transform.eulerAngles.y;
            // Pri obnoveni pouzijeme povodne nastavenu vysku a vzdialenost zaberu.
            thirdPersonPitch = Mathf.Clamp(Mathf.Atan2(cameraHeight - focusHeight, distance + lookAhead)
                * Mathf.Rad2Deg, minPitch, maxPitch);
            pitch = firstPerson ? Mathf.Clamp(firstPersonPitch, firstPersonMinPitch, firstPersonMaxPitch) : thirdPersonPitch;
            switchingView = false;
            initialized = false;
        }

        private void BeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (camera != viewCamera || !firstPerson || target == null)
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
            float offset = firstPerson ? 0f : GetFramingPitchOffset();
            pitch = Mathf.Clamp(pitch, firstPerson ? firstPersonMinPitch : minPitch - offset,
                firstPerson ? firstPersonMaxPitch : maxPitch - offset);
        }
    }
}
