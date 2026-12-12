// pattern: Mixed (needs refactoring)
using System;
using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using YARG.Core;
using YARG.Core.Audio;
using YARG.Core.Engine;
using YARG.Core.Diagnostics;
using YARG.Core.Game;
using YARG.Core.Logging;
using YARG.Core.Song;
using YARG.Gameplay.HUD;
using YARG.Helpers;
using YARG.Integration;
using YARG.Integration.Maestro;
using YARG.Integration.RB3E;
using YARG.Integration.Sacn;
using YARG.Integration.StageKit;
using YARG.Input.Bindings;
using YARG.Menu.Filters;
using YARG.Menu.History;
using YARG.Menu.MusicLibrary;
using YARG.Menu.Persistent;
using YARG.Menu.Settings;
using YARG.Player;
using YARG.Scores;
using YARG.Settings.Metadata;
using YARG.Settings.Types;
using YARG.Song;
using YARG.Song.Exporters;
using YARG.Venue;
using CharacterType = YARG.Venue.Characters.VenueCharacter.CharacterType;
using Object = UnityEngine.Object;

namespace YARG.Settings
{
    public enum EliteHeadFinish { InnerPulse, Glass, Matte, MattePulse, Flat }

    public enum EliteColoredHeadFinish { Rectangular, Flat, Glass, InnerPulse }

    public enum EliteShellFinish
    {
        Glass, InnerPulse, Flat, Matte, MattePulse, Candy, FiestaBell, Rectangular, SixFret,
        Circular, CircularTap, Cymbal, KickBeam, PedalBeam, WellGlass, OpenGlow, HopoGlow, Wildcard
    }

    public enum FiestaSurfaceFinish
    {
        Original, Glassy, InnerPulse
    }

    public enum PedalBeamEffect
    {
        Original = 0,
        GemFlow = 1,
        SustainShimmer = 2,
    }

    public enum EliteFretStudyCase
    {
        Profile, WideFlams, CompactFlams, CollisionsOnly, StaggeredRows, FixedThinBands, CollisionAwareThinBands, FixedWidths
    }

    public enum DoubleKickWarningStyle
    {
        Off = 0,
        EdgeRails = 1,
        BeaterFlames = 2,
        EmberTrails = 3,
        EmberTrailsAndFlames = 4
    }

    public enum FretBoundaryDotSubdivision
    {
        Eighth = 8,
        Sixteenth = 16,
        ThirtySecond = 32,
        SixtyFourth = 64,
        HundredTwentyEighth = 128
    }

    public enum SongLengthLabelMode
    {
        RangeLabels,
        LegacyLabels,
    }

    public enum ShowMeanSongOffsetCalibrationMode
    {
        Off,
        OnlyOnePlayer,
        Always,
    }

    public enum QualityMode
    {
        NativeAA = 0,
        UltraQuality = 1,
        Quality = 2,
        Balanced = 3,
        Performance = 4,
        UltraPerformance = 5,
    }

    public enum MaximumRating
    {
        Family_Friendly,
        Supervision_Recommended,
        Mature,
        Unspecified,
        No_Rating,
        Sensitive_Content,
        Any
    }

    public enum CustomCharacterSource
    {
        // None means "the user did not specify a custom character"
        None,
        File,
        Addressable
    }

    public enum ReverbMode
    {
        Performance = 0,
        Quality = 1
    }

    public struct CustomCharacterInfo : IEquatable<CustomCharacterInfo>
    {
        public CustomCharacterSource          Source;
        public string                         Identifier;

        public bool Equals(CustomCharacterInfo other)
        {
            return Source == other.Source && Identifier == other.Identifier;
        }

#nullable enable
        public override bool Equals(object? obj)
#nullable disable
        {
            return obj is CustomCharacterInfo other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(Source, Identifier);
        }

        public static bool operator == (CustomCharacterInfo left, CustomCharacterInfo right)
        {
            return left.Equals(right);
        }

        public static bool operator != (CustomCharacterInfo left, CustomCharacterInfo right)
        {
            return !left.Equals(right);
        }
    }

    public static partial class SettingsManager
    {
        internal const FretBoundaryDotSubdivision DEFAULT_FRET_BOUNDARY_DOT_SPACING =
            FretBoundaryDotSubdivision.ThirtySecond;

        public class SettingContainer
        {
            /// <summary>
            /// Have the settings been initialized?
            /// </summary>
            public static bool IsInitialized = false;

            #region Hidden Settings

            public List<string> SongFolders = new();
            public string SongUpdatesDtaPath = string.Empty;
            public string SongUpgradesDtaPath = string.Empty;
            public bool ExplicitSongSourcesConfigured = true;
            public bool ShowExplicitSongSourcesWarning;

            public bool ShowAntiPiracyDialog = true;
            public bool ShowEngineInconsistencyDialog = true;
            public bool ShowExperimentalWarningDialog = true;

            [JsonProperty("LastWindowsAudioDevice")]
            public string LastSharedAudioDevice = "Default";
            public string LastAsioDevice = string.Empty;
            public string LastWasapiDevice = string.Empty;

            public SortAttribute LibrarySort = SortAttribute.Name;
            public SortAttribute PreviousLibrarySort = SortAttribute.Name;

            public Dictionary<string, HUDPositionProfile> HUDPositionProfiles = new();

            private static MetronomeSample? _previousMetronomeSound;

            public bool ShowCustomCharacterInstructions = true;

            // This is user-controllable, but hidden because it is not exposed in the settings menu.
            // it is a dictionary because in the future we will allow multiple band members to be customized
            // and we want to enforce the constraint that kind be unique
            public Dictionary<CharacterType,CustomCharacterInfo> CustomCharacters = new();
            public List<CustomCharacterInfo> HiddenCharacters = new();

            #endregion

            #region General

            public static float GetUpscaleRatioFromQualityMode(QualityMode qualityMode)
            {
                return qualityMode switch
                {
                    QualityMode.NativeAA         => 1.0f,
                    QualityMode.UltraQuality     => 1.2f,
                    QualityMode.Quality          => 1.5f,
                    QualityMode.Balanced         => 1.7f,
                    QualityMode.Performance      => 2.0f,
                    QualityMode.UltraPerformance => 3.0f,
                    _                            => 1.0f
                };
            }

            public void OpenCalibrator()
            {
                SettingsMenu.OpenOnNextMenuLoad();
                SettingsMenu.Instance.PrepareForSceneTransition();
                GlobalVariables.Instance.LoadScene(SceneIndex.Calibration);
            }

            public IntSetting AudioCalibration { get; } = new(0);
            public IntSetting VideoCalibration { get; } = new(0);
            public ToggleSetting AutoCalibrateAudio { get; } = new(false);
            public ToggleSetting AutoCalibrateVideo { get; } = new(false);
            public ToggleSetting AutoCalibrateOffset { get; } = new(false);
            public DropdownSetting<ShowMeanSongOffsetCalibrationMode> ShowMeanSongOffsetCalibration { get; } = new(ShowMeanSongOffsetCalibrationMode.OnlyOnePlayer)
            {
                ShowMeanSongOffsetCalibrationMode.Off,
                ShowMeanSongOffsetCalibrationMode.OnlyOnePlayer,
                ShowMeanSongOffsetCalibrationMode.Always
            };
            public ToggleSetting UseSongOffsetCalibration { get; } = new(true);

            public ToggleSetting AccountForHardwareLatency { get; } = new(true);

            public void OpenVenueFolder()
            {
                FileExplorerHelper.OpenFolder(VenueLoader.VenueFolder);
            }

            public DropdownSetting<NoFailMode> NoFail { get; } = new(NoFailMode.Off)
            {
                NoFailMode.Off,
                NoFailMode.On,
                NoFailMode.NoMeter
            };

            public ToggleSetting DisableDefaultBackground  { get; } = new(false);
            public ToggleSetting DisableGlobalBackgrounds  { get; } = new(false);
            public ToggleSetting DisablePerSongBackgrounds { get; } = new(false);
            public ToggleSetting WaitForSongVideo          { get; } = new(true);
            public ToggleSetting AllowRemoteContent        { get; } = new(true);


            public SliderSetting InputPollingFrequency { get; } = new(250f, 60f, 1000f,
                (value) => InputSystem.pollingFrequency = value
            );
            public ToggleSetting VoiceActivatedVocalStarPower { get; } = new(true);
            public ToggleSetting EnablePracticeSP { get; } = new(false);
            public SliderSetting PracticeRestartDelay { get; } = new(2f, 0.5f, 5f);

            public ToggleSetting ShowBattery { get; } = new(false, ShowBatteryCallback);
            public ToggleSetting ShowTime { get; } = new(false, ShowTimeCallback);
            public ToggleSetting MemoryStats { get; } = new(false, MemoryStatsCallback);
            public ToggleSetting ShowActivePlayers { get; } = new(false, ShowActivePlayersCallback);
            public ToggleSetting ShowActiveBots { get; } = new(false, ShowActiveBotsCallback);

            public ToggleSetting ReconnectProfiles  { get; } = new(true);
            public ToggleSetting AutoCreateProfiles { get; } = new(true);

            public ToggleSetting ReduceNoteSpeedByDifficulty { get; } = new(true);

            public ToggleSetting LearningGuides { get; } = new(false);

            public SliderSetting ShowCursorTimer      { get; } = new(2f, 0f, 5f);

            public ToggleSetting PauseOnDeviceDisconnect { get; } = new(true);
            public ToggleSetting PauseOnFocusLoss { get; } = new(true);
            public ToggleSetting MuteOnFocusLoss { get; } = new(false);

            public ToggleSetting WrapAroundNavigation { get; } = new(true);

            public DropdownSetting<DiscordRichPresenceMode> DiscordRichPresence { get; }
                = new(DiscordRichPresenceMode.Show, DiscordRichPresenceCallback)
                {
                    DiscordRichPresenceMode.Show,
                    DiscordRichPresenceMode.Limited,
                    DiscordRichPresenceMode.Hide
                };

            public ToggleSetting AmIAwesome { get; } = new(false);

            #endregion

            #region Songs

            private static void RefreshSongs()
            {
                // During JSON deserialization callbacks run before SettingsManager.Settings is assigned.
                // LoadSettings invokes them again once the container has been initialized.
                if (!IsInitialized)
                {
                    return;
                }

                SongContainer.RequestContainerRefresh();
                MusicLibraryMenu.SetReload(MusicLibraryReloadState.Full);
                HistoryMenu.ForceUpdate = true;
            }

            public DropdownSetting<SongRating> MaxSongRating { get; }
                = new(SongRating.None, _ => RefreshSongs())
            {
                SongRating.Family_Friendly,
                SongRating.Supervision_Recommended,
                SongRating.Mature,
                SongRating.Sensitive_Content,
                SongRating.None,
            };

            // If MaxSongRating is set to anything other than Family_Friendly,
            // this setting could change the available songs, so we need to refresh the song list
            public ToggleSetting CensorMatureContent { get; } = new(false, _ => RefreshSongs());

            public ToggleSetting AllowDuplicateSongs { get; } = new(true, _ => MusicLibraryMenu.SetReload(MusicLibraryReloadState.Partial));
            public ToggleSetting UseFullDirectoryForPlaylists { get; } = new(false);

            public ToggleSetting ShowFavoriteButton { get; } = new(true);
            public ToggleSetting ShowRecommendedSongs { get; } = new(true, ShowRecommendedSongsCallback);
            public ToggleSetting OnlyShowPlayableSongs { get; } = new(false, RefreshLibraryFilterCallback);

            public DropdownSetting<SongLengthLabelMode> SongLengthLabels { get; }
                = new(SongLengthLabelMode.RangeLabels, _ => RefreshSongs())
                {
                    SongLengthLabelMode.RangeLabels,
                    SongLengthLabelMode.LegacyLabels,
                };

            public ToggleSetting EnablePlayAShow { get; } = new(true);
            public SliderSetting PlayAShowTimeout { get; } = new (10.0f, 1.0f, 30.0f);
            public ToggleSetting RequireAllDifficulties { get; } = new(true);

            public DropdownSetting<DifficultyRingMode> DifficultyRings { get; }
                = new(DifficultyRingMode.Classic)
                {
                    DifficultyRingMode.Classic,
                    DifficultyRingMode.Expanded,
                };

            public DropdownSetting<GenrelizerMode> Genrelizer { get; } =
                new(GenrelizerMode.Genrelize)
                {
                    GenrelizerMode.Genrelize,
                    GenrelizerMode.Overgenrelize,
                    GenrelizerMode.Off,
                };

            public DropdownSetting<HighScoreInfoMode> HighScoreInfo { get; }
                = new(HighScoreInfoMode.Stars)
                {
                    HighScoreInfoMode.Stars,
                    HighScoreInfoMode.Score,
                    HighScoreInfoMode.Off
                };

            public DropdownSetting<HighScoreHistoryMode> HighScoreHistory { get; }
                = new(HighScoreHistoryMode.HighestPercentageDifficulty, _ =>
                {
                    ScoreContainer.InvalidateScoreCache();
                    SongContainer.InvalidateStarsCache();
                    MusicLibraryMenu.SetReload(MusicLibraryReloadState.Partial);
                })
                {
                    HighScoreHistoryMode.HighestPercentageOverall,
                    HighScoreHistoryMode.HighestPercentageDifficulty,
                    HighScoreHistoryMode.HighestPercentageCurrentDifficulty,
                    HighScoreHistoryMode.HighestScoreOverall,
                    HighScoreHistoryMode.HighestScoreDifficulty,
                    HighScoreHistoryMode.HighestScoreCurrentDifficulty,
                };

            public ToggleSetting ShowPercentDecimals { get; } = new(false);

            #endregion

            #region Sound

            public ToggleSetting EnableNormalization { get; } = new(true);
            public VolumeSetting MasterMusicVolume   { get; } = new(0.75f, v => GlobalAudioHandler.SetMasterVolume(v));

            private static void ApplyStemVolumeSetting(SongStem stem, float volume)
            {
                var gameManager = UnityEngine.Object.FindAnyObjectByType<YARG.Gameplay.GameManager>();
                if (gameManager != null)
                    gameManager.ApplyStemVolumeSetting(stem, volume);
                else
                    GlobalAudioHandler.SetVolumeSetting(stem, volume);
            }

            public VolumeSetting GuitarVolume { get; } =
                new(1f, v => ApplyStemVolumeSetting(SongStem.Guitar, v));

            public VolumeSetting RhythmVolume { get; } =
                new(1f, v => ApplyStemVolumeSetting(SongStem.Rhythm, v));

            public VolumeSetting BassVolume { get; } =
                new(1f, v => ApplyStemVolumeSetting(SongStem.Bass, v));

            public VolumeSetting KeysVolume { get; } =
                new(1f, v => ApplyStemVolumeSetting(SongStem.Keys, v));

            public VolumeSetting DrumsVolume { get; } =
                new(1f, v =>
                {
                    ApplyStemVolumeSetting(SongStem.Drums1, v);
                    ApplyStemVolumeSetting(SongStem.Drums2, v);
                    ApplyStemVolumeSetting(SongStem.Drums3, v);
                    ApplyStemVolumeSetting(SongStem.Drums4, v);
                });

            public VolumeSetting VocalsVolume { get; } =
                new(1f, v => ApplyStemVolumeSetting(SongStem.Vocals, v));

            public VolumeSetting SongVolume { get; } =
                new(1f, v => ApplyStemVolumeSetting(SongStem.Song, v));

            public VolumeSetting CrowdVolume { get; } =
                new(1f, v => ApplyStemVolumeSetting(SongStem.Crowd, v));

            public VolumeSetting SfxVolume { get; } =
                new(0.8f, v => GlobalAudioHandler.SetVolumeSetting(SongStem.Sfx, v));

            public VolumeSetting VenueSfxVolume { get; } =
                new(0.8f, v => GlobalAudioHandler.SetVolumeSetting(SongStem.VenueSample, v));

            public VolumeSetting DrumSfxVolume { get; } =
                new(0.8f, v => GlobalAudioHandler.SetVolumeSetting(SongStem.DrumSfx, v));

            public VolumeSetting MetronomeVolume { get; } =
                new(0.5f, v => GlobalAudioHandler.SetVolumeSetting(SongStem.Metronome, v));

            /// <summary>
            /// Floor volume for mute-on-miss. 0 = full mute (default),
            /// 1 = no muting at all. When players miss notes, the stem
            /// volume lerps between this floor and full volume based on
            /// how many players are still audible.
            /// </summary>
            public VolumeSetting MuteOnMissVolume { get; } = new(0f);

            public VolumeSetting PreviewVolume { get; } = new(0.25f);
            public VolumeSetting MusicPlayerVolume { get; } = new(0.15f, MusicPlayerVolumeCallback);
            public VolumeSetting VocalMonitoring { get; } =
                new(0.7f, 1f, VocalMonitoringCallback);

            public VolumeSetting VocalReverb { get; } =
                new(0.25f, 1f, VocalReverbCallback);

            private bool _automaticPlaybackBufferWasEnabled = true;

            public ToggleSetting AutomaticPlaybackBuffer { get; }

            public IntSetting PlaybackBufferLength { get; }
                = new(75, 0, GlobalAudioHandler.MaximumBufferLength,
                    GlobalAudioHandler.SetBufferLength);

            public SettingContainer()
            {
                AutomaticPlaybackBuffer = new(true, AutomaticPlaybackBufferChanged);
                EliteDoubleKickWarningThroughMeasures.EditableWhen = () => EliteKickEdges.Value != EliteKickEdgeCue.Off ||
                    EliteKickBeaters.Value != EliteKickBeaterCue.Off;
                ShowEliteKickSparks.EditableWhen = () => EliteKickEdges.Value == EliteKickEdgeCue.Embers;
                StaggerEliteKickSparkAnimation.EditableWhen = () => ShowEliteKickSparks.Value && ShowEliteKickSparks.EditableWhen();
                PlaybackBufferLength.EditableWhen = () => !AutomaticPlaybackBuffer.Value;
                FpsCap.EditableWhen = () => !VSync.Value;
                FullResolutionTextures.EditableWhen = AnisotropicFiltering.EditableWhen =
                    DetailedModels.EditableWhen = FullSkinningQuality.EditableWhen =
                    AmbientOcclusion.EditableWhen = HighQualityShadows.EditableWhen =
                    SoftShadows.EditableWhen = AdditionalLightShadows.EditableWhen =
                    HighQualityLighting.EditableWhen = EnhancedReflections.EditableWhen =
                    HighwayAntiAliasing.EditableWhen = VenueAntiAliasing.EditableWhen = () => !LowQuality.Value;
                HighwayAntiAliasingQuality.EditableWhen = () => !LowQuality.Value &&
                    HighwayAntiAliasing.Value == VenueAntiAliasingMethod.SMAA;
                VenueAntiAliasingQuality.EditableWhen = () => !LowQuality.Value && VenuePostProcessing.Value &&
                    VenueAntiAliasing.Value == VenueAntiAliasingMethod.SMAA;
                VenueTemporalAntiAliasingQuality.EditableWhen = () => !LowQuality.Value && VenuePostProcessing.Value &&
                    VenueAntiAliasing.Value == VenueAntiAliasingMethod.TAA;
            }

            public SliderSetting MicrophoneSensitivity { get; } = new(2f, -50f, 50f);

            public DropdownSetting<AudioFxMode> MuteOnMiss { get; } = new(AudioFxMode.MultitrackOnly)
            {
                AudioFxMode.Off,
                AudioFxMode.MultitrackOnly,
                AudioFxMode.On
            };

            public DropdownSetting<AudioFxMode> UseStarpowerFx { get; } = new(AudioFxMode.On)
            {
                AudioFxMode.Off,
                AudioFxMode.MultitrackOnly,
                AudioFxMode.On
            };

            public ToggleSetting UseCrowdCheering { get; } = new(true);

            public ToggleSetting UseCrowdIdle { get; } = new(true);

            public ToggleSetting UseStarPowerClaps { get; } = new(true);

            public ToggleSetting UsePerformanceClaps { get; } = new(true);

            public ToggleSetting UseVenueSfx { get; } = new(true);

            public ToggleSetting OverstrumAndOverhitSoundEffects { get; } = new(true);

            public ToggleSetting AlwaysOnDrumSFX { get; } = new(false);

            public ToggleSetting UseWhammyFx { get; } = new(true, v => GlobalAudioHandler.UseWhammyFx = v);

            public SliderSetting WhammyPitchShiftAmount { get; } = new(1, 1, 5, v => GlobalAudioHandler.WhammyPitchShiftAmount = v);

            public ToggleSetting UseChipmunkSpeed { get; } = new(false, UseChipmunkSpeedChange);

            public ToggleSetting ApplyVolumesInMusicLibrary { get; } = new(true);

            public ToggleSetting ApplyVolumesInMusicPlayer { get; } = new(false, ApplyVolumesInMusicPlayerChange);

            public ToggleSetting EnableVoxSamples { get; } = new(true);

            public DropdownSetting<MetronomeSample> MetronomeSound { get; }
                = new(MetronomeSample.None, MetronomePreviewCallback)
                {
                    MetronomeSample.None,
                    MetronomeSample.Castanet,
                    MetronomeSample.Clap,
                    MetronomeSample.Party,
                    MetronomeSample.Quartz,
                    MetronomeSample.Sine,
                    MetronomeSample.Square,
                    MetronomeSample.Trashcan
                };

            #endregion

            #region Graphics

            public ToggleSetting VSync            { get; } = new(true, VSyncCallback);
            public IntSetting    FpsCap           { get; } = new(60, 0, onChange: FpsCapCallback);
            public IntSetting    VenueFpsCap      { get; } = new(60, 0);
            public IntSetting    BackgroundFpsCap { get; } = new(10, 0, onChange: FpsCapCallback);

            public DropdownSetting<FullScreenMode> FullscreenMode { get; }
                = new(FullScreenMode.FullScreenWindow, FullscreenModeCallback)
                {
#if UNITY_STANDALONE_WIN
                    FullScreenMode.ExclusiveFullScreen,
#elif UNITY_STANDALONE_OSX
                FullScreenMode.MaximizedWindow,
#endif
                    FullScreenMode.FullScreenWindow,
                    FullScreenMode.Windowed,
                };

            public DropdownSetting<QualityMode> VenueRenderingQuality { get; }
                 = new(QualityMode.NativeAA, VenueQualityModeCallback)
                 {
                     QualityMode.NativeAA,
                     QualityMode.UltraQuality,
                     QualityMode.Quality,
                     QualityMode.Balanced,
                     QualityMode.Performance,
                     QualityMode.UltraPerformance
                 };

            public AntialiasingSetting HighwayAntiAliasing { get; }
                = new(YARG.VenueAntiAliasingMethod.SMAA, false, VenueAACallback);

            public DropdownSetting<AntialiasingQuality> HighwayAntiAliasingQuality { get; }
                = new(AntialiasingQuality.Low, _ => GraphicsQualityCallback(false))
                { AntialiasingQuality.Low, AntialiasingQuality.Medium, AntialiasingQuality.High };

            public AntialiasingSetting VenueAntiAliasing { get; }
                = new(YARG.VenueAntiAliasingMethod.None, true, VenueAACallback);

            public DropdownSetting<AntialiasingQuality> VenueAntiAliasingQuality { get; }
                = new(AntialiasingQuality.High, _ => GraphicsQualityCallback(false))
                { AntialiasingQuality.Low, AntialiasingQuality.Medium, AntialiasingQuality.High };

            public DropdownSetting<TemporalAAQuality> VenueTemporalAntiAliasingQuality { get; }
                = new(TemporalAAQuality.High, _ => GraphicsQualityCallback(false))
                {
                    TemporalAAQuality.VeryLow, TemporalAAQuality.Low, TemporalAAQuality.Medium,
                    TemporalAAQuality.High, TemporalAAQuality.VeryHigh
                };

            public ToggleSetting VenuePostProcessing { get; } = new(true, GraphicsQualityCallback);
            public ToggleSetting ReduceFlashingLights { get; } = new(false);
            public ResolutionSetting Resolution { get; } = new(ResolutionCallback);
            public ToggleSetting FpsStats { get; } = new(false, FpsCounterCallback);

            public ToggleSetting LowQuality { get; } = new(false, GraphicsQualityCallback);
            public ToggleSetting FullResolutionTextures { get; } = new(true, GraphicsQualityCallback);
            public ToggleSetting AnisotropicFiltering { get; } = new(true, GraphicsQualityCallback);
            public ToggleSetting DetailedModels { get; } = new(true, GraphicsQualityCallback);
            public ToggleSetting FullSkinningQuality { get; } = new(true, GraphicsQualityCallback);
            public ToggleSetting AmbientOcclusion { get; } = new(true, GraphicsQualityCallback);
            public ToggleSetting HighQualityShadows { get; } = new(true, GraphicsQualityCallback);
            public ToggleSetting SoftShadows { get; } = new(true, GraphicsQualityCallback);
            public ToggleSetting AdditionalLightShadows { get; } = new(true, GraphicsQualityCallback);
            public ToggleSetting HighQualityLighting { get; } = new(true, GraphicsQualityCallback);
            public ToggleSetting EnhancedReflections { get; } = new(true, GraphicsQualityCallback);
            public ToggleSetting DisableBloom { get; } = new(false, DisableBloomCallback);
            public ToggleSetting DisableFilmGrain { get; } = new(false, DisableFilmGrainCallback);

            public DropdownSetting<StarPowerHighwayFxMode> StarPowerHighwayFx { get; }
                = new(StarPowerHighwayFxMode.On)
                {
                    StarPowerHighwayFxMode.On,
                    StarPowerHighwayFxMode.Reduced,
                    StarPowerHighwayFxMode.Off
                };

            public SliderSetting SongBackgroundOpacity { get; } = new(1f, 0f, 1f);
            public ToggleSetting StaticVocalsMode { get; } = new(false);
            public ToggleSetting DisablePartyVocalsCountIns { get; } = new(false);
            public ToggleSetting UseThreeLaneLyricsInHarmony { get; } = new(true);
            public ToggleSetting EnableTrackEffects { get; } = new(true);
            public ToggleSetting EnableHighwayAnimation { get; } = new(true);
            public SliderSetting KickBounceMultiplier { get; } = new(1f, 0f, 2f);
            public SliderSetting HighwayTiltMultiplier { get; } = new(0.5f, 0f, 0.85f);

            public ToggleSetting ShowHitWindow { get; } = new(false, ShowHitWindowCallback);
            public ToggleSetting DisableTextNotifications { get; } = new(false);

            public DropdownSetting<NoteStreakFrequencyMode> NoteStreakFrequency { get; }
                = new(NoteStreakFrequencyMode.Frequent)
                {
                    NoteStreakFrequencyMode.Frequent,
                    NoteStreakFrequencyMode.Sparse,
                    NoteStreakFrequencyMode.Disabled
                };

            public DropdownSetting<VocalStreakFrequencyMode> VocalStreakFrequency { get; }
                = new(VocalStreakFrequencyMode.Frequent)
                {
                    VocalStreakFrequencyMode.Frequent,
                    VocalStreakFrequencyMode.Sparse,
                    VocalStreakFrequencyMode.Disabled
                };

            public DropdownSetting<CountdownDisplayMode> CountdownDisplay { get; }
                = new(CountdownDisplayMode.Measures)
                {
                    CountdownDisplayMode.Measures,
                    CountdownDisplayMode.Seconds,
                    CountdownDisplayMode.Disabled
                };

            public DropdownSetting<UnisonDisplaySetting> UnisonDisplay { get; }
                = new(UnisonDisplaySetting.MultiplayerOnly)
                {
                    UnisonDisplaySetting.Always,
                    UnisonDisplaySetting.MultiplayerOnly,
                    UnisonDisplaySetting.Disabled
                };

            public ToggleSetting ShowPlayerNameWhenStartingSong { get; } = new(true);

            public DropdownSetting<LyricDisplayMode> LyricDisplay { get; }
                = new(LyricDisplayMode.Normal)
                {
                    LyricDisplayMode.Normal,
                    LyricDisplayMode.Transparent,
                    LyricDisplayMode.NoBackground,
                    LyricDisplayMode.Disabled
                };

            public ToggleSetting KeepLyricBar { get; } = new(false);

            public DropdownSetting<SongProgressMode> SongTimeOnScoreBox { get; }
                = new(SongProgressMode.CountUpAndTotal)
                {
                    SongProgressMode.None,
                    SongProgressMode.CountUpAndTotal,
                    SongProgressMode.CountDownAndTotal,
                    SongProgressMode.CountUpOnly,
                    SongProgressMode.CountDownOnly,
                    SongProgressMode.TotalOnly
                };

            public ToggleSetting GraphicalProgressOnScoreBox { get; } = new(true);

            public ColorSetting GraphicalSongProgressTint { get; }
                = new ColorSetting(Color.white, false);

            public ToggleSetting KeepSongInfoVisible { get; } = new(false);

            #endregion

            #region File Management

            public void ExportSongsJson()
            {
                SongExport.Export(SongExport.ExportFormat.Json);
            }

            public void ExportSongsText()
            {
                SongExport.Export(SongExport.ExportFormat.Text);
            }


            public void ExportSongsCsv()
            {
                SongExport.Export(SongExport.ExportFormat.Csv);
            }

            public void ExportSongsWeb()
            {
                SongExport.Export(SongExport.ExportFormat.WebBrowser);
            }

            public void CopyCurrentSongTextFilePath()
            {
                GUIUtility.systemCopyBuffer = CurrentSongController.TextFilePath;
            }

            public void CopyCurrentSongJsonFilePath()
            {
                GUIUtility.systemCopyBuffer = CurrentSongController.JsonFilePath;
            }

            public void OpenPersistentDataPath()
            {
                FileExplorerHelper.OpenFolder(PathHelper.PersistentDataPath);
            }

            public void OpenExecutablePath()
            {
                FileExplorerHelper.OpenFolder(PathHelper.ExecutablePath);
            }

            public async void RemoveRemoteContent()
            {
                // Pop confirmation dialog
                DialogManager.Instance.ShowConfirmDeleteDialog("Are you sure you want to remove all cached content?\n\nRemote content you access will be redownloaded, possibly causing loading delays.",
                    () =>
                    {
                        var result = Caching.ClearCache();
                        if (!result)
                        {
                            YargLogger.LogWarning("Failed to clear some cached items.");
                        }
                    },
                    "");
            }

            #endregion

            #region Lighting Peripherals
            public ToggleSetting StageKitEnabled  { get; } = new(true, StageKitEnabledCallback);
            public ToggleSetting DMXEnabled       { get; } = new(false, DMXEnabledCallback);
            public ToggleSetting RB3EEnabled      { get; } = new(false, RB3EEnabledCallback);

            public DMXChannelsSetting DMXDimmerChannels { get; } = new(
                new[] { 01, 09, 17, 25, 33, 41, 49, 57 }, v => { if (SacnInterpreter.Instance != null) SacnInterpreter.Instance.DimmerChannels = v; });

            public DMXChannelsSetting DMXRedChannels { get; } = new(
                new[] { 02, 10, 18, 26, 34, 42, 50, 58 }, v => { if (SacnInterpreter.Instance != null) SacnInterpreter.Instance.RedChannels = v; });

            public DMXChannelsSetting DMXGreenChannels { get; } = new(
                new[] { 03, 11, 19, 27, 35, 43, 51, 59 }, v => { if (SacnInterpreter.Instance != null) SacnInterpreter.Instance.GreenChannels = v; });

            public DMXChannelsSetting DMXBlueChannels { get; } = new(
                new[] { 04, 12, 20, 28, 36, 44, 52, 60 }, v => { if (SacnInterpreter.Instance != null) SacnInterpreter.Instance.BlueChannels = v; });

            public DMXChannelsSetting DMXYellowChannels { get; } = new(
                new[] { 05, 13, 21, 29, 37, 45, 53, 61 }, v => { if (SacnInterpreter.Instance != null) SacnInterpreter.Instance.YellowChannels = v; });

            public DMXChannelsSetting DMXFogChannels { get; } = new(
                new[] { 06, 14, 22, 30, 38, 46, 54, 62 }, v => { if (SacnInterpreter.Instance != null) SacnInterpreter.Instance.FogChannels = v; });

            public DMXChannelsSetting DMXStrobeChannels { get; } = new(
                new[] { 07, 15, 23, 31, 39, 47, 55, 63 }, v => { if (SacnInterpreter.Instance != null) SacnInterpreter.Instance.StrobeChannels = v; });

            public IntSetting DMXCueChangeChannel { get; } =
                new(8, 1, 512, v => { if (SacnInterpreter.Instance != null) SacnInterpreter.Instance.CueChangeChannel = v; });

            public IPv4Setting RB3EBroadcastIP { get; } =
                new("255.255.255.255", ip => { if (RB3EHardware.Instance != null) RB3EHardware.Instance.IPAddress = IPAddress.Parse(ip); });

            public IntSetting DMXBeatlineChannel { get; } =
                new(14, 1, 512, v => { if (SacnInterpreter.Instance != null) SacnInterpreter.Instance.BeatlineChannel = v; });

            public IntSetting DMXBonusEffectChannel { get; } =
                new(15, 1, 512, v => { if (SacnInterpreter.Instance != null) SacnInterpreter.Instance.BonusEffectChannel = v; });

            public IntSetting DMXKeyframeChannel { get; } =
                new(16, 1, 512, v => { if (SacnInterpreter.Instance != null) SacnInterpreter.Instance.KeyframeChannel = v; });

            public IntSetting DMXDrumsChannel { get; } =
                new(22, 1, 512, v => { if (SacnInterpreter.Instance != null) SacnInterpreter.Instance.DrumChannel = v; });

            public IntSetting DMXPostProcessingChannel { get; } =
                new(23, 1, 512, v => { if (SacnInterpreter.Instance != null) SacnInterpreter.Instance.PostProcessingChannel = v; });

            public IntSetting DMXGuitarChannel { get; } =
                new(24, 1, 512, v => { if (SacnInterpreter.Instance != null) SacnInterpreter.Instance.GuitarChannel = v; });

            public IntSetting DMXBassChannel { get; } = new(30, 1, 512, v => { if (SacnInterpreter.Instance != null) SacnInterpreter.Instance.BassChannel = v; });

            //NYI
            //public IntSetting DMXPerformerChannel { get; } = new(31, 1, 512);

            public IntSetting DMXKeysChannel { get; } = new(32, 1, 512, v => { if (SacnInterpreter.Instance != null) SacnInterpreter.Instance.KeysChannel = v; });

            public IPv4Setting DMXLocalIP { get; } = new(defaultValue: string.Empty, allowEmpty: true);

            public IntSetting DMXUniverseChannel { get; } = new(1, 1, 65535);

            public IntSetting DMXTargetFPS { get; } = new(44, 10, 60);

            public IntSetting DMXPulseDuration { get; } = new(60, 0, 500);

            public DMXChannelsSetting DMXDimmerValues { get; } = new(new[] { 255, 255, 255, 255, 255, 255, 255, 255 });

            #endregion

            #region Debug and Developer

            public ToggleSetting InputDeviceLogging { get; } = new(false, InputDeviceLoggingCallback);

            public ToggleSetting ShowAdvancedMusicLibraryOptions { get; } = new(false);

            public ToggleSetting ShowAdvancedSettings { get; } = new(false);

            public DropdownSetting<LogLevel> MinimumLogLevel { get; } = new(
#if UNITY_EDITOR
                LogLevel.Debug,
#else
                LogLevel.Info,
#endif
                SetLogLevelCallback
            )
            {
                LogLevel.Trace,
                LogLevel.Debug,
                LogLevel.Info,
                LogLevel.Warning,
                LogLevel.Error,
                // No real need to distinguish these two,
                // they're very important to have in logs regardless
                // LogLevel.Exception,
                // LogLevel.Failure,
            };

            #endregion

            #region Experimental

            public ToggleSetting DataStreamEnable { get; } = new(false, DataStreamEnableCallback );
            public ToggleSetting MaestroEnable { get; } = new(false, MaestroEnableCallback);

            public ToggleSetting MaestroGoDirectlyToSummary { get; } = new(false);
            public ToggleSetting SuppressReplayAnalysisDialogs { get; } = new(false);
            public ToggleSetting EnableEliteDrumsDowncharts { get; } = new(false);
            public DropdownSetting<EliteFretStudyCase> EliteFretStudy { get; } = new(EliteFretStudyCase.Profile)
            {
                EliteFretStudyCase.Profile,
                EliteFretStudyCase.WideFlams,
                EliteFretStudyCase.CompactFlams,
                EliteFretStudyCase.CollisionsOnly,
                EliteFretStudyCase.FixedThinBands,
                EliteFretStudyCase.CollisionAwareThinBands
            };
            public DropdownSetting<EliteKickEdgeCue> EliteKickEdges { get; } = new(EliteKickEdgeCue.Rails)
                { EliteKickEdgeCue.Off, EliteKickEdgeCue.Rails, EliteKickEdgeCue.Embers };
            public DropdownSetting<EliteKickBeaterCue> EliteKickBeaters { get; } = new(EliteKickBeaterCue.Off)
                { EliteKickBeaterCue.Off, EliteKickBeaterCue.Always, EliteKickBeaterCue.FullMultiplier };
            public ToggleSetting ShowEliteKickSparks { get; } = new(true);
            public ToggleSetting StaggerEliteKickSparkAnimation { get; } = new(true);
            public ToggleSetting EliteDoubleKickWarningThroughMeasures { get; } = new(true);
            public ToggleSetting EliteHiHatClosureForgiveness { get; } = new(true);
            public IntSetting EliteHatClatterEarlyMs { get; } = new(50, 0, 100);
            public IntSetting EliteHatClatterLateMs { get; } = new(15, 0, 100);
            public ToggleSetting LenientHiHatArticulation { get; } = new(false);
            public ToggleSetting AlternateGhostScoring { get; } = new(false);
            public DropdownSetting<FretBoundaryDotSubdivision> EliteFretBoundaryDotSpacing { get; } =
                new(DEFAULT_FRET_BOUNDARY_DOT_SPACING)
                {
                    FretBoundaryDotSubdivision.Eighth,
                    FretBoundaryDotSubdivision.Sixteenth,
                    FretBoundaryDotSubdivision.ThirtySecond,
                    FretBoundaryDotSubdivision.SixtyFourth,
                    FretBoundaryDotSubdivision.HundredTwentyEighth
                };
            public ToggleSetting AlwaysShowEliteFretBoundaryDots { get; } = new(false);
            public ToggleSetting ColorEliteHeldFretCenters { get; } = new(false);
            public ToggleSetting ColorEliteAllFretCenters { get; } = new(false);
            public DropdownSetting<DrumPanningPreference> PreferredDrumPanning { get; } =
                new(DrumPanningPreference.DontChange, value => GlobalAudioHandler.PreferredDrumPanning = value)
                {
                    DrumPanningPreference.DontChange,
                    DrumPanningPreference.ForceAudiencePanning,
                    DrumPanningPreference.ForceDrummerPanning
                };
            public SliderSetting EliteHiHatWaitingOpacity { get; } = new(28, 0, 100);
            public SliderSetting EliteHiHatHeldOpacity { get; } = new(33, 0, 100);
            public SliderSetting EliteHiHatWaitingGlow { get; } = new(35, 0, 200);
            public SliderSetting EliteHiHatHeldGlow { get; } = new(70, 0, 200);
            private const string OPEN_HAT_GLOW = "_YargOpenHatGlowAdjustments";
            private const string OPEN_HAT_SHADOW = "_YargOpenHatShadowAdjustments";
            public SliderSetting EliteOpenHatGhostGlow { get; } = GlowSlider(OPEN_HAT_GLOW, 0, 40, 26);
            public SliderSetting EliteOpenHatNeutralGlow { get; } = GlowSlider(OPEN_HAT_GLOW, 1, 60, 47);
            public SliderSetting EliteOpenHatAccentGlow { get; } = GlowSlider(OPEN_HAT_GLOW, 2, 80, 72);
            public SliderSetting EliteOpenHatGlowMinimum { get; } = GlowSlider(OPEN_HAT_GLOW, 3, 5, 12);
            public SliderSetting EliteOpenHatShadowMinimum { get; } = GlowSlider(OPEN_HAT_SHADOW, 0, 0.5f, 12);
            public SliderSetting EliteOpenHatShadowPeak { get; } = GlowSlider(OPEN_HAT_SHADOW, 1, 10, 50, 100);

            private const string CYMBAL_FLAM_GLOW = "_YargCymbalFlamGlowAdjustments";
            public SliderSetting EliteCymbalFlamGlowMinimum { get; } = GlowSlider(CYMBAL_FLAM_GLOW, 0, 35, 35, 100);
            public SliderSetting EliteCymbalFlamGlowMaximum { get; } = GlowSlider(CYMBAL_FLAM_GLOW, 1, 100, 100);

            public void OpenEliteDrumExperiments() => SettingsMenu.Instance.SelectTabByName(ExperimentalTab.TAB_NAME);

            public void ResetOpenHatGlow()
            {
                EliteOpenHatGhostGlow.ResetToDefault();
                EliteOpenHatNeutralGlow.ResetToDefault();
                EliteOpenHatAccentGlow.ResetToDefault();
                EliteOpenHatGlowMinimum.ResetToDefault();
                EliteOpenHatShadowMinimum.ResetToDefault();
                EliteOpenHatShadowPeak.ResetToDefault();
            }

            // Zero adjustment reproduces the authored material even before settings load.
            private static SliderSetting GlowSlider(string property, int channel, float defaultPercent,
                float authoredPercent, float maximum = 200) =>
                new(defaultPercent, 0, maximum, value =>
                {
                    var gains = Shader.GetGlobalVector(property);
                    gains[channel] = (float.IsNaN(value) ? defaultPercent : value) / authoredPercent - 1f;
                    Shader.SetGlobalVector(property, gains);
                });

            public DropdownSetting<EliteHeadFinish> EliteDrumHeadFinish { get; } = new(EliteHeadFinish.InnerPulse,
                value => Shader.SetGlobalFloat("_YargEliteHeadFinish", (float)value))
            {
                EliteHeadFinish.InnerPulse, EliteHeadFinish.Glass, EliteHeadFinish.Flat, EliteHeadFinish.Matte, EliteHeadFinish.MattePulse
            };

            public DropdownSetting<EliteColoredHeadFinish> EliteDrumColoredHeadFinish { get; } = new(EliteColoredHeadFinish.Rectangular,
                YARG.Themes.EliteHeadZones.RefreshFinish)
            {
                EliteColoredHeadFinish.Rectangular, EliteColoredHeadFinish.Flat, EliteColoredHeadFinish.Glass, EliteColoredHeadFinish.InnerPulse
            };

            public ToggleSetting EliteGemColorInCenter { get; } = new(false,
                YARG.Themes.EliteHeadZones.Refresh);

            public DropdownSetting<EliteShellFinish> EliteDrumShellFinish { get; } = new(EliteShellFinish.Glass,
                YARG.Gameplay.Visuals.NoteGroup.RefreshEliteShellFinish)
            {
                EliteShellFinish.Glass,
                EliteShellFinish.InnerPulse,
                EliteShellFinish.Flat,
                EliteShellFinish.Matte,
                EliteShellFinish.MattePulse,
                EliteShellFinish.Candy,
                EliteShellFinish.FiestaBell,
                EliteShellFinish.Rectangular,
                EliteShellFinish.SixFret,
                EliteShellFinish.Circular,
                EliteShellFinish.CircularTap,
                EliteShellFinish.Cymbal,
                EliteShellFinish.KickBeam,
                EliteShellFinish.PedalBeam,
                EliteShellFinish.WellGlass,
                EliteShellFinish.OpenGlow,
                EliteShellFinish.HopoGlow,
                EliteShellFinish.Wildcard,
            };

            public DropdownSetting<FiestaSurfaceFinish> FiestaGemSurface { get; } = new(FiestaSurfaceFinish.Original,
                value => Shader.SetGlobalFloat("_YargFiestaSurface", (float)value))
            {
                FiestaSurfaceFinish.Original,
                FiestaSurfaceFinish.Glassy,
                FiestaSurfaceFinish.InnerPulse,
            };

            public ToggleSetting EliteSplashFlames { get; } = new(false);

            public DropdownSetting<PedalBeamEffect> ElitePedalBeamEffect { get; } = new(PedalBeamEffect.GemFlow,
                value => Shader.SetGlobalFloat("_YargElitePedalBeamEffect", (float) value))
            {
                PedalBeamEffect.Original,
                PedalBeamEffect.GemFlow,
                PedalBeamEffect.SustainShimmer,
            };
            // Compatibility input for the one-time profile migration; no longer a global control.
            public DropdownSetting<DrumFlamLayout> EliteFlamLayout { get; } = new(DrumFlamLayout.V)
            {
                DrumFlamLayout.V,
                DrumFlamLayout.Bucket,
                DrumFlamLayout.Parallel
            };
            public ToggleSetting RawMidiLogging { get; } = new(false);
            // Fires both on real user changes and once during settings load
            // (ForceInvokeCallback). Only an actual value change should trigger a
            // rebuild; the load-time invocation just records the starting value.
            private static bool _cumulativeUpdatesBaselineSet;
            private static bool _cumulativeUpdatesBaseline;

            public ToggleSetting UseCumulativeSongUpdates { get; } = new(false, value =>
            {
                if (!_cumulativeUpdatesBaselineSet)
                {
                    _cumulativeUpdatesBaselineSet = true;
                    _cumulativeUpdatesBaseline = value;
                    return;
                }
                if (value == _cumulativeUpdatesBaseline)
                {
                    return;
                }
                _cumulativeUpdatesBaseline = value;
                DialogManager.Instance.ShowMessage("Song Library Rescan Required",
                    "The song update mode has changed. Re-scan your song library from the Songs settings tab (or restart the game) for the new behavior to take effect.");
            });

            public void ShowMaestroPairingPin()
            {
                var maestro = MaestroController.Instance;
                if (maestro == null || !maestro.IsEnabled || string.IsNullOrEmpty(maestro.PairingToken))
                {
                    DialogManager.Instance.ShowMessage("Maestro Unavailable", "Enable Maestro first to generate a pairing PIN.");
                    return;
                }
                DialogManager.Instance.ShowMessage("Maestro Pairing PIN", $"{maestro.PairingToken}\\n\\nDo not show this PIN to anyone you do not trust.");
            }
            public DropdownSetting<BandComboType> BandComboTypeSetting { get; } = new(BandComboType.Off)
            {
                BandComboType.Off,
                BandComboType.Lenient,
                BandComboType.Strict
            };
            public DropdownSetting<ReverbMode> ReverbImplementation { get; } = new(ReverbMode.Performance,
                ReverbImplementationCallback)
            {
                ReverbMode.Performance,
                ReverbMode.Quality
            };
            public ToggleSetting SaveScoresWithBots { get; } = new(false);
            public ToggleSetting FrameGraph { get; } = new(false);
            public ToggleSetting TimingDiagnostics { get; } = new(false);
            public ToggleSetting TargetedPerformanceChecks { get; } = new(false, TargetedPerformance.SetEnabled);
            public SliderSetting FontScaling { get; } = new(0f, 0f, 100f, FontScalingCallback);

            public DropdownSetting<AudioOutputMode> OutputMode { get; } = new(AudioOutputMode.Shared,
                OutputModeCallback)
            {
                AudioOutputMode.Shared,
                AudioOutputMode.Asio,
                AudioOutputMode.WasapiExclusive
            };
            public OutputDeviceSetting OutputDevice { get; } = new("Default", OutputDeviceCallback);
            public OutputBufferSizeSetting AsioBufferSize { get; } = new(0);
            public OutputChannelDefaultSetting OutputChannelDefault { get; } = new(1, OutputChannelDefaultCallback);
            public OutputChannelSetting OutputChannelDrumSfx { get; } = new(-1, OutputChannelDrumSfxCallback);
            public OutputChannelSetting OutputChannelSfx { get; } = new(-1, OutputChannelSfxCallback);
            public OutputChannelSetting OutputChannelVox { get; } = new(-1, OutputChannelVoxCallback);
            public OutputChannelSetting OutputChannelMetronome { get; } = new(-1, OutputChannelMetronomeCallback);

            public CustomCharacterSetting CustomVocalsCharacter { get; } = new(string.Empty, CharacterType.Vocals, CustomCharacterCallback);

            public void RefreshAsioBufferSize()
            {
                AsioBufferSize.UpdateValues();
                if (SettingsMenu.Instance?.gameObject.activeInHierarchy == true)
                {
                    SettingsMenu.Instance.RefreshAndKeepPosition();
                }
            }
            #endregion

            #region Helpers
            private static void ResetChannelSetting(OutputChannelSetting channelSetting, SongStem stem, int defaultValue = -1)
            {
                channelSetting.UpdateValues();

                // Only change value if the current value exceeds the number of available channels on the device
                int currentValue = channelSetting.Value;
                if (currentValue > GlobalAudioHandler.GetOutputChannelCount())
                {
                    channelSetting.Value = defaultValue;
                    SetOutputChannel(channelSetting, stem);
                }

            }

            private static void SetOutputChannel(OutputChannelSetting channelSetting, SongStem stem)
            {
                GlobalAudioHandler.SetOutputChannel(stem, channelSetting.Value == -1 ? Settings.OutputChannelDefault.Value : channelSetting.Value);
            }
            #endregion

            #region Callbacks

            private void AutomaticPlaybackBufferChanged(bool enabled)
            {
                var wasEnabled = _automaticPlaybackBufferWasEnabled;
                _automaticPlaybackBufferWasEnabled = enabled;
                if (IsInitialized && enabled && !wasEnabled)
                {
                    PlaybackBufferLength.Value = 0;
                }
            }

            private static void SetLogLevelCallback(LogLevel level)
            {
                YargLogger.MinimumLogLevel = level;
            }

            private static void DiscordRichPresenceCallback(DiscordRichPresenceMode mode)
            {
                // Dispose Discord instance if rich presence is turned off, otherwise try initializing it again
                if (mode == DiscordRichPresenceMode.Hide)
                {
                    DiscordController.Instance?.TryDispose();
                }
                else
                {
                    DiscordController.Instance?.CreateInstance();
                }
            }

            private static void ShowBatteryCallback(bool value)
            {
                // Only show if battery status is reported and has a valid value
                value &= SystemInfo.batteryStatus != BatteryStatus.Unknown &&
                    SystemInfo.batteryLevel is >= 0 and <= 1;
                StatsManager.Instance?.SetShowing(StatsManager.Stat.Battery, value);
            }

            private static void ShowTimeCallback(bool value)
            {
                StatsManager.Instance?.SetShowing(StatsManager.Stat.Time, value);
            }

            private static void MemoryStatsCallback(bool value)
            {
#if UNITY_EDITOR
                // Force in editor
                value = true;
#endif

                StatsManager.Instance?.SetShowing(StatsManager.Stat.Memory, value);
            }

            private static void ShowActivePlayersCallback(bool value)
            {
                StatsManager.Instance?.SetShowing(StatsManager.Stat.ActivePlayers, value);
            }

            private static void ShowActiveBotsCallback(bool value)
            {
                StatsManager.Instance?.SetShowing(StatsManager.Stat.ActiveBots, value);
            }

            private static void ShowRecommendedSongsCallback(bool value)
            {
                if (FiltersMenu.Instance != null && FiltersMenu.Instance.gameObject.activeInHierarchy)
                {
                    // Defer refresh until the filters menu closes to avoid switching navigation schemes.
                    MusicLibraryMenu.SetReload(MusicLibraryReloadState.Partial);
                    return;
                }

                var library = Object.FindFirstObjectByType<MusicLibraryMenu>();
                if (library != null)
                {
                    library.RefreshAndReselect();
                }
                else
                {
                    MusicLibraryMenu.SetReload(MusicLibraryReloadState.Partial);
                }
            }

            private static void RefreshLibraryFilterCallback(bool value)
            {
                if (FiltersMenu.Instance != null && FiltersMenu.Instance.gameObject.activeInHierarchy)
                {
                    // Defer refresh until the filters menu closes to avoid switching navigation schemes.
                    MusicLibraryMenu.SetReload(MusicLibraryReloadState.Partial);
                    return;
                }

                FiltersMenu.RefreshActiveFilterPredicate();
                var library = Object.FindFirstObjectByType<MusicLibraryMenu>();
                if (library != null)
                {
                    library.RefreshAndReselect();
                }
                else
                {
                    MusicLibraryMenu.SetReload(MusicLibraryReloadState.Partial);
                }
            }

            private static void MaestroEnableCallback(bool value)
            {
                if (!IsInitialized || MaestroController.Instance == null) return;
                if (value) MaestroController.Instance.StartHost();
                else MaestroController.Instance.StopHost();
            }

            private static void DataStreamEnableCallback(bool value)
            {
                //To avoid being toggled on twice at start
                if (!IsInitialized)
                {
                    return;
                }
                DataStreamController.Instance?.HandleEnabledChanged(value);
            }

            private static void FontScalingCallback(float value)
            {
                MenuFontScaler.Instance?.SetFontScalePercent(value);
            }


            private static void RB3EEnabledCallback(bool value)
            {
                RB3EHardware.Instance?.HandleEnabledChanged(value);
            }

            private static void StageKitEnabledCallback(bool value)
            {
                //To avoid being toggled on twice at start
                if (!IsInitialized)
                {
                    return;
                }
                StageKitHardware.Instance?.HandleEnabledChanged(value);
            }

            private static void DMXEnabledCallback(bool value)
            {
                SacnHardware.Instance?.HandleEnabledChanged(value);
            }

            private static void VSyncCallback(bool value)
            {
                FramePacing.Apply();
            }

            private static void FpsCounterCallback(bool value)
            {
#if UNITY_EDITOR
                // Force in editor
                value = true;
#endif

                StatsManager.Instance?.SetShowing(StatsManager.Stat.FPS, value);
            }

            private static void VenueAACallback(VenueAntiAliasingMethod value)
            {
                GraphicsManager.Instance?.ApplyGraphicsSettings();
            }

            private static void FpsCapCallback(int value)
            {
                FramePacing.Apply();
            }

            private static void FullscreenModeCallback(FullScreenMode value)
            {
                // Unity saves this information automatically
                if (!IsInitialized)
                {
                    return;
                }

                Screen.fullScreenMode = value;
            }

            private static void VenueQualityModeCallback(QualityMode value)
            {
                // Unity saves this information automatically
                if (!IsInitialized)
                {
                    return;
                }

                if (GraphicsManager.Instance != null)
                {
                    GraphicsManager.Instance.VenueRenderScale = 1.0f / GetUpscaleRatioFromQualityMode(value);
                }
            }

            private static void ResolutionCallback(Resolution? value)
            {
                // Unity saves this information automatically
                if (!IsInitialized)
                {
                    return;
                }

                var resolution = value ?? ScreenHelper.GetScreenResolution();
                ScreenHelper.SetResolution(resolution);

                // Make sure to refresh the preview since it'll look stretched if we don't
                SettingsMenu.Instance?.RefreshPreview(true);
            }

            private static void GraphicsQualityCallback(bool value)
            {
                GraphicsManager.Instance?.ApplyGraphicsSettings();
            }

            private static void DisableBloomCallback(bool value)
            {
                if (GraphicsManager.Instance != null)
                {
                    GraphicsManager.Instance.BloomEnabled = !value;
                }
            }

            private static void DisableFilmGrainCallback(bool value)
            {
                if (GraphicsManager.Instance != null)
                {
                    GraphicsManager.Instance.FilmGrainEnabled = !value;
                }
            }

            private static void ShowHitWindowCallback(bool value)
            {
                SettingsMenu.Instance?.RefreshPreview();
            }

            private static void VocalMonitoringCallback(float volume)
            {
                foreach (var player in PlayerContainer.Players)
                {
                    foreach (var mic in player.Bindings.Microphones)
                    {
                        mic.SetMonitoringLevel(volume);
                    }
                }
            }

            private static void VocalReverbCallback(float wet)
            {
                foreach (var player in PlayerContainer.Players)
                {
                    foreach (var mic in player.Bindings.Microphones)
                    {
                        mic.SetReverbLevel(wet);
                    }
                }
            }

            private static void ReverbImplementationCallback(ReverbMode mode)
            {
                if (!IsInitialized)
                {
                    return;
                }

                BindingsContainer.ReleaseMicrophones();
                try
                {
                    if (!GlobalAudioHandler.ReinitializeOutput())
                    {
                        YargLogger.LogError("Failed to reinitialize audio output after reverb implementation change");
                        ToastManager.ToastError("Failed to reinitialize audio output after reverb change.");
                    }
                }
                finally
                {
                    BindingsContainer.ResolveMicrophones();
                }
            }

            private static void MusicPlayerVolumeCallback(float volume)
            {
                HelpBar.Instance?.MusicPlayer.UpdateVolume(volume);
            }

            // private static void WhammyOversampleFactorChange(int value)
            // {
            //     AudioManager.WhammyOversampleFactor = value;
            // }

            private static void UseChipmunkSpeedChange(bool value)
            {
                GlobalAudioHandler.IsChipmunkSpeedup = value;
            }

            private static void ApplyVolumesInMusicPlayerChange(bool value)
            {
                StemSettings.ApplySettings = value;
            }

            private static void InputDeviceLoggingCallback(bool value)
            {
                if (!value) return;

                foreach (var device in InputSystem.devices)
                {
                    YargLogger.LogFormatInfo("Description for device {0}:\n{1}\n", device.displayName,
                        item2: device.description.ToJson());
                }
            }

            private static void OutputDeviceCallback(string name)
            {
                // Unity saves this information automatically
                if (!IsInitialized)
                {
                    return;
                }

                BindingsContainer.ReleaseMicrophones();
                try
                {
                    GlobalAudioHandler.SetOutputDevice(name);
                }
                finally
                {
                    BindingsContainer.ResolveMicrophones();
                }

                string activeDevice = Settings.OutputDevice.Value;
                AudioOutputMode mode = GlobalAudioHandler.GetOutputMode(activeDevice);
                Settings.OutputMode.SetValueWithoutNotify(mode);
                Settings.RememberOutputDevice(mode, activeDevice);

                Settings.AsioBufferSize.UpdateValues();

                ResetChannelSetting(Settings.OutputChannelDefault, SongStem.Master, 1);
                ResetChannelSetting(Settings.OutputChannelDrumSfx, SongStem.DrumSfx);
                ResetChannelSetting(Settings.OutputChannelSfx, SongStem.Sfx);
                ResetChannelSetting(Settings.OutputChannelVox, SongStem.VoxSample);
                ResetChannelSetting(Settings.OutputChannelMetronome, SongStem.Metronome);
                SettingsMenu.Instance?.RefreshAndKeepPosition();
            }

            private static void OutputModeCallback(AudioOutputMode mode)
            {
                if (!IsInitialized)
                {
                    return;
                }

                string currentDevice = Settings.OutputDevice.Value;
                AudioOutputMode currentMode = GlobalAudioHandler.GetOutputMode(currentDevice);
                Settings.RememberOutputDevice(currentMode, currentDevice);
                Settings.OutputDevice.UpdateValues(mode);

                if (currentMode == mode && Settings.OutputDevice.FindAvailable(currentDevice) == currentDevice)
                {
                    SettingsMenu.Instance?.RefreshAndKeepPosition();
                    return;
                }

                string preferred = mode switch
                {
                    AudioOutputMode.Asio => Settings.LastAsioDevice,
                    AudioOutputMode.WasapiExclusive => Settings.LastWasapiDevice,
                    _ => Settings.LastSharedAudioDevice
                };
                string target = Settings.OutputDevice.FindAvailable(preferred);

                if (string.IsNullOrEmpty(target))
                {
                    Settings.OutputMode.SetValueWithoutNotify(currentMode);
                    Settings.OutputDevice.UpdateValues(currentMode);
                    string errorMsg = mode == AudioOutputMode.WasapiExclusive
                        ? "No WASAPI output devices were found."
                        : "No ASIO output devices were found.";
                    ToastManager.ToastError(errorMsg);
                    SettingsMenu.Instance?.RefreshAndKeepPosition();
                    return;
                }

                Settings.OutputDevice.Value = target;
            }

            public void OpenAsioControlPanel()
            {
                if (!IsInitialized || GlobalAudioHandler.GetOutputMode(Settings.OutputDevice.Value) !=
                    AudioOutputMode.Asio)
                {
                    return;
                }

                if (!GlobalAudioHandler.OpenOutputControlPanel())
                {
                    ToastManager.ToastError("Failed to open ASIO control panel.");
                    return;
                }

                if (!GlobalAudioHandler.ReinitializeOutput())
                {
                    ToastManager.ToastError("Failed to reinitialize audio after closing ASIO control panel.");
                    return;
                }

                RefreshAsioBufferSize();
            }

            internal void RememberOutputDevice(AudioOutputMode mode, string name)
            {
                if (mode == AudioOutputMode.Asio)
                {
                    Settings.LastAsioDevice = name;
                }
                else if (mode == AudioOutputMode.WasapiExclusive)
                {
                    Settings.LastWasapiDevice = name;
                }
                else
                {
                    Settings.LastSharedAudioDevice = name;
                }
            }

            private static void OutputChannelDefaultCallback(int channelId)
            {
                // Unity saves this information automatically
                if (!IsInitialized)
                {
                    return;
                }

                GlobalAudioHandler.SetOutputChannel(SongStem.Master, channelId);

                SetOutputChannel(Settings.OutputChannelDrumSfx, SongStem.DrumSfx);
                SetOutputChannel(Settings.OutputChannelSfx, SongStem.Sfx);
                SetOutputChannel(Settings.OutputChannelVox, SongStem.VoxSample);
                SetOutputChannel(Settings.OutputChannelMetronome, SongStem.Metronome);
            }

            private static void OutputChannelDrumSfxCallback(int channelId)
            {
                // Unity saves this information automatically
                if (!IsInitialized)
                {
                    return;
                }

                SetOutputChannel(Settings.OutputChannelDrumSfx, SongStem.DrumSfx);
            }

            private static void OutputChannelMetronomeCallback(int channelId)
            {
                // Unity saves this information automatically
                if (!IsInitialized)
                {
                    return;
                }

                SetOutputChannel(Settings.OutputChannelMetronome, SongStem.Metronome);
            }

            private static void OutputChannelSfxCallback(int channelId)
            {
                // Unity saves this information automatically
                if (!IsInitialized)
                {
                    return;
                }

                SetOutputChannel(Settings.OutputChannelSfx, SongStem.Sfx);
            }

            private static void OutputChannelVoxCallback(int channelId)
            {
                // Unity saves this information automatically
                if (!IsInitialized)
                {
                    return;
                }

                SetOutputChannel(Settings.OutputChannelVox, SongStem.VoxSample);
            }

            private static void MetronomePreviewCallback(MetronomeSample sample)
            {
                // Unity saves this information automatically
                if (!IsInitialized)
                {
                    return;
                }

                // Only play sound if this isn't the initial settings load to avoid beeping on start up
                if (_previousMetronomeSound != null)
                {
                    _ = metronomePreview(sample);
                }

                _previousMetronomeSound = sample;
            }

            private static async Task metronomePreview(MetronomeSample sample)
            {
                GlobalAudioHandler.PlayMetronomeSoundEffect(sample, MetronomePitch.Hi);
                await Task.Delay(200);
                GlobalAudioHandler.PlayMetronomeSoundEffect(sample, MetronomePitch.Lo);
                await Task.Delay(200);
                GlobalAudioHandler.PlayMetronomeSoundEffect(sample, MetronomePitch.Lo);
                await Task.Delay(200);
                GlobalAudioHandler.PlayMetronomeSoundEffect(sample, MetronomePitch.Lo);
            }

            private static void CustomCharacterCallback(string file)
            {
                // CharacterPreviewBuilder.CharacterFile = file;
                _ = CharacterPreviewBuilder.ChangeCharacter(file);
            }
            #endregion
        }
    }
}
