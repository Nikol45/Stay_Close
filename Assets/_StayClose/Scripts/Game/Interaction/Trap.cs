using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Cub;
using StayClose.Game.Hunter;
using StayClose.Game.Player;
using StayClose.Game.Presentation;

namespace StayClose.Game.Interaction
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider))]
    public class Trap : MonoBehaviour
    {
        private const float PawSearchRadius = 1.5f;
        private const float ClosedJawAngle = 88f;
        private const float SnapDuration = 0.12f;
        private const float CubPawReach = 0.2f;

        [SerializeField, Min(0f)] private float damage = 20f;
        [SerializeField, Min(0f)] private float holdDuration = 1f;
        [SerializeField, Min(0f)] private float pawContactHeight = 0.05f;

        private BoxCollider plate;
        private float activationRadius;
        private PlayerStats player;
        private PlayerController playerMovement;
        private GroundTilt playerPaws;
        private CubController cub;
        private HunterController hunter;
        private bool used;
        private bool holdingPlayer;
        private Transform[] jaws;
        private Vector3[] jawSides;

        // Armed traps in the scene, the cub walks around them.
        private static readonly List<Trap> armedTraps = new();

        public bool IsSprung => used;

        private void Awake()
        {
            plate = GetComponent<BoxCollider>();
            plate.isTrigger = true;
            activationRadius = GetActivationRadius(plate);
        }

        private void OnEnable() => armedTraps.Add(this);

        // True when the step from current to next goes deeper into the area around an armed trap.
        // A step out of the area is allowed, so the cub never gets stuck inside it.
        public static bool IsStepIntoTrap(Vector3 current, Vector3 next, float margin)
        {
            foreach (Trap trap in armedTraps)
            {
                if (trap.used)
                    continue;

                Vector3 center = trap.plate.bounds.center;
                float radius = trap.activationRadius + margin;
                float nextDistance = FlatDistance(next, center);
                if (nextDistance < radius && nextDistance < FlatDistance(current, center))
                    return true;
            }
            return false;
        }

        public static bool IsNearTrap(Vector3 point, float margin)
        {
            foreach (Trap trap in armedTraps)
            {
                if (!trap.used && FlatDistance(point, trap.plate.bounds.center) < trap.activationRadius + margin)
                    return true;
            }
            return false;
        }

        private static float FlatDistance(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        private void Start()
        {
            if (!SceneReferences.TryFindUnique(SceneReferences.PlayerTag, this, out player))
            {
                enabled = false;
                return;
            }

            playerMovement = player.GetComponent<PlayerController>();
            playerPaws = player.GetComponentInChildren<GroundTilt>();
            SceneReferences.TryFindUnique(SceneReferences.CubTag, this, out cub, false);
            hunter = HunterController.Find(this);

            if (playerPaws == null || playerPaws.Paws == null || playerPaws.Paws.Length == 0)
            {
                Debug.LogWarning("Trap: Assign the fox paws in GroundTilt so traps can detect steps.", this);
                enabled = false;
            }
        }

        private void Update()
        {
            if (used)
                return;

            if (IsMotherOnPlate())
            {
                Spring();
                player.TakeDamage(damage);
                if (playerMovement != null && !playerMovement.IsMovementLocked)
                    StartCoroutine(HoldPlayer());
            }
            else if (IsCubOnPlate())
            {
                Spring();
                cub.GetStats().TakeDamage(damage);
                cub.HoldInTrap(holdDuration);
            }
        }

        private bool IsMotherOnPlate()
        {
            if (!player.IsAlive() || player.GetHealth() <= 0f
                || (player.transform.position - transform.position).sqrMagnitude > PawSearchRadius * PawSearchRadius)
                return false;

            foreach (Transform paw in playerPaws.Paws)
            {
                if (paw != null && IsOnPlate(GroundTilt.GetPawPad(paw)))
                    return true;
            }

            return false;
        }

        private bool IsCubOnPlate()
        {
            if (cub == null || !cub.isActiveAndEnabled || !cub.GetStats().IsAlive())
                return false;

            Transform body = cub.transform;
            return IsOnPlate(body.position) || IsOnPlate(body.position + body.forward * CubPawReach)
                || IsOnPlate(body.position - body.forward * CubPawReach);
        }

        private bool IsOnPlate(Vector3 point)
        {
            Bounds area = plate.bounds;
            if (point.y > area.max.y + pawContactHeight)
                return false;

            Vector3 offset = point - area.center;
            offset.y = 0f;
            return offset.sqrMagnitude <= activationRadius * activationRadius;
        }

        private static float GetActivationRadius(BoxCollider box)
        {
            Vector3 size = Vector3.Scale(box.size, box.transform.lossyScale);
            return Mathf.Max(Mathf.Abs(size.x), Mathf.Abs(size.z)) * 0.5f;
        }

        private void OnDrawGizmosSelected()
        {
            BoxCollider box = GetComponent<BoxCollider>();
            if (box == null)
                return;

            float radius = GetActivationRadius(box);
            Gizmos.color = Color.red;
            Vector3 center = box.bounds.center;
            Vector3 previous = center + Vector3.forward * radius;
            for (int i = 1; i <= 32; i++)
            {
                float angle = i * Mathf.PI * 2f / 32f;
                Vector3 next = center + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * radius;
                Gizmos.DrawLine(previous, next);
                previous = next;
            }
        }

        internal bool DebugReset()
        {
            if (holdingPlayer) return false;
            RestoreSprung(false);
            return true;
        }

        internal void RestoreSprung(bool sprung)
        {
            StopAllCoroutines();
            ReleasePlayer();
            used = sprung;
            SetJawAngle(sprung ? ClosedJawAngle : 0f);
        }

        private void Spring()
        {
            used = true;
            StartCoroutine(SnapJaws());
            AudioController.Instance?.PlayTrap(transform.position);

            if (hunter != null)
                hunter.HearTrap(transform.position);
        }

        private IEnumerator SnapJaws()
        {
            for (float elapsed = 0f; elapsed < SnapDuration; elapsed += Time.deltaTime)
            {
                float progress = elapsed / SnapDuration;
                SetJawAngle(ClosedJawAngle * progress * progress);
                yield return null;
            }

            SetJawAngle(ClosedJawAngle);
        }

        private void SetJawAngle(float angle)
        {
            if (jaws == null && (angle <= 0f || !TryBuildJaws()))
                return;

            for (int i = 0; i < jaws.Length; i++)
                jaws[i].localRotation = Quaternion.AngleAxis(angle, Vector3.Cross(jawSides[i], Vector3.up));
        }

        private bool TryBuildJaws()
        {
            MeshFilter model = FindModel();
            if (model == null || model.sharedMesh == null || !model.sharedMesh.isReadable)
                return false;

            Mesh mesh = model.sharedMesh;
            Bounds bounds = mesh.bounds;
            Vector3 side = bounds.size.x >= bounds.size.z ? Vector3.forward : Vector3.right;
            Vector3 hinge = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            var renderer = model.GetComponent<MeshRenderer>();

            jawSides = new[] { side, -side };
            jaws = new Transform[jawSides.Length];
            for (int i = 0; i < jaws.Length; i++)
                jaws[i] = CreateJaw(model.transform, renderer, CopySide(mesh, jawSides[i], hinge), hinge);

            renderer.enabled = false;
            return true;
        }

        private MeshFilter FindModel()
        {
            foreach (MeshFilter filter in GetComponentsInChildren<MeshFilter>())
            {
                if (filter.gameObject != gameObject)
                    return filter;
            }

            return null;
        }

        private static Transform CreateJaw(Transform model, MeshRenderer source, Mesh mesh, Vector3 hinge)
        {
            var pivot = new GameObject("Jaw").transform;
            pivot.SetParent(model, false);
            pivot.localPosition = hinge;

            var half = new GameObject("JawMesh", typeof(MeshFilter), typeof(MeshRenderer));
            half.transform.SetParent(pivot, false);
            half.transform.localPosition = -hinge;
            half.GetComponent<MeshFilter>().sharedMesh = mesh;
            half.GetComponent<MeshRenderer>().sharedMaterials = source.sharedMaterials;
            return pivot;
        }

        private static Mesh CopySide(Mesh source, Vector3 side, Vector3 hinge)
        {
            Mesh half = Instantiate(source);
            Vector3[] vertices = source.vertices;
            for (int subMesh = 0; subMesh < source.subMeshCount; subMesh++)
            {
                int[] triangles = source.GetTriangles(subMesh);
                var kept = new List<int>(triangles.Length);
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    Vector3 center = (vertices[triangles[i]] + vertices[triangles[i + 1]] + vertices[triangles[i + 2]]) / 3f;
                    if (Vector3.Dot(center - hinge, side) < 0f)
                        continue;

                    kept.Add(triangles[i]);
                    kept.Add(triangles[i + 1]);
                    kept.Add(triangles[i + 2]);
                }
                half.SetTriangles(kept, subMesh);
            }

            return half;
        }

        private IEnumerator HoldPlayer()
        {
            holdingPlayer = true;
            playerMovement.SetMovementLocked(true);

            yield return new WaitForSeconds(holdDuration);

            ReleasePlayer();
        }

        private void ReleasePlayer()
        {
            if (!holdingPlayer)
                return;

            holdingPlayer = false;
            playerMovement.SetMovementLocked(false);
        }

        private void OnDisable()
        {
            armedTraps.Remove(this);
            StopAllCoroutines();
            ReleasePlayer();
            if (used)
                SetJawAngle(ClosedJawAngle);
        }
    }
}
