using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using YARG.Core.Chart;
using YARG.Core.Game;
using YARG.Gameplay.Player;
using YARG.Gameplay.Visuals;
using YARG.Helpers.Extensions;
using YARG.Themes;
using static YARG.Core.Chart.EliteDrumNote;

namespace YARG.Settings.Preview
{
    public partial class FakeTrackPlayer
    {
        internal YargProfile EliteHighwayProfile { get; set; }
        internal EliteStaggeredRows PreviewRows { get; private set; }
        private FretArray _splitFrets;
        private EliteDrumsRollLayout _previewRoll;
        private EliteFretBoundaryDotVisual _previewDots;
        private ThemePreset _previewTheme;
        private readonly Dictionary<int, HighwayOrderingInfo> _previewOrdering = new();
        private readonly List<EliteDrumNote> _layoutOnsets = new();

        private void ConfigureEliteRows(EliteDrumsResolvedLayout layout)
        {
            if (EliteHighwayProfile == null) return;
            EliteDrumsPlayer.BuildFretOrdering(_previewOrdering, layout, LeftyFlip);
            PreviewRows = EliteHighwayStudy.CreateRows(EliteHighwayProfile.EliteRows, _previewOrdering,
                CurrentGameModeInfo.HighwayWidth, LeftyFlip, layout.KickMode == EliteDrumsLayoutKickMode.Bars);
            if (PreviewRows?.Count > 0)
            {
                if (_splitFrets == null)
                {
                    var root = new GameObject("Preview hand receptors");
                    root.transform.SetParent(_fretArray.transform, false);
                    _splitFrets = root.AddComponent<FretArray>();
                }
                _splitFrets.TrackWidth = CurrentGameModeInfo.HighwayWidth;
                _splitFrets.InitializeEliteRowEffects(PreviewRows.Ordering, PreviewRows.Count,
                    CreateEliteDrumsFretColorProvider(layout, ColorProfile.EliteDrums), _previewTheme);
                _fretArray.SetColumnVisibility(false);
                _splitFrets.transform.SetLayerRecursive(_fretArray.gameObject.layer);
            }
            ReplanEliteLayout();
        }

        internal static int PreviewPad(EliteDrumsColorRole role) => role switch
        {
            EliteDrumsColorRole.Snare or EliteDrumsColorRole.HandFlam => (int)EliteDrumPad.Snare,
            EliteDrumsColorRole.HatOpen or EliteDrumsColorRole.HatClosed or EliteDrumsColorRole.HatIndifferent => (int)EliteDrumPad.HiHat,
            EliteDrumsColorRole.Tom1 => (int)EliteDrumPad.Tom1,
            EliteDrumsColorRole.Tom2 => (int)EliteDrumPad.Tom2,
            EliteDrumsColorRole.Tom3 => (int)EliteDrumPad.Tom3,
            EliteDrumsColorRole.LeftCrash => (int)EliteDrumPad.LeftCrash,
            EliteDrumsColorRole.Ride => (int)EliteDrumPad.Ride,
            EliteDrumsColorRole.RightCrash => (int)EliteDrumPad.RightCrash,
            EliteDrumsColorRole.Stomp or EliteDrumsColorRole.Splash => (int)EliteDrumPad.HatPedal,
            EliteDrumsColorRole.Wildcard => (int)EliteDrumPad.Wildcard,
            _ => (int)EliteDrumPad.Kick
        };

        private void PlanPreviewChord(List<FakeNoteData> chord)
        {
            var layout = CurrentGameModeInfo.EliteLayout;
            if (layout == null || layout.Lanes.Count == 0) return;
            // Keep the recent passage for rapid-alternation and activity windows while the generator loops.
            _layoutOnsets.RemoveAll(note => note.Time < PreviewTime - 5d);
            foreach (var group in chord.Where(n => n.EliteDescriptor.HasValue).GroupBy(n => n.Time))
            {
                EliteDrumNote parent = null;
                foreach (var data in group)
                {
                    var role = data.EliteDescriptor.Value.Role;
                    var head = new EliteDrumNote(PreviewPad(role), DrumNoteType.Neutral, EliteDrumsHatState.Indifferent,
                        role == EliteDrumsColorRole.Splash ? EliteDrumsHatPedalType.Splash : EliteDrumsHatPedalType.Stomp,
                        data.EliteHandFlam, DrumNoteFlags.None, NoteFlags.None, EliteDrumsChannelFlag.None,
                        data.Time, (uint)(data.Time * 960d), role == EliteDrumsColorRole.DoubleKick, isFlatFlam: data.EliteFlatFlam);
                    if (parent == null) parent = head;
                    else parent.AddChildNote(head);
                }
                if (parent != null) _layoutOnsets.Add(parent);
            }
            ReplanEliteLayout();
            if (PreviewRows != null)
            {
                // A split-row cymbal can cover a seam on the front row.
                foreach (var kick in chord.Where(n => n.EliteDescriptor?.Role == EliteDrumsColorRole.KickFlam))
                {
                    int occupied = 0;
                    var boundaries = PreviewRows.GetKickBoundaries(kick.Time);
                    int columns = boundaries.Length - 1;
                    float width = CurrentGameModeInfo.HighwayWidth;
                    foreach (var member in chord)
                    {
                        if (member.Time != kick.Time || member.EliteDescriptor is not { IsBar: false } desc ||
                            !PreviewRows.TryGetHand(PreviewPad(desc.Role), kick.Time, out var seat)) continue;
                        for (int col = 0; col < columns; col++)
                            if (FiestaKickPlacement.Edge(col, columns, boundaries, width) < seat.Center + seat.Width * .5f - .00001f &&
                                FiestaKickPlacement.Edge(col + 1, columns, boundaries, width) > seat.Center - seat.Width * .5f + .00001f)
                                occupied |= 1 << col;
                    }
                    kick.EliteKickHandColumns = occupied;
                }
            }
            foreach (FakeNote note in _notePool.AllSpawned)
                note.OnSettingChanged();
        }

        private void ReplanEliteLayout()
        {
            var profile = EliteHighwayProfile;
            var layout = CurrentGameModeInfo.EliteLayout;
            var count = layout.Lanes.Count;
            bool bars = layout.KickMode == EliteDrumsLayoutKickMode.Bars;
            int Receptor(EliteDrumNote note) => layout.KickMode == EliteDrumsLayoutKickMode.Split && note.IsDoubleKick
                ? EliteDrumsPlayer.SECOND_KICK_RECEPTOR : note.Pad;
            if (PreviewRows != null)
            {
                if (PreviewRows.ThinBands && profile.MoveThinBands)
                    PreviewRows.PlanCollisions(_layoutOnsets, Receptor, expandFlams: profile.DynamicFretWidths && profile.ExpandFretsForFlams);
                return;
            }
            int Column(int key) => _previewOrdering.TryGetValue(key, out var receptor) ? receptor.Position : 0;
            int Occupied(EliteDrumNote note)
            {
                if (note.Pad == (int)EliteDrumPad.Wildcard || bars && EliteDrumsPlayer.IsFootPad(note.Pad)) return (1 << count) - 1;
                int col = Column(Receptor(note));
                if (note.Pad != (int)EliteDrumPad.HatPedal) return 1 << col;
                var (first, end) = EliteDrumsRuntimeGeometry.GetPedalColumnRange(col, count);
                return ((1 << (end - first)) - 1) << first;
            }
            _previewRoll = new EliteDrumsRollLayout(Array.Empty<EliteDrumsRollLayout.Strip>(), _layoutOnsets, count,
                LeftyFlip, Receptor, n => EliteDrumsRuntimeGeometry.GetCollisionPartner(layout, n), Column, null,
                Occupied, profile.DynamicFretWidths, profile.ExpandFretsForFlams, bars, layout.GetRestingEdges(LeftyFlip),
                CurrentGameModeInfo.HighwayWidth, layout.FitGemsToFret, profile.RapidAlternationThreshold,
                EliteDrumsPlayer.GetActiveWeights(profile, layout, LeftyFlip), profile.MaxDynamicFretScale, profile.InactiveFretWeight, profile.AnchorFrets);
            if (profile.MarkerFrequency == EliteMarkerFrequency.Never) return;
            bool always = profile.MarkerFrequency == EliteMarkerFrequency.Always;
            if (!_previewRoll.HasExpansion && !always && _previewDots == null) return;
            if (_previewDots == null)
            {
                var root = new GameObject("Preview fret markers") { layer = _fretArray.gameObject.layer };
                root.transform.SetParent(transform, false);
                _previewDots = root.AddComponent<EliteFretBoundaryDotVisual>();
            }
            _previewDots.gameObject.layer = _fretArray.gameObject.layer;
            var spacing = _previewDots.ApplyProfileStyle(profile);
            _previewDots.SetEliteRows(_previewRoll, spacing, profile, layout, _eliteProjectionLayout,
                ColorProfile.EliteDrums, LeftyFlip, n => Column(Receptor(n)));
        }

        internal float[] PreviewEdges(double time) => PreviewRows?.GetKickBoundaries(time) ?? _previewRoll?.Sample(time);
    }
}
