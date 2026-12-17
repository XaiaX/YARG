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

            const int STAR_POWER_BAR = -2;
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
                    if (column >= 0 && PreviewRows?.IsTriangle(column) == true &&
                        !InsideTriangle(camera, mesh.transform, viewport)) continue;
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
            if (SelectedGameMode is GameMode.FiveFretGuitar or GameMode.SixFretGuitar or GameMode.EliteDrums)
            {
                var bar = GetComponentInChildren<StarpowerBar>();
                if (bar != null && bar.PreviewBar != null) Consider(bar.PreviewBar.transform, -1, STAR_POWER_BAR);
            }
            if (selected < 0 && kick == -1) return false;
            ClearSpotlights();
            if (kick == STAR_POWER_BAR)
                QueueBarSamples();
            else if (CurrentGameModeInfo.Generator is EliteDrumsFakeNoteGenerator elite)
                QueueEliteFret(elite, selected, kick);
            else
                QueueStandardFret(selected, kick);
            _spotlightRemaining = _fretSamples.Count;
            return _spotlightRemaining != 0;
        }

        private static bool InsideTriangle(HighwayCameraRendering camera, Transform face, Vector2 point)
        {
            Vector2 Project(float x, float z) => camera.CurvedWorldToViewport(
                face.TransformPoint(new Vector3(x, .4f, z)), 0);
            float Side(Vector2 a, Vector2 b) =>
                (b.x - a.x) * (point.y - a.y) - (b.y - a.y) * (point.x - a.x);

            var left = Project(-.5f, -.5f);
            var right = Project(.5f, -.5f);
            var apex = Project(0, .5f);
            bool positive = Side(left, right) >= 0f;
            return (Side(right, apex) >= 0f) == positive && (Side(apex, left) >= 0f) == positive;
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
                int repeats = role is EliteDrumsColorRole.Kick or EliteDrumsColorRole.DoubleKick
                    or EliteDrumsColorRole.KickFlam ? 3 : 1;
                for (int i = 0; i < EliteDrumsFakeNoteGenerator.VariationCount(role); i++)
                {
                    for (int repeat = 0; repeat < repeats; repeat++)
                        _fretSamples.Enqueue(generator.CreateColorVariation(0, role, i));
                }
            }
        }

        private void QueueBarSamples()
        {
            var generator = CurrentGameModeInfo.Generator;
            if (generator is EliteDrumsFakeNoteGenerator elite)
            {
                for (int i = 0; i < 4; i++)
                {
                    var splash = elite.CreateColorVariation(0, EliteDrumsColorRole.Splash, 0);
                    splash.SplashDuration = SPAWN_FREQ * 2;
                    _fretSamples.Enqueue(splash);
                    _fretSamples.Enqueue(elite.CreateColorVariation(0, EliteDrumsColorRole.Stomp, 0));
                }
                return;
            }

            foreach (var type in new[] { ThemeNoteType.Open, ThemeNoteType.OpenHOPO })
                for (int i = 0; i < 4; i++)
                    _fretSamples.Enqueue(generator.CreateTypeSpotlightNote(0, type, _random));
        }

        private void QueueStandardFret(int column, int beater)
        {
            if (beater >= 0)
            {
                bool secondary = (beater == 0) != LeftyFlip;
                int secondFret = SelectedGameMode == GameMode.FiveLaneDrums
                    ? (int) ColorProfile.FiveLaneDrumsFret.DoubleKick : (int) ColorProfile.FourLaneDrumsFret.DoubleKick;
                for (int i = 0; i < 8; i++)
                    _fretSamples.Enqueue(new FakeNoteData
                    {
                        Fret = secondary ? secondFret : 0, CenterNote = true, NoteType = ThemeNoteType.Kick
                    });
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
                void Add(ThemeNoteType type) => _fretSamples.Enqueue(new FakeNoteData { Fret = fret, NoteType = type });
                if (SelectedGameMode is GameMode.FourLaneDrums or GameMode.FiveLaneDrums)
                {
                    bool five = SelectedGameMode == GameMode.FiveLaneDrums;
                    bool cymbal = UseCymbalModels && (five ? fret is 2 or 4 : fret != 1);
                    bool pad = !five || !cymbal;
                    int count = cymbal && pad ? 3 : 6;
                    void Repeat(ThemeNoteType type)
                    {
                        for (int i = 0; i < count; i++) Add(type);
                    }
                    if (cymbal)
                    {
                        Repeat(ThemeNoteType.Cymbal);
                        Repeat(ThemeNoteType.CymbalGhost);
                        Repeat(ThemeNoteType.CymbalAccent);
                    }
                    if (pad)
                    {
                        Repeat(ThemeNoteType.Normal);
                        Repeat(ThemeNoteType.Ghost);
                        Repeat(ThemeNoteType.Accent);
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
                else if (SelectedGameMode == GameMode.FiveFretGuitar)
                {
                    foreach (var type in new[] { ThemeNoteType.Normal, ThemeNoteType.HOPO, ThemeNoteType.Tap })
                        for (int i = 0; i < 4; i++) Add(type);
                }
                else
                {
                    Add(ThemeNoteType.Normal);
                }
            }
        }
    }
}
