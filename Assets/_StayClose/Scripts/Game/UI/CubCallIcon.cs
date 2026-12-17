using UnityEngine;
using StayClose.Game.Core;
using StayClose.Game.Cub;

namespace StayClose.Game.UI
{
    public class CubCallIcon : ActionIcon
    {
        private const string ReadyText = "R";

        private CubController cub;

        protected internal override bool IsShown => cub != null && cub.GetStage() >= CubStage.WaterTrips && cub.GetStats().IsAlive();

        public static CubCallIcon Create(Transform parent, Font font, InventoryPanel style, CubController cub)
        {
            var icon = Build<CubCallIcon>(parent, font, style, string.Empty);
            icon.cub = cub;
            return icon;
        }

        protected override void Refresh()
        {
            Show(ReadyText, cub.GetCallProblem() == null);
            SetCaption(cub.IsFollowing ? "Nechať čakať" : "Zavolať mláďa");
        }
    }
}
