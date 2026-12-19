// predstavuje zdroj vody pre hráča a mláďa
using UnityEngine;
using StayClose.Game.Animals;
using StayClose.Game.Player;
using StayClose.Game.Presentation;

namespace StayClose.Game.Interaction
{
    public class WaterSource : Interactable
    {
        [SerializeField, Min(0.1f)]
        private float drinkDistance = 1f;
        [SerializeField]
        private string sourceId = "Pond_01";

        private const float DrinkAnimationDelay = 0.5f;
        private const float MaxBankHeight = 1.5f;
        private const float ShoreMargin = 0.2f;
        private const float ShoreSearchStep = 0.25f;
        private const float ShoreSearchDistance = 60f;
        private const float MaxEdgeGap = 2f;
        private const int ShoreSearchDirections = 16;

        private FrogWaterArea[] areas;

        private void Awake() {
            areas = GetComponentsInChildren<FrogWaterArea>();
        }

        public override bool CanInteract(PlayerInteraction player) {
            if (player == null || !player.TryGetComponent(out PlayerController movement) || movement.IsSwimming)
                return false;

            Vector3 position = player.transform.position;
            return Mathf.Abs(position.y - SurfaceHeight) <= MaxBankHeight && IsWaterInReach(position);
        }

        private bool IsWaterInReach(Vector3 position) {
            for (int i = 0; i < ShoreSearchDirections; i++) {
                Vector3 direction = Quaternion.Euler(0f, i * 360f / ShoreSearchDirections, 0f) * Vector3.forward;
                if (IsWaterAt(position + direction * drinkDistance))
                    return true;
            }

            return false;
        }

        public override string GetPrompt(PlayerInteraction player) => "[E] Napiť sa";

        public override void Interact(PlayerInteraction player) {
            PlayerStats stats = player.GetPlayerStats();
            stats.Drink(stats.GetMaximumHydration());
            AudioController.Instance?.PlayDrink(player.transform);
            if (player.TryGetComponent(out ActorAnimation animation))
                animation.Sniff(DrinkAnimationDelay);
        }

        public string GetSourceId() => sourceId;

        public float SurfaceHeight => transform.position.y;

        public bool IsWaterAt(Vector3 point) {
            foreach (FrogWaterArea area in areas) {
                if (area.ContainsXZ(point))
                    return true;
            }

            return IsFloodedEdge(point);
        }

        private bool IsFloodedEdge(Vector3 point) {
            Terrain terrain = Terrain.activeTerrain;
            return terrain != null
                && terrain.SampleHeight(point) + terrain.transform.position.y < SurfaceHeight
                && TryFindNearestWater(point, out Vector3 water)
                && (water - point).sqrMagnitude <= MaxEdgeGap * MaxEdgeGap;
        }

        public bool TryFindNearestWater(Vector3 point, out Vector3 water) {
            water = point;
            float nearest = float.PositiveInfinity;
            foreach (FrogWaterArea area in areas) {
                Vector3 candidate = area.ClosestPoint(point);
                float distance = (candidate - point).sqrMagnitude;
                if (distance >= nearest)
                    continue;

                nearest = distance;
                water = candidate;
            }

            return nearest < float.PositiveInfinity;
        }

        public bool TryFindShore(Vector3 from, out Vector3 shore, out Vector3 towardWater) {
            shore = from;
            towardWater = Vector3.zero;
            if (!TryFindNearestWater(from, out Vector3 water))
                return false;

            Vector3 outward = from - water;
            if (outward.sqrMagnitude > 0.0001f)
                return TryFindBank(water, outward.normalized, out shore, out towardWater);

            float nearest = float.PositiveInfinity;
            for (int i = 0; i < ShoreSearchDirections; i++) {
                Vector3 direction = Quaternion.Euler(0f, i * 360f / ShoreSearchDirections, 0f) * Vector3.forward;
                if (!TryFindBank(water, direction, out Vector3 bank, out Vector3 facing))
                    continue;

                float distance = (bank - from).sqrMagnitude;
                if (distance >= nearest)
                    continue;

                nearest = distance;
                shore = bank;
                towardWater = facing;
            }

            return nearest < float.PositiveInfinity;
        }

        private bool TryFindBank(Vector3 water, Vector3 outward, out Vector3 bank, out Vector3 towardWater) {
            bank = water;
            towardWater = -outward;
            for (float distance = ShoreMargin; distance <= ShoreSearchDistance; distance += ShoreSearchStep) {
                bank = water + outward * distance;
                if (!IsWaterAt(bank))
                    return true;
            }

            return false;
        }
    }
}
