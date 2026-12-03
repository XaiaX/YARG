using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using YARG.Core;
using YARG.Core.Chart;
using static YARG.Core.Chart.EliteDrumNote;

namespace YARG.Tests.EditMode
{
    public sealed class EliteStompLeadInTests
    {
        private static EliteDrumNote Note(uint tick, EliteDrumPad pad = EliteDrumPad.HatPedal,
            EliteDrumsHatState state = EliteDrumsHatState.Indifferent,
            EliteDrumsHatPedalType kind = EliteDrumsHatPedalType.Stomp) =>
            new(pad, DrumNoteType.Neutral, state, kind, false, DrumNoteFlags.None, NoteFlags.None,
                EliteDrumsChannelFlag.None, tick / 960d, tick, false);

        private static (uint Start, uint End)[] Build(params EliteDrumNote[] notes) => Build(null, notes);

        private static (uint Start, uint End)[] Build(uint[] pairs, EliteDrumNote[] notes)
        {
            var chart = new InstrumentDifficulty<EliteDrumNote>(Instrument.EliteDrums, Difficulty.Expert,
                notes.OrderBy(n => n.Tick).ToList(), new(), new());
            var sync = new SyncTrack(480);
            sync.Tempos.Add(new TempoChange(120, 0, 0));
            var sustains = EliteHiHatSustain.Generate(chart, sync);
            var type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("YARG.Gameplay.Visuals.EliteStompLeadIn"))
                .First(t => t != null);
            var result = (IEnumerable)type.GetMethod("Build").Invoke(null, new object[] { chart.Notes, sustains, 480u, pairs });
            return result.Cast<object>().Select(v => ((uint)type.GetField("StartTick").GetValue(v),
                (uint)type.GetField("EndTick").GetValue(v))).ToArray();
        }

        [TestCase(1920u)]
        [TestCase(3840u)]
        public void TimeAloneDoesNotRearmTheStompHint(uint distance)
        {
            var intervals = Build(Note(960), Note(960 + distance));
            Assert.That(intervals.Length, Is.EqualTo(1));
            Assert.That(intervals[0], Is.EqualTo((0u, 960u)));
        }

        [TestCase(240u)]
        [TestCase(241u)]
        public void OpenHandsOffWhenFootIsFree(uint gap)
        {
            var open = Note(1920 - gap, EliteDrumPad.HiHat, EliteDrumsHatState.Open);
            var intervals = Build(open, Note(1920));
            Assert.That(intervals[0], Is.EqualTo((960u, open.Tick)));
            Assert.That(intervals.Length, Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ClosedOpenStompNeedsNoCueUnlessSecondKickIntervenes(bool secondKick)
        {
            var kick = Note(1560, EliteDrumPad.Kick);
            kick.IsDoubleKick = secondKick;
            var intervals = Build(Note(1440, EliteDrumPad.HiHat, EliteDrumsHatState.Closed), kick,
                Note(1680, EliteDrumPad.HiHat, EliteDrumsHatState.Open), Note(1920));
            Assert.That(intervals.Length, Is.EqualTo(secondKick ? 1 : 0));
        }

        [Test]
        public void PairedKickFlamRearmsTheHint()
        {
            var kick = new EliteDrumNote(EliteDrumPad.Kick, DrumNoteType.Neutral, EliteDrumsHatState.Indifferent,
                EliteDrumsHatPedalType.Stomp, true, DrumNoteFlags.None, NoteFlags.None, EliteDrumsChannelFlag.None,
                2, 1920, false);
            var notes = new[] { Note(960), kick, Note(2880) };
            Assert.That(Build(notes).Length, Is.EqualTo(1));
            Assert.That(Build(new[] { kick.Tick }, notes).Length, Is.EqualTo(2));
        }

        [Test]
        public void StompNearSongStartUsesAvailableTicksAndCoincidentClosedIsNotIntervening()
        {
            var stomp = Note(120);
            stomp.AddChildNote(Note(120, EliteDrumPad.HiHat, EliteDrumsHatState.Closed));
            Assert.That(Build(stomp), Is.EqualTo(new[] { (0u, 120u) }));
        }

        [Test]
        public void InvisiblePedalCannotCreateCuesAndChordChildCan()
        {
            var chord = Note(3840, EliteDrumPad.Snare);
            chord.AddChildNote(Note(3840));
            var intervals = Build(Note(960, kind: EliteDrumsHatPedalType.InvisibleTerminator),
                Note(2760, kind: EliteDrumsHatPedalType.InvisibleTerminator), chord);
            Assert.That(intervals, Is.EqualTo(new[] { (2880u, 3840u) }));
        }
    }
}
