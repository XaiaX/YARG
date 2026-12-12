using System;
using System.Collections.Generic;
using UnityEngine;
using YARG.Core;
using YARG.Core.Chart;
using YARG.Core.Game;
using YARG.Gameplay.Player;
using YARG.Gameplay.Visuals;
using YARG.Themes;

namespace YARG.Settings.Preview
{
    public partial class FakeTrackPlayer
    {
        internal bool PreviewPaused { get; set; }
        private readonly Queue<FakeNoteData> _fretSamples = new();

        internal bool InspectFretAt(Vector2 viewport)
        {
            if (!_initialized || _cameraPositioner == null) return false;
            var camera = _cameraPositioner.GetComponent<HighwayCameraRendering>();
            var columns = (_splitFrets != null && PreviewRows != null ? _splitFrets : _fretArray).PreviewColumns;
            if (columns == null) return false;

            int selected = -1, kick = -1;
            float best = float.PositiveInfinity;
            void Consider(Transform fret, int column, int kickIndex)
            {
                if (fret == null || !fret.gameObject.activeInHierarchy) return;
                foreach (var mesh in fret.GetComponentsInChildren<MeshRenderer>())
                {
                    if (!mesh.enabled || mesh.forceRenderingOff) continue;
                    var bounds = mesh.localBounds;
                    var min = Vector2.positiveInfinity;
                    var max = Vector2.negativeInfinity;
                    for (int i = 0; i < 8; i++)
                    {
                        var corner = new Vector3((i & 1) == 0 ? bounds.min.x : bounds.max.x,
                            (i & 2) == 0 ? bounds.min.y : bounds.max.y, (i & 4) == 0 ? bounds.min.z : bounds.max.z);
                        var projected = camera.CurvedWorldToViewport(mesh.transform.TransformPoint(corner), 0);
                        min = Vector2.Min(min, projected);
                        max = Vector2.Max(max, projected);
                    }
                    if (!Rect.MinMaxRect(min.x, min.y, max.x, max.y).Contains(viewport)) continue;
                    float distance = (viewport - (min + max) * .5f).sqrMagnitude;
                    if (distance >= best) continue;
                    best = distance;
                    selected = column;
                    kick = kickIndex;
                }
            }

            for (int i = 0; i < columns.Count; i++) Consider(columns[i], i, -1);
            var beaters = _fretArray.PreviewKickFrets;
            for (int i = 0; i < beaters.Count; i++) Consider(beaters[i].transform, -1, i);
            if (selected < 0 && kick < 0) return false;
            ClearSpotlights();
            if (CurrentGameModeInfo.Generator is EliteDrumsFakeNoteGenerator elite)
                QueueEliteFret(elite, selected, kick);
            else
                QueueStandardFret(selected, kick);
            _spotlightRemaining = _fretSamples.Count;
            return _spotlightRemaining != 0;
        }

        private void QueueEliteFret(EliteDrumsFakeNoteGenerator generator, int column, int beater)
        {
            var layout = CurrentGameModeInfo.EliteLayout;
            foreach (EliteDrumsColorRole role in Enum.GetValues(typeof(EliteDrumsColorRole)))
            {
                if (role is EliteDrumsColorRole.HandFlam or EliteDrumsColorRole.Wildcard) continue;
                var first = generator.CreateColorVariation(0, role, 0);
                string source = first.EliteDescriptor.Value.DedicatedLaneSource ?? EliteSource(role);
                if (beater >= 0)
                {
                    bool secondary = (beater == 0) != LeftyFlip;
                    if (source != null || (role != EliteDrumsColorRole.KickFlam &&
                        (role == EliteDrumsColorRole.DoubleKick) != secondary)) continue;
                }
                else
                {
                    if (source == null || !layout.SourceToLane.TryGetValue(source, out int lane)) continue;
                    if (PreviewRows != null)
                    {
                        int pad = source == "kick2" ? EliteDrumsPlayer.SECOND_KICK_RECEPTOR :
                            source == "hi-hat" ? (int)EliteDrumNote.EliteDrumPad.HiHat : PreviewPad(role);
                        if (!PreviewRows.TryGetHand(pad, out var slot) || slot.Index != column) continue;
                    }
                    else if ((LeftyFlip ? layout.Lanes.Count - 1 - lane : lane) != column) continue;
                }
                for (int i = 0; i < EliteDrumsFakeNoteGenerator.VariationCount(role); i++)
                    _fretSamples.Enqueue(generator.CreateColorVariation(0, role, i));
            }
        }

        private void QueueStandardFret(int column, int beater)
        {
            if (beater >= 0)
            {
                foreach (var type in new[] { ThemeNoteType.Kick, ThemeNoteType.KickFlam })
                    _fretSamples.Enqueue(new FakeNoteData { CenterNote = true, NoteType = type });
                return;
            }
            foreach (var (key, position) in CurrentGameModeInfo.HighwayOrdering)
            {
                if (position != column) continue;
                // Classic cymbals alias the four pad columns; their variants are emitted with the pad.
                if (SelectedGameMode == GameMode.FourLaneDrums && key > 4) continue;
                int fret = key;
                if (SelectedGameMode == GameMode.FourLaneDrums && LeftyFlip)
                    fret = key switch { 1 => 4, 4 => 1, _ => key };
                void Add(ThemeNoteType type, int form = 0) => _fretSamples.Enqueue(new FakeNoteData
                    { Fret = fret, NoteType = type, ClassicHandFlam = form != 0, ClassicFlatFlam = form == 2 });
                if (SelectedGameMode is GameMode.FourLaneDrums or GameMode.FiveLaneDrums)
                {
                    bool five = SelectedGameMode == GameMode.FiveLaneDrums;
                    for (int form = 0; form < 3; form++)
                    {
                        if (!five || fret is not (2 or 4))
                        {
                            Add(ThemeNoteType.Ghost, form);
                            Add(ThemeNoteType.Normal, form);
                            Add(ThemeNoteType.Accent, form);
                        }
                        if (five ? fret is 2 or 4 : fret != 1)
                        {
                            Add(ThemeNoteType.CymbalGhost, form);
                            Add(ThemeNoteType.Cymbal, form);
                            Add(ThemeNoteType.CymbalAccent, form);
                        }
                    }
                }
                else if (SelectedGameMode == GameMode.SixFretGuitar)
                {
                    bool up = fret <= 3;
                    Add(up ? ThemeNoteType.SixFretUp : ThemeNoteType.SixFretDown);
                    Add(up ? ThemeNoteType.SixFretUpHOPO : ThemeNoteType.SixFretDownHOPO);
                    Add(up ? ThemeNoteType.SixFretUpTap : ThemeNoteType.SixFretDownTap);
                    if (up)
                    {
                        Add(ThemeNoteType.SixFretBarre);
                        Add(ThemeNoteType.SixFretBarreHOPO);
                        Add(ThemeNoteType.SixFretBarreTap);
                    }
                }
                else
                {
                    Add(ThemeNoteType.Normal);
                    if (SelectedGameMode == GameMode.FiveFretGuitar)
                    {
                        Add(ThemeNoteType.HOPO);
                        Add(ThemeNoteType.Tap);
                    }
                }
            }
        }
    }
}
