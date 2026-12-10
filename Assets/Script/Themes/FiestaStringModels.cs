using System;
using System.Collections.Generic;
using UnityEngine;

namespace YARG.Themes
{
    internal static class FiestaStringModels
    {
        private static readonly ThemeNoteType[] TYPES = {
            ThemeNoteType.Normal, ThemeNoteType.HOPO, ThemeNoteType.Tap, ThemeNoteType.Open, ThemeNoteType.OpenHOPO
        };

        internal static void Apply(Dictionary<ThemeNoteType, GameObject> regular, Dictionary<ThemeNoteType, GameObject> stars)
        {
            foreach (var type in TYPES)
            {
                if (!regular.ContainsKey(type)) continue;
                regular[type] = Resources.Load<GameObject>("FiestaStrings/" + type)
                    ?? throw new InvalidOperationException("Missing Fiesta note for " + type);
                stars.Remove(type);
            }
        }
    }
}
