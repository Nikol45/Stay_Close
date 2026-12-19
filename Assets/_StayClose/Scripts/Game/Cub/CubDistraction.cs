// riadi odlákanie poľovníka mláďaťom

using UnityEngine;
using UnityEngine.AI;
using StayClose.Game.Core;
using StayClose.Game.Hunter;

namespace StayClose.Game.Cub
{
    [DisallowMultipleComponent, RequireComponent(typeof(CubController), typeof(CubCare))]
    public class CubDistraction : MonoBehaviour
    {
        private const float TrunkClearance = 0.5f;
        private const float HidingSpotCheckInterval = 0.5f;

        [SerializeField, Min(0f)] private float cooldown = 30f;
        [SerializeField, Min(1f)] private float hideSearchRadius = 12f;

        private CubController cub;
        private CubStats stats;
        private CubCare care;
        private GameInput input;
        private HunterController hunter;
        private float readyAt;
        private bool hasHidingSpot;
        private Vector3 hidingSpot;
        private float nextHidingSpotCheck;
        private (Vector3 Position, float Radius)[] trees = System.Array.Empty<(Vector3, float)>();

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
            CollectTrees();
        }

        internal void ResetCooldown() => readyAt = 0f;

        internal void RestoreCooldown(float remaining)
        {
            readyAt = Time.time + Mathf.Clamp(remaining, 0f, cooldown);
            nextHidingSpotCheck = 0f;
            hasHidingSpot = false;
        }

        private void CollectTrees()
        {
            Terrain terrain = Terrain.activeTerrain;
            if (terrain == null)
                return;

            TerrainData data = terrain.terrainData;
            float[] trunkRadii = System.Array.ConvertAll(data.treePrototypes,
                tree => tree.prefab != null && tree.prefab.TryGetComponent(out CapsuleCollider trunk) ? trunk.radius : 0f);
            var found = new System.Collections.Generic.List<(Vector3, float)>();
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
            if (cub.IsLyingLow && (hunter == null || !hunter.IsAgitated))
                cub.SitUp();

            if (IsUnlocked && Time.time >= nextHidingSpotCheck)
                RefreshHidingSpot();

            if (input != null && input.GameplayEnabled && GameInput.WasDistractPressed())
                TryDistract();
        }

        public string GetProblem()
        {
            if (!stats.IsAlive())
                return "Mláďa už nežije.";
            if (cub.IsRunningToHide)
                return "Mláďa už beží do úkrytu.";
            if (cub.IsSleeping || cub.IsReturningHome || cub.IsSeekingWater || cub.IsDrinking || cub.IsSwimming || care.IsNursing)
                return "Mláďa teraz nemôže odlákať poľovníka.";
            if (RemainingCooldown > 0f)
                return $"Odlákanie bude znova pripravené o {Mathf.CeilToInt(RemainingCooldown)} s.";
            if (stats.HasLowNeeds)
                return "Mláďa je príliš hladné alebo smädné, aby odlákalo poľovníka.";
            if (hunter == null || !hunter.CanHearCall(transform.position))
                return "Poľovník je príliš ďaleko, nepočul by mláďa.";
            if (hunter.HasPlayerInSight)
                return "Poľovník ťa práve vidí, odlákanie by nezabralo.";
            if (!hasHidingSpot)
                return "V blízkosti nie je strom, za ktorý by sa mláďa schovalo.";
            return null;
        }

        public bool TryDistract()
        {
            if (cub.GetStage() != CubStage.Companion || care.IsStormUnderway)
                return false;

            RefreshHidingSpot();
            string problem = GetProblem();
            Vector3 towardHunter = problem == null ? Vector3.ProjectOnPlane(hunter.ActorPosition - hidingSpot, Vector3.up) : Vector3.forward;
            if (problem == null && !cub.TryRunToHide(hidingSpot, Quaternion.LookRotation(towardHunter), OnHidingSpotReached))
                problem = "Mláďa sa do úkrytu nedostane.";

            care.ShowMessage(problem ?? "Mláďa beží do úkrytu.");
            return problem == null;
        }

        private void OnHidingSpotReached(bool arrived)
        {
            if (!arrived || hunter == null)
            {
                care.ShowMessage("Mláďa sa do úkrytu nedostalo.");
                return;
            }

            if (TryGetComponent(out CubStats stats)) stats.PlayHidingCall();
            hunter.InvestigateCall(transform.position);
            readyAt = Time.time + cooldown;
            care.ShowMessage("Mláďa zavolalo z úkrytu. Poľovník ide preveriť zvuk.");
        }

        private void RefreshHidingSpot()
        {
            nextHidingSpotCheck = Time.time + HidingSpotCheckInterval;
            if (hunter == null)
                hunter = HunterController.Find(this);
            hasHidingSpot = hunter != null && hunter.CanHearCall(transform.position) && TryFindHidingSpot(out hidingSpot);
        }

        private bool TryFindHidingSpot(out Vector3 spot)
        {
            spot = transform.position;
            float nearest = hideSearchRadius * hideSearchRadius;
            bool found = false;
            foreach ((Vector3 position, float radius) in trees)
            {
                Vector3 away = Vector3.ProjectOnPlane(position - hunter.ActorPosition, Vector3.up).normalized;
                Vector3 point = position + away * (radius + TrunkClearance);
                float distance = (point - transform.position).sqrMagnitude;
                if (distance >= nearest || !NavMesh.SamplePosition(point, out _, 1f, NavMesh.AllAreas)
                    || !hunter.CanHearCall(point) || !hunter.IsBehindTree(point))
                    continue;

                nearest = distance;
                spot = point;
                found = true;
            }
            return found;
        }
    }
}
