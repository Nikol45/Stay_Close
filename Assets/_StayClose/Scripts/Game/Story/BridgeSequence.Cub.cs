using StayClose.Game.Cub;
using UnityEngine;

namespace StayClose.Game.Story
{
    public partial class BridgeSequence
    {
        [Header("Mláďa na kmeni")]
        [SerializeField, Min(0.3f)] private float cubTrailDistance = 1.1f;
        [SerializeField, Min(0.1f)] private float cubLogSpeed = 0.8f;
        [SerializeField, Min(0.01f)] private float cubSlideDelay = 0.4f;
        [SerializeField, Min(0f)] private float cubSlipPush = 0.5f;

        private const float CubReachDistance = 0.1f;
        private const float CubBankJumpDuration = 0.7f;
        private const float CubBankJumpHeight = 0.5f;

        private CubController crossingCub;
        private bool cubOnLog;
        private bool cubLeads;
        private float cubProgress;
        private float cubOffset;
        private float cubOffsetVelocity;
        private float cubLean;
        private float cubLeanVelocity;
        private bool cubJumpingToBank;
        private bool cubOnBank;
        private float cubJumpTime;
        private Vector3 cubJumpStart;
        private Vector3 cubJumpEnd;

        private float MetersPerProgress => Mathf.Max(PathTangent(progress).magnitude, 0.01f);

        private void BeginCubCrossing()
        {
            cubJumpingToBank = cubOnBank = false;
            crossingCub = cubStats != null && cubStats.IsAlive() ? cubStats.GetComponent<CubController>() : null;
            if (crossingCub == null || !crossingCub.CanFollow)
            {
                crossingCub = null;
                return;
            }

            cubLeads = cubOnLog && IsCubAtLogPoint(0.5f) && cubProgress > progress;
            if (!cubLeads)
                PlaceCubBehindMother();

            crossingCub.BeginLogCrossing();
        }

        private void PlaceCubBehindMother()
        {
            cubOnLog = false;
            cubOffset = cubOffsetVelocity = cubLean = cubLeanVelocity = 0f;
            cubProgress = Mathf.Max(0f, progress - cubTrailDistance / MetersPerProgress);
            if (!IsCubAtLogPoint(3f) && TryGetCubLogPoint(out Vector3 position))
                crossingCub.PlaceAt(position, Quaternion.LookRotation(PathHeading(cubProgress), Vector3.up));
        }

        private bool IsCubAtLogPoint(float distance) => TryGetCubLogPoint(out Vector3 point)
            && Vector3.Distance(crossingCub.transform.position, point) <= distance;

        private void UpdateCrossingCub(float dt)
        {
            if (crossingCub == null)
                return;

            if (cubOnBank)
            {
                FaceMotherFromBank(dt);
                return;
            }
            if (cubJumpingToBank)
            {
                AdvanceCubBankJump(dt);
                return;
            }
            if (cubLeads && cubProgress >= 1f && TryGetCubLanding(out cubJumpEnd))
            {
                BeginCubBankJump();
                return;
            }

            cubOffset = Mathf.SmoothDamp(cubOffset, lateralOffset, ref cubOffsetVelocity, cubSlideDelay, Mathf.Infinity, dt);
            cubLean = Mathf.SmoothDamp(cubLean, GetBodyLeanAngle(Balance), ref cubLeanVelocity, cubSlideDelay, Mathf.Infinity, dt);

            Vector3 current = crossingCub.transform.position;
            Vector3 target = current;
            float gap = cubTrailDistance / MetersPerProgress;
            float wantedProgress = Mathf.Min(1f, cubLeads ? progress + gap : progress - gap);
            if (cubOnLog || wantedProgress >= cubProgress)
            {
                cubOnLog |= IsCubAtLogPoint(CubReachDistance);
                if (cubOnLog && !crossingCub.IsReactingToSlip)
                    cubProgress = Mathf.MoveTowards(cubProgress, Mathf.Max(cubProgress, wantedProgress), cubLogSpeed * dt / MetersPerProgress);
                if (TryGetCubLogPoint(out Vector3 logPoint))
                    target = logPoint;
            }

            Vector3 next = Vector3.MoveTowards(current, target, cubLogSpeed * 2f * dt);
            Quaternion rotation = Quaternion.LookRotation(PathHeading(cubProgress), Vector3.up)
                * Quaternion.AngleAxis(-cubLean, Vector3.forward);
            crossingCub.MoveOnLog(next, rotation, Vector3.ProjectOnPlane(next - current, Vector3.up).magnitude / dt);
        }

        private bool TryGetCubLanding(out Vector3 landing)
        {
            landing = default;
            Vector3 heading = PathHeading(1f);
            Vector3 right = Vector3.Cross(Vector3.up, heading);
            if (!TryFindBankEdge(out Vector3 edge)
                || !TryGetBankGround(edge + heading * 1.3f + right * 0.5f, out RaycastHit ground))
                return false;

            landing = ground.point + Vector3.up * crossingCub.FeetOffset;
            return true;
        }

        private void BeginCubBankJump()
        {
            cubJumpingToBank = true;
            cubJumpTime = 0f;
            cubJumpStart = crossingCub.transform.position;
            crossingCub.SetWalking(false);
            crossingCub.BeginLeapPose();
        }

        private void AdvanceCubBankJump(float dt)
        {
            cubJumpTime += dt;
            float progress = Mathf.Clamp01(cubJumpTime / CubBankJumpDuration);
            Vector3 position = Vector3.Lerp(cubJumpStart, cubJumpEnd, progress)
                + Vector3.up * (CubBankJumpHeight * 4f * progress * (1f - progress));
            Vector3 flight = Vector3.ProjectOnPlane(cubJumpEnd - cubJumpStart, Vector3.up);
            crossingCub.MoveOnLog(position, Quaternion.LookRotation(flight), 0f);
            crossingCub.PlayLeapFlight(progress);
            if (progress < 1f)
                return;

            cubJumpingToBank = false;
            cubOnBank = true;
            crossingCub.PlayFarewellPose(tiltHead: false);
        }

        private void FaceMotherFromBank(float dt)
        {
            Quaternion towardMother = Quaternion.LookRotation(Vector3.ProjectOnPlane(body.position - cubJumpEnd, Vector3.up));
            crossingCub.MoveOnLog(cubJumpEnd,
                Quaternion.RotateTowards(crossingCub.transform.rotation, towardMother, 270f * dt), 0f);
        }

        private bool TryGetCubLogPoint(out Vector3 position)
        {
            position = default;
            Vector3 point = PathPoint(cubProgress);
            Transform log = logCollider.transform;
            float limit = GetSlipLimit(log, log.InverseTransformPoint(point).z, true);
            Vector3 right = Vector3.Cross(Vector3.up, PathHeading(cubProgress));
            if (!TryGetSupport(point + right * Mathf.Clamp(cubOffset, -limit, limit), out RaycastHit support))
                return false;

            position = support.point + Vector3.up * crossingCub.FeetOffset;
            return true;
        }

        private void PlayCubSlip()
        {
            if (crossingCub == null)
                return;

            cubOffsetVelocity += RandomSide() * cubSlipPush;
            crossingCub.PlaySlipReaction(crackDelay + dropDuration + 0.3f);
        }

        private void ReleaseCrossingCub()
        {
            if (crossingCub == null)
                return;

            crossingCub.EndLogCrossing();
            if (!cubOnLog)
                crossingCub.StartFollowing();
            crossingCub = null;
        }
    }
}
