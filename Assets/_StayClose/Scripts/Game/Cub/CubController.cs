// riadi rast, pohyb a správanie mláďaťa

using UnityEngine;
using StayClose.Game.Core;

namespace StayClose.Game.Cub
{
    [DisallowMultipleComponent, RequireComponent(typeof(CubStats))]
    public class CubController : MonoBehaviour
    {
        [Tooltip("Newborn: day 1; Weaning: days 2-3; Water Trips: days 4-5; Companion: day 6 onward. Set manually for now.")]
        [SerializeField] private CubStage stage = CubStage.Newborn;
        private CubStats stats;

        private void Awake()
        {
            stats = GetComponent<CubStats>();
        }

        public CubStage GetStage() => stage;
        public CubStats GetStats() => stats;
    }
}
