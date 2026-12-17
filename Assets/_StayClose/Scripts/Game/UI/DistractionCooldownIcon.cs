using UnityEngine;
using StayClose.Game.Cub;

namespace StayClose.Game.UI
{
    public class DistractionCooldownIcon : ActionIcon
    {
        private const string ReadyText = "Q";

        private CubDistraction distraction;

        protected internal override bool IsShown => distraction != null && distraction.IsUnlocked;

        public static DistractionCooldownIcon Create(Transform parent, Font font, InventoryPanel style, CubDistraction distraction)
        {
            var icon = Build<DistractionCooldownIcon>(parent, font, style, "Odlákať poľovníka");
            icon.distraction = distraction;
            return icon;
        }

        protected override void Refresh() =>
            ShowWithCooldown(ReadyText, distraction.GetProblem() == null, distraction.RemainingCooldown, distraction.Cooldown);
    }
}
