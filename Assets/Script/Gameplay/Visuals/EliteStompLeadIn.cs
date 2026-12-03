using System;
using System.Collections.Generic;
using YARG.Core.Chart;
using static YARG.Core.Chart.EliteDrumNote;

namespace YARG.Gameplay.Visuals
{
    internal readonly struct EliteStompLeadIn
    {
        public readonly EliteDrumNote Stomp, OpenHat;
        public readonly int ForwardIndex;
        public readonly uint StartTick, EndTick, FadeOriginTick;

        private EliteStompLeadIn(EliteDrumNote stomp, uint start, uint end, uint fadeOrigin,
            EliteDrumNote openHat = null, int forwardIndex = -1)
        {
            Stomp = stomp;
            OpenHat = openHat;
            ForwardIndex = forwardIndex;
            StartTick = start;
            EndTick = end;
            FadeOriginTick = fadeOrigin;
        }

        public static List<EliteStompLeadIn> Build(IReadOnlyList<EliteDrumNote> chords,
            IReadOnlyList<EliteHiHatSustain> ringing, uint resolution, IReadOnlyList<uint> pairedKickTicks = null)
        {
            var result = new List<EliteStompLeadIn>();
            if (resolution == 0) return result;
            uint? lastStomp = null, lastClosed = null;
            var pairs = pairedKickTicks is { Count: > 0 } ? new HashSet<uint>(pairedKickTicks) : null;
            bool footMayBeAway = true;
            EliteDrumNote lastOpen = null;
            int nextTail = 0;
            for (int i = 0; i < chords.Count;)
            {
                uint tick = chords[i].Tick;
                EliteDrumNote stomp = null;
                EliteDrumNote open = null;
                bool closed = false, splash = false, secondKick = false;
                do
                {
                    foreach (var note in chords[i++].AllNotes)
                    {
                        if (note.IsBigRockEnding) continue;
                        secondKick |= note.Pad == (int)EliteDrumPad.Kick &&
                            (note.IsDoubleKick || note.IsKickFlam && pairs?.Contains(tick) == true);
                        splash |= note.OriginalPad == (int)EliteDrumPad.HatPedal && note.IsSplash;
                        if (note.OriginalPad == (int)EliteDrumPad.HatPedal && note.IsStomp)
                            stomp = note;
                        if (note.OriginalPad == (int)EliteDrumPad.HiHat)
                        {
                            if (note.IsOpen) open = note;
                            closed |= note.IsClosed;
                        }
                    }
                } while (i < chords.Count && chords[i].Tick == tick);

                if (stomp != null)
                {
                    bool followsOpen = lastOpen != null && (ulong)(tick - lastOpen.Tick) * 2 <= resolution;
                    uint start = (uint)Math.Max(0L, (long)tick - 2L * resolution);
                    if (lastStomp.HasValue) start = Math.Max(start, lastStomp.Value);
                    if (lastClosed.HasValue) start = Math.Max(start, lastClosed.Value);
                    bool closedTooRecently = lastClosed.HasValue && (ulong)(tick - lastClosed.Value) * 2 < resolution;
                    if (footMayBeAway && !closedTooRecently && start < tick)
                    {
                        while (nextTail < ringing.Count && ringing[nextTail].EndTick <= start) nextTail++;
                        uint cursor = start;
                        for (int j = nextTail; j < ringing.Count && ringing[j].StartTick < tick; j++)
                        {
                            var tail = ringing[j];
                            if (cursor < tail.StartTick)
                            {
                                bool joins = lastOpen != null && tail.StartTick == lastOpen.Tick && tail.EndTick == tick;
                                result.Add(new EliteStompLeadIn(stomp, cursor, tail.StartTick, start,
                                    joins ? lastOpen : null, joins ? j : -1));
                            }
                            cursor = Math.Max(cursor, tail.EndTick);
                        }
                        if (cursor < tick)
                        {
                            // Core omits very short open tails. Keep the visual handoff for those pairs too.
                            var openInGap = followsOpen && lastOpen.Tick >= cursor ? lastOpen : null;
                            result.Add(new EliteStompLeadIn(stomp, cursor, tick, start, openInGap));
                        }
                    }
                    lastStomp = tick;
                }
                if (secondKick) footMayBeAway = true;
                if (closed || splash || stomp != null) footMayBeAway = false;
                if (open != null) lastOpen = open;
                if (closed) lastClosed = tick;
            }
            return result;
        }
    }
}
