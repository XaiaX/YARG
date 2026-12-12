using System;
using System.Collections.Generic;
using UnityEngine;
using YARG.Core;

namespace YARG.Themes
{
    internal static class EliteThemeModels
    {
        internal static bool UsesFiestaFoot(ThemeNoteType type) =>
            type is ThemeNoteType.Kick or ThemeNoteType.DedicatedLaneKick or
                >= ThemeNoteType.HatStomp and <= ThemeNoteType.DedicatedLaneKickFlamAccent;

        internal static void FitCymbalWidths(GameObject instance)
        {
            foreach (var note in instance.GetComponentsInChildren<ThemeNote>(true))
            {
                if (note.NoteType is not (ThemeNoteType.Cymbal or ThemeNoteType.CymbalAccent or ThemeNoteType.CymbalGhost
                    or >= ThemeNoteType.OpenHiHat and <= ThemeNoteType.ClosedHiHatGhost
                    or >= ThemeNoteType.CymbalFlam and <= ThemeNoteType.ClosedHiHatFlamAccent)) continue;

                // Keep the layout-controlled note root and the animated top pivots intact.
                foreach (Transform child in note.transform)
                {
                    var scale = child.localScale;
                    scale.x *= .90f;
                    child.localScale = scale;
                    var position = child.localPosition;
                    position.x *= .90f;
                    child.localPosition = position;
                }
            }
        }

        internal static void Apply(VisualStyle style, EliteFlatFlamStyle flatStyle,
            Dictionary<ThemeNoteType, GameObject> regular, Dictionary<ThemeNoteType, GameObject> stars)
        {
            if (style is VisualStyle.FiveFretGuitar or VisualStyle.FiveLaneKeys)
            {
                FiestaStringModels.Apply(regular, stars);
                return;
            }

            FiestaKickModels.Apply(regular, stars, style, whiteAccentTop: true);
            Replace(ThemeNoteType.Normal, "SingleNeutral");
            Replace(ThemeNoteType.Ghost, "SingleGhost");
            Replace(ThemeNoteType.Accent, "SingleAccent");
            if (style != VisualStyle.EliteDrums) return;
            string flat = flatStyle == EliteFlatFlamStyle.CenterBandRegular ? "CompactFlat" : "Flat";
            Replace(ThemeNoteType.EliteFlatFlam, flat + "Neutral");
            Replace(ThemeNoteType.EliteFlatFlamGhost, flat + "Ghost");
            Replace(ThemeNoteType.EliteFlatFlamAccent, flat + "Accent");
            Replace(ThemeNoteType.EliteVFlam, "NonflatNeutral");
            Replace(ThemeNoteType.EliteVFlamGhost, "NonflatGhost");
            Replace(ThemeNoteType.EliteVFlamAccent, "NonflatAccent");

            void Replace(ThemeNoteType type, string name)
            {
                regular[type] = Resources.Load<GameObject>("EliteCylinders/" + name)
                    ?? throw new InvalidOperationException("Missing Elite drum " + name);
                stars.Remove(type);
            }
        }
    }
}
