using StayClose.Game.Cub;
using StayClose.Game.Presentation;
using UnityEngine;

namespace StayClose.Game.Story
{
    public partial class BridgeSequence
    {
        [Header("Mláďa na kmeni")]
        [SerializeField, Min(0.3f)] private float cubTrailDistance = 1.1f;
        [SerializeField, Min(0.1f)] private float cubLogSpeed = 0.8f;
        [SerializeField, HideInInspector, Min(0.01f)] private float cubSlideDelay = 0.4f;
        [SerializeField, HideInInspector, Min(0f)] private float cubSlipPush = 0.5f;

        private const float CubReachDistance = 0.1f;
        private const float CubBankJumpHeight = 0.5f;
        private const float CubBankJumpDuration = 0.65f;
        private const float CubFinalApproach = 0.75f;

        private CubController crossingCub;
        private bool cubOnLog;
        private bool cubLeads;
        private float cubProgress;
        private float cubOffset;
        private float cubOffsetVelocity;
        private float cubLean;
        private float cubLeanVelocity;
        private bool cubReachedBank;
        private bool cubBankRun;
        private float cubJumpElapsed;
        private Vector3 cubJumpStart;
        private Vector3 cubJumpEnd;
        private Quaternion cubJumpRotation;
        private Rigidbody cubJumpBody;
        private RigidbodyInterpolation cubJumpInterpolation;
        private Animator cubJumpAnimator;
        private AnimatorUpdateMode cubJumpUpdateMode;

        private float MetersPerProgress => Mathf.Max(PathTangent(progress).magnitude, 0.01f);

        private void BeginCubCrossing(bool atTakeoff)
        {
            cubReachedBank = cubBankRun = false;
            crossingCub = cubStats != null && cubStats.IsAlive() ? cubStats.GetComponent<CubController>() : null;
            if (crossingCub == null || !crossingCub.CanFollow)
            {
                crossingCub = null;
                return;
            }

            if (atTakeoff)
            {
                cubProgress = 1f;
                cubOffset = cubOffsetVelocity = cubLean = cubLeanVelocity = 0f;
                cubOnLog = true;
                if (TryGetLanding(out Vector3 motherLanding))
                {
                    cubReachedBank = true;
                    crossingCub.PlaceAt(GetCubLanding(motherLanding), Quaternion.LookRotation(PathHeading(1f), Vector3.up));
                }
                else if (TryGetCubLogPoint(out Vector3 position))
                    crossingCub.PlaceAt(position, Quaternion.LookRotation(PathHeading(1f), Vector3.up));
            }

            cubLeads = atTakeoff || (cubOnLog && IsCubAtLogPoint(0.5f) && cubProgress > progress);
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
            if (crossingCub == null || cubReachedBank || cubJumpBody != null)
                return;

            bool finalApproach = progress >= CubFinalApproach;
            bool atTip = cubProgress >= 1f;
            cubOffset = Mathf.SmoothDamp(cubOffset, atTip ? 0f : lateralOffset, ref cubOffsetVelocity, cubSlideDelay, Mathf.Infinity, dt);
            cubLean = Mathf.SmoothDamp(cubLean, atTip ? 0f : GetBodyLeanAngle(Balance), ref cubLeanVelocity, cubSlideDelay, Mathf.Infinity, dt);

            Vector3 current = crossingCub.transform.position;
            Vector3 target = current;
            float gap = cubTrailDistance / MetersPerProgress;
            float wantedProgress = finalApproach ? 1f : Mathf.Min(1f, cubLeads ? progress + gap : progress - gap);
            if (cubOnLog || wantedProgress >= cubProgress)
            {
                cubOnLog |= IsCubAtLogPoint(CubReachDistance);
                if (cubOnLog && !crossingCub.IsReactingToSlip)
                    cubProgress = Mathf.MoveTowards(cubProgress, Mathf.Max(cubProgress, wantedProgress), cubLogSpeed * dt / MetersPerProgress);
                if (TryGetCubLogPoint(out Vector3 logPoint))
                    target = logPoint;
            }

            Vector3 next = Vector3.MoveTowards(current, target, cubLogSpeed * 2f * dt);
            if (atTip && cubOnLog && dropStarted && !dropping && !crossingCub.IsReactingToSlip
                && TryGetCubLogPoint(out Vector3 tip) && Vector3.Distance(current, tip) <= 0.03f
                && TryGetLanding(out Vector3 motherLanding))
            {
                BeginCubBankJump(GetCubLanding(motherLanding));
                return;
            }
            Quaternion rotation = Quaternion.LookRotation(PathHeading(cubProgress), Vector3.up)
                * Quaternion.AngleAxis(-cubLean, Vector3.forward);
            float speed = Vector3.ProjectOnPlane(next - current, Vector3.up).magnitude / dt;
            crossingCub.MoveOnLog(next, rotation, speed);
        }

        private Vector3 GetCubLanding(Vector3 motherLanding)
        {
            Vector3 heading = PathHeading(1f);
            Vector3 right = Vector3.Cross(Vector3.up, heading);
            Vector3 bankPoint = motherLanding + heading * 1.3f + right * 0.5f;
            if (TryGetBankGround(bankPoint, out RaycastHit ground) && ground.normal.y >= 0.68f)
                return ground.point + Vector3.up * crossingCub.FeetOffset;

            return motherLanding + Vector3.up * (crossingCub.FeetOffset + mother.GuidedFootOffset - surfaceOffset);
        }

        private void BeginCubBankJump(Vector3 landing)
        {
            cubJumpElapsed = 0f;
            cubJumpStart = crossingCub.transform.position;
            cubJumpEnd = landing;
            Vector3 heading = Vector3.ProjectOnPlane(cubJumpEnd - cubJumpStart, Vector3.up);
            cubJumpRotation = Quaternion.LookRotation(heading, Vector3.up);
            cubJumpBody = crossingCub.GetComponent<Rigidbody>();
            cubJumpInterpolation = cubJumpBody.interpolation;
            cubJumpBody.interpolation = RigidbodyInterpolation.None;
            cubJumpAnimator = crossingCub.GetComponentInChildren<Animator>();
            if (cubJumpAnimator != null)
            {
                cubJumpUpdateMode = cubJumpAnimator.updateMode;
                cubJumpAnimator.updateMode = AnimatorUpdateMode.UnscaledTime;
            }
            crossingCub.SetWalking(false);
            crossingCub.BeginLeapPose();
        }

        private void AdvanceCubBankJump(float dt)
        {
            if (crossingCub == null || cubJumpBody == null)
                return;

            cubJumpElapsed += dt;
            float flight = Mathf.Clamp01(cubJumpElapsed / CubBankJumpDuration);
            Vector3 position = Vector3.Lerp(cubJumpStart, cubJumpEnd, flight)
                + Vector3.up * (CubBankJumpHeight * 4f * flight * (1f - flight));
            crossingCub.transform.SetPositionAndRotation(position, cubJumpRotation);
            cubJumpBody.position = position;
            cubJumpBody.rotation = cubJumpRotation;
            crossingCub.PlayLeapFlight(flight);
            if (flight >= 1f)
            {
                cubReachedBank = true;
                if (cubJumpAnimator != null)
                    ActorAnimation.BlendToAction(cubJumpAnimator, ActorAnimation.IdleState, 0.12f);
                RestoreCubJumpSettings();
            }
        }

        private void RestoreCubJumpSettings()
        {
            if (cubJumpBody != null) cubJumpBody.interpolation = cubJumpInterpolation;
            if (cubJumpAnimator != null) cubJumpAnimator.updateMode = cubJumpUpdateMode;
            cubJumpBody = null;
            cubJumpAnimator = null;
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
            if (crossingCub == null || cubReachedBank || cubJumpBody != null)
                return;

            cubOffsetVelocity += RandomSide() * cubSlipPush;
            crossingCub.PlaySlipReaction(crackDelay + dropDuration + 0.3f);
            if (cubStats != null) cubStats.PlayHurtCall();
        }

        // right after landing on the far bank the cub runs ahead, the ending then leads it back to the mother
        private void StartCubBankRun()
        {
            if (crossingCub == null || cubBankRun || !cubReachedBank || cubJumpBody != null || ending == null || reachedBank)
                return;

            cubBankRun = true;
            crossingCub.EndLogCrossing();
            ending.BeginCubRun(crossingCub, mother.transform);
        }

        private void ReleaseCrossingCub()
        {
            RestoreCubJumpSettings();
            if (crossingCub == null)
                return;

            if (cubBankRun)
            {
                // the mother fell or the crossing was reset before she reached the bank
                if (!reachedBank)
                {
                    ending.CancelCubRun();
                    crossingCub.CancelPointTrip();
                }
            }
            else
            {
                crossingCub.EndLogCrossing();
                if (!cubOnLog)
                    crossingCub.StartFollowing();
            }
            cubBankRun = false;
            crossingCub = null;
        }
    }
}
