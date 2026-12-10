using System.Collections.Generic;
using UnityEngine;

namespace YARG.Themes
{
    internal static class FiestaCymbalModels
    {
        private static readonly ThemeNoteType[] Ordinary =
        {
            ThemeNoteType.Cymbal, ThemeNoteType.CymbalGhost, ThemeNoteType.CymbalAccent
        };

        private static readonly ThemeNoteType[] Elite =
        {
            ThemeNoteType.ClosedHiHat, ThemeNoteType.ClosedHiHatGhost, ThemeNoteType.ClosedHiHatAccent,
            ThemeNoteType.OpenHiHat, ThemeNoteType.OpenHiHatGhost, ThemeNoteType.OpenHiHatAccent,
            ThemeNoteType.CymbalFlam, ThemeNoteType.CymbalFlamGhost, ThemeNoteType.CymbalFlamAccent,
            ThemeNoteType.ClosedHiHatFlam, ThemeNoteType.ClosedHiHatFlamGhost, ThemeNoteType.ClosedHiHatFlamAccent,
            ThemeNoteType.OpenHiHatFlam, ThemeNoteType.OpenHiHatFlamGhost, ThemeNoteType.OpenHiHatFlamAccent
        };

        internal static void Apply(Dictionary<ThemeNoteType, GameObject> regular,
            Dictionary<ThemeNoteType, GameObject> starPower, VisualStyle style)
        {
            foreach (var type in Ordinary) Replace(type);
            if (style == VisualStyle.EliteDrums)
                foreach (var type in Elite) Replace(type);

            void Replace(ThemeNoteType type)
            {
                var model = Resources.Load<GameObject>($"FiestaCymbals/{style} {type}");
                if (!model) throw new System.InvalidOperationException("Missing Fiesta cymbal for " + type);
                regular[type] = model;
                starPower.Remove(type);
            }
        }
    }
}
