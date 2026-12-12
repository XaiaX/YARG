using System.Collections.Generic;
using UnityEngine;

namespace YARG.Themes
{
    internal static class FiestaKickModels
    {
        internal static void Apply(Dictionary<ThemeNoteType, GameObject> regular, Dictionary<ThemeNoteType, GameObject> stars, VisualStyle style, bool whiteAccentTop = false)
        {
            if (style == VisualStyle.EliteDrums)
            {
                Assign(ThemeNoteType.HatStomp, "FiestaPedals/HatStomp");
                Assign(ThemeNoteType.HatSplash, "FiestaPedals/HatSplash");
            }

            foreach (bool dedicated in new[] { false, true })
            foreach (bool flam in new[] { false, true })
            foreach (string dynamic in new[] { "Normal", "Ghost", "Accent" })
            {
                var type = EliteKickAppearance.Select(dynamic == "Accent", dynamic == "Ghost", flam, dedicated);
                string folder = whiteAccentTop && dynamic == "Accent" ? "EliteAccentKicks/" : "FiestaKicks/";
                Assign(type, folder + (dedicated ? "Lane" : "Highway") + (flam ? "Flam" : "") + dynamic);
            }

            void Assign(ThemeNoteType type, string path)
            {
                if (!regular.ContainsKey(type)) return;
                regular[type] = Resources.Load<GameObject>(path)
                    ?? throw new System.InvalidOperationException("Missing Fiesta foot model at " + path);
                stars.Remove(type);
            }
        }
    }
}
