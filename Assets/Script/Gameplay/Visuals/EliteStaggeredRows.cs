using System;
using System.Collections.Generic;
using System.Linq;
using YARG.Core.Chart;
using YARG.Gameplay.Player;

namespace YARG.Gameplay.Visuals
{
    internal sealed class EliteStaggeredRows
    {
        // The original staggered study moves both the target and the cymbal head.
        internal const float FLAM_WIDTH_FACTOR = 1.5f;
        internal const float BACK_ROW_OFFSET = .34f;
        internal readonly struct Slot
        {
            internal readonly int Index;
            internal readonly float Center, Width, ReceptorOffset;
            internal Slot(int index, float center, float width, float receptorOffset) =>
                (Index, Center, Width, ReceptorOffset) = (index, center, width, receptorOffset);
        }

        private readonly Dictionary<int, Slot> _hands = new();
        internal readonly Dictionary<int, HighwayOrderingInfo> Ordering = new();
        internal readonly float[] KickBoundaries;
        internal int Count { get; }
        internal bool ThinBands { get; }
        internal bool FullRowHiHat { get; }
        internal bool Triangles { get; }
        internal bool MoveFrets { get; }
        private readonly bool[] _paired;
        private readonly float _faceWidth;
        private readonly float _handEdge;
        internal bool IsTriangle(int index) => Triangles && _paired[index];
        internal bool SpansBothRows(int pad) => FullRowHiHat && pad == (int)EliteDrumNote.EliteDrumPad.HiHat;
        internal float StrikeOffsetFor(int pad) => ThinBands || !EliteDrumsPlayer.IsCymbal(pad)
            ? 0f : SpansBothRows(pad) ? BACK_ROW_OFFSET * .5f : BACK_ROW_OFFSET;

        // Thin receptors bracket the same visual hit line as a regular drum fret.
        private float ReceptorDepth(bool cymbal) => ThinBands
            ? (cymbal ? .07f : -.07f)
            : (cymbal ? BACK_ROW_OFFSET : 0f);
        private readonly float _roadWidth;
        private readonly Slot[] _rest;
        private readonly float[] _leftLimit, _rightLimit;
        private readonly int[] _byCenter, _front;
        private readonly int _spanningHat;
        private readonly List<double> _times = new();
        private readonly List<Slot[]> _poses = new();


        internal EliteStaggeredRows(IReadOnlyDictionary<int, HighwayOrderingInfo> ordering, float roadWidth, bool lefty,
            bool thinBands = false, bool dedicatedKicks = false, bool fullRowHiHat = false, bool cymbalsLeft = false,
            bool triangles = false, bool reduceTriangleGems = false, bool moveFrets = true)
        {
            ThinBands = thinBands;
            Triangles = triangles;
            MoveFrets = moveFrets;
            FullRowHiHat = fullRowHiHat || triangles;
            _roadWidth = roadWidth;
            // The kick beaters project inboard of both highway edges at the strike line.
            _handEdge = roadWidth * .5f - (thinBands ? .055f : 0f);
            // Walk the saved columns before mirroring, ordering only the two members
            // of a shared column by the player's offset preference.
            var seats = ordering.Where(pair => HasSlot(pair.Key))
                .GroupBy(pair => (pair.Value.Position, Cymbal: EliteDrumsPlayer.IsCymbal(pair.Key)))
                .OrderBy(group => lefty ? -group.Key.Position : group.Key.Position)
                .ThenBy(group => group.Key.Cymbal == cymbalsLeft ? 0 : 1).ToArray();
            Count = seats.Length;
            var positions = new float[Count];
            _paired = new bool[Count];
            float front = -1f, back = -1f, previous = -.5f;
            for (int i = 0; i < Count; i++)
            {
                bool cymbal = seats[i].Key.Cymbal;
                bool both = seats[i].Any(pair => SpansBothRows(pair.Key));
                if (Triangles)
                {
                    bool shared = i > 0 && seats[i - 1].Key.Position == seats[i].Key.Position;
                    bool nextShared = i + 1 < Count && seats[i + 1].Key.Position == seats[i].Key.Position;
                    bool hatColumn = both || shared && seats[i - 1].Any(pair => SpansBothRows(pair.Key)) ||
                        nextShared && seats[i + 1].Any(pair => SpansBothRows(pair.Key));
                    _paired[i] = !hatColumn && (shared || nextShared);
                    bool interlock = i > 0 && _paired[i] && _paired[i - 1];
                    positions[i] = i == 0 ? 0f : previous + (interlock ? .5f : 1f);
                    previous = positions[i];
                    continue;
                }
                float occupied = both ? Math.Max(front, back) : cymbal ? back : front;
                float center = Math.Max(previous + .5f, occupied + 1f);
                positions[i] = previous = center;
                if (!cymbal || both) front = center;
                if (cymbal || both) back = center;
            }
            float halfSpan = FullRowHiHat ? _handEdge : roadWidth * .5f;
            float pitch = 2f * halfSpan / (previous + 1f);
            _faceWidth = Math.Min(pitch, EliteDrumsRuntimeGeometry.AUTHORED_FRET_WIDTH);
            float gemScale = triangles && reduceTriangleGems
                ? seats.Select(seat => seat.Key.Position).Distinct().Count() / (float)Math.Ceiling(previous + 1f)
                : 1f;
            for (int i = 0; i < Count; i++)
            {
                float center = (positions[i] + .5f) * pitch - halfSpan;
                float width = _paired[i] ? _faceWidth * gemScale : _faceWidth;
                float left = Math.Max(-_handEdge, center - width * .5f);
                float right = Math.Min(_handEdge, center + width * .5f);
                center = (left + right) * .5f;
                bool both = seats[i].Any(pair => SpansBothRows(pair.Key));
                float depth = both ? (ReceptorDepth(false) + ReceptorDepth(true)) * .5f : ReceptorDepth(seats[i].Key.Cymbal);
                if (triangles && !_paired[i]) depth = 0f;
                var slot = new Slot(i, lefty ? -center : center, right - left, depth);
                foreach (var (key, info) in seats[i])
                {
                    _hands.Add(key, slot);
                    Ordering.Add(key, new HighwayOrderingInfo(i, info.ColorIndex));
                }
            }
            // A pedal strike flashes the same target as its hat, but its full-width glyph stays on the front line.
            int hat = (int) EliteDrumNote.EliteDrumPad.HiHat;
            if (Ordering.TryGetValue(hat, out var hatOrdering))
                Ordering[(int) EliteDrumNote.EliteDrumPad.HatPedal] = hatOrdering;

            _rest = _hands.Values.GroupBy(slot => slot.Index).OrderBy(group => group.Key)
                .Select(group => group.First()).ToArray();
            _byCenter = _rest.OrderBy(slot => slot.Center).Select(slot => slot.Index).ToArray();
            _spanningHat = FullRowHiHat && _hands.TryGetValue(hat, out var exclusive) ? exclusive.Index : -1;
            _front = _byCenter.Where(i => _rest[i].ReceptorOffset <= 0 || i == _spanningHat).ToArray();
            _leftLimit = Enumerable.Repeat(-_handEdge, Count).ToArray();
            _rightLimit = Enumerable.Repeat(_handEdge, Count).ToArray();
            // A note is placed at its arrival position for the whole approach.
            // Protect originally separated cross-row pairs even at different arrival times.
            for (int i = 0; MoveFrets && !Triangles && i < Count; i++)
            for (int k = i + 1; k < Count; k++)
            {
                var a = _rest[_byCenter[i]];
                var b = _rest[_byCenter[k]];
                float end = a.Center + a.Width * .5f, begin = b.Center - b.Width * .5f;
                if (a.ReceptorOffset == b.ReceptorOffset || end > begin + .00001f) continue;
                float midpoint = (begin + end) * .5f;
                _rightLimit[i] = Math.Min(_rightLimit[i], midpoint);
                _leftLimit[k] = Math.Max(_leftLimit[k], midpoint);
            }
            var drumCenters = _hands.Where(pair => !EliteDrumsPlayer.IsCymbal(pair.Key) || SpansBothRows(pair.Key))
                .Select(pair => pair.Value.Center).Distinct().OrderBy(x => x).ToArray();
            KickBoundaries = new float[drumCenters.Length + 1];
            for (int i = 1; i < drumCenters.Length; i++)
                KickBoundaries[i] = .5f + (drumCenters[i - 1] + drumCenters[i]) * .5f / roadWidth;
            KickBoundaries[drumCenters.Length] = 1f;

            bool HasSlot(int key) => EliteDrumsNoteElement.IsHandFlamPad(key) || (dedicatedKicks &&
                (key == (int)EliteDrumNote.EliteDrumPad.Kick || key == EliteDrumsPlayer.SECOND_KICK_RECEPTOR));

        }

        internal bool TryGetHand(int pad, out Slot slot) => _hands.TryGetValue(pad, out slot);

        private sealed class Onset
        {
            internal int Heads, After, Flams;
            internal bool Pedal;
            internal readonly List<int> Starts = new(), Ends = new();
        }

        internal void PlanCollisions(IReadOnlyList<EliteDrumNote> notes, Func<EliteDrumNote, int> receptorOf,
            IEnumerable<EliteDrumsRollLayout.Strip> rolls = null, IReadOnlyList<EliteHiHatSustain> sustains = null, bool expandFlams = false)
        {
            _times.Clear();
            _poses.Clear();
            var events = new SortedDictionary<double, Onset>();
            Onset At(double time)
            {
                if (!events.TryGetValue(time, out var onset)) events.Add(time, onset = new Onset());
                return onset;
            }
            foreach (var chord in notes)
                foreach (var head in chord.AllNotes)
                {
                    if (head.IsInvisibleTerminator) continue;
                    if (TryGetHand(receptorOf(head), out var slot))
                    {
                        var onset = At(head.Time);
                        onset.Heads |= 1 << slot.Index;
                        if (expandFlams && head.IsHandFlam) onset.Flams |= 1 << slot.Index;
                    }
                    if (head.OriginalPad == (int)EliteDrumNote.EliteDrumPad.HatPedal && (head.IsStomp || head.IsSplash))
                        At(head.Time).Pedal = true;
                }
            if (rolls != null)
                foreach (var strip in rolls)
                    if (!strip.FullWidth && TryGetHand(strip.Receptor, out var slot))
                    {
                        At(strip.Segment.StartTime).Starts.Add(slot.Index);
                        At(strip.Segment.EndTime).Ends.Add(slot.Index);
                    }

            var cached = new Dictionary<(int, int), Slot[]>();
            Slot[] Pose(int mask, int flams = 0)
            {
                if (!cached.TryGetValue((mask, flams), out var pose)) cached.Add((mask, flams), pose = Pack(mask, flams));
                return pose;
            }
            // A pedal cue shares the nearby hat's position but does not reserve a hand slot.
            int hatMask = TryGetHand((int)EliteDrumNote.EliteDrumPad.HiHat, out var hat) ? 1 << hat.Index : 0;
            var onsets = events.ToArray();
            var masks = new int[onsets.Length];
            var chosen = new int[onsets.Length];
            var distance = Enumerable.Repeat(double.PositiveInfinity, onsets.Length).ToArray();
            var lookup = new Dictionary<double, int>();
            var rollCounts = new int[Count];
            int active = 0;
            for (int i = 0; i < onsets.Length; i++)
            {
                var (time, onset) = onsets[i];
                lookup[time] = i;
                foreach (int slot in onset.Starts)
                    if (++rollCounts[slot] == 1) active |= 1 << slot;
                chosen[i] = masks[i] = active | onset.Heads;
                foreach (int slot in onset.Ends)
                    if (--rollCounts[slot] == 0) active &= ~(1 << slot);
                onset.After = active;
            }

            void Extend(IReadOnlyList<int> indices, double maxGap)
            {
                for (int step = 1; step >= -1; step -= 2)
                {
                    int anchor = -1;
                    for (int k = step == 1 ? 0 : indices.Count - 1; k >= 0 && k < indices.Count; k += step)
                    {
                        int i = indices[k];
                        if (Pose(masks[i]) != _rest) { anchor = i; continue; }
                        if (anchor < 0) continue;
                        var (time, onset) = onsets[i];
                        int required = masks[i] | (onset.Pedal ? hatMask : 0);
                        if (required == 0 || (required & ~masks[anchor]) != 0 ||
                            Math.Abs(time - onsets[indices[k - step]].Key) > maxGap)
                        {
                            anchor = -1;
                            continue;
                        }
                        double gap = Math.Abs(time - onsets[anchor].Key);
                        if (gap < distance[i])
                        {
                            chosen[i] = masks[anchor];
                            distance[i] = gap;
                        }
                    }
                }
            }
            if (MoveFrets) Extend(Enumerable.Range(0, onsets.Length).ToArray(), .425);
            var chain = new List<int>();
            var linkedFromPrevious = new bool[onsets.Length];
            if (MoveFrets && sustains != null)
            {
                uint? previousEnd = null;
                foreach (var sustain in sustains)
                {
                    bool open = sustain.Generators.Any(n => n.IsOpen) && !HiHatSustainExpansion.HasVisiblePedal(sustain);
                    if (!open || previousEnd != sustain.StartTick)
                    {
                        Extend(chain, double.PositiveInfinity);
                        chain.Clear();
                    }
                    if (open && lookup.TryGetValue(sustain.StartTime, out int index))
                    {
                        if (chain.Count > 0)
                            for (int k = chain[^1] + 1; k <= index; k++) linkedFromPrevious[k] = true;
                        chain.Add(index);
                    }
                    previousEnd = open ? sustain.EndTick : (uint?)null;
                }
                Extend(chain, double.PositiveInfinity);
            }

            void Key(double t, Slot[] pose)
            {
                _times.Add(t);
                _poses.Add(pose);
            }
            const double approach = .30;
            int indexOfOnset = 0;
            int held = 0;
            double previous = double.NegativeInfinity;
            foreach (var (time, onset) in events)
            {
                // Only genuinely simultaneous heads or sounding rolls request space.
                // A quiet stretch returns to the pose required by its sustained rolls.
                if (time - previous > 2 * approach && !linkedFromPrevious[indexOfOnset])
                {
                    if (!double.IsNegativeInfinity(previous)) Key(previous + approach, Pose(held));
                    Key(time - approach, Pose(held));
                }
                Key(time, Pose(chosen[indexOfOnset++], onset.Flams));
                held = onset.After;
                previous = time;
            }
            if (_times.Count != 0) Key(previous + approach, _rest);
            if (!MoveFrets) return;

            // Keep a repeated chord's pose through a brief run of ordinary hits.
            // Pairs separated at rest remain separated in every packed pose.
            int lastPacked = -1;
            for (int i = 0; i < _poses.Count; i++)
            {
                if (_poses[i] == _rest) continue;
                if (lastPacked >= 0 && _poses[i] == _poses[lastPacked] && _times[i] - _times[lastPacked] <= .85)
                {
                    for (int k = lastPacked + 1; k < i; k++) _poses[k] = _poses[i];
                }
                lastPacked = i;
            }
        }

        private Slot[] Pack(int occupied, int flams)
        {
            // Edges encode the order within each row and between all occupied
            // receptors, including pairs which are initially far enough apart.
            var gap = new float[Count, Count];
            float Width(Slot slot) => slot.Width * ((flams & (1 << slot.Index)) != 0 ? FLAM_WIDTH_FACTOR : 1f);
            bool overlap = flams != 0;
            for (int i = 0; i < Count; i++)
            for (int k = i + 1; k < Count; k++)
            {
                var a = _rest[_byCenter[i]];
                var b = _rest[_byCenter[k]];
                bool both = (occupied & (1 << a.Index)) != 0 && (occupied & (1 << b.Index)) != 0;
                if (!MoveFrets && !both) continue;
                if (Triangles && !both && (IsTriangle(a.Index) || IsTriangle(b.Index)))
                {
                    gap[i, k] = _faceWidth * .25f;
                    continue;
                }
                if (!Triangles && a.ReceptorOffset != b.ReceptorOffset && !both &&
                    a.Index != _spanningHat && b.Index != _spanningHat) continue;
                gap[i, k] = (Width(a) + Width(b)) * .5f;
                overlap |= b.Center - a.Center < gap[i, k] - .00001f;
            }
            if (!overlap) return _rest;

            // For each possible first slot, bound the scale by the available room
            // through every required separation up to each last slot. This gives
            // the exact largest feasible scale without iterating over candidates.
            var left = new float[Count];
            var distance = new float[Count];
            float scale = 1f;
            for (int first = 0; first < Count; first++)
            {
                for (int i = first; i < Count; i++)
                {
                    float half = Width(_rest[_byCenter[i]]) * .5f;
                    distance[i] = i == first ? half : float.NegativeInfinity;
                    for (int k = first; k < i; k++)
                        if (gap[k,i] > 0) distance[i] = Math.Max(distance[i], distance[k] + gap[k,i]);
                    if (!float.IsNegativeInfinity(distance[i]))
                        scale = Math.Min(scale, (_rightLimit[i] - _leftLimit[first]) / (distance[i] + half));
                }
            }
            for (int i = 0; i < Count; i++)
            {
                left[i] = _leftLimit[i] + Width(_rest[_byCenter[i]]) * scale * .5f;
                for (int k = 0; k < i; k++)
                    if (gap[k,i] > 0) left[i] = Math.Max(left[i], left[k] + gap[k,i] * scale);
            }
            var right = new float[Count];
            for (int i = Count - 1; i >= 0; i--)
            {
                right[i] = _rightLimit[i] - Width(_rest[_byCenter[i]]) * scale * .5f;
                for (int k = i + 1; k < Count; k++)
                    if (gap[i,k] > 0) right[i] = Math.Min(right[i], right[k] - gap[i,k] * scale);
            }

            // Average two feasible placements, each preferring home and pushing
            // only its downstream neighbors. Mirroring swaps the two sweeps.
            var forward = new float[Count];
            for (int i = 0; i < Count; i++)
            {
                forward[i] = Math.Clamp(_rest[_byCenter[i]].Center, left[i], Math.Max(left[i], right[i]));
                for (int k = 0; k < i; k++)
                    if (gap[k,i] > 0) forward[i] = Math.Max(forward[i], forward[k] + gap[k,i] * scale);
            }
            var result = new Slot[Count];
            for (int i = Count - 1; i >= 0; i--)
            {
                var slot = _rest[_byCenter[i]];
                right[i] = Math.Clamp(slot.Center, left[i], Math.Max(left[i], right[i]));
                for (int k = i + 1; k < Count; k++)
                    if (gap[i,k] > 0) right[i] = Math.Min(right[i], right[k] - gap[i,k] * scale);
                result[slot.Index] = new Slot(slot.Index, (forward[i] + right[i]) * .5f, Width(slot) * scale, slot.ReceptorOffset);
            }
            return result;
        }

        internal float FaceWidth(Slot slot, double time)
        {
            if (!IsTriangle(slot.Index)) return slot.Width;
            float width = Math.Min(_faceWidth, 2f * (_handEdge - Math.Abs(slot.Center)));
            for (int i = Math.Max(0, slot.Index - 1); i <= Math.Min(Count - 1, slot.Index + 1); i++)
            {
                if (i == slot.Index) continue;
                var neighbor = Sample(i, time);
                float span = 2f * Math.Abs(neighbor.Center - slot.Center);
                width = Math.Min(width, IsTriangle(i) ? span : span - neighbor.Width);
            }
            return Math.Max(0f, width);
        }

        internal bool TryGetHand(int pad, double time, out Slot slot)
        {
            if (!TryGetHand(pad, out slot)) return false;
            slot = Sample(slot.Index, time);
            return true;
        }

        private Slot Sample(int index, double time)
        {
            if (_times.Count == 0 || time < _times[0] || time > _times[^1]) return _rest[index];
            int k = _times.BinarySearch(time);
            if (k >= 0) return _poses[k][index];
            k = ~k;
            var a = _poses[k - 1][index];
            var b = _poses[k][index];
            float t = (float)((time - _times[k - 1]) / (_times[k] - _times[k - 1]));
            return new Slot(index, a.Center + t * (b.Center - a.Center), a.Width + t * (b.Width - a.Width), a.ReceptorOffset);
        }

        internal (float Center, float Width) GetPedalFootprint(Slot hat)
        {
            float width = Math.Min(3f * hat.Width, _roadWidth);
            if (ThinBands) return (hat.Center, Math.Min(width, _roadWidth - 2f * Math.Abs(hat.Center)));
            float limit = (_roadWidth - width) * .5f;
            return (Math.Clamp(hat.Center, -limit, limit), width);
        }

        internal float[] GetKickBoundaries(double time)
        {
            if (!MoveFrets || _times.Count == 0) return KickBoundaries;
            var seams = new float[_front.Length + 1];
            for (int i = 1; i < _front.Length; i++)
                seams[i] = .5f + (Sample(_front[i-1], time).Center + Sample(_front[i], time).Center) / (2 * _roadWidth);
            seams[^1] = 1;
            return seams;
        }

        internal EliteDrumsRollLayout.PathPoint[] GetStripPath(int receptor, double start, double end, bool pedal = false)
        {
            if (_times.Count == 0 || end <= start || !TryGetHand(receptor, out var home)) return null;
            var points = new List<EliteDrumsRollLayout.PathPoint>();
            void Add(double t)
            {
                var slot = Sample(home.Index, t);
                var (center, width) = pedal ? GetPedalFootprint(slot) : (slot.Center, slot.Width);
                points.Add(new EliteDrumsRollLayout.PathPoint((float)((t - start) / (end - start)),
                    center, width));
            }
            Add(start);
            int first = _times.BinarySearch(start);
            for (int i = first < 0 ? ~first : first + 1; i < _times.Count && _times[i] < end; i++) Add(_times[i]);
            Add(end);
            return points.All(p => Math.Abs(p.Center - points[0].Center) < .00001f &&
                Math.Abs(p.Width - points[0].Width) < .00001f) ? null : points.ToArray();
        }
    }
}
