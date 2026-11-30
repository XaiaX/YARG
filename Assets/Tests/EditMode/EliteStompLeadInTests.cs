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

        private static (uint Start, uint End)[] Build(params EliteDrumNote[] notes)
        {
            var chart = new InstrumentDifficulty<EliteDrumNote>(Instrument.EliteDrums, Difficulty.Expert,
                notes.OrderBy(n => n.Tick).ToList(), new(), new());
            var sync = new SyncTrack(480);
            sync.Tempos.Add(new TempoChange(120, 0, 0));
            var sustains = EliteHiHatSustain.Generate(chart, sync);
            var type = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("YARG.Gameplay.Visuals.EliteStompLeadIn"))
                .First(t => t != null);
            var result = (IEnumerable)type.GetMethod("Build").Invoke(null, new object[] { chart.Notes, sustains, 480u });
            return result.Cast<object>().Select(v => ((uint)type.GetField("StartTick").GetValue(v),
                (uint)type.GetField("EndTick").GetValue(v))).ToArray();
        }

        [TestCase(1920u, false)]
        [TestCase(1921u, true)]
        public void PreviousExplicitStompAtWholeNoteStillCounts(uint distance, bool isolated)
        {
            var intervals = Build(Note(960), Note(960 + distance));
            Assert.That(intervals.Length, Is.EqualTo(isolated ? 2 : 1));
            Assert.That(intervals[0], Is.EqualTo((0u, 960u)));
            if (isolated) Assert.That(intervals[1], Is.EqualTo((distance, 960 + distance)));
        }

        [TestCase(240u, true)]
        [TestCase(241u, false)]
        public void OpenWithinEighthOverridesIsolationAndHandsOffToForwardSustain(uint gap, bool visible)
        {
            var open = Note(1920 - gap, EliteDrumPad.HiHat, EliteDrumsHatState.Open);
            var intervals = Build(Note(720), open, Note(1920));
            Assert.That(intervals.Length, Is.EqualTo(visible ? 2 : 1));
            if (visible) Assert.That(intervals[1], Is.EqualTo((960u, open.Tick)));
        }

        [TestCase(240u, true)]
        [TestCase(239u, false)]
        public void InterveningClosedHatLimitsLeadIn(uint gap, bool visible)
        {
            var intervals = Build(Note(1920 - gap, EliteDrumPad.HiHat, EliteDrumsHatState.Closed), Note(1920));
            Assert.That(intervals.Length, Is.EqualTo(visible ? 1 : 0));
            if (visible) Assert.That(intervals[0], Is.EqualTo((1920 - gap, 1920u)));
        }

        [Test]
        public void StompNearSongStartUsesAvailableTicksAndCoincidentClosedIsNotIntervening()
        {
            var stomp = Note(120);
            stomp.AddChildNote(Note(120, EliteDrumPad.HiHat, EliteDrumsHatState.Closed));
            Assert.That(Build(stomp), Is.EqualTo(new[] { (0u, 120u) }));
        }

        [Test]
        public void SplashAndInvisiblePedalCannotCreateCuesAndChordChildCan()
        {
            var chord = Note(3840, EliteDrumPad.Snare);
            chord.AddChildNote(Note(3840));
            var intervals = Build(Note(2640, kind: EliteDrumsHatPedalType.Splash),
                Note(2760, kind: EliteDrumsHatPedalType.InvisibleTerminator), chord);
            Assert.That(intervals, Is.EqualTo(new[] { (2880u, 3840u) }));
        }
    }
}
