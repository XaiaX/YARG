using System;
using System.Collections.Generic;
using UnityEngine;
using YARG.Core;
using YARG.Core.Game;
using YARG.Gameplay;
using YARG.Gameplay.Player;
using YARG.Gameplay.Visuals;
using YARG.Helpers.Extensions;
using YARG.Settings.Customization;
using YARG.Settings.Metadata;
using YARG.Themes;

namespace YARG.Settings.Preview
{
    // pattern: Imperative Shell
    public class FakeNote : MonoBehaviour, IPoolable
    {
        [Serializable]
        public struct NoteTypePair
        {
            public ThemeNoteType NoteType;
            public bool StarPower;
            public NoteGroup Group;
        }

        public Pool ParentPool { get; set; }

        public FakeNoteData NoteRef { get; set; }
        public FakeTrackPlayer FakeTrackPlayer { get; set; }

        private NoteGroup _currentNoteGroup;
        private float _strikeOffset;
        private readonly Dictionary<NoteGroup, Vector3> _authoredGroupScales = new();
        private readonly Dictionary<NoteGroup, Vector3> _authoredGroupPositions = new();
        private readonly Dictionary<NoteGroup, EliteDrumsRuntimeGeometry.ModelGeometry> _geometry = new();
        private readonly Dictionary<NoteGroup, NoteGroup> _flamCompanions = new();
        private readonly EliteDrumsRuntimeGeometry.GemFitReference _fitReference = new();

        private EliteDrumsRuntimeGeometry.ModelGeometry FitModel(ThemeNoteType type, bool star)
        {
            // A missing fused model is drawn as two singles in both preview and play.
            if (Array.IndexOf(ThemeNoteModelFallbacks.EliteFusedFlamTypes, type) >= 0 &&
                !_noteGroups.Exists(p => p.NoteType == type && !p.StarPower)) return null;
            var group = FindNoteGroup(type, star);
            return group == null ? null : Geometry(group);
        }

        private EliteDrumsRuntimeGeometry.ModelGeometry Geometry(NoteGroup group)
        {
            if (!_geometry.TryGetValue(group, out var geometry))
            {
                geometry = new EliteDrumsRuntimeGeometry.ModelGeometry(group.transform);
                _geometry.Add(group, geometry);
            }
            return geometry;
        }

        // We can't use a dictionary here (Unity L)
        [SerializeField]
        private List<NoteTypePair> _noteGroups;

        private HiHatSustainVisual _splashTrail;
        private SustainLine _normalSustain;
        private SustainLine _openSustain;
        private SustainLine _activeSustain;
        private readonly Dictionary<Material, Material> _materialDefaults = new();

        public void EnableFromPool()
        {
            if (_materialDefaults.Count == 0)
            {
                foreach (var renderer in GetComponentsInChildren<MeshRenderer>(true))
                {
                    foreach (var material in renderer.materials)
                    {
                        if (!_materialDefaults.ContainsKey(material))
                            _materialDefaults.Add(material, new Material(material));
                    }
                }
            }
            // Capture and restore theme-authored transforms before each pooled use.
            // This keeps repeated layout/model changes from accumulating scale or offset.
            foreach (var noteGroup in _noteGroups)
            {
                if (!_authoredGroupScales.ContainsKey(noteGroup.Group))
                {
                    _authoredGroupScales.Add(noteGroup.Group, noteGroup.Group.transform.localScale);
                    _authoredGroupPositions.Add(noteGroup.Group, noteGroup.Group.transform.localPosition);
                }
                Geometry(noteGroup.Group).Reset(noteGroup.Group.transform);
                noteGroup.Group.transform.localScale = _authoredGroupScales[noteGroup.Group];
                noteGroup.Group.transform.localPosition = _authoredGroupPositions[noteGroup.Group];
                noteGroup.Group.SetActive(false);
            }

            // Find the correct note group, with hierarchical fallback for
            // cymbal variants (CymbalAccent/CymbalGhost → Cymbal → Normal)
            var initialType = NoteRef.EliteDescriptor is { ModelType: ThemeNoteType.DedicatedLaneKick }
                ? ThemeNoteType.DedicatedLaneKick : NoteRef.NoteType;
            _currentNoteGroup = FindNoteGroup(initialType,
                NoteRef.ForceStarPower ?? FakeTrackPlayer.ForceStarPowerNotes);

            if (!NoteRef.CenterNote)
            {
                // Set the position. If the game mode provides explicit X positions
                // (e.g. piano-key spacing for pro keys, 3-lane layout for six-fret),
                // use those; otherwise fall back to the uniform lane formula.
                var info = FakeTrackPlayer.CurrentGameModeInfo;
                float x;
                if (info.NoteXPositions is { Length: > 0 } positions
                    && NoteRef.Fret >= 0 && NoteRef.Fret < positions.Length)
                {
                    x = positions[NoteRef.Fret];
                }
                else
                {
                    int fretCount = info.LaneCount;
                    x = TrackPlayer.TRACK_WIDTH / fretCount * NoteRef.Fret
                        - TrackPlayer.TRACK_WIDTH / 2f - 1f / fretCount;
                }
                transform.localPosition = new Vector3(x, 0f, 0f);
            }
            else
            {
                // Set the position
                transform.localPosition = Vector3.zero;
            }

            _currentNoteGroup.SetActive(true);
            _currentNoteGroup.Initialize();

            // Open HOPO notes have EmissionAddition: 1 in the prefab which
            // washes the color to white. Reset it so the dedicated color shows.
            if (NoteRef.NoteType == ThemeNoteType.OpenHOPO)
            {
                _currentNoteGroup.ResetEmissionAddition();
            }

            if (NoteRef.SustainDuration > 0)
            {
                ref var line = ref (NoteRef.CenterNote ? ref _openSustain : ref _normalSustain);
                if (line == null)
                {
                    line = Instantiate(FakeTrackPlayer.SustainTemplate(NoteRef.CenterNote), transform, false);
                    line.gameObject.layer = gameObject.layer;
                }
                gameObject.SetActive(true);
                line.gameObject.SetActive(true);
                line.Initialize((float)NoteRef.SustainDuration * FakeTrackPlayer.NOTE_SPEED,
                    NoteRef.CenterNote ? _currentNoteGroup : null);
                _activeSustain = line;
            }

            // Force update position and other properties
            OnSettingChanged();
            Update();

            if (NoteRef != null) gameObject.SetActive(true);
        }

        private ThemeNoteType EliteModelType(ThemeNoteType type) => FakeTrackPlayer.UseCymbalModels ? type : type switch
        {
            ThemeNoteType.Cymbal or ThemeNoteType.OpenHiHat or ThemeNoteType.ClosedHiHat => ThemeNoteType.Normal,
            ThemeNoteType.CymbalAccent or ThemeNoteType.OpenHiHatAccent or ThemeNoteType.ClosedHiHatAccent => ThemeNoteType.Accent,
            ThemeNoteType.CymbalGhost or ThemeNoteType.OpenHiHatGhost or ThemeNoteType.ClosedHiHatGhost => ThemeNoteType.Ghost,
            _ => type
        };

        private ThemeNoteType ResolveEliteFlamType(FakeNoteData data, ThemeNoteType drumType)
        {
            if (data.EliteHandFlam &&
                ThemeNoteModelFallbacks.GetEliteFusedFlamType(drumType, data.EliteFlatFlam,
                    FakeTrackPlayer.FlamLayout, FakeTrackPlayer.UseVolumeCymbals) is { } fused &&
                _noteGroups.Exists(pair => pair.NoteType == fused && !pair.StarPower))
                return fused;
            return drumType;
        }

        private NoteGroup FindNoteGroup(ThemeNoteType type, bool starPower)
        {
            if (starPower)
            {
                var starPowerPair = _noteGroups.Find(i => i.NoteType == type && i.StarPower);
                if (starPowerPair.Group != null) return starPowerPair.Group;
            }
            // Try the exact regular type first
            var pair = _noteGroups.Find(i => i.NoteType == type && !i.StarPower);
            if (pair.Group != null) return pair.Group;

            if (EliteKickAppearance.OptionalTypes.Contains(type))
                return FindNoteGroup(EliteKickAppearance.IsDedicated(type)
                    ? ThemeNoteType.DedicatedLaneKick : ThemeNoteType.Kick, starPower);

            var ordinaryType = type switch
            {
                ThemeNoteType.OpenHiHat => ThemeNoteType.Cymbal,
                ThemeNoteType.OpenHiHatAccent => ThemeNoteType.CymbalAccent,
                ThemeNoteType.OpenHiHatGhost => ThemeNoteType.CymbalGhost,
                ThemeNoteType.ClosedHiHat => ThemeNoteType.Cymbal,
                ThemeNoteType.ClosedHiHatAccent => ThemeNoteType.CymbalAccent,
                ThemeNoteType.ClosedHiHatGhost => ThemeNoteType.CymbalGhost,
                ThemeNoteType.HatStomp or ThemeNoteType.HatSplash => ThemeNoteType.DedicatedLaneKick,
                _ => type
            };
            if (ordinaryType != type) return FindNoteGroup(ordinaryType, starPower);

            // Cymbal variants fall back to Cymbal before Normal
            if (type is ThemeNoteType.CymbalAccent or ThemeNoteType.CymbalGhost)
            {
                pair = _noteGroups.Find(i => i.NoteType == ThemeNoteType.Cymbal && !i.StarPower);
                if (pair.Group != null) return pair.Group;
            }

            // Final fallback: Normal
            return _noteGroups.Find(i => i.NoteType == ThemeNoteType.Normal && !i.StarPower).Group;
        }

        internal static void GetEliteLayoutRegion(EliteDrumsResolvedLayout layout, string source, bool cymbal,
            bool lefty, bool offset, bool paired, out float center, out float width)
        {
            int laneIndex = layout.SourceToLane[source];
            var lane = layout.Lanes[laneIndex];
            width = layout.GetLaneWidth(laneIndex, TrackPlayer.TRACK_WIDTH);
            center = layout.GetLaneX(laneIndex, TrackPlayer.TRACK_WIDTH, lefty);

            // Only a saved lane containing both a drum and cymbal gets separate preview
            // regions, matching gameplay's layout geometry when paired gems are offset.
            if (paired && lane.Kind == EliteDrumsLayoutSlotKind.Ordinary && lane.EffectiveIds.Count == 2)
            {
                YARG.Gameplay.Visuals.EliteDrumsRuntimeGeometry.GetPairRegion(center, width, cymbal,
                    lefty, offset, out center, out width);
            }
        }

        public void OnSettingChanged()
        {
            foreach (var group in _noteGroups) Geometry(group.Group);
            foreach (var companion in _flamCompanions.Values) companion.SetActive(false);
            foreach (var pair in _geometry) pair.Value.Reset(pair.Key.transform);
            var colorProfile = FakeTrackPlayer.ColorProfile;
            var highwayPreset = FakeTrackPlayer.HighwayPreset;

            // Update color
            var info = FakeTrackPlayer.CurrentGameModeInfo;
            var useStarPower = NoteRef.ForceStarPower ?? FakeTrackPlayer.ForceStarPowerNotes;
            bool dedicatedEliteKick = NoteRef.EliteDescriptor is { Role: EliteDrumsColorRole.Kick or EliteDrumsColorRole.DoubleKick } &&
                info.EliteLayout is { KickMode: not EliteDrumsLayoutKickMode.Bars };
            var selectedType = NoteRef.NoteType;
            if (dedicatedEliteKick && !EliteKickAppearance.IsDedicated(selectedType))
                selectedType = EliteKickAppearance.Select(selectedType == ThemeNoteType.KickAccent,
                    selectedType == ThemeNoteType.KickGhost, false, true);
            if (NoteRef.EliteDescriptor != null) selectedType = EliteModelType(selectedType);
            if (FakeTrackPlayer.SelectedGameMode is GameMode.FourLaneDrums or GameMode.FiveLaneDrums &&
                !FakeTrackPlayer.UseCymbalModels)
            {
                selectedType = selectedType switch
                {
                    ThemeNoteType.Cymbal => ThemeNoteType.Normal,
                    ThemeNoteType.CymbalGhost => ThemeNoteType.Ghost,
                    ThemeNoteType.CymbalAccent => ThemeNoteType.Accent,
                    _ => selectedType
                };
            }
            var resolvedType = ResolveEliteFlamType(NoteRef, selectedType);
            bool fusedEliteFlam = resolvedType != selectedType;
            selectedType = resolvedType;
            var selectedGroup = FindNoteGroup(selectedType, useStarPower);
            selectedGroup.SetFlatFlamMarker(NoteRef.EliteHandFlam && NoteRef.EliteFlatFlam);
            if (selectedGroup != _currentNoteGroup)
            {
                _currentNoteGroup.SetActive(false);
                _currentNoteGroup = selectedGroup;
                _currentNoteGroup.SetActive(true);
                _currentNoteGroup.Initialize();
                if (NoteRef.NoteType == ThemeNoteType.OpenHOPO)
                {
                    _currentNoteGroup.ResetEmissionAddition();
                }
            }

            // Guitar lefty flip reverses the color order (Green<->Orange, Red<->Blue)
            // without moving notes: look up the mirrored fret's color, but keep the
            // note's own fret (and thus its lane position).
            FakeNoteData colorRef = NoteRef;
            if (FakeTrackPlayer.LeftyFlip
                && FakeTrackPlayer.SelectedGameMode == GameMode.FiveFretGuitar
                && !NoteRef.CenterNote)
            {
                colorRef = new FakeNoteData
                {
                    Time = NoteRef.Time,
                    Fret = 6 - NoteRef.Fret,
                    CenterNote = NoteRef.CenterNote,
                    NoteType = NoteRef.NoteType
                };
            }

            var color = NoteRef.EliteDescriptor is { Role: EliteDrumsColorRole.KickFlam }
                ? (useStarPower ? colorProfile.EliteDrums.GetNoteStarPowerColor(EliteDrumsColorRole.KickFlam)
                    : colorProfile.EliteDrums.GetNoteColor(EliteDrumsColorRole.KickFlam)).ToUnityColor()
                : useStarPower && info.NoteStarPowerColorProvider is not null
                    ? info.NoteStarPowerColorProvider(colorProfile, colorRef)
                    : info.NoteColorProvider(colorProfile, colorRef);

            // Open HOPO notes use a dedicated color (the prefab's
            // EmissionAddition: 1 washes to white by default)
            if (NoteRef.NoteType == ThemeNoteType.OpenHOPO &&
                FakeTrackPlayer.SelectedGameMode == GameMode.FiveFretGuitar)
            {
                color = (useStarPower
                    ? colorProfile.FiveFretGuitar.OpenHopoNoteStarPower
                    : colorProfile.FiveFretGuitar.OpenHopoNote).ToUnityColor();
            }

            // Miss is the highest-priority preview override.
            if (NoteRef.ForceMiss)
            {
                color = (FakeTrackPlayer.SelectedGameMode switch
                {
                    GameMode.EliteDrums => colorProfile.EliteDrums.Miss,
                    GameMode.FiveFretGuitar => colorProfile.FiveFretGuitar.Miss,
                    GameMode.FourLaneDrums  => colorProfile.FourLaneDrums.Miss,
                    GameMode.FiveLaneDrums  => colorProfile.FiveLaneDrums.Miss,
                    GameMode.ProKeys        => FakeTrackPlayer.UseFiveLaneKeys
                        ? colorProfile.FiveFretGuitar.Miss
                        : colorProfile.ProKeys.Miss,
                    _ => colorProfile.FiveFretGuitar.Miss,
                }).ToUnityColor();
            }

            // Override dark-strip emission for tap and ghost notes from the
            // color profile. These note types have a strip material with
            // EmissionMultiplier 0 in the prefab; the user can boost it.
            float stripEmission = GetStripEmission(
                FakeTrackPlayer.SelectedGameMode, NoteRef.NoteType, colorProfile);
            if (stripEmission >= 0f)
            {
                _currentNoteGroup.OverrideZeroEmission(stripEmission);
            }

            if (FakeTrackPlayer.SelectedGameMode == GameMode.FiveFretGuitar ||
                FakeTrackPlayer.SelectedGameMode == GameMode.ProKeys && FakeTrackPlayer.UseFiveLaneKeys)
                _currentNoteGroup.SetFiveFretGlow(colorProfile.FiveFretGuitar, useStarPower);
            if (NoteRef.EliteDescriptor is { Role: EliteDrumsColorRole.Kick or EliteDrumsColorRole.DoubleKick or EliteDrumsColorRole.KickFlam })
                _currentNoteGroup.SetKickBeamColorLift(colorProfile.EliteDrums, useStarPower,
                    NoteRef.EliteDescriptor.Value.Role == EliteDrumsColorRole.DoubleKick, FakeTrackPlayer.LeftyFlip);
            if (NoteRef.CenterNote && FakeTrackPlayer.SelectedGameMode is GameMode.FourLaneDrums or GameMode.FiveLaneDrums)
            {
                bool five = FakeTrackPlayer.SelectedGameMode == GameMode.FiveLaneDrums;
                int secondFret = five ? (int) ColorProfile.FiveLaneDrumsFret.DoubleKick : (int) ColorProfile.FourLaneDrumsFret.DoubleKick;
                _currentNoteGroup.SetKickBeamColorLift(five ? colorProfile.FiveLaneDrums : colorProfile.FourLaneDrums,
                    useStarPower, NoteRef.Fret == secondFret, FakeTrackPlayer.LeftyFlip);
            }
            float accentGlow = FakeTrackPlayer.SelectedGameMode switch
            {
                GameMode.FourLaneDrums => colorProfile.FourLaneDrums.AccentGlowPercent,
                GameMode.FiveLaneDrums => colorProfile.FiveLaneDrums.AccentGlowPercent,
                _ => colorProfile.EliteDrums.AccentGlowPercent
            };
            if (NoteRef.EliteDescriptor.HasValue || selectedType is ThemeNoteType.Accent or ThemeNoteType.CymbalAccent)
                _currentNoteGroup.SetAccentGlow(accentGlow, classicDrums: FakeTrackPlayer.SelectedGameMode is GameMode.FourLaneDrums or GameMode.FiveLaneDrums);
            if (FakeTrackPlayer.SelectedGameMode == GameMode.EliteDrums)
                _currentNoteGroup.SetEliteGhostStrip(colorProfile.EliteDrums.GhostStripEmission);
            _currentNoteGroup.SetColorWithEmission(color, color);
            _currentNoteGroup.ConfigureOpenHatGlow(FakeTrackPlayer.OpenHatGlow, FakeTrackPlayer.OpenHatPulsesPerQuarter, preview: true, leftyFlip: FakeTrackPlayer.LeftyFlip);
            if (NoteRef.EliteDescriptor == null && NoteRef.CenterNote &&
                FakeTrackPlayer.SelectedGameMode is GameMode.FourLaneDrums or GameMode.FiveLaneDrums &&
                (selectedType is ThemeNoteType.KickFlam or ThemeNoteType.DedicatedLaneKickFlam) && _currentNoteGroup.HasKickFlamColors)
            {
                var secondary = FakeTrackPlayer.SelectedGameMode == GameMode.FourLaneDrums
                    ? useStarPower ? colorProfile.FourLaneDrums.DoubleKickStarpower : colorProfile.FourLaneDrums.DoubleKickNote
                    : useStarPower ? colorProfile.FiveLaneDrums.DoubleKickStarpower : colorProfile.FiveLaneDrums.DoubleKickNote;
                _currentNoteGroup.SetKickFlamColors(color, NoteRef.ForceMiss ? color : secondary.ToUnityColor(), FakeTrackPlayer.LeftyFlip);
            }
            if (NoteRef.EliteDescriptor is { Role: EliteDrumsColorRole.KickFlam } && _currentNoteGroup.HasKickFlamColors)
            {
                var (lower, upper) = EliteKickAppearance.FlamColors(colorProfile.EliteDrums,
                    useStarPower, NoteRef.ForceMiss);
                _currentNoteGroup.SetKickFlamColors(lower.ToUnityColor(), upper.ToUnityColor(), FakeTrackPlayer.LeftyFlip);
            }

            // Six-fret note models share materials with the barre models, so
            // standard up/down notes need their secondary color set to the same
            // color as the primary. A barre combines the black and white fret of
            // a lane pair: primary black, secondary white. Lefty flip swaps rows.
            var sustainColor = color;
            if (FakeTrackPlayer.SelectedGameMode == GameMode.SixFretGuitar)
            {
                bool isBarre = NoteRef.NoteType is ThemeNoteType.SixFretBarre
                    or ThemeNoteType.SixFretBarreTap or ThemeNoteType.SixFretBarreHOPO;
                bool isUp = NoteRef.NoteType is ThemeNoteType.SixFretUp
                    or ThemeNoteType.SixFretUpHOPO or ThemeNoteType.SixFretUpTap;
                bool isDown = NoteRef.NoteType is ThemeNoteType.SixFretDown
                    or ThemeNoteType.SixFretDownHOPO or ThemeNoteType.SixFretDownTap;

                if (isUp || isDown || isBarre)
                {
                    if (FakeTrackPlayer.LeftyFlip)
                    {
                        (isUp, isDown) = (isDown, isUp);
                    }

                    bool isBlack = isUp || isBarre;
                    var primary = (useStarPower
                        ? isBlack
                            ? colorProfile.SixFretGuitar.BlackNoteStarPower
                            : colorProfile.SixFretGuitar.WhiteNoteStarPower
                        : isBlack
                            ? colorProfile.SixFretGuitar.BlackNote
                            : colorProfile.SixFretGuitar.WhiteNote).ToUnityColor();
                    var secondary = primary;
                    if (isBarre)
                    {
                        secondary = (useStarPower
                            ? isBlack
                                ? colorProfile.SixFretGuitar.WhiteNoteStarPower
                                : colorProfile.SixFretGuitar.BlackNoteStarPower
                            : isBlack
                                ? colorProfile.SixFretGuitar.WhiteNote
                                : colorProfile.SixFretGuitar.BlackNote).ToUnityColor();
                    }

                    if (NoteRef.ForceMiss)
                    {
                        primary = color;
                    }

                    _currentNoteGroup.SetColorWithEmission(primary, primary);
                    _currentNoteGroup.SetSecondaryColor(secondary, secondary);
                    sustainColor = primary;
                    if (_activeSustain != null) _activeSustain.SetSecondaryColor(secondary);
                }
            }

            if (_activeSustain != null)
                _activeSustain.SetState(NoteRef.ForceMiss ? SustainState.Missed : SustainState.Waiting, sustainColor);

            // Set metal color
            var metalColor = (FakeTrackPlayer.SelectedGameMode switch
            {
                GameMode.EliteDrums => colorProfile.EliteDrums.GetMetalColor(useStarPower),
                GameMode.FiveFretGuitar => colorProfile.FiveFretGuitar.GetMetalColor(useStarPower),
                GameMode.SixFretGuitar => colorProfile.SixFretGuitar.GetMetalColor(useStarPower),
                GameMode.FourLaneDrums  => colorProfile.FourLaneDrums.GetMetalColor(useStarPower),
                GameMode.FiveLaneDrums  => colorProfile.FiveLaneDrums.GetMetalColor(useStarPower),
                GameMode.ProKeys        => FakeTrackPlayer.UseFiveLaneKeys
                    ? colorProfile.FiveFretGuitar.GetMetalColor(useStarPower)
                    : colorProfile.ProKeys.GetMetalColor(useStarPower),
                _ => colorProfile.FiveFretGuitar.GetMetalColor(false),
            }).ToUnityColor();
            _currentNoteGroup.SetDrumHeadColor(colorProfile.EliteDrums);
            _currentNoteGroup.SetMetalColor(metalColor);

            // Update height
            float width = NoteRef.EliteDescriptor?.Width ?? 1f;
            bool layoutPedal = NoteRef.EliteDescriptor is { Role: EliteDrumsColorRole.Stomp or EliteDrumsColorRole.Splash } &&
                info.EliteLayout != null;
            float pedalCenter = 0f;
            float pedalWidth = 0f;
            int pedalSections = 0;
            var eliteLayout = info.EliteLayout;
            float highwayWidth = info.HighwayWidth;
            _strikeOffset = 0f;
            var rows = FakeTrackPlayer.PreviewRows;
            var boundaries = FakeTrackPlayer.PreviewEdges(NoteRef.Time) ?? eliteLayout?.GetRestingEdges(FakeTrackPlayer.LeftyFlip);
            bool hasPedalCut = NoteRef.EliteKickHasPedal && eliteLayout?.KickMode == EliteDrumsLayoutKickMode.Bars;
            if (layoutPedal || hasPedalCut)
            {
                int column = info.EliteLayout.SourceToLane["hi-hat"];
                if (FakeTrackPlayer.LeftyFlip) column = info.LaneCount - 1 - column;
                pedalSections = EliteDrumsRuntimeGeometry.GetPedalRegion(column, info.LaneCount,
                    highwayWidth, out pedalCenter, out pedalWidth, rows == null ? boundaries : null);
                if (rows != null && rows.TryGetHand((int)YARG.Core.Chart.EliteDrumNote.EliteDrumPad.HiHat, NoteRef.Time, out var hat))
                {
                    (pedalCenter, pedalWidth) = rows.GetPedalFootprint(hat);
                    pedalSections = 3;
                }
                if (layoutPedal) width = 1f;
            }
            transform.localScale = new Vector3(width, highwayPreset.NoteHeight, 1f);
            if (info.LaneCount > 0 && FakeTrackPlayer.SelectedGameMode == GameMode.EliteDrums &&
                selectedType is ThemeNoteType.Kick or ThemeNoteType.KickAccent or ThemeNoteType.KickGhost or
                    ThemeNoteType.KickFlam or ThemeNoteType.KickFlamAccent or ThemeNoteType.KickFlamGhost)
                _currentNoteGroup.ConfigureKickLanes(info.LaneCount, boundaries);
            if (NoteRef.ClassicHandFlam && !NoteRef.CenterNote && info.LaneCount > 0 &&
                FakeTrackPlayer.SelectedGameMode is GameMode.FourLaneDrums or GameMode.FiveLaneDrums)
            {
                var ownGeometry = Geometry(_currentNoteGroup);
                if (!_flamCompanions.TryGetValue(_currentNoteGroup, out var companion))
                {
                    ownGeometry.Reset(_currentNoteGroup.transform);
                    companion = Instantiate(_currentNoteGroup, transform);
                    _flamCompanions.Add(_currentNoteGroup, companion);
                    Geometry(companion);
                }
                float center = transform.localPosition.x;
                bool cymbal = selectedType is ThemeNoteType.Cymbal or ThemeNoteType.CymbalAccent or ThemeNoteType.CymbalGhost;
                EliteDrumsRuntimeGeometry.FitPairWithAuthoredWidth(ownGeometry, _currentNoteGroup.transform,
                    Geometry(companion), companion.transform, info.LaneCount, center,
                    TrackPlayer.TRACK_WIDTH / info.LaneCount, center, !NoteRef.ClassicFlatFlam,
                    FakeTrackPlayer.FlamLayout, cymbal, FakeTrackPlayer.LeftyFlip,
                    TrackPlayer.TRACK_WIDTH / (FakeTrackPlayer.SelectedGameMode == GameMode.FiveLaneDrums ? 5f : 4f));
                companion.SetActive(true);
                companion.InitializeFlamCompanion();
                if (stripEmission >= 0f) companion.OverrideZeroEmission(stripEmission);
                companion.SetAccentGlow(accentGlow, classicDrums: true);
                companion.SetColorWithEmission(color, color);
                companion.ConfigureOpenHatGlow(FakeTrackPlayer.OpenHatGlow, FakeTrackPlayer.OpenHatPulsesPerQuarter, preview: true, leftyFlip: FakeTrackPlayer.LeftyFlip);
                companion.SetDrumHeadColor(colorProfile.EliteDrums);
                companion.SetMetalColor(metalColor);
            }
            if (NoteRef.EliteDescriptor == null && NoteRef.CenterNote && selectedType == ThemeNoteType.KickFlam &&
                info.LaneCount > 0 && FakeTrackPlayer.SelectedGameMode is GameMode.FourLaneDrums or GameMode.FiveLaneDrums)
            {
                var split = _currentNoteGroup.GetComponentInChildren<ClassicKickFlamVisual>(true);
                if (!FiestaKickSlices.TryConfigureClassicFlam(_currentNoteGroup, transform.parent, TrackPlayer.TRACK_WIDTH,
                    info.LaneCount, NoteRef.ClassicFirstHandColumn, NoteRef.ClassicSecondHandColumn, FakeTrackPlayer.LeftyFlip) &&
                    split != null)
                {
                    var endpoints = ClassicKickFlamLayout.GetInnerColumns(info.LaneCount,
                        NoteRef.ClassicFirstHandColumn, NoteRef.ClassicSecondHandColumn,
                        FakeTrackPlayer.SelectedGameMode == GameMode.FiveLaneDrums, FakeTrackPlayer.LeftyFlip);
                    float pitch = TrackPlayer.TRACK_WIDTH / info.LaneCount;
                    split.Configure(transform.parent, TrackPlayer.TRACK_WIDTH,
                        endpoints.Left * pitch - TrackPlayer.TRACK_WIDTH * .5f,
                        endpoints.Right * pitch - TrackPlayer.TRACK_WIDTH * .5f);
                }
            }
            if (NoteRef.EliteDescriptor is { } elite)
            {
                var authoredScale = _authoredGroupScales[_currentNoteGroup];
                _currentNoteGroup.transform.localScale = authoredScale;
                _currentNoteGroup.transform.localPosition = _authoredGroupPositions[_currentNoteGroup];
                float? fittedWidth = !Mathf.Approximately(highwayWidth, TrackPlayer.TRACK_WIDTH) &&
                    elite.IsBar && !layoutPedal && info.EliteLayout?.KickMode == EliteDrumsLayoutKickMode.Bars
                    ? highwayWidth : (float?)null;
                int handLane = -1;
                float? seatWidth = null;
                bool weighted = false;
                float x = elite.IsBar
                    ? layoutPedal
                        ? pedalCenter
                        : info.EliteLayout is { KickMode: EliteDrumsLayoutKickMode.Split } barLayout
                            ? (elite.Role == EliteDrumsColorRole.DoubleKick
                                ? barLayout.GetSourceX("kick2", highwayWidth, FakeTrackPlayer.LeftyFlip)
                                : barLayout.GetSourceX("kick1", highwayWidth, FakeTrackPlayer.LeftyFlip))
                            : 0f
                    : TrackPlayer.TRACK_WIDTH / info.LaneCount * elite.Fret
                    - TrackPlayer.TRACK_WIDTH / 2f - 1f / info.LaneCount;
                if ((dedicatedEliteKick || elite.DedicatedLaneSource != null) && info.EliteLayout is { } kickLayout)
                {
                    string source = elite.DedicatedLaneSource ?? (kickLayout.KickMode == EliteDrumsLayoutKickMode.Combined
                        ? "kick" : elite.Role == EliteDrumsColorRole.DoubleKick ? "kick2" : "kick1");
                    int lane = kickLayout.SourceToLane[source];
                    x = kickLayout.GetLaneX(lane, highwayWidth, FakeTrackPlayer.LeftyFlip);
                    float laneWidth = kickLayout.GetLaneWidth(lane, highwayWidth);
                    transform.localScale = transform.localScale.WithX(1f);
                    float depthScale = EliteDrumsRuntimeGeometry.GetDedicatedKickDepthScale(kickLayout, kickLayout.GrowHighway, laneWidth);
                    if (kickLayout.FitGemsToFret)
                        laneWidth *= EliteDrumsRuntimeGeometry.FIT_FRACTION;
                    transform.localScale = Vector3.Scale(transform.localScale, new Vector3(1f, depthScale, depthScale));
                    fittedWidth = laneWidth;
                }
                else if (elite.Role == EliteDrumsColorRole.Wildcard)
                {
                    x = 0f;
                    fittedWidth = highwayWidth;
                }
                if (info.EliteLayout != null && !elite.IsBar && info.LaneCount > 0)
                {
                    string source = elite.Role switch
                    {
                        EliteDrumsColorRole.Snare or EliteDrumsColorRole.HandFlam => "snare",
                        EliteDrumsColorRole.HatIndifferent or EliteDrumsColorRole.HatOpen or EliteDrumsColorRole.HatClosed => "hi-hat",
                        EliteDrumsColorRole.Tom1 => "tom1",
                        EliteDrumsColorRole.Tom2 => "tom2",
                        EliteDrumsColorRole.Tom3 => "tom3",
                        EliteDrumsColorRole.LeftCrash => "left-crash",
                        EliteDrumsColorRole.Ride => "ride",
                        EliteDrumsColorRole.RightCrash => "right-crash",
                        _ => null
                    };
                    if (source != null)
                    {
                        // Mirror the lane first, like the gameplay highway ordering, then
                        // Obtain the resolved lane before the measured pair fit below.
                        handLane = info.EliteLayout.SourceToLane[source];
                        x = info.EliteLayout.GetLaneX(handLane, highwayWidth, FakeTrackPlayer.LeftyFlip);
                        weighted = EliteDrumsRuntimeGeometry.UsesWeightedGemLayout(info.EliteLayout, info.EliteLayout.GrowHighway);
                        float pairWidth = weighted ? EliteDrumsRuntimeGeometry.AUTHORED_FRET_WIDTH :
                            info.EliteLayout.GetLaneWidth(handLane, highwayWidth);
                        if (rows != null && rows.TryGetHand(FakeTrackPlayer.PreviewPad(elite.Role), NoteRef.Time, out var seat))
                        {
                            weighted = false;
                            x = seat.Center;
                            pairWidth = seat.Width;
                            seatWidth = seat.Width;
                            _strikeOffset = rows.StrikeOffsetFor(FakeTrackPlayer.PreviewPad(elite.Role));
                        }
                        else if (FakeTrackPlayer.EliteHighwayProfile != null && boundaries != null)
                        {
                            int col = FakeTrackPlayer.LeftyFlip ? info.LaneCount - 1 - handLane : handLane;
                            x = ((boundaries[col] + boundaries[col + 1]) * .5f - .5f) * highwayWidth;
                            seatWidth = (boundaries[col + 1] - boundaries[col]) * highwayWidth;
                        }
                        // Match live gems: resize the authored model from its five-lane baseline,
                        // while the wrapper retains only the descriptor's model width.
                        transform.localScale = transform.localScale.WithX(elite.Width);
                        float factor = EliteDrumsRuntimeGeometry.GetAuthoredLaneScale(pairWidth,
                            TrackPlayer.TRACK_WIDTH / 5f);
                        _currentNoteGroup.transform.localScale = new Vector3(
                            authoredScale.x * factor, authoredScale.y, authoredScale.z);
                    }
                }
                else if (FakeTrackPlayer.LeftyFlip && !elite.IsBar)
                {
                    x = -x;
                }
                float offset = dedicatedEliteKick || weighted ? 0f : elite.Offset;
                if (elite.Width == 2f / 3f && info.EliteLayout != null)
                    offset *= info.EliteLayout.GetLaneWidth(TrackPlayer.TRACK_WIDTH) /
                        (TrackPlayer.TRACK_WIDTH / 5f);
                if ((elite.Role is EliteDrumsColorRole.Stomp or EliteDrumsColorRole.Splash) &&
                    info.EliteLayout != null)
                    offset = 0f;
                transform.localPosition = transform.localPosition.WithX(x + offset);
                // Fit only after the wrapper reaches its final X; moving it afterward
                // would move the renderer bounds away from their fitted center.
                var kickSlices = elite.IsBar && eliteLayout?.KickMode == EliteDrumsLayoutKickMode.Bars &&
                    elite.Role is EliteDrumsColorRole.Kick or EliteDrumsColorRole.DoubleKick or EliteDrumsColorRole.KickFlam
                    ? _currentNoteGroup.GetComponentInChildren<FiestaKickSlices>(true) : null;
                if (kickSlices == null && fittedWidth is { } targetModelWidth)
                {
                    float parentScale = Mathf.Abs(transform.parent.lossyScale.x);
                    float targetCenter = transform.parent.TransformPoint(new Vector3(x, 0f, 0f)).x;
                    FitCurrentModelWidth(targetModelWidth * parentScale, targetCenter);
                }
                if (kickSlices != null)
                {
                    int hands = 0;
                    for (int column = 0; column < info.LaneCount; column++)
                        if ((NoteRef.EliteKickHandColumns & (1 << column)) != 0)
                            hands |= 1 << (FakeTrackPlayer.LeftyFlip ? info.LaneCount - 1 - column : column);
                    if (rows != null) hands = NoteRef.EliteKickHandColumns;
                    float left = pedalCenter - pedalWidth * .5f, right = pedalCenter + pedalWidth * .5f;
                    float gapLeft = 0f, gapRight = 0f;
                    bool hasGap = elite.Role == EliteDrumsColorRole.KickFlam &&
                        FiestaKickPlacement.FindFlamGap(boundaries?.Length - 1 ?? info.LaneCount, boundaries, highwayWidth, FakeTrackPlayer.LeftyFlip,
                            hands, hasPedalCut, left, right, out gapLeft, out gapRight);
                    kickSlices.Configure(transform.parent, highwayWidth, hasPedalCut, left, right, hasGap, gapLeft, gapRight);
                }
                if (info.EliteLayout != null &&
                    elite.Role is EliteDrumsColorRole.Stomp or EliteDrumsColorRole.Splash)
                {
                    var renderedTransform = _currentNoteGroup.transform;
                    if (info.LaneCount > 0)
                    {
                        _currentNoteGroup.ConfigurePedalSections(pedalSections);
                        float targetWidth = pedalWidth * Mathf.Abs(transform.parent.lossyScale.x);
                        float targetCenter = transform.parent.TransformPoint(new Vector3(x, 0f, 0f)).x;
                        FitCurrentModelWidth(targetWidth, targetCenter);
                        if (NoteRef.SplashDuration > 0)
                        {
                            if (_splashTrail == null)
                            {
                                var trail = new GameObject("Preview splash") { layer = gameObject.layer };
                                trail.transform.SetParent(transform, false);
                                _splashTrail = trail.AddComponent<HiHatSustainVisual>();
                            }
                            _splashTrail.gameObject.SetActive(true);
                            _splashTrail.PreviewSplash(pedalWidth, (float)NoteRef.SplashDuration * FakeTrackPlayer.NOTE_SPEED, color);
                        }
                    }
                    double tickDuration = 1d / (120d * 480d / 60d);
                    renderedTransform.localPosition = renderedTransform.localPosition.WithZ(
                        _currentNoteGroup.PedalStrikeAligned ? 0f :
                            EliteDrumsRuntimeGeometry.GetVisualLeadOffset((float) FakeTrackPlayer.NOTE_SPEED, tickDuration));
                }
                bool splitEliteFlam = NoteRef.EliteHandFlam && !fusedEliteFlam;
                if (info.EliteLayout != null && (fusedEliteFlam || splitEliteFlam || rows == null && NoteRef.ElitePairPartner != null))
                {
                    transform.localScale = transform.localScale.WithX(1f);
                    float center = weighted ? 0f : transform.localPosition.x;
                    float laneWidth = weighted ? EliteDrumsRuntimeGeometry.AUTHORED_FRET_WIDTH : seatWidth ?? info.EliteLayout.GetLaneWidth(TrackPlayer.TRACK_WIDTH);
                    var ownGeometry = Geometry(_currentNoteGroup);
                    if (splitEliteFlam)
                    {
                        if (!_flamCompanions.TryGetValue(_currentNoteGroup, out var companion))
                        {
                            ownGeometry.Reset(_currentNoteGroup.transform);
                            companion = Instantiate(_currentNoteGroup, transform);
                            _flamCompanions.Add(_currentNoteGroup, companion);
                            Geometry(companion);
                        }
                        EliteDrumsRuntimeGeometry.FitPair(ownGeometry, _currentNoteGroup.transform,
                            Geometry(companion), companion.transform, info.LaneCount, center, laneWidth,
                            center, !NoteRef.EliteFlatFlam, FakeTrackPlayer.FlamLayout,
                            _noteGroups.Exists(pair => pair.Group == _currentNoteGroup && pair.NoteType is
                                ThemeNoteType.Cymbal or ThemeNoteType.CymbalAccent or ThemeNoteType.CymbalGhost
                                or ThemeNoteType.OpenHiHat or ThemeNoteType.OpenHiHatAccent or ThemeNoteType.OpenHiHatGhost
                                or ThemeNoteType.ClosedHiHat or ThemeNoteType.ClosedHiHatAccent or ThemeNoteType.ClosedHiHatGhost),
                            FakeTrackPlayer.LeftyFlip);
                        companion.SetActive(true);
                        companion.InitializeFlamCompanion();
                        companion.SetAccentGlow(colorProfile.EliteDrums.AccentGlowPercent);
                        companion.SetEliteGhostStrip(colorProfile.EliteDrums.GhostStripEmission);
                        companion.SetColorWithEmission(color, color);
                        companion.ConfigureOpenHatGlow(FakeTrackPlayer.OpenHatGlow, FakeTrackPlayer.OpenHatPulsesPerQuarter, preview: true, leftyFlip: FakeTrackPlayer.LeftyFlip);
                        companion.SetDrumHeadColor(colorProfile.EliteDrums);
                        companion.SetMetalColor(metalColor);
                    }
                    else if (rows == null && !weighted && NoteRef.ElitePairPartner?.EliteDescriptor is { } partner)
                    {
                        bool partnerStar = NoteRef.ElitePairPartner.ForceStarPower ?? FakeTrackPlayer.ForceStarPowerNotes;
                        var partnerType = ResolveEliteFlamType(NoteRef.ElitePairPartner, EliteModelType(partner.ModelType));
                        var other = FindNoteGroup(partnerType, partnerStar);
                        bool cymbal = elite.Role is EliteDrumsColorRole.HatIndifferent or EliteDrumsColorRole.HatOpen
                            or EliteDrumsColorRole.HatClosed or EliteDrumsColorRole.LeftCrash
                            or EliteDrumsColorRole.Ride or EliteDrumsColorRole.RightCrash;
                        bool right = cymbal != FakeTrackPlayer.LeftyFlip;
                        EliteDrumsRuntimeGeometry.FitPair(Geometry(right ? other : _currentNoteGroup),
                            right ? null : _currentNoteGroup.transform,
                            Geometry(right ? _currentNoteGroup : other), right ? _currentNoteGroup.transform : null,
                            info.LaneCount, center, laneWidth, center, false);
                    }
                    else if (fusedEliteFlam)
                    {
                        EliteDrumsRuntimeGeometry.FitFusedFlam(ownGeometry, _currentNoteGroup.transform,
                            info.LaneCount, center, laneWidth, center);
                    }
                }
                if (weighted)
                {
                    float restWidth = info.EliteLayout.GetLaneWidth(handLane, highwayWidth);
                    float available = seatWidth ?? restWidth;
                    bool paired = NoteRef.ElitePairPartner?.EliteDescriptor != null;
                    float partnerWidth = 0f;
                    if (paired)
                    {
                        available *= .5f;
                        bool right = IsCymbal(elite.ModelType) != FakeTrackPlayer.LeftyFlip;
                        x += (right ? .5f : -.5f) * available;
                        var data = NoteRef.ElitePairPartner;
                        var single = EliteModelType(data.EliteDescriptor.Value.ModelType);
                        var resolved = ResolveEliteFlamType(data, single);
                        for (int v = 0; v < 2; v++)
                        {
                            var model = FitModel(resolved, v != 0);
                            float left, rightEdge;
                            if (data.EliteHandFlam && single == resolved)
                                EliteDrumsRuntimeGeometry.GetSplitBounds(model, info.LaneCount, data.EliteFlatFlam,
                                    FakeTrackPlayer.FlamLayout, IsCymbal(single), FakeTrackPlayer.LeftyFlip, out left, out rightEdge);
                            else model.Extents(1f, 0f, out left, out rightEdge);
                            partnerWidth = Mathf.Max(partnerWidth, rightEdge - left);
                        }
                    }
                    float min = float.PositiveInfinity, max = float.NegativeInfinity;
                    Geometry(_currentNoteGroup).EncapsulatePlacedX(_currentNoteGroup.transform, ref min, ref max);
                    if (splitEliteFlam)
                    {
                        var companion = _flamCompanions[_currentNoteGroup];
                        Geometry(companion).EncapsulatePlacedX(companion.transform, ref min, ref max);
                    }
                    float reference = info.EliteLayout.FitGemsToFret ? _fitReference.Width(info.EliteLayout.Lanes[handLane],
                        info.LaneCount, FakeTrackPlayer.FlamLayout, FakeTrackPlayer.UseVolumeCymbals, FakeTrackPlayer.UseCymbalModels,
                        FakeTrackPlayer.LeftyFlip, FitModel) : EliteDrumsRuntimeGeometry.AUTHORED_FRET_WIDTH;
                    if (!info.EliteLayout.FitGemsToFret && !paired && NoteRef.EliteHandFlam)
                    {
                        float half = (max - min) * .5f * restWidth / EliteDrumsRuntimeGeometry.AUTHORED_FRET_WIDTH;
                        float outside = (highwayWidth - restWidth) * .5f;
                        if (outside > 0f) x *= (highwayWidth * .5f - half) / outside;
                    }
                    transform.localScale = new Vector3(1f, highwayPreset.NoteHeight, 1f);
                    EliteDrumsRuntimeGeometry.PlaceWeightedGem(transform, info.EliteLayout, restWidth, reference, available,
                        x, min, max, partnerWidth, paired);
                }
            }
        }

        private static bool IsCymbal(ThemeNoteType type) => type is ThemeNoteType.Cymbal or ThemeNoteType.CymbalAccent
            or ThemeNoteType.CymbalGhost or ThemeNoteType.OpenHiHat or ThemeNoteType.OpenHiHatAccent or ThemeNoteType.OpenHiHatGhost
            or ThemeNoteType.ClosedHiHat or ThemeNoteType.ClosedHiHatAccent or ThemeNoteType.ClosedHiHatGhost;

        private void FitCurrentModelWidth(float targetWorldWidth, float targetWorldCenter)
        {
            var renderers = _currentNoteGroup.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return;
            float left = float.PositiveInfinity;
            float right = float.NegativeInfinity;
            foreach (var renderer in renderers)
            {
                left = Mathf.Min(left, renderer.bounds.min.x);
                right = Mathf.Max(right, renderer.bounds.max.x);
            }
            float currentWidth = right - left;
            float parentScale = Mathf.Abs(_currentNoteGroup.transform.parent.lossyScale.x);
            if (currentWidth <= 0f || parentScale <= 0f) return;

            float factor = targetWorldWidth / currentWidth;
            var groupTransform = _currentNoteGroup.transform;
            var scale = groupTransform.localScale;
            groupTransform.localScale = new Vector3(scale.x * factor, scale.y, scale.z);
            float currentCenter = (left + right) / 2f;
            float scaledCenter = groupTransform.position.x + (currentCenter - groupTransform.position.x) * factor;
            var position = groupTransform.localPosition;
            groupTransform.localPosition = new Vector3(position.x +
                (targetWorldCenter - scaledCenter) / parentScale, position.y, position.z);
        }

        protected void Update()
        {
            if (NoteRef != null && FakeTrackPlayer != null) RefreshPosition();
        }

        public void RefreshPosition()
        {
            float z =
                TrackPlayer.STRIKE_LINE_POS + _strikeOffset            // Shift origin to this row's strike line
                + (float) (NoteRef.Time - FakeTrackPlayer.PreviewTime) // Get time of note relative to now
                * FakeTrackPlayer.NOTE_SPEED;                          // Adjust speed (units/s)

            var cacheTransform = transform;
            cacheTransform.localPosition = cacheTransform.localPosition.WithZ(z);

            if (z + NoteRef.SustainDuration * FakeTrackPlayer.NOTE_SPEED < -4f)
            {
                ParentPool.Return(this);
            }
        }

        internal static float GetStripEmission(GameMode gameMode, ThemeNoteType noteType,
            ColorProfile colorProfile)
        {
            return noteType switch
            {
                ThemeNoteType.Tap => colorProfile.FiveFretGuitar.TapStripEmission / 100f,
                ThemeNoteType.Ghost or ThemeNoteType.CymbalGhost => gameMode switch
                {
                    GameMode.FourLaneDrums => colorProfile.FourLaneDrums.GhostStripEmission / 100f,
                    GameMode.FiveLaneDrums => colorProfile.FiveLaneDrums.GhostStripEmission / 100f,
                    _ => -1f,
                },
                _ => -1f,
            };
        }

        public void DisableIntoPool()
        {
            if (_activeSustain != null)
            {
                _activeSustain.gameObject.SetActive(false);
                _activeSustain = null;
            }
            if (_splashTrail != null) _splashTrail.gameObject.SetActive(false);
            foreach (var companion in _flamCompanions.Values) companion.SetActive(false);
            foreach (var pair in _geometry) pair.Value.Reset(pair.Key.transform);
            foreach (var pair in _noteGroups)
            {
                pair.Group.SetActive(false);
            }
            foreach (var pair in _materialDefaults)
            {
                pair.Key.CopyPropertiesFromMaterial(pair.Value);
            }
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
            transform.localScale = Vector3.one;
            _currentNoteGroup = null;
            NoteRef = null;
            FakeTrackPlayer = null;
            gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            foreach (var pair in _materialDefaults)
            {
                Destroy(pair.Key);
                Destroy(pair.Value);
            }
        }

        public static GameObject CreateFakeNoteFromTheme(ThemePreset themePreset, VisualStyle style) =>
            CreateFakeNoteForProfile(themePreset, style, YargProfile.DEFAULT_USE_VOLUME_CYMBALS);

        internal static GameObject CreateFakeNoteForProfile(ThemePreset themePreset, VisualStyle style, bool useVolumeCymbals,
            EliteFlatFlamStyle flatFlamStyle = EliteFlatFlamStyle.Classic)
        {
            bool realistic = themePreset == ThemePreset.Elite && themePreset.SupportedStyles.Contains(style);
            bool fiesta = themePreset == ThemePreset.FourteenNightFiesta && themePreset.SupportedStyles.Contains(style);
            var themeContainer = ThemeManager.Instance.GetThemeContainer(themePreset, style);
            var component = themeContainer.GetThemeComponent();
            var regular = component.GetNoteModelsForVisualStyle(style, false);
            var stars = component.GetNoteModelsForVisualStyle(style, true);
            if (style == VisualStyle.EliteDrums)
            {
                (regular, stars) = ThemeNoteModelFallbacks.ResolveEliteModels(regular, stars);
                if (themePreset.ForceVolumeCymbals || useVolumeCymbals) component.ApplyEliteVolumeCymbals(regular, stars);
                if (fiesta) FiestaPadFlamModels.Apply(flatFlamStyle, regular, stars);
                else if (!realistic) ThemeManager.Instance.ApplyCenterBandFlatFlams(themeContainer, flatFlamStyle, regular, stars);
            }
            else if (style is VisualStyle.FourLaneDrums or VisualStyle.FiveLaneDrums)
                (regular, stars) = ThemeNoteModelFallbacks.ResolveClassicDrumModels(regular, stars);
            if (realistic)
            {
                if (style is VisualStyle.FourLaneDrums or VisualStyle.FiveLaneDrums) component.ApplyEliteVolumeCymbals(regular, stars);
                EliteThemeModels.Apply(style, flatFlamStyle, regular, stars);
            }
            else if (fiesta && style is (VisualStyle.FiveFretGuitar or VisualStyle.FiveLaneKeys))
                FiestaStringModels.Apply(regular, stars);
            else if (fiesta)
            {
                FiestaPadModels.Apply(regular, stars, style);
                FiestaKickModels.Apply(regular, stars, style);
                FiestaCymbalModels.Apply(regular, stars, style);
            }
            var prefab = CreateFakeNoteFromModels(regular, stars);
            if (realistic && style is (VisualStyle.EliteDrums or VisualStyle.FourLaneDrums or VisualStyle.FiveLaneDrums))
                EliteShellPalette.ApplyCymbalRims(prefab);
            if (fiesta || realistic) FiestaNoteAppearance.Apply(prefab, realistic && style is not (VisualStyle.FiveFretGuitar or VisualStyle.FiveLaneKeys));
            if (style == VisualStyle.EliteDrums)
                NormalizeElitePreviewBars(prefab.GetComponent<FakeNote>());
            return prefab;
        }

        private static void NormalizeElitePreviewBars(FakeNote fake)
        {
            // Descriptor widths assume a full-highway baseline. Scale the
            // wrapper, keeping all author-edited model transforms intact.
            foreach (var pair in fake._noteGroups)
            {
                if (!EliteKickAppearance.IsKick(pair.NoteType) && pair.NoteType is not (
                    ThemeNoteType.HatStomp or ThemeNoteType.HatSplash or ThemeNoteType.Wildcard))
                    continue;
                var renderers = pair.Group.GetComponentsInChildren<MeshRenderer>(true);
                if (renderers.Length == 0) continue;
                var bounds = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
                if (bounds.size.x <= 0.00001f) continue;
                var scale = pair.Group.transform.localScale;
                scale.x *= TrackPlayer.TRACK_WIDTH / bounds.size.x;
                pair.Group.transform.localScale = scale;
            }
        }

        public static GameObject CreateFakeNoteFromModels(
            IReadOnlyDictionary<ThemeNoteType, GameObject> models,
            IReadOnlyDictionary<ThemeNoteType, GameObject> starPowerModels = null)
        {
            (models, starPowerModels) = ThemeNoteModelFallbacks.ResolveHiHatModels(models, starPowerModels);
            // Create GameObject
            var notePrefab = new GameObject("Note Prefab");
            notePrefab.transform.localPosition = Vector3.zero;
            var fakeNote = notePrefab.AddComponent<FakeNote>();

            // Create note groups
            fakeNote._noteGroups = new List<NoteTypePair>();
            foreach (var (type, gameObject) in models)
            {
                fakeNote._noteGroups.Add(new NoteTypePair
                {
                    NoteType = type,
                    Group = NoteGroup.CreateNoteGroupFromTheme(notePrefab.transform, gameObject)
                });
            }

            if (starPowerModels != null)
            {
                foreach (var (type, model) in starPowerModels)
                {
                    fakeNote._noteGroups.Add(new NoteTypePair
                    {
                        NoteType = type,
                        StarPower = true,
                        Group = NoteGroup.CreateNoteGroupFromTheme(notePrefab.transform, model)
                    });
                }
            }

            foreach (var pair in fakeNote._noteGroups)
            {
                pair.Group.SetActive(false);
            }

            // Set layer
            fakeNote.transform.SetLayerRecursive(LayerMask.NameToLayer("Settings Preview"));

            return notePrefab;
        }
    }
}
