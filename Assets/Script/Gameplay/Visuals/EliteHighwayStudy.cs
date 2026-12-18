using System.Collections.Generic;
using YARG.Core.Game;
using YARG.Settings;

namespace YARG.Gameplay.Visuals
{
    internal static class EliteHighwayStudy
    {
        internal static EliteStaggeredRows CreateRows(YargProfile profile,
            IReadOnlyDictionary<int, HighwayOrderingInfo> ordering, float width, bool lefty, bool barKicks)
        {
            if (profile.EliteRows is EliteRowArrangement.ThinBands or EliteRowArrangement.Triangles)
                return new EliteStaggeredRows(ordering, width, lefty, true, !barKicks,
                    profile.FullRowHiHat, profile.CymbalsLeftOfDrums,
                    profile.EliteRows == EliteRowArrangement.Triangles, profile.ReduceTriangleGems, profile.MoveThinBands);
            return null;
        }

        // Recipes are applied by the editor once. Gameplay reads the resulting profile fields.
        internal static void ApplyRecipe(YargProfile profile, EliteFretStudyCase recipe)
        {
            if (recipe == EliteFretStudyCase.Profile) return;
            if (recipe == EliteFretStudyCase.FixedWidths)
            {
                profile.DynamicFretWidths = false;
                profile.FretActivityMode = EliteFretActivityMode.Off;
                profile.MoveThinBands = false;
                return;
            }
            profile.EliteRows = recipe switch
            {
                EliteFretStudyCase.StaggeredRows or EliteFretStudyCase.FixedThinBands or EliteFretStudyCase.CollisionAwareThinBands => EliteRowArrangement.ThinBands,
                _ => EliteRowArrangement.Single
            };
            profile.AnchorFrets = profile.EliteRows == EliteRowArrangement.Single;
            profile.CompactFlamGems = recipe != EliteFretStudyCase.WideFlams;
            profile.MoveThinBands = recipe == EliteFretStudyCase.CollisionAwareThinBands;
            if (!profile.AnchorFrets) return;
            profile.MaxDynamicFretScale = 1.25f;
            profile.InactiveFretWeight = .05f;
            profile.ExpandFretsForFlams = recipe == EliteFretStudyCase.WideFlams;
            profile.RapidAlternationThreshold = recipe == EliteFretStudyCase.CollisionsOnly
                ? EliteRapidAlternation.None : EliteRapidAlternation.Auto;
        }
    }
}
