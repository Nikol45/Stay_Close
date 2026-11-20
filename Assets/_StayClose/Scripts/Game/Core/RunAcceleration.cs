using UnityEngine;

namespace StayClose.Game.Core
{
    internal struct RunAcceleration
    {
        private const float Curve = 3f;
        private static readonly float CurveScale = Mathf.Log(1f + Curve);

        private float startedAt;
        private float initialSpeed;
        private float targetSpeed;

        private float Elapsed => Time.time - startedAt;

        public float Speed
        {
            get
            {
                float progress = Mathf.Clamp01(Elapsed);
                float eased = Mathf.Log(1f + Curve * progress) / CurveScale;
                return Mathf.Lerp(initialSpeed, targetSpeed, eased);
            }
        }

        // NavMesh acceleration must allow the steepest part of the speed curve.
        public float AccelerationFloor => Elapsed < 1f
            ? (targetSpeed - initialSpeed) * Curve / CurveScale
            : 0f;

        public void Begin(float currentSpeed, float runSpeed)
        {
            startedAt = Time.time;
            initialSpeed = Mathf.Clamp(currentSpeed, 0f, runSpeed);
            targetSpeed = runSpeed;
        }
    }
}
