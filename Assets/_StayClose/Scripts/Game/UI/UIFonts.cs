using TMPro;
using UnityEngine;

namespace StayClose.Game.UI
{
    // Use Itim for headings and controls, and Mali for the rest of the text.
    internal static class UIFonts
    {
        private static Font heading;
        private static Font light;
        private static Font regular;
        private static Font medium;
        private static Font semibold;
        private static Font bold;
        private static Font italic;
        private static TMP_FontAsset prompt;

        internal static Font Heading => heading != null ? heading : heading = Resources.Load<Font>("Fonts/Itim-Regular");
        internal static Font Light => light != null ? light : light = Resources.Load<Font>("Fonts/Mali-Light");
        internal static Font Regular => regular != null ? regular : regular = Resources.Load<Font>("Fonts/Mali-Regular");
        internal static Font Medium => medium != null ? medium : medium = Resources.Load<Font>("Fonts/Mali-Medium");
        internal static Font Semibold => semibold != null ? semibold : semibold = Resources.Load<Font>("Fonts/Mali-SemiBold");
        internal static Font Bold => bold != null ? bold : bold = Resources.Load<Font>("Fonts/Mali-Bold");
        internal static Font Italic => italic != null ? italic : italic = Resources.Load<Font>("Fonts/Mali-Italic");

        internal static void ApplyPromptFont(TMP_Text label)
        {
            if (prompt == null && Semibold != null)
                prompt = TMP_FontAsset.CreateFontAsset(Semibold);
            if (prompt == null)
                return;

            label.font = prompt;
        }
    }
}
