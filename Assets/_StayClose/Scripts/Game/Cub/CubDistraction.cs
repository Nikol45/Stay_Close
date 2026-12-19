// riadi odlákanie poľovníka mláďaťom: podržané Q mieri úkryt za stromom, pustené Q tam mláďa pošle

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using StayClose.Game.Core;
using StayClose.Game.Hunter;
using StayClose.Game.Interaction;
using StayClose.Game.Story;

namespace StayClose.Game.Cub
{
    [DisallowMultipleComponent, RequireComponent(typeof(CubController), typeof(CubCare))]
    public class CubDistraction : MonoBehaviour
    {
        private const float TrunkClearance = 0.5f;
        private const float AimRefreshInterval = 0.15f;
        private const int MaxCheckedTrees = 12;

        [SerializeField, Min(0f)] private float cooldown = 40f;
        [Tooltip("The nearest tree the cub can hide behind, measured from the mother.")]
        [SerializeField, Min(1f)] private float minHideDistance = 15f;
        [Tooltip("The farthest tree the cub can hide behind, measured from the mother.")]
        [SerializeField, Min(1f)] private float maxHideDistance = 22f;
        [Tooltip("Degrees of aim one metre of extra distance is worth, so a farther tree wins unless a nearer one is aimed at.")]
        [SerializeField, Min(0f)] private float farTreePreference = 1.5f;
        [Tooltip("Half angle of the cone around the camera view where trees are searched.")]
        [SerializeField, Range(5f, 90f)] private float aimAngle = 30f;
        [Tooltip("Longest way the cub runs to the tree, so it does not take a big detour.")]
        [SerializeField, Min(1f)] private float maxRouteLength = 30f;

        private CubController cub;
        private CubStats stats;
        private CubCare care;
        private GameInput input;
        private StoryController story;
        private HunterController hunter;
        private float readyAt;
        private (Vector3 Position, float Radius)[] trees = System.Array.Empty<(Vector3, float)>();
        private readonly List<(Vector3 Position, float Radius, float Score)> candidates = new();
        private readonly CubHidingSilhouette silhouette = new();
        private NavMeshPath routePath;

        private bool aiming;
        private float nextAimRefresh;
        private bool hasTarget;
        private Vector3 target;
        private Quaternion targetFacing;
        private string targetProblem;
        private string shownProblem;

        public float Cooldown => cooldown;
        public float RemainingCooldown => Mathf.Max(0f, readyAt - Time.time);
        public bool IsUnlocked => cub.GetStage() == CubStage.Companion && stats.IsAlive();

        private void Awake()
        {
            cub = GetComponent<CubController>();
            stats = GetComponent<CubStats>();
            care = GetComponent<CubCare>();
        }

        private void Start()
        {
            SceneReferences.TryFindUnique(SceneReferences.GameControllerTag, this, out input, false);
            SceneReferences.TryFindUnique(SceneReferences.StoryControllerTag, this, out story, false);
            CollectTrees();
        }

        private void OnDisable() => StopAiming();

        private void OnDestroy() => silhouette.Destroy();

        internal void ResetCooldown() => readyAt = 0f;

        internal void RestoreCooldown(float remaining)
        {
            readyAt = Time.time + Mathf.Clamp(remaining, 0f, cooldown);
            StopAiming();
        }

        private void CollectTrees()
        {
            Terrain terrain = Terrain.activeTerrain;
            if (terrain == null)
                return;

            TerrainData data = terrain.terrainData;
            float[] trunkRadii = System.Array.ConvertAll(data.treePrototypes,
                tree => tree.prefab != null && tree.prefab.TryGetComponent(out CapsuleCollider trunk) ? trunk.radius : 0f);
            var found = new List<(Vector3, float)>();
            foreach (TreeInstance tree in data.treeInstances)
            {
                // Hríby a iné rastliny bez kmeňa nie sú úkryt.
                float radius = trunkRadii[tree.prototypeIndex] * tree.widthScale;
                if (radius > 0f)
                    found.Add((terrain.transform.position + Vector3.Scale(tree.position, data.size), radius));
            }
            trees = found.ToArray();
        }

        private void Update()
        {
            // after the hunter calms down the hidden cub gets up and runs back to the mother
            if (cub.IsLyingLow && (hunter == null || !hunter.IsAgitated))
                cub.ReturnToMother();

            bool gameplay = input != null && input.GameplayEnabled;
            if (gameplay && GameInput.WasDistractPressed())
                StartAiming();

            if (!aiming)
                return;
            if (!gameplay || GetProblem() != null)
            {
                StopAiming();
                return;
            }
            if (!GameInput.IsDistractHeld())
            {
                SendToTarget();
                return;
            }
            if (Time.time >= nextAimRefresh)
                RefreshAim();
        }

        // problems that do not depend on the chosen tree, the Q icon is grey while one of them applies
        public string GetProblem()
        {
            if (!stats.IsAlive())
                return "Mláďa už nežije.";
            if (cub.IsRunningToHide || cub.IsLyingLow)
                return "Mláďa sa práve skrýva.";
            if (cub.IsSleeping || cub.IsReturningHome || cub.IsSeekingWater || cub.IsDrinking || cub.IsSwimming || care.IsNursing)
                return "Mláďa teraz nemôže odlákať poľovníka.";
            if (RemainingCooldown > 0f)
                return $"Odlákanie bude znova pripravené o {Mathf.CeilToInt(RemainingCooldown)} s.";
            if (stats.HasLowNeeds)
                return "Mláďa je príliš hladné alebo smädné, aby odlákalo poľovníka.";
            if (!cub.IsFollowing)
                return "Mláďa musí ísť s tebou. Zavolaj ho [R].";
            if (hunter == null)
                hunter = HunterController.Find(this);
            if (hunter == null || !CanHunterHearAnyTree())
                return "Poľovník je príliš ďaleko, nepočul by mláďa.";
            if (hunter.HasPlayerInSight)
                return "Poľovník ťa práve vidí, odlákanie by nezabralo.";
            return null;
        }

        // the tree closest to the hunter can lie at most maxHideDistance from the mother
        private bool CanHunterHearAnyTree()
        {
            Transform mother = cub.Mother;
            if (mother == null)
                return false;
            Vector3 towardHunter = Vector3.ProjectOnPlane(hunter.ActorPosition - mother.position, Vector3.up);
            return hunter.CanHearCall(mother.position + Vector3.ClampMagnitude(towardHunter, maxHideDistance));
        }

        private void StartAiming()
        {
            if (cub.GetStage() != CubStage.Companion || care.IsStormUnderway)
                return;

            string problem = GetProblem();
            if (problem != null)
            {
                care.ShowMessage(problem);
                return;
            }

            aiming = true;
            shownProblem = null;
            silhouette.Create(transform, cub.Model);
            care.ShowMessage("Pozri sa, kam sa má mláďa schovať, a pusti [Q].");
            RefreshAim();
        }

        private void StopAiming()
        {
            aiming = false;
            hasTarget = false;
            silhouette.Destroy();
        }

        private void SendToTarget()
        {
            bool found = hasTarget;
            string problem = targetProblem;
            Vector3 spot = target;
            Quaternion facing = targetFacing;
            StopAiming();

            if (found && problem == null && !cub.TryRunToHide(spot, facing, OnHidingSpotReached))
                problem = "Mláďa sa do úkrytu nedostane.";
            else if (!found)
                problem = "Tým smerom nie je strom, za ktorý by sa mláďa schovalo.";

            care.ShowMessage(problem ?? "Mláďa beží do úkrytu.");
        }

        private void OnHidingSpotReached(bool arrived)
        {
            if (!arrived || hunter == null)
            {
                care.ShowMessage("Mláďa sa do úkrytu nedostalo.");
                cub.ReturnToMother();
                return;
            }

            stats.PlayHidingCall();
            hunter.InvestigateCall(transform.position);
            readyAt = Time.time + cooldown;
            story?.TryCompleteEvent(StoryController.DistractionStep);
            care.ShowMessage("Mláďa zavolalo z úkrytu. Poľovník ide preveriť zvuk, mláďa sa vráti, keď sa upokojí.");
        }

        private void RefreshAim()
        {
            nextAimRefresh = Time.time + AimRefreshInterval;
            hasTarget = TryFindTarget(out target, out targetFacing, out targetProblem);
            if (hasTarget)
                silhouette.Show(target, targetFacing, targetProblem == null);
            else
                silhouette.Hide();

            string problem = hasTarget ? targetProblem : "Tým smerom nie je strom, za ktorý by sa mláďa schovalo.";
            if (problem != null && problem != shownProblem)
                care.ShowMessage(problem);
            shownProblem = problem;
        }

        // The tree closest to the view direction wins, a farther one is preferred a little.
        // A tree the hunter would not hear is still shown, but in red.
        private bool TryFindTarget(out Vector3 spot, out Quaternion facing, out string problem)
        {
            spot = transform.position;
            facing = transform.rotation;
            problem = null;
            Transform mother = cub.Mother;
            Camera view = Camera.main;
            if (mother == null || view == null || hunter == null)
                return false;

            Vector3 origin = mother.position;
            Vector3 look = Vector3.ProjectOnPlane(view.transform.forward, Vector3.up);
            if (look.sqrMagnitude < 0.01f)
                return false;

            candidates.Clear();
            foreach ((Vector3 position, float radius) in trees)
            {
                Vector3 offset = Vector3.ProjectOnPlane(position - origin, Vector3.up);
                float distance = offset.magnitude;
                float angle = Vector3.Angle(look, offset);
                if (distance >= minHideDistance && distance <= maxHideDistance && angle <= aimAngle)
                    candidates.Add((position, radius, angle + (maxHideDistance - distance) * farTreePreference));
            }
            if (candidates.Count == 0)
                return false;
            candidates.Sort((a, b) => a.Score.CompareTo(b.Score));

            bool hasFallback = false;
            for (int i = 0; i < candidates.Count && i < MaxCheckedTrees; i++)
            {
                if (!TryGetSpotBehind(candidates[i].Position, candidates[i].Radius, out Vector3 point))
                    continue;

                string pointProblem = GetSpotProblem(point);
                if (pointProblem != null && hasFallback)
                    continue;

                spot = point;
                problem = pointProblem;
                Vector3 towardHunter = Vector3.ProjectOnPlane(hunter.ActorPosition - point, Vector3.up);
                facing = towardHunter.sqrMagnitude > 0.01f ? Quaternion.LookRotation(towardHunter) : transform.rotation;
                hasFallback = true;
                if (pointProblem == null)
                    return true;
            }
            return hasFallback;
        }

        // the cub lies on the side of the trunk turned away from the hunter
        private bool TryGetSpotBehind(Vector3 tree, float radius, out Vector3 spot)
        {
            Vector3 away = Vector3.ProjectOnPlane(tree - hunter.ActorPosition, Vector3.up).normalized;
            spot = tree + away * (radius + TrunkClearance);
            if (!NavMesh.SamplePosition(spot, out NavMeshHit hit, 1f, NavMesh.AllAreas))
                return false;

            spot.y = hit.position.y;
            Terrain terrain = Terrain.activeTerrain;
            if (terrain != null)
                spot.y = terrain.SampleHeight(spot) + terrain.transform.position.y;
            return !Trap.IsNearTrap(spot, cub.TrapMargin + 0.5f);
        }

        private string GetSpotProblem(Vector3 spot)
        {
            if (!hunter.CanHearCall(spot))
                return "Poľovník by mláďa odtiaľ nepočul.";
            if (!hunter.IsBehindTree(spot))
                return "Poľovník by mláďa za týmto stromom videl.";
            if (!IsRouteShort(spot))
                return "Cesta k tomuto stromu je pre mláďa príliš dlhá.";
            return null;
        }

        private bool IsRouteShort(Vector3 spot)
        {
            routePath ??= new NavMeshPath();
            if (!NavMesh.SamplePosition(transform.position, out NavMeshHit start, 2f, NavMesh.AllAreas)
                || !NavMesh.SamplePosition(spot, out NavMeshHit end, 1f, NavMesh.AllAreas)
                || !NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, routePath)
                || routePath.status != NavMeshPathStatus.PathComplete)
                return false;

            float length = 0f;
            Vector3[] corners = routePath.corners;
            for (int i = 1; i < corners.Length; i++)
                length += Vector3.Distance(corners[i - 1], corners[i]);
            return length <= maxRouteLength;
        }
    }
}
