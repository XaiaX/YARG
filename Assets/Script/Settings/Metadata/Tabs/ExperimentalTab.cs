// pattern: Imperative Shell
using YARG.Core;
using YARG.Core.Game;
using YARG.Menu.Settings;
using YARG.Settings.Preview;
using Tuning = YARG.Settings.SettingsManager.SettingContainer;

namespace YARG.Settings.Metadata
{
    internal sealed class ExperimentalTab : MetadataTab
    {
        private readonly TrackPreviewBuilder _drums = new()
        {
            StartingGameMode = GameMode.EliteDrums,
            EliteLayoutOverride = EliteDrumsLayoutPreset.Full,
            UseVolumeCymbals = true
        };

        private readonly TrackPreviewBuilder _fiesta = new()
        {
            StartingGameMode = GameMode.EliteDrums,
            EliteLayoutOverride = EliteDrumsLayoutPreset.Compact,
            ThemeOverride = YARG.Themes.ThemePreset.FourteenNightFiesta
        };
        private readonly TrackPreviewBuilder _eliteFinish = new()
        {
            StartingGameMode = GameMode.EliteDrums,
            EliteLayoutOverride = EliteDrumsLayoutPreset.Compact,
            ThemeOverride = YARG.Themes.ThemePreset.Elite,
            GlowPreview = EliteGlowPreview.DrumFinishes
        };
        private TrackPreviewBuilder _finishPreview;

        internal const string TAB_NAME = "EliteDrumExperiments";

        internal ExperimentalTab() : base(TAB_NAME, "Beaker", new CharacterPreviewBuilder()) { }

        protected override IPreviewBuilder PreviewBuilder =>
            _finishPreview ?? (_drums.GlowPreview == EliteGlowPreview.None ? base.PreviewBuilder : _drums);

        public override void OnTabExit()
        {
            _finishPreview = null;
            _drums.GlowPreview = EliteGlowPreview.None;
        }

        public override void OnSettingSelected(string unlocalizedName)
        {
            var sequence = unlocalizedName switch
            {
                nameof(Tuning.EliteOpenHatGhostGlow) or nameof(Tuning.EliteOpenHatNeutralGlow) or
                nameof(Tuning.EliteOpenHatAccentGlow) or nameof(Tuning.EliteOpenHatGlowMinimum) or
                nameof(Tuning.EliteOpenHatShadowMinimum) or nameof(Tuning.EliteOpenHatShadowPeak) or
                nameof(Tuning.ResetOpenHatGlow) => EliteGlowPreview.OpenHats,
                nameof(Tuning.EliteCymbalFlamGlowMinimum) or nameof(Tuning.EliteCymbalFlamGlowMaximum) => EliteGlowPreview.CymbalFlams,
                nameof(Tuning.ElitePedalBeamEffect) or nameof(Tuning.EliteSplashFlames) => EliteGlowPreview.Pedals,
                _ => EliteGlowPreview.None
            };
            var finish = unlocalizedName switch
            {
                nameof(Tuning.EliteDrumHeadFinish) or nameof(Tuning.EliteDrumShellFinish) or nameof(Tuning.EliteGemColorInCenter) or nameof(Tuning.EliteDrumColoredHeadFinish) => _eliteFinish,
                nameof(Tuning.FiestaGemSurface) => _fiesta,
                _ => null
            };
            if (_finishPreview == finish && _drums.GlowPreview == sequence) return;
            _finishPreview = finish;
            _drums.GlowPreview = sequence;
            SettingsMenu.Instance?.RefreshPreview();
        }
    }
}
