using UnityEngine;
using YARG.Core;

namespace YARG.Themes
{
    internal static class EliteCenterBandModels
    {
        public static GameObject Get(ThemeNoteType noteType, EliteFlatFlamStyle style)
        {
            string width = style switch
            {
                EliteFlatFlamStyle.CenterBandWide => "Wide",
                EliteFlatFlamStyle.CenterBandRegular => "Regular",
                _ => null
            };
            string dynamic = noteType switch
            {
                ThemeNoteType.EliteFlatFlam => "Neutral",
                ThemeNoteType.EliteFlatFlamGhost => "Ghost",
                ThemeNoteType.EliteFlatFlamAccent => "Accent",
                _ => null
            };
            return width != null && dynamic != null
                ? Resources.Load<GameObject>($"EliteCenterBand/{width}{dynamic}")
                : null;
        }
    }
}
