using YARG.Settings;

namespace YARG.Gameplay.Visuals
{
    internal static class EliteHighwayStudy
    {
        private static EliteFretStudyCase Selected => SettingsManager.Settings?.EliteFretStudy.Value ?? EliteFretStudyCase.Profile;
        internal static bool Anchored => Selected is EliteFretStudyCase.WideFlams or EliteFretStudyCase.CompactFlams or EliteFretStudyCase.CollisionsOnly;
        internal static bool OnlyCollisions => Selected == EliteFretStudyCase.CollisionsOnly;
        internal static bool StaggeredRows => Selected == EliteFretStudyCase.StaggeredRows;
        internal static bool ThinBands => Selected is EliteFretStudyCase.FixedThinBands or EliteFretStudyCase.CollisionAwareThinBands;
        internal static bool MoveThinBands => Selected == EliteFretStudyCase.CollisionAwareThinBands;
        internal static bool StandardFlams => ThinBands || Selected is EliteFretStudyCase.CompactFlams or EliteFretStudyCase.CollisionsOnly or EliteFretStudyCase.StaggeredRows;
    }
}
