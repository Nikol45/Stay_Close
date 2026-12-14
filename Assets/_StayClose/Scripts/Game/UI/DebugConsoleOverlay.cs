#if UNITY_EDITOR || DEVELOPMENT_BUILD
using StayClose.Game.Core;
using StayClose.Game.Hunter;
using StayClose.Game.Player;
using UnityEngine;
using UnityEngine.AI;

namespace StayClose.Game.UI
{
    internal sealed class DebugConsoleOverlay : MonoBehaviour
    {
        private bool scent;
        private bool vision;
        private bool navigationPaths;

        internal static void SetVisible(PlayerController player, string layer, bool visible)
        {
            if (!player.TryGetComponent(out DebugConsoleOverlay overlay))
                overlay = player.gameObject.AddComponent<DebugConsoleOverlay>();
            switch (layer)
            {
                case "scent": overlay.scent = visible; break;
                case "vision": overlay.vision = visible; break;
                case "nav": overlay.navigationPaths = visible; break;
            }
            overlay.enabled = overlay.scent || overlay.vision || overlay.navigationPaths;
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || Camera.main is not Camera camera) return;
            if (scent && TryGetComponent(out PlayerScent playerScent))
                DrawArc(camera, transform.position, Vector3.forward, playerScent.DebugRadius, 360f, Color.cyan);
            if (vision && HunterController.Find(this) is HunterController hunter)
            {
                var (pose, range, angle) = hunter.DebugVision;
                if (pose != null)
                    DrawArc(camera, pose.position + Vector3.up, pose.forward, range, angle, Color.yellow);
            }
            if (navigationPaths)
            {
                foreach (NavMeshAgent agent in FindObjectsByType<NavMeshAgent>(FindObjectsSortMode.None))
                {
                    if (!agent.isOnNavMesh || !agent.hasPath) continue;
                    Vector3[] corners = agent.path.corners;
                    for (int i = 1; i < corners.Length; i++)
                        DrawLine(camera, corners[i - 1] + Vector3.up * 0.15f, corners[i] + Vector3.up * 0.15f, Color.green);
                }
            }
        }

        private static void DrawArc(Camera camera, Vector3 origin, Vector3 forward, float range, float angle, Color color)
        {
            Vector3 first = origin + Quaternion.AngleAxis(-angle * 0.5f, Vector3.up) * forward * range;
            Vector3 previous = first;
            for (int i = 1; i <= 32; i++)
            {
                Vector3 point = origin + Quaternion.AngleAxis(angle * (i / 32f - 0.5f), Vector3.up) * forward * range;
                DrawLine(camera, previous, point, color);
                previous = point;
            }
            if (angle >= 360f) return;
            DrawLine(camera, origin, first, color);
            DrawLine(camera, origin, previous, color);
        }

        private static void DrawLine(Camera camera, Vector3 a, Vector3 b, Color color)
        {
            a = camera.WorldToScreenPoint(a);
            b = camera.WorldToScreenPoint(b);
            if (a.z <= 0f || b.z <= 0f) return;
            Vector2 start = new Vector2(a.x, Screen.height - a.y);
            Vector2 offset = new Vector2(b.x - a.x, a.y - b.y);
            Matrix4x4 matrix = GUI.matrix;
            Color previousColor = GUI.color;
            GUI.color = color;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(offset.y, offset.x) * Mathf.Rad2Deg, start);
            GUI.DrawTexture(new Rect(start.x, start.y, offset.magnitude, 2f), Texture2D.whiteTexture);
            GUI.matrix = matrix;
            GUI.color = previousColor;
        }
    }
}
#endif
