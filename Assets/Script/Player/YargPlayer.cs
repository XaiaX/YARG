using System;
using UnityEngine.InputSystem;
using YARG.Core;
using YARG.Core.Engine;
using YARG.Core.Chart;
using YARG.Core.Game;
using YARG.Core.Input;
using YARG.Core.Replays;
using YARG.Input;
using YARG.Settings.Customization;
using YARG.Themes;

namespace YARG.Player
{
    public class YargPlayer : IDisposable
    {
        public event MenuInputEvent MenuInput;

        public YargProfile Profile { get; private set; }

        /// <summary>
        /// Whether or not the player is sitting out for the current song. The
        /// persistent Maestro preference lives on <see cref="Profile"/>.
        /// </summary>
        public bool SittingOut;

        public ResolvedDrumPlayback ResolvedDrumPlayback { get; private set; }
        public DrumScoreIdentity? DrumScoreIdentity { get; private set; }
        public InstrumentDifficulty<DrumNote> PlayableDrumDifficulty { get; private set; }
        public InstrumentDifficulty<EliteDrumNote> PlayableEliteDrumDifficulty { get; private set; }

        public void ClearDrumPlayback()
        {
            ResolvedDrumPlayback = null;
            DrumScoreIdentity = null;
            PlayableDrumDifficulty = null;
            PlayableEliteDrumDifficulty = null;
        }

        public int? ScoreDrumExtraKicks => Profile.GameMode == GameMode.EliteDrums && DrumScoreIdentity is { } identity
            ? (identity.HasExtraKickContribution ? 1 : 0) : (int?) null;

        public Difficulty ScoreDifficulty => DrumScoreIdentity?.BaseDifficulty ?? Profile.CurrentDifficulty;

        public void SetDrumScoreIdentity(DrumScoreIdentity identity)
        {
            if (ResolvedDrumPlayback == null || identity.BaseDifficulty != ResolvedDrumPlayback.BaseDifficulty ||
                identity.ScoreCategory != ResolvedDrumPlayback.ScoreCategory)
                throw new InvalidOperationException("Score identity must match the loaded drum source and base difficulty.");
            DrumScoreIdentity = identity;
        }

        public void SetDrumPlayback(ResolvedDrumPlayback resolved,
            InstrumentDifficulty<DrumNote> classic, InstrumentDifficulty<EliteDrumNote> elite)
        {
            if (ResolvedDrumPlayback != null) throw new InvalidOperationException("Drum playback already resolved for this song");
            if (resolved == null || (resolved.RequestedOutput == Instrument.EliteDrums
                ? elite == null || classic != null : classic == null || elite != null))
                throw new ArgumentException("Resolved drum output requires exactly one matching playable difficulty");
            ResolvedDrumPlayback = resolved;
            PlayableDrumDifficulty = classic;
            PlayableEliteDrumDifficulty = elite;
        }

        public bool InputsEnabled { get; private set; }
        public ProfileBindings Bindings { get; private set; }

        public EnginePreset    EnginePreset    { get; private set; }
        public ThemePreset     ThemePreset     { get; private set; }
        public ColorProfile    ColorProfile    { get; private set; }
        public CameraPreset    CameraPreset    { get; private set; }
        public HighwayPreset   HighwayPreset   { get; private set; }
        public RockMeterPreset RockMeterPreset { get; private set; }
        public EliteDrumsLayoutPreset EliteDrumsLayout { get; private set; } = EliteDrumsLayoutPreset.Compact;

        /// <summary>
        /// Whether or not the score is valid.
        /// </summary>
        /// <remarks>Could be invalidated due abusing pauses or no fail mode.</remarks>
        public bool IsScoreValid { get; set; } = true;

        public bool IsReplay { get; private set; }
        public int ReplayIndex = -1;

        /// <summary>
        /// Overrides the engine parameters in the gameplay player.
        /// This is only used when loading replays.
        /// </summary>
        public BaseEngineParameters EngineParameterOverride { get; set; }

        public bool IsMissingMicrophone => !IsReplay
            && (Profile.GameMode == GameMode.Vocals || Profile.GameMode == GameMode.PartyVocals)
            && Bindings.Microphone == null
            && !Profile.IsBot;

        public bool IsMissingInputDevice => !IsReplay
            && Profile.GameMode != GameMode.Vocals
            && Profile.GameMode != GameMode.PartyVocals
            && !Bindings.HasDeviceAssigned
            && !Profile.IsBot;

        public YargPlayer(YargProfile profile, ProfileBindings bindings)
        {
            Profile = profile;
            Bindings = bindings;
            SittingOut = profile.MaestroSittingOut;
            IsReplay = false;
        }

        public YargPlayer(ReplayFrame frame, ReplayData replay)
        {
            Profile = frame.Profile;
            Bindings = null;
            EngineParameterOverride = frame.EngineParameters;
            IsReplay = true;

            EnginePreset = CustomContentManager.EnginePresets.GetPresetById(Profile.EnginePreset)
                ?? EnginePreset.Default;
            ThemePreset = CustomContentManager.ThemePresets.GetPresetById(Profile.ThemePreset)
                ?? ThemePreset.Default;
            ColorProfile = replay.GetColorProfile(Profile.ColorProfile)
                ?? CustomContentManager.ColorProfiles.GetPresetById(Profile.ColorProfile)
                ?? ColorProfile.Default;
            CameraPreset = replay.GetCameraPreset(Profile.CameraPreset)
                ?? CustomContentManager.CameraSettings.GetPresetById(Profile.CameraPreset)
                ?? CameraPreset.Default;

            HighwayPreset = CustomContentManager.HighwayPresets.GetPresetById(Profile.HighwayPreset)
                ?? HighwayPreset.Default;

            RockMeterPreset = replay.GetRockMeterPreset(Profile.RockMeterPreset)
                ?? CustomContentManager.RockMeterPresets.GetPresetById(Profile.RockMeterPreset)
                ?? RockMeterPreset.Normal;

            // Replay presentation is recorded content, never a mutable external preset reference.
            var recordedLayout = Profile.ReplayEliteDrumsLayout;
            EliteDrumsLayout = recordedLayout != null &&
                EliteDrumsLayoutValidator.Validate(recordedLayout).IsRuntimeSupported
                ? recordedLayout.Copy() : EliteDrumsLayoutPreset.Compact;
            if (Profile.GameMode == GameMode.EliteDrums)
                ColorProfile = ColorProfile.ForEliteLayout(ColorProfile, EliteDrumsLayout);
        }

        public void SwapToProfile(YargProfile profile, ProfileBindings bindings, bool resolveDevices)
        {
            // Force-disable inputs
            bool enabled = InputsEnabled;
            DisableInputs();

            // Swap to the new profile
            Bindings?.Dispose();
            Profile = profile;
            ClearDrumPlayback();
            Bindings = bindings;

            // Resolve bindings
            if (resolveDevices)
            {
                Bindings?.ResolveDevices();
            }

            // Re-enable inputs
            if (enabled)
            {
                EnableInputs();
            }
        }

        public void RefreshPresets()
        {
            EnginePreset = CustomContentManager.EnginePresets.GetPresetById(Profile.EnginePreset)
                ?? EnginePreset.Default;
            Profile.EnginePreset = EnginePreset.Id;
            ThemePreset = CustomContentManager.ThemePresets.GetPresetById(Profile.ThemePreset)
                ?? ThemePreset.Default;
            // A missing theme can become available again after content reloads. Keep its saved ID.
            ColorProfile = CustomContentManager.ColorProfiles.GetPresetById(Profile.ColorProfile)
                ?? ColorProfile.Default;
            Profile.ColorProfile = ColorProfile.Id;
            CameraPreset = CustomContentManager.CameraSettings.GetPresetById(Profile.CameraPreset)
                ?? CameraPreset.Default;
            Profile.CameraPreset = CameraPreset.Id;
            HighwayPreset = CustomContentManager.HighwayPresets.GetPresetById(Profile.HighwayPreset)
                ?? HighwayPreset.Default;
            Profile.HighwayPreset = HighwayPreset.Id;
            RockMeterPreset = CustomContentManager.RockMeterPresets.GetPresetById(Profile.RockMeterPreset) ??
                RockMeterPreset.Normal;
            Profile.RockMeterPreset = RockMeterPreset.Id;

            var selectedLayout = CustomContentManager.EliteDrumsLayouts.GetUsablePresetById(Profile.EliteDrumsLayout);
            EliteDrumsLayout = selectedLayout?.Copy() ?? EliteDrumsLayoutPreset.Compact;
            if (Profile.GameMode == GameMode.EliteDrums)
                ColorProfile = ColorProfile.ForEliteLayout(ColorProfile, EliteDrumsLayout);
            // Preserve the reference for recovery, while recording the actual presentation used.
            Profile.ReplayEliteDrumsLayout = EliteDrumsLayout.Copy();
            if (selectedLayout == null && Profile.EliteDrumsLayout != EliteDrumsLayoutPreset.CompactId &&
                Profile.GameMode == GameMode.EliteDrums)
            {
                YARG.Menu.Persistent.ToastManager.ToastInformation(
                    YARG.Localization.Localize.Key("Menu.EliteLayout.Fallback"));
            }
        }

        public void EnableInputs()
        {
            if (InputsEnabled || Bindings == null)
            {
                return;
            }

            Bindings.EnableInputs();
            Bindings.MenuInputProcessed += OnMenuInput;
            InputManager.RegisterPlayer(this);

            InputsEnabled = true;
        }

        public void DisableInputs()
        {
            if (!InputsEnabled || Bindings == null)
            {
                return;
            }

            Bindings.DisableInputs();
            Bindings.MenuInputProcessed -= OnMenuInput;
            InputManager.UnregisterPlayer(this);

            InputsEnabled = false;
        }

        private void OnMenuInput(ref GameInput input)
        {
            MenuInput?.Invoke(this, ref input);
        }

        public void Dispose()
        {
            DisableInputs();
            Bindings?.Dispose();
        }
    }
}
