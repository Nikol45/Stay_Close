// volne obzeranie, pohlad prvej a tretej osoby a ochrana kamery pred stenami

using StayClose.Game.Core;
using UnityEngine;
using UnityEngine.Rendering;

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
        [SerializeField, Range(-80f, 80f)] private float minPitch = -50f;
        [SerializeField, Range(-80f, 80f)] private float maxPitch = 75f;

        [Header("Horizontal Look")]
        [SerializeField, Min(0f)] private float horizontalSensitivity = 1f;

        [Header("First Person")]
        [SerializeField] private bool firstPerson;
        [SerializeField, Min(0.05f)] private float firstPersonHeight = 0.38f;
        [SerializeField, Min(0f)] private float firstPersonForward = 0.25f;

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
        private float yaw;
        private float currentDistance;
        private float zoomVelocity;
        private float collisionOffset;
        private float collisionVelocity;
        private bool initialized;
        private Camera viewCamera;
        private Transform bodyTarget;
        private Renderer[] bodyRenderers;
        private bool[] previousRendering;
        private bool bodyHidden;
        private Transform headBone;
        private Vector3 headScale;
        [SerializeField] private bool showFirstPersonBody = true;
        private float originalNearClip;

        public bool IsFirstPerson => firstPerson;
        public Quaternion PlanarRotation => Quaternion.Euler(0f, yaw, 0f);

        private void Awake()
        {
            gameInput = FindFirstObjectByType<GameInput>();
            SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out target);
        }

        private void OnEnable()
        {
            viewCamera = GetComponent<Camera>();
            originalNearClip = viewCamera.nearClipPlane;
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
        }

        private void Update()
        {
            if (target == null || Time.deltaTime <= 0f)
                return;

            if (gameInput == null || gameInput.CameraEnabled)
            {
                if (GameInput.WasToggleViewPressed())
                {
                    firstPerson = !firstPerson;
                    RestoreBody();
                }

                Vector2 look = GameInput.ReadCameraLook();
                UpdateVerticalLook(look.y);
                yaw = Mathf.Repeat(yaw + look.x * horizontalSensitivity, 360f);
            }
        }

        private void LateUpdate()
        {
            if (target == null || Time.deltaTime <= 0f)
                return;

            // Lov uz spracoval stlacenie aj pustenie tlacidla v tomto snimku.
            if ((gameInput == null || gameInput.CameraEnabled)
                && (playerHunt == null || !playerHunt.UsesPounceScroll))
                distance -= GameInput.ReadCameraZoom() * zoomSpeed;
            distance = Mathf.Clamp(distance, minZoomDistance, maxZoomDistance);

            viewCamera.nearClipPlane = firstPerson ? Mathf.Min(originalNearClip, 0.03f) : originalNearClip;
            if (firstPerson)
                FollowFirstPerson();
            else
                FollowTarget(Time.deltaTime);
        }

        private void UpdateVerticalLook(float mouseInput)
        {
            pitch = Mathf.Clamp(pitch - mouseInput * verticalSensitivity, minPitch, maxPitch);
        }

        private void FollowFirstPerson()
        {
            Vector3 eye = target.position + Vector3.up * firstPersonHeight;
            Vector3 direction = PlanarRotation * Vector3.forward * firstPersonForward;
            float clearDistance = FindClearDistance(eye, direction);
            transform.SetPositionAndRotation(eye + direction.normalized * clearDistance,
                Quaternion.Euler(pitch, yaw, 0f));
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

            // Otocenie lisky nesmie menit smer, ktory si hracka nastavila mysou.
            Vector3 forward = PlanarRotation * Vector3.forward;
            Vector3 pivot = target.position + Vector3.up * focusHeight;
            Vector3 lookPoint = pivot + forward * lookAhead;
            float orbitDistance = new Vector2(currentDistance + lookAhead, cameraHeight - focusHeight).magnitude;
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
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

        private void ResetFollow()
        {
            playerHunt = target != null ? target.GetComponentInParent<PlayerHunt>() : null;
            yaw = target != null ? target.eulerAngles.y : transform.eulerAngles.y;
            // Pri obnoveni pouzijeme povodne nastavenu vysku a vzdialenost zaberu.
            pitch = Mathf.Clamp(Mathf.Atan2(cameraHeight - focusHeight, distance + lookAhead)
                * Mathf.Rad2Deg, minPitch, maxPitch);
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
                bodyRenderers = target.GetComponentsInChildren<Renderer>(true);
                previousRendering = new bool[bodyRenderers.Length];
                headBone = null;
                foreach (Transform bone in target.GetComponentsInChildren<Transform>(true))
                {
                    if (bone.name == "Head")
                    {
                        headBone = bone;
                        break;
                    }
                }
            }

            if (showFirstPersonBody && headBone != null)
            {
                // Labky pouzivaju povodnu animaciu. Hlava neprekryva kameru zvnutra.
                headScale = headBone.localScale;
                headBone.localScale = Vector3.one * 0.001f;
                bodyHidden = true;
                return;
            }

            for (int i = 0; i < bodyRenderers.Length; i++)
            {
                if (bodyRenderers[i] == null)
                    continue;
                previousRendering[i] = bodyRenderers[i].forceRenderingOff;
                bodyRenderers[i].forceRenderingOff = true;
            }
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

            if (showFirstPersonBody && headBone != null)
            {
                headBone.localScale = headScale;
                bodyHidden = false;
                return;
            }

            for (int i = 0; i < bodyRenderers.Length; i++)
                if (bodyRenderers[i] != null)
                    bodyRenderers[i].forceRenderingOff = previousRendering[i];
            bodyHidden = false;
        }

        private void OnValidate()
        {
            maxZoomDistance = Mathf.Max(minZoomDistance, maxZoomDistance);
            distance = Mathf.Clamp(distance, minZoomDistance, maxZoomDistance);
            maxPitch = Mathf.Max(minPitch, maxPitch);
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        }
    }
}
