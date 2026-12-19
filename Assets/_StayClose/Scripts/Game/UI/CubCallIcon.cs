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
            var icon = Build<CubCallIcon>(parent, font, style, ReadyText, string.Empty);
            icon.cub = cub;
            return icon;
        }

        protected override void Refresh()
        {
            Show(cub.GetCallProblem() == null);
            // once the cub follows, R has nothing to do and stays grey
            string caption = cub.IsFollowing ? "Mláďa je s tebou" : "Zavolať mláďa";
            SetCaption(cub.IsBeyondCallRange ? "Mimo dosahu" : caption);
        }
    }
}
