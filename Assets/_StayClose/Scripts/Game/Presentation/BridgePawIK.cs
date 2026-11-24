using System;
using StayClose.Game.Player;
using StayClose.Game.Story;
using UnityEngine;
using UnityEngine.Serialization;

namespace StayClose.Game.Presentation
{
    [Serializable]
    internal sealed class BridgePawIK
    {
        [Tooltip("Smery ohybu v rovnakom poradi ako Paws.")]
        [SerializeField] private Transform[] hints;
        [SerializeField, Min(0.01f)] private float correctiveReach = 0.036f;
        [SerializeField, Min(0.08f)] private float stepDuration = 0.22f;
        [SerializeField, Min(0f)] private float stepLift = 0.018f;
        [SerializeField, Min(0f)] private float idleGive = 0.009f;
        [SerializeField, Min(0.5f)] private float idleInterval = 3.4f;
        [SerializeField, Min(0.005f)] private float strongGiveDistance = 0.024f;
        [SerializeField, Min(0.01f)] private float contactBlendSpeed = 16f;
        [SerializeField, Min(0.005f)] private float swingClearance = 0.045f;
        [SerializeField, Min(0f)] private float weightShift = 0.014f;
        [SerializeField, Min(0f)] private float maxCrouch = 0.025f;
        [SerializeField] private Transform leftReachPaw;
        [SerializeField] private Transform rightReachPaw;
        [FormerlySerializedAs("edgeReachResponse")]
        [SerializeField, Min(0.1f)] private float straightLegResponse = 8f;

        // The paw bone points down through the pad. Its up axis points toward the toes.
        private const float PadDepth = 0.017f;
        private const float ContactGap = 0.003f;
        private const float MaxPawTurn = 24f;
        private const float ReleaseContact = 0.2f;

        private sealed class Leg
        {
            public Transform shoulder, root, mid, paw, hint;
            public Quaternion shoulderPose, rootPose, midPose, pawPose;
            public bool poseApplied;
            public bool hasSurface, planted;
            public Vector3 naturalPoint, naturalNormal, anchorLocal;
            public Vector3 goal;
            public Quaternion goalRotation;
            public float weight, lift;
            public float reachSide, reachWeight;
        }

        private Leg[] legs;
        private bool active, wasMoving;
        private int stepping = -1, nextIdleLeg;
        private float idleTime, stepTime;
        private Vector3 stepStart, stepEnd, givePoint;
        private bool idleStep;
        private bool strongIdleStep;
        private int pendingSlipSide, completedSlipSide;
        private int slippingGaitLeg = -1;
        private float gaitSlipTime;
        private Vector3 gaitSlipStart, gaitSlipEnd;
        private Vector3 bodyOffset;
        private float signedReach;
        internal float IdlePawGive { get; private set; }

        internal void RequestSlip(int direction) => pendingSlipSide = direction;

        internal int TakeSlip()
        {
            int side = completedSlipSide;
            completedSlipSide = 0;
            return side;
        }

        internal void RestorePose()
        {
            if (legs == null) return;
            foreach (Leg leg in legs)
            {
                if (leg == null || !leg.poseApplied) continue;
                if (leg.shoulder) leg.shoulder.localRotation = leg.shoulderPose;
                leg.root.localRotation = leg.rootPose;
                leg.mid.localRotation = leg.midPose;
                leg.paw.localRotation = leg.pawPose;
                leg.poseApplied = false;
            }
        }

        internal void ResetContacts()
        {
            signedReach = 0f;
            pendingSlipSide = completedSlipSide = nextIdleLeg = 0;
            wasMoving = false;
            if (!active) return;
            active = false;
            stepping = -1;
            slippingGaitLeg = -1;
            idleTime = 0f;
            bodyOffset = Vector3.zero;
            IdlePawGive = 0f;
            foreach (Leg leg in legs)
            {
                if (leg == null) continue;
                leg.planted = false;
                leg.weight = leg.lift = leg.reachWeight = 0f;
            }
        }

        internal void UpdateReach(float balance, float dt)
        {
            float target = Mathf.Abs(balance) > BridgeSequence.GreenBalanceLimit ? Mathf.Sign(balance) : 0f;
            signedReach = Mathf.MoveTowards(signedReach, target, straightLegResponse * dt);
        }

        private float ReachSide(Transform paw) => paw == leftReachPaw ? -1f : paw == rightReachPaw ? 1f : 0f;

        internal bool IsReleasingPaw(Transform paw) => ReachSide(paw) * signedReach >= ReleaseContact;

        internal void Apply(PlayerController player, Transform rig, Transform[] paws, Collider support, bool moving, float dt)
        {
            if (paws == null || paws.Length == 0) return;
            if (legs == null) BindLegs(paws);
            if (dt > 0f)
            {
                UpdateContacts(player, support, moving, dt);
                active = true;
            }
            if (!active) return;

            rig.position += bodyOffset;
            rig.position += Vector3.up * GetStraightLegClearance(support);
            foreach (Leg leg in legs)
            {
                if (leg != null && (leg.weight > 0.001f || leg.reachWeight > 0.001f))
                    ApplyLegPose(leg);
            }
        }

        private void BindLegs(Transform[] paws)
        {
            legs = new Leg[paws.Length];
            for (int i = 0; i < paws.Length; i++)
            {
                Transform paw = paws[i];
                if (!paw || !paw.parent || !paw.parent.parent) continue;
                float side = ReachSide(paw);
                Transform root = paw.parent.parent;
                legs[i] = new Leg
                {
                    paw = paw,
                    mid = paw.parent,
                    root = root,
                    shoulder = side != 0f ? root.parent : null,
                    hint = hints != null && i < hints.Length ? hints[i] : null,
                    reachSide = side
                };
            }
        }

        private void UpdateContacts(PlayerController player, Collider support, bool moving, float dt)
        {
            Transform log = support.transform;
            Vector3 normal = player.GuidedNormal;
            Vector3 slip = player.GuidedSlipVelocity;
            if (moving != wasMoving)
            {
                stepping = -1;
                slippingGaitLeg = -1;
                idleTime = 0f;
                foreach (Leg leg in legs)
                {
                    if (leg == null) continue;
                    leg.planted = false;
                    leg.lift = 0f;
                }
                wasMoving = moving;
            }

            for (int i = 0; i < legs.Length; i++)
            {
                Leg leg = legs[i];
                if (leg == null) continue;
                leg.reachWeight = leg.shoulder ? Mathf.Clamp01(signedReach * leg.reachSide) : 0f;

                Vector3 pad = leg.paw.position + leg.paw.forward * PadDepth;
                leg.hasSurface = false;
                if (leg.reachWeight < ReleaseContact && TrySurface(support, normal, pad, out RaycastHit hit))
                {
                    leg.hasSurface = true;
                    leg.naturalPoint = hit.point;
                    leg.naturalNormal = hit.normal;
                }
                if (!leg.hasSurface)
                {
                    leg.planted = false;
                    leg.lift = 0f;
                    leg.weight = Mathf.MoveTowards(leg.weight, 0f, contactBlendSpeed * dt);
                    if (stepping == i) stepping = -1;
                    continue;
                }
                if (moving)
                    UpdateGaitContact(leg, support, normal, slip, pad.y - leg.naturalPoint.y, i, dt);
                else
                {
                    if (!leg.planted) leg.anchorLocal = log.InverseTransformPoint(leg.naturalPoint);
                    leg.planted = true;
                    leg.weight = Mathf.MoveTowards(leg.weight, 1f, contactBlendSpeed * dt);
                }
            }

            // Use an existing planted contact, then yield with the current gait or the idle recovery step.
            if (pendingSlipSide != 0 && stepping < 0 && slippingGaitLeg < 0)
                TryStartPawSlip(player.transform, support, normal, moving);
            if (moving)
                UpdateGaitSlip(dt);
            else
                UpdateIdleStep(player, support, normal, slip, dt);
            // A fidget temporarily pulls the balance toward the giving paw.
            IdlePawGive = stepping >= 0 && idleStep && !strongIdleStep
                ? PawSide(player.transform, legs[stepping]) * Mathf.Sin(Mathf.PI * Mathf.Clamp01(stepTime / stepDuration))
                : 0f;
            UpdateGoalsAndBody(player.transform, log, normal, moving, dt);
        }

        private float GetStraightLegClearance(Collider support)
        {
            foreach (Leg leg in legs)
            {
                if (leg == null || leg.reachWeight <= 0.001f) continue;
                float length = Vector3.Distance(leg.shoulder.position, leg.root.position)
                    + Vector3.Distance(leg.root.position, leg.mid.position)
                    + Vector3.Distance(leg.mid.position, leg.paw.position);
                Vector3 pad = leg.shoulder.position + Vector3.down * (length + PadDepth);
                var ray = new Ray(pad + Vector3.up * 0.35f, Vector3.down);
                // Lift only for wood directly under the straight leg.
                if (support.Raycast(ray, out RaycastHit hit, 0.35f))
                    return Mathf.Max(0f, hit.point.y + ContactGap - pad.y) * leg.reachWeight;
            }
            return 0f;
        }

        private void TryStartPawSlip(Transform actor, Collider support, Vector3 normal, bool moving)
        {
            Transform log = support.transform;
            Vector3 direction = Vector3.ProjectOnPlane(actor.right, normal).normalized * pendingSlipSide;
            for (int legIndex = 0; legIndex < legs.Length; legIndex++)
            {
                int index = (nextIdleLeg + legIndex) % legs.Length;
                Leg leg = legs[index];
                if (leg == null || !leg.planted || leg.weight < 0.7f || PawSide(actor, leg) != pendingSlipSide)
                    continue;

                Vector3 anchor = log.TransformPoint(leg.anchorLocal);
                if (!TrySurface(support, normal, anchor + direction * strongGiveDistance, out RaycastHit hit))
                    continue;

                Vector3 target = log.InverseTransformPoint(hit.point);
                if (moving)
                {
                    slippingGaitLeg = index;
                    gaitSlipTime = 0f;
                    gaitSlipStart = leg.anchorLocal;
                    gaitSlipEnd = target;
                }
                else
                {
                    givePoint = target;
                    StartStep(index, log.InverseTransformPoint(leg.naturalPoint), true);
                    strongIdleStep = true;
                }
                nextIdleLeg = (index + 1) % legs.Length;
                completedSlipSide = pendingSlipSide;
                pendingSlipSide = 0;
                return;
            }
        }

        private void UpdateGaitSlip(float dt)
        {
            if (slippingGaitLeg < 0) return;
            Leg leg = legs[slippingGaitLeg];
            if (!leg.planted || !leg.hasSurface)
            {
                slippingGaitLeg = -1;
                return;
            }

            gaitSlipTime += dt;
            float progress = Mathf.Clamp01(gaitSlipTime / (stepDuration * 0.45f));
            leg.anchorLocal = Vector3.Lerp(gaitSlipStart, gaitSlipEnd, Mathf.SmoothStep(0f, 1f, progress));
            if (progress >= 1f) slippingGaitLeg = -1;
        }

        private void UpdateGaitContact(Leg leg, Collider support, Vector3 normal, Vector3 slip, float clearance, int index, float dt)
        {
            Transform log = support.transform;
            // Measure lift from the authored animation. Each paw enters and leaves support separately.
            float stance = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.01f, swingClearance, clearance));
            if (stance < 0.15f)
                leg.planted = false;
            else if (stance > 0.7f && !leg.planted)
            {
                leg.anchorLocal = log.InverseTransformPoint(leg.naturalPoint);
                leg.planted = true;
            }
            if (leg.planted)
            {
                Vector3 anchor = log.TransformPoint(leg.anchorLocal);
                float give = 0.18f + 0.08f * index;
                if (slip.sqrMagnitude > 0.000001f && TrySurface(support, normal, anchor + slip * (give * dt), out RaycastHit hit))
                    leg.anchorLocal = log.InverseTransformPoint(hit.point);
                float drift = Vector3.Distance(anchor, leg.naturalPoint);
                stance *= 1f - Mathf.InverseLerp(correctiveReach, correctiveReach * 2f, drift);
            }
            leg.weight = Mathf.MoveTowards(leg.weight, stance, contactBlendSpeed * dt);
        }

        private void UpdateIdleStep(PlayerController player, Collider support, Vector3 normal, Vector3 slip, float dt)
        {
            Transform log = support.transform;
            if (stepping < 0)
            {
                int furthest = -1;
                float largestDrift = correctiveReach;
                for (int i = 0; i < legs.Length; i++)
                {
                    Leg leg = legs[i];
                    if (leg == null || !leg.planted) continue;
                    float drift = Vector3.Distance(log.TransformPoint(leg.anchorLocal), leg.naturalPoint);
                    if (drift <= largestDrift) continue;
                    largestDrift = drift;
                    furthest = i;
                }
                if (furthest >= 0)
                {
                    Leg leg = legs[furthest];
                    Vector3 destination = leg.naturalPoint + slip * (stepDuration * 0.5f);
                    Vector3 point = TrySurface(support, normal, destination, out RaycastHit hit) ? hit.point : leg.naturalPoint;
                    Vector3 anchor = log.TransformPoint(leg.anchorLocal);
                    givePoint = log.InverseTransformPoint(Vector3.MoveTowards(anchor, point, idleGive));
                    StartStep(furthest, log.InverseTransformPoint(point), false);
                }
                else if (slip.sqrMagnitude > 0.000004f)
                    idleTime = 0f;
                else if (idleGive > 0f && (idleTime += dt) >= idleInterval)
                {
                    int index = nextIdleLeg;
                    nextIdleLeg = (nextIdleLeg + 1) % legs.Length;
                    Leg leg = legs[index];
                    idleTime = 0f;
                    if (leg != null && leg.planted)
                    {
                        Vector3 anchor = log.TransformPoint(leg.anchorLocal);
                        Vector3 inward = Vector3.ProjectOnPlane(player.transform.position - anchor, normal).normalized;
                        if (TrySurface(support, normal, anchor + inward * idleGive, out RaycastHit hit))
                        {
                            givePoint = log.InverseTransformPoint(hit.point);
                            StartStep(index, log.InverseTransformPoint(leg.naturalPoint), true);
                        }
                    }
                }
            }
            if (stepping < 0) return;

            Leg foot = legs[stepping];
            stepTime += dt;
            float t = Mathf.Clamp01(stepTime / stepDuration);
            float givePhase = idleStep ? 0.45f : 0.25f;
            if (t < givePhase)
                foot.anchorLocal = Vector3.Lerp(stepStart, givePoint, Mathf.SmoothStep(0f, 1f, t / givePhase));
            else
            {
                float liftPhase = Mathf.InverseLerp(givePhase, 1f, t);
                foot.anchorLocal = Vector3.Lerp(givePoint, stepEnd, Mathf.SmoothStep(0f, 1f, liftPhase));
                foot.lift = Mathf.Sin(Mathf.PI * liftPhase) * stepLift * (idleStep ? 0.5f : 1f);
            }
            if (t >= 1f)
            {
                foot.lift = 0f;
                stepping = -1;
            }
        }

        private void StartStep(int index, Vector3 destination, bool fidget)
        {
            stepping = index;
            stepTime = idleTime = 0f;
            stepStart = legs[index].anchorLocal;
            stepEnd = destination;
            idleStep = fidget;
            strongIdleStep = false;
        }

        private void UpdateGoalsAndBody(Transform actor, Transform log, Vector3 normal, bool moving, float dt)
        {
            Vector3 shift = Vector3.zero;
            float supportWeight = 0f;
            foreach (Leg leg in legs)
            {
                if (leg == null || !leg.hasSurface) continue;
                Vector3 point = leg.planted ? log.TransformPoint(leg.anchorLocal) : leg.naturalPoint;
                leg.goalRotation = AlignPaw(leg.paw, leg.naturalNormal);
                leg.goal = point + leg.naturalNormal * (ContactGap + leg.lift)
                    - leg.goalRotation * Vector3.forward * PadDepth;
                if (leg.planted && leg.lift <= 0.001f)
                {
                    shift += (point - leg.naturalPoint) * leg.weight;
                    supportWeight += leg.weight;
                }
            }
            if (supportWeight > 0f) shift /= supportWeight;
            shift = Vector3.ProjectOnPlane(shift, normal) * (moving ? 0.16f : 0.35f);
            if (stepping >= 0)
            {
                shift -= actor.right * (PawSide(actor, legs[stepping]) * weightShift
                    * Mathf.Sin(Mathf.PI * Mathf.Clamp01(stepTime / stepDuration)));
            }
            shift = Vector3.ClampMagnitude(shift, weightShift);

            // Seat the visual body within the planted legs' reach before solving them individually.
            float crouch = 0f;
            foreach (Leg leg in legs)
            {
                if (leg == null || !leg.hasSurface || !leg.planted || leg.lift > 0.001f || leg.weight < 0.5f) continue;
                float reach = Vector3.Distance(leg.root.position, leg.mid.position) + Vector3.Distance(leg.mid.position, leg.paw.position);
                float extension = Vector3.Distance(leg.root.position + shift, leg.goal) - (reach - 0.004f);
                crouch = Mathf.Max(crouch, extension);
            }
            float crouchLimit = moving ? maxCrouch * 0.35f : maxCrouch;
            Vector3 targetOffset = shift - normal * Mathf.Min(crouch, crouchLimit);
            bodyOffset = Vector3.Lerp(bodyOffset, targetOffset, 1f - Mathf.Exp(-14f * dt));
        }

        private static float PawSide(Transform actor, Leg leg) =>
            Mathf.Sign(Vector3.Dot(leg.paw.position - actor.position, actor.right));

        private static Quaternion AlignPaw(Transform paw, Vector3 normal)
        {
            Quaternion align = Quaternion.FromToRotation(-paw.forward, normal);
            return Quaternion.RotateTowards(paw.rotation, align * paw.rotation, MaxPawTurn);
        }

        private static bool TrySurface(Collider support, Vector3 normal, Vector3 point, out RaycastHit hit)
        {
            var ray = new Ray(point + Vector3.up * 0.35f, Vector3.down);
            return support.Raycast(ray, out hit, 0.7f) && Vector3.Dot(hit.normal, normal) >= 0.95f;
        }

        private static void ApplyLegPose(Leg leg)
        {
            if (leg.shoulder) leg.shoulderPose = leg.shoulder.localRotation;
            leg.rootPose = leg.root.localRotation;
            leg.midPose = leg.mid.localRotation;
            leg.pawPose = leg.paw.localRotation;
            leg.poseApplied = true;

            Quaternion orientation = leg.paw.rotation;
            if (leg.weight > 0.001f)
            {
                SolveContact(leg);
                orientation = Quaternion.Slerp(orientation, leg.goalRotation, leg.weight);
            }
            if (leg.reachWeight > 0.001f)
            {
                PointDown(leg.shoulder, leg.root, leg.reachWeight);
                PointDown(leg.root, leg.mid, leg.reachWeight);
                PointDown(leg.mid, leg.paw, leg.reachWeight);
                Quaternion straightPaw = Quaternion.FromToRotation(orientation * Vector3.forward, Vector3.down) * orientation;
                orientation = Quaternion.Slerp(orientation, straightPaw, leg.reachWeight);
            }
            leg.paw.rotation = orientation;
        }

        private static void PointDown(Transform joint, Transform nextJoint, float weight)
        {
            Vector3 segment = nextJoint.position - joint.position;
            Quaternion vertical = Quaternion.FromToRotation(segment, Vector3.down);
            joint.rotation = Quaternion.Slerp(Quaternion.identity, vertical, weight) * joint.rotation;
        }

        private static void SolveContact(Leg leg)
        {
            Vector3 root = leg.root.position;
            Vector3 upper = leg.mid.position - root;
            Vector3 lower = leg.paw.position - leg.mid.position;
            Vector3 target = Vector3.Lerp(leg.paw.position, leg.goal, leg.weight) - root;
            float a = upper.magnitude, b = lower.magnitude;
            if (a < 0.001f || b < 0.001f || target.sqrMagnitude < 0.000001f) return;

            Vector3 axis = target.normalized;
            Vector3 bend = Vector3.ProjectOnPlane(upper, axis).normalized;
            if (leg.hint)
            {
                Vector3 hint = Vector3.ProjectOnPlane(leg.hint.position - root, axis).normalized;
                if (bend == Vector3.zero) bend = hint;
                else if (Vector3.Dot(bend, hint) > 0f) bend = Vector3.Lerp(bend, hint, 0.25f).normalized;
            }
            if (bend == Vector3.zero) return;

            // Analytic two-bone solve. Keep the original segment lengths and a small bend at full reach.
            float distance = Mathf.Clamp(target.magnitude, Mathf.Abs(a - b) + 0.0005f, a + b - 0.0005f);
            float along = (a * a - b * b + distance * distance) / (2f * distance);
            Vector3 joint = axis * along + bend * Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
            Vector3 tip = root + axis * distance;

            leg.root.rotation = Quaternion.FromToRotation(upper, joint) * leg.root.rotation;
            leg.mid.rotation = Quaternion.FromToRotation(leg.paw.position - leg.mid.position, tip - leg.mid.position) * leg.mid.rotation;
        }
    }
}
