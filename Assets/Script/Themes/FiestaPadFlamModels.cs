using System.Collections.Generic;
using UnityEngine;
using YARG.Core;

namespace YARG.Themes
{
    internal static class FiestaPadFlamModels
    {
        internal static void Apply(EliteFlatFlamStyle style, Dictionary<ThemeNoteType, GameObject> regular,
            Dictionary<ThemeNoteType, GameObject> starPower)
        {
            var flatWidth = style == EliteFlatFlamStyle.CenterBandRegular ? "Regular" : "Wide";
            Assign(ThemeNoteType.EliteFlatFlam, flatWidth + "FlatNeutral");
            Assign(ThemeNoteType.EliteFlatFlamGhost, flatWidth + "FlatGhost");
            Assign(ThemeNoteType.EliteFlatFlamAccent, flatWidth + "FlatAccent");
            Assign(ThemeNoteType.EliteVFlam, "WideVNeutral");
            Assign(ThemeNoteType.EliteVFlamGhost, "WideVGhost");
            Assign(ThemeNoteType.EliteVFlamAccent, "WideVAccent");

            void Assign(ThemeNoteType type, string name)
            {
                regular[type] = Resources.Load<GameObject>("FiestaPadFlams/" + name)
                    ?? throw new System.InvalidOperationException("Missing Fiesta pad flam " + name);
                starPower.Remove(type);
            }
        }
    }
}
