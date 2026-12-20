using StayClose.Game.Player;
using UnityEngine;

namespace StayClose.Game.Presentation
{
    [DefaultExecutionOrder(-110), DisallowMultipleComponent]
    public sealed class GroundTilt : MonoBehaviour
    {
        [SerializeField] private PlayerController player;
        [SerializeField] private ActorAnimation actorAnimation;
        [SerializeField] private Transform visualRig;
        [SerializeField] private Transform[] paws;
        [SerializeField, HideInInspector, Min(0f)] private float maxPawLift = 0.22f;
        [SerializeField, HideInInspector, Min(0f)] private float maxBodyRaise = 0.07f;
        [SerializeField, HideInInspector, Min(0f)] private float maxBodyLower = 0.25f;
        [SerializeField, HideInInspector, Range(0f, 45f)] private float maxBodyTilt = 26f;
        [SerializeField, HideInInspector, Min(0f)] private float bodyResponse = 12f;
        [SerializeField, HideInInspector, Min(0.01f)] private float bodyHeightSpeed = 0.55f;
        [SerializeField, HideInInspector, Min(1f)] private float bodyTiltSpeed = 90f;
        [SerializeField, HideInInspector, Range(0f, 45f)] private float uphillPoseStart = 22f;
        [SerializeField, HideInInspector, Range(0f, 30f)] private float uphillPitchLimit = 20f;
        [SerializeField, HideInInspector, Min(0f)] private float uphillCrouch = 0.07f;

        private Quaternion poseRotation;
        private Vector3 posePosition;
        private Quaternion tilt = Quaternion.identity;
        private float height;
        private float pawOffset;
        private bool applied;
        private uint teleportVersion;

        internal Transform[] Paws => paws;

        internal static Vector3 GetPawPad(Transform paw) => paw.position + paw.forward * 0.017f;

        internal Quaternion WorldTilt
        {
            get
            {
                if (!applied || !player || !visualRig || teleportVersion != player.TeleportVersion)
                    return Quaternion.identity;

                Transform parent = visualRig.parent;
                Quaternion parentRotation = parent != null ? parent.rotation : Quaternion.identity;
                return parentRotation * tilt * Quaternion.Inverse(parentRotation);
            }
        }

        private void Update() => RestorePose();
        private void OnDisable() => RestorePose();

        private void RestorePose()
        {
            if (!applied)
                return;

            visualRig.SetLocalPositionAndRotation(posePosition, poseRotation);
            applied = false;
        }

        private void LateUpdate()
        {
            if (!player || !visualRig)
                return;

            if (teleportVersion != player.TeleportVersion)
            {
                teleportVersion = player.TeleportVersion;
                tilt = Quaternion.identity;
                height = 0f;
                pawOffset = 0f;
            }

            Quaternion targetTilt = player.IsJumping ? tilt : Quaternion.identity;
            float targetHeight = 0f;
            bool fitTerrain = player.isActiveAndEnabled && !player.IsJumping && !player.IsFlying
                && !player.IsPouncing() && (!actorAnimation || !actorAnimation.IsBusy || actorAnimation.IsSniffing);
            TerrainCollider terrain = fitTerrain ? player.GroundTerrain : null;
            Collider support = fitTerrain && player.IsGuidedMovement ? player.GuidedSupport : terrain;
            if (support && player.IsGuidedMovement)
            {
                Vector3 normal = transform.InverseTransformDirection(player.GuidedNormal);
                Quaternion supportTilt = Quaternion.FromToRotation(Vector3.up, normal);
                targetTilt = supportTilt * Quaternion.AngleAxis(-player.GuidedLeanAngle, Vector3.forward);
            }
            if (terrain && player.TerrainTiltNormal is Vector3 terrainNormal)
            {
                Vector3 normal = transform.InverseTransformDirection(terrainNormal);
                float pitch = Mathf.Atan2(-normal.z, normal.y) * Mathf.Rad2Deg;
                float fullClimb = Mathf.Max(uphillPoseStart + 1f, player.MaximumSlope - 5f);
                float climb = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(uphillPoseStart, fullClimb, pitch));
                float uphillZ = -normal.y * Mathf.Tan(uphillPitchLimit * Mathf.Deg2Rad);
                normal.z = Mathf.Lerp(normal.z, Mathf.Max(normal.z, uphillZ), climb);
                targetTilt = Quaternion.RotateTowards(Quaternion.identity,
                    Quaternion.FromToRotation(Vector3.up, normal), maxBodyTilt);

                float downhill = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(15f, 40f, -pitch));
                float crouch = uphillCrouch * climb + 0.025f * downhill;
                float seat = player.GetGroundHeight(visualRig.position) - visualRig.position.y;
                targetHeight = Mathf.Clamp(seat - crouch, -maxBodyLower - crouch, maxBodyRaise);
            }

            float dt = Time.timeScale > 0f ? Time.deltaTime : 0f;
            float blend = 1f - Mathf.Exp(-bodyResponse * dt);
            height = Mathf.MoveTowards(height, Mathf.Lerp(height, targetHeight, blend), bodyHeightSpeed * dt);
            tilt = Quaternion.RotateTowards(tilt, Quaternion.Slerp(tilt, targetTilt, blend), bodyTiltSpeed * dt);
            posePosition = visualRig.localPosition;
            poseRotation = visualRig.localRotation;
            Vector3 localUp = transform.InverseTransformVector(Vector3.up);
            visualRig.SetLocalPositionAndRotation(posePosition + localUp * height, tilt * poseRotation);
            float targetOffset = support ? GetPawOffset(support) : 0f;
            pawOffset = Mathf.MoveTowards(pawOffset, Mathf.Lerp(pawOffset, targetOffset, blend), bodyHeightSpeed * dt);
            if (support)
                pawOffset = Mathf.Max(pawOffset, targetOffset);
            visualRig.localPosition += localUp * pawOffset;
            applied = true;
        }

        private float GetPawOffset(Collider terrain)
        {
            if (paws == null || paws.Length == 0)
                return 0f;

            float clearance = float.PositiveInfinity;
            int supported = 0;
            foreach (Transform paw in paws)
            {
                if (!paw) continue;

                // the foot bone's forward axis points through the pad and up points toward the toes
                Vector3 pad = GetPawPad(paw);
                float pawClearance = Mathf.Min(GetClearance(terrain, pad), GetClearance(terrain, pad + paw.up * 0.018f));
                if (float.IsPositiveInfinity(pawClearance)) continue;

                clearance = Mathf.Min(clearance, pawClearance);
                supported++;
            }

            if (supported == 0)
                return 0f;

            float maxLower = supported == paws.Length && !player.IsMoving() ? 0.04f : 0f;
            return Mathf.Clamp(-clearance, -maxLower, maxPawLift);
        }

        private static float GetClearance(Collider terrain, Vector3 point)
        {
            const float probeHeight = 0.4f;
            var ray = new Ray(point + Vector3.up * probeHeight, Vector3.down);
            return terrain.Raycast(ray, out RaycastHit hit, 2f * probeHeight)
                ? point.y - hit.point.y
                : float.PositiveInfinity;
        }
    }
}
