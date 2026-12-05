using System;
using System.Collections.Generic;
using UnityEngine;
using YARG.Core.Chart;
using YARG.Core.Engine.Drums;
using YARG.Core.Game;
using YARG.Gameplay.Player;
using YARG.Helpers.Extensions;

namespace YARG.Gameplay.Visuals
{
    public sealed partial class HiHatSustainVisual
    {
        private struct StompRibbon
        {
            public double Start, End;
            public float StartOpacity, EndOpacity;
            public float Center, Width;
            public EliteDrumNote Note, OpenHat;
            public float StartBlend, EndBlend;
            public int ForwardIndex;
            public bool AfterOpen;
        }

        private StompRibbon[] _leadIns = Array.Empty<StompRibbon>();
        private readonly HashSet<int> _wideOpenTails = new();
        private Color _stompColor, _stompStarPowerColor;

        private void ClearStompLeadIns()
        {
            _leadIns = Array.Empty<StompRibbon>();
            _wideOpenTails.Clear();
        }

        internal void ConfigureStompLeadIns(EliteDrumsPlayer player)
        {
            if (!player.Player.Profile.ShowStompLeadIns || _sync == null || player.NoteTrack.NativeElitePedalsFiltered ||
                ((DrumsEngineParameters)_engine.BaseParameters).EliteHiHatSustains == 0)
            {
                ClearStompLeadIns();
                return;
            }
            _wideOpenTails.Clear();
            var palette = player.Player.ColorProfile.EliteDrums;
            _stompColor = SustainLine.GetBrighterColorIfTooDark(palette.GetNoteColor(EliteDrumsColorRole.Stomp).ToUnityColor());
            _stompStarPowerColor = SustainLine.GetBrighterColorIfTooDark(palette.GetNoteStarPowerColor(EliteDrumsColorRole.Stomp).ToUnityColor());
            var segments = EliteStompLeadIn.Build(player.NoteTrack.Notes, _engine.HiHatSustains, _sync.Resolution, player.PairedKickTicks);
            var ribbons = new List<StompRibbon>(segments.Count * 2);
            int hat = (int)EliteDrumNote.EliteDrumPad.HiHat;
            int column = player.GetVisualPosition(hat);
            bool oneFret = player.Player.Profile.OneFretHiHatSustains;
            for (int i = 0; i < segments.Count; i++)
            {
                var slice = segments[i];
                double offset = slice.Stomp.Time - _sync.TickToTime(slice.Stomp.Tick);
                float center = transform.localPosition.x;
                float width = _width;
                if (player.StaggeredRows != null && player.StaggeredRows.TryGetHand(hat, slice.Stomp.Time, out var slot))
                {
                    (center, width) = oneFret ? (slot.Center, slot.Width) : player.StaggeredRows.GetPedalFootprint(slot);
                }
                else if (player.TryGetKickBoundaries(slice.Stomp) is { } edges)
                {
                    var (first, end) = oneFret ? (column, column + 1) :
                        EliteDrumsRuntimeGeometry.GetPedalColumnRange(column, player.LaneCount);
                    center = ((edges[first] + edges[end]) * .5f - .5f) * player.HighwayWidth;
                    width = (edges[end] - edges[first]) * player.HighwayWidth;
                }
                uint start = slice.StartTick;
                uint eighth = Math.Max(1u, _sync.Resolution / 2);
                uint fadeTicks = eighth;
                if (slice.OpenHat != null && slice.OpenHat.Tick > slice.FadeOriginTick)
                    fadeTicks = Math.Min(fadeTicks, slice.OpenHat.Tick - slice.FadeOriginTick);
                uint fadeEnd = slice.FadeOriginTick + fadeTicks;
                if (slice.ForwardIndex >= 0) _wideOpenTails.Add(slice.ForwardIndex);
                uint openTick = slice.OpenHat?.Tick ?? slice.EndTick;
                // Keep the stomp hue through the run-up, then blend over the last eighth before the hat.
                uint blendStart = Math.Max(start, openTick - Math.Min(openTick, eighth));
                int tempo = _sync.Tempos.LowerBound(start) + 1;
                while (start < slice.EndTick)
                {
                    uint end = slice.EndTick;
                    if (start < fadeEnd) end = Math.Min(end, fadeEnd);
                    if (slice.OpenHat != null && start < blendStart) end = Math.Min(end, blendStart);
                    if (slice.OpenHat != null && start < openTick) end = Math.Min(end, openTick);
                    while (tempo < _sync.Tempos.Count && _sync.Tempos[tempo].Tick <= start) tempo++;
                    if (tempo < _sync.Tempos.Count) end = Math.Min(end, _sync.Tempos[tempo].Tick);
                    Append(end);
                }

                float Blend(uint tick) => slice.OpenHat == null ? 0 : tick >= openTick ? 1 :
                    tick <= blendStart ? 0 : (tick - blendStart) / (float)(openTick - blendStart);

                void Append(uint end)
                {
                    if (end <= start) return;
                    ribbons.Add(new StompRibbon
                    {
                        Start = _sync.TickToTime(start) + offset,
                        End = _sync.TickToTime(end) + offset,
                        StartOpacity = Mathf.Clamp01((start - slice.FadeOriginTick) / (float)fadeTicks),
                        EndOpacity = Mathf.Clamp01((end - slice.FadeOriginTick) / (float)fadeTicks),
                        Center = center - transform.localPosition.x,
                        Width = width,
                        OpenHat = slice.OpenHat, ForwardIndex = slice.ForwardIndex,
                        StartBlend = Blend(start), EndBlend = Blend(end),
                        AfterOpen = slice.OpenHat != null && start >= openTick,
                        Note = slice.Stomp
                    });
                    start = end;
                }
            }
            _leadIns = ribbons.ToArray();
        }

        private void AddStompLeadIns(double now, double visibleEnd, float speed)
        {
            int low = 0, high = _leadIns.Length;
            while (low < high)
            {
                int mid = low + (high - low) / 2;
                if (_leadIns[mid].End <= now) low = mid + 1;
                else high = mid;
            }
            for (int i = low; i < _leadIns.Length && _leadIns[i].Start < visibleEnd; i++)
            {
                var ribbon = _leadIns[i];
                double start = Math.Max(now, ribbon.Start);
                double end = Math.Min(visibleEnd, ribbon.End);
                if (start >= end) continue;
                bool showPhrase = !((DrumsEngineParameters)_engine.BaseParameters).NoStarPowerOverlap ||
                    !_engine.EngineStats.IsStarPowerActive;
                var color = showPhrase && ribbon.Note.IsStarPower ? _stompStarPowerColor : _stompColor;
                var hatColor = showPhrase && ribbon.OpenHat?.IsStarPower == true ? _starPowerColor : _color;
                bool active = ribbon.AfterOpen && ribbon.OpenHat.WasHit;
                if (ribbon.ForwardIndex >= 0 && ReferenceEquals(_engine.ActiveHiHatSustain,
                    _engine.HiHatSustains[ribbon.ForwardIndex])) continue;
                double offset = active ? ribbon.Note.Time - _sync.TickToTime(ribbon.Note.Tick) : 0;
                double origin = active ? QuarterNoteAt(now, offset) : 0;
                float phase = (float)(origin - Math.Floor(origin));
                int columns = Math.Max(1, Mathf.CeilToInt(ribbon.Width / .06f));
                for (int side = 0; side < 2; side++)
                {
                    int row = _vertices.Count;
                    double time = side == 0 ? start : end;
                    float along = (float)((time - ribbon.Start) / (ribbon.End - ribbon.Start));
                    float blend = Mathf.Lerp(ribbon.StartBlend, ribbon.EndBlend, along);
                    var rowColor = Color.Lerp(color, hatColor, blend);
                    rowColor.a = (active ? _heldOpacity : _waitingOpacity) * Mathf.Lerp(ribbon.StartOpacity, ribbon.EndOpacity, along);
                    float z = TrackPlayer.STRIKE_LINE_POS + (float)(time - now) * speed;
                    float strikeBlend = ribbon.AfterOpen ? (float)((ribbon.Note.Time - time) / (ribbon.Note.Time - ribbon.OpenHat.Time)) : blend;
                    float wave = active ? (float)(QuarterNoteAt(time, offset) - origin) : 0;
                    for (int j = 0; j <= columns; j++)
                    {
                        float u = (float)j / columns;
                        float x = ribbon.Center + (u - .5f) * ribbon.Width;
                        if (ribbon.ForwardIndex >= 0)
                        {
                            var edges = _rollOffsets?[ribbon.ForwardIndex].Tail ?? default;
                            float joinX = (u - .5f) * _width + TailOffset(edges, u);
                            x = Mathf.Lerp(x, joinX, blend);
                        }
                        _vertices.Add(new Vector3(x, 0, z + strikeBlend * _hatStrikeOffset));
                        _uv.Add(new Vector2(u, (float)time));
                        _fade.Add(new Vector2(1, active ? 1 : 0));
                        _state.Add(new Vector2(0, 1));
                        _waves.Add(new Vector4(wave, phase, (float)(ribbon.Note.Time - time) * speed, 1));
                        _envelopes.Add(new Vector3(1, 2, 1));
                        _colors.Add(rowColor);
                        if (side == 0 || j == 0) continue;
                        int a = row + j - 1, b = a - columns - 1;
                        _triangles.Add(b); _triangles.Add(a); _triangles.Add(b + 1);
                        _triangles.Add(b + 1); _triangles.Add(a); _triangles.Add(a + 1);
                    }
                }
            }
        }
    }
}
