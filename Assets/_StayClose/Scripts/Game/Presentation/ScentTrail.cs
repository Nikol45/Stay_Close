using System;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace StayClose.Game.Presentation
{
    internal sealed class ScentTrail : IDisposable
    {
        private const int PointCount = 48;
        private const float MaximumLength = 14f;
        private const float HoverHeight = 0.3f;
        private const float SwayWidth = 0.36f;
        private const float SwayLength = 5.5f;
        private const float SwaySpeed = 0.12f;
        private const float FollowSpeed = 8f;
        // a switch to a closer prey moves the trail over slowly
        private const float SwitchFollowSpeed = 2.5f;
        private const float SwitchDuration = 1f;

        private static readonly int ColorProperty = Shader.PropertyToID("_Color");

        private readonly LineRenderer line;
        private readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        private readonly NavMeshPath path = new NavMeshPath();
        private readonly Vector3[] points = new Vector3[PointCount];
        private readonly Vector3[] sway = new Vector3[PointCount];
        private readonly Vector3[] shown = new Vector3[PointCount];
        private readonly Color color;
        private Transform shownTarget;
        private float switchProgress = 1f;

        public ScentTrail(Material material)
        {
            color = material.GetColor(ColorProperty);
            line = new GameObject("Scent Trail").AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.positionCount = PointCount;
            line.textureMode = LineTextureMode.Tile;
            line.alignment = LineAlignment.TransformZ;
            line.transform.rotation = Quaternion.LookRotation(Vector3.up);
            line.widthCurve = new AnimationCurve(new Keyframe(0f, 0.3f), new Keyframe(0.15f, 0.65f), new Keyframe(1f, 0.25f));
            line.colorGradient = CreateFade();
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.enabled = false;
        }

        private static Gradient CreateFade()
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.04f), new GradientAlphaKey(0.7f, 0.8f), new GradientAlphaKey(0f, 1f) });
            return gradient;
        }

        public void Show(Vector3 origin, Transform target, float startDistance, float alpha, float deltaTime)
        {
            PlanPoints(origin, target.position, startDistance);
            if (line.enabled && shownTarget != null && target != shownTarget) switchProgress = 0f;
            shownTarget = target;
            switchProgress = Mathf.MoveTowards(switchProgress, 1f, deltaTime / SwitchDuration);
            float speed = Mathf.Lerp(SwitchFollowSpeed, FollowSpeed, switchProgress * switchProgress);
            float blend = line.enabled ? 1f - Mathf.Exp(-speed * deltaTime) : 1f;
            for (int i = 0; i < PointCount; i++)
                shown[i] = Vector3.Lerp(shown[i], points[i], blend);

            line.enabled = true;
            line.SetPositions(shown);
            properties.SetColor(ColorProperty, new Color(color.r, color.g, color.b, color.a * alpha));
            line.SetPropertyBlock(properties);
        }

        public void Hide()
        {
            line.enabled = false;
            shownTarget = null;
        }

        private void PlanPoints(Vector3 origin, Vector3 target, float startDistance)
        {
            Vector3[] corners = FindPath(origin, target);
            float length = 0f;
            for (int i = 1; i < corners.Length; i++)
                length += Vector3.Distance(corners[i - 1], corners[i]);
            float end = Mathf.Min(length, MaximumLength);
            // the path leaves straight from the middle of the fox, the visible part starts a little further
            float start = Mathf.Min(startDistance, end);

            for (int i = 0; i < PointCount; i++)
                points[i] = PointAlong(corners, Mathf.Lerp(start, end, i / (PointCount - 1f)));
            SmoothCorners();
            AddSway(end - start);
        }

        private Vector3[] FindPath(Vector3 origin, Vector3 target)
        {
            if (NavMesh.SamplePosition(origin, out NavMeshHit start, 3f, NavMesh.AllAreas)
                && NavMesh.SamplePosition(target, out NavMeshHit end, 3f, NavMesh.AllAreas)
                && NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, path)
                && path.status == NavMeshPathStatus.PathComplete && path.corners.Length > 1)
                return path.corners;
            return new[] { origin, target };
        }

        private static Vector3 PointAlong(Vector3[] corners, float distance)
        {
            for (int i = 1; i < corners.Length; i++)
            {
                float segment = Vector3.Distance(corners[i - 1], corners[i]);
                if (distance <= segment)
                    return Vector3.Lerp(corners[i - 1], corners[i], distance / Mathf.Max(segment, 0.001f));
                distance -= segment;
            }
            return corners[^1];
        }

        private void SmoothCorners()
        {
            for (int pass = 0; pass < 6; pass++)
            {
                Vector3 previous = points[0];
                for (int i = 1; i < PointCount - 1; i++)
                {
                    Vector3 current = points[i];
                    points[i] = (previous + current + points[i + 1]) / 3f;
                    previous = current;
                }
            }
        }

        private void AddSway(float length)
        {
            Terrain terrain = Terrain.activeTerrain;
            for (int i = 0; i < PointCount; i++)
            {
                float share = i / (PointCount - 1f);
                Vector3 forward = points[Mathf.Min(i + 1, PointCount - 1)] - points[Mathf.Max(i - 1, 0)];
                Vector3 side = Vector3.Cross(Vector3.up, forward).normalized;
                float phase = share * length / SwayLength - Time.time * SwaySpeed;
                sway[i] = side * (Mathf.Sin(phase * 2f * Mathf.PI) * SwayWidth * Mathf.Sin(share * Mathf.PI));
            }

            for (int i = 0; i < PointCount; i++)
            {
                points[i] += sway[i];
                if (terrain != null)
                    points[i].y = Mathf.Max(points[i].y, terrain.SampleHeight(points[i]) + terrain.transform.position.y);
                points[i].y += HoverHeight;
            }
        }

        public void Dispose()
        {
            if (line != null)
                UnityEngine.Object.Destroy(line.gameObject);
        }
    }
}
