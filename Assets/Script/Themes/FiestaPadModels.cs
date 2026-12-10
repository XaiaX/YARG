using System.Collections.Generic;
using UnityEngine;

namespace YARG.Themes
{
    internal static class FiestaPadModels
    {
        internal static void Apply(Dictionary<ThemeNoteType, GameObject> regular,
            Dictionary<ThemeNoteType, GameObject> starPower, VisualStyle style)
        {
            foreach (var type in new[] { ThemeNoteType.Normal, ThemeNoteType.Ghost, ThemeNoteType.Accent })
            {
                var model = Resources.Load<GameObject>("FiestaPads/" + style + " " + type);
                if (!model) throw new System.InvalidOperationException("Missing Fiesta pad for " + type);
                regular[type] = model;
                starPower.Remove(type);
            }
        }
    }
}
