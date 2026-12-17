using System.Collections.Generic;
using YARG.Core;
using YARG.Core.Game;
using static YARG.Themes.ThemeManager;

namespace YARG.Themes
{
    // pattern: Functional Core
    public partial class ThemePreset
    {
        public static ThemePreset Default = new("Rectangular", true)
        {
            AssetBundleThemePath = "Themes/Rectangular",
            SupportedStyles =
            {
                VisualStyle.FiveFretGuitar,
                VisualStyle.SixFretGuitar,
                VisualStyle.FourLaneDrums,
                VisualStyle.FiveLaneDrums,
                VisualStyle.FiveLaneKeys,
                VisualStyle.ProKeys,
                VisualStyle.EliteDrums
            },
            PreferredColorProfile = ColorProfile.Default.Id,
            PreferredCameraPreset = CameraPreset.Default.Id
        };

        // Share the authored silhouettes and material bindings. Each preset receives its own
        // template cache, so Fiesta can dress its instances independently of Rectangular.
        public static readonly ThemePreset FourteenNightFiesta = new("Fourteen Night Fiesta", true)
        {
            Name = ColorProfile.Fiesta.Name,
            AssetBundleThemePath = Default.AssetBundleThemePath,
            PreferredColorProfile = ColorProfile.Fiesta.Id,
            ForceVolumeCymbals = true,
            ForceRoundedHiHatRings = true,
            SupportedStyles =
            {
                VisualStyle.FiveFretGuitar,
                VisualStyle.FiveLaneKeys,
                VisualStyle.FourLaneDrums,
                VisualStyle.FiveLaneDrums,
                VisualStyle.EliteDrums
            }
        };

        public static readonly ThemePreset Elite = new("Elite", true)
        {
            AssetBundleThemePath = Default.AssetBundleThemePath,
            PreferredColorProfile = ColorProfile.Elite.Id,
            ForceVolumeCymbals = true,
            ForceRoundedHiHatRings = true,
            SupportedStyles =
            {
                VisualStyle.FiveFretGuitar, VisualStyle.FiveLaneKeys,
                VisualStyle.FourLaneDrums, VisualStyle.FiveLaneDrums, VisualStyle.EliteDrums
            }
        };

        public static readonly List<ThemePreset> Defaults = new()
        {
            Default,
            FourteenNightFiesta,
            Elite,
            new ThemePreset("Circular (Beta)", true)
            {
                AssetBundleThemePath = "Themes/Circular",
                SupportedStyles =
                {
                    VisualStyle.FiveFretGuitar,
                    VisualStyle.SixFretGuitar,
                    VisualStyle.FiveLaneKeys
                },
                PreferredColorProfile = ColorProfile.CircularDefault.Id,
                PreferredCameraPreset = CameraPreset.CircularDefault.Id,
            },
            new ThemePreset("YARG on Fire", true)
            {
                AssetBundleThemePath = "Themes/AprilFools",
                SupportedStyles =
                {
                    VisualStyle.FiveFretGuitar,
                    VisualStyle.SixFretGuitar,
                    VisualStyle.FourLaneDrums,
                    VisualStyle.FiveLaneDrums,
                    VisualStyle.FiveLaneKeys
                },
                PreferredColorProfile = ColorProfile.AprilFoolsDefault.Id,
                PreferredCameraPreset = CameraPreset.CircularDefault.Id,
            }
        };
    }
}