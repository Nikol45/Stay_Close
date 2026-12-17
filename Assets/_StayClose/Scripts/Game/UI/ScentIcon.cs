using UnityEngine;
using StayClose.Game.Player;

namespace StayClose.Game.UI
{
    public class ScentIcon : ActionIcon
    {
        private const string ReadyText = "C";

        private PlayerScent scent;
        private CubCallIcon callIcon;

        protected internal override bool IsShown => scent != null;

        public static ScentIcon Create(Transform parent, Font font, InventoryPanel style, PlayerScent scent, CubCallIcon callIcon)
        {
            var icon = Build<ScentIcon>(parent, font, style, "Čuchanie");
            icon.scent = scent;
            icon.callIcon = callIcon;
            return icon;
        }

        protected override void Refresh()
        {
            Place(callIcon != null && callIcon.IsShown ? 1 : 0, 0);
            ShowWithCooldown(ReadyText, scent.CanSniff, scent.CooldownRemaining, scent.Cooldown);
        }
    }
}
