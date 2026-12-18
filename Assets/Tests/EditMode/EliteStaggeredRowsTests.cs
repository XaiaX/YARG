using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using static YARG.Core.Chart.EliteDrumNote;
using YARG.Core.Chart;
using YARG.Core.Game;
using Pad = YARG.Core.Chart.EliteDrumNote.EliteDrumPad;

namespace YARG.Tests.EditMode
{
    public sealed class EliteStaggeredRowsTests
    {
        private const BindingFlags FIELDS = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void SharedColumnDirectionAndExclusiveHatRespectSavedOrder(bool lefty, bool reverse)
        {
            var rows = Make(EliteDrumsLayoutPreset.Compact, lefty, true, true, reverse);
            var tom = Slot(rows, Pad.Tom1);
            var crash = Slot(rows, Pad.LeftCrash);
            Assert.That(crash.X > tom.X, Is.EqualTo(!(lefty ^ reverse)));
            var hat = Slot(rows, Pad.HiHat);
            foreach (var pad in new[] { Pad.Snare, Pad.Tom1, Pad.LeftCrash, Pad.Tom2, Pad.Ride, Pad.Tom3, Pad.RightCrash })
            {
                var other = Slot(rows, pad);
                Assert.That(Math.Abs(other.X - hat.X) + .00001f, Is.GreaterThanOrEqualTo((other.Width + hat.Width) * .5f));
            }
            var full = Make(EliteDrumsLayoutPreset.Full, lefty, true, false, reverse);
            Assert.That(Slot(full, Pad.Ride).X > Slot(full, Pad.Tom3).X, Is.EqualTo(!lefty));
            Assert.That(Slot(full, Pad.LeftCrash).X < Slot(full, Pad.Tom1).X, Is.EqualTo(!lefty));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CompactAndFullPreserveRowOrderAndMirrorAcrossTheWholeRoad(bool full)
        {
            var preset = full ? EliteDrumsLayoutPreset.Full : EliteDrumsLayoutPreset.Compact;
            var right = Make(preset, false);
            var left = Make(preset, true);
            var front = new[] { Pad.Snare, Pad.Tom1, Pad.Tom2, Pad.Tom3 }.Select(pad => Slot(right, pad)).ToArray();
            var back = new[] { Pad.HiHat, Pad.LeftCrash, Pad.Ride, Pad.RightCrash }.Select(pad => Slot(right, pad)).ToArray();
            float pitch = front[1].X - front[0].X;
            Assert.That(pitch, Is.GreaterThan(0f));
            for (int i = 0; i < 4; i++)
            {
                Assert.That(front[i].Z, Is.Zero);
                Assert.That(back[i].Z, Is.GreaterThan(0f));
                if (!full) Assert.That(back[i].X - front[i].X, Is.EqualTo(.5f * pitch).Within(.00001f));
            }
            Assert.That(front[0].X - front[0].Width * .5f, Is.GreaterThanOrEqualTo(-1f));
            Assert.That(back[^1].X + back[^1].Width * .5f, Is.LessThanOrEqualTo(1f));

            foreach (Pad pad in Enum.GetValues(typeof(Pad)))
            {
                if (pad is Pad.Kick or Pad.HatPedal or Pad.Wildcard) continue;
                var normal = Slot(right, pad);
                var mirror = Slot(left, pad);
                Assert.That(mirror.X, Is.EqualTo(-normal.X).Within(.00001f));
                Assert.That(mirror.Z, Is.EqualTo(normal.Z));
                Assert.That(mirror.Width, Is.EqualTo(normal.Width));
            }
            var seams = (float[])right.GetType().GetField("KickBoundaries", FIELDS).GetValue(right);
            Assert.That(seams.Length, Is.EqualTo(5));
            for (int i = 1; i < 4; i++)
                Assert.That(2 * (seams[i] - .5f), Is.EqualTo((front[i - 1].X + front[i].X) * .5f).Within(.00001f));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MergedCrashesShareOneReceptorInTheirSavedColumn(bool lefty)
        {
            var preset = EliteDrumsLayoutEditor.Place(EliteDrumsLayoutPreset.Compact, 4, "right-crash>left-crash");
            var rows = Make(preset, lefty, true);
            var drums = new[] { Pad.Snare, Pad.Tom1, Pad.Tom2, Pad.Tom3 }.Select(pad => Slot(rows, pad)).ToArray();
            var cymbals = new[] { Pad.HiHat, Pad.Ride, Pad.RightCrash }.Select(pad => Slot(rows, pad)).ToArray();
            float direction = lefty ? -1f : 1f;
            // The last column pairs the merged crashes with tom 3.
            Assert.That(direction * cymbals[2].X, Is.GreaterThan(direction * drums[3].X));
            for (int i = 1; i < drums.Length; i++)
                Assert.That(direction * drums[i].X, Is.GreaterThan(direction * drums[i - 1].X));
            Assert.That(Slot(rows, Pad.LeftCrash), Is.EqualTo(Slot(rows, Pad.RightCrash)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CollisionPoseClearsEveryOccupiedSlotOnReorderedMergedKit(bool lefty)
        {
            var preset = EliteDrumsLayoutPreset.Compact;
            preset.Merges = new[] { new EliteDrumsLayoutMerge
                { EffectiveId = "ride+right-crash", Sources = new[] { "ride", "right-crash" } } };
            preset.Slots[3].Cymbal = "ride+right-crash";
            preset.Slots[4].Cymbal = null;
            (preset.Slots[0], preset.Slots[4]) = (preset.Slots[4], preset.Slots[0]);
            var rows = Make(preset, lefty, true);
            var pads = new[] { Pad.HiHat, Pad.Snare, Pad.Tom1, Pad.LeftCrash, Pad.Tom2, Pad.RightCrash, Pad.Tom3 };
            var heads = pads.Select(pad => new EliteDrumNote(pad, DrumNoteType.Neutral,
                EliteDrumsHatState.Indifferent, EliteDrumsHatPedalType.Stomp, false,
                DrumNoteFlags.None, NoteFlags.None, EliteDrumsChannelFlag.None, 1, 960, false)).ToArray();
            foreach (var head in heads.Skip(1)) heads[0].AddChildNote(head);
            rows.GetType().GetMethod("PlanCollisions", FIELDS).Invoke(rows, new object[]
                { new[] { heads[0] }, (Func<EliteDrumNote, int>) (n => n.Pad), null, null, false });
            var hits = pads.Select(p => Slot(rows, p, 1)).OrderBy(slot => slot.X).ToArray();
            for (int i = 1; i < hits.Length; i++)
                Assert.That(hits[i].X - hits[i-1].X + .00001f,
                    Is.GreaterThanOrEqualTo((hits[i].Width + hits[i-1].Width) * .5f));
            Assert.That(hits[0].X - hits[0].Width * .5f, Is.GreaterThanOrEqualTo(-.94501f));
            Assert.That(hits[^1].X + hits[^1].Width * .5f, Is.LessThanOrEqualTo(.94501f));
            Assert.That(Slot(rows, Pad.RightCrash, 1), Is.EqualTo(Slot(rows, Pad.Ride, 1)));
            foreach (Pad pad in pads)
                Assert.That(Slot(rows, pad, 1.5), Is.EqualTo(Slot(rows, pad)));
        }

        [Test]
        public void ThreeChordSequenceKeepsClearanceAcrossDifferentArrivalTimes()
        {
            var rows = Make(EliteDrumsLayoutPreset.Compact, false, true);
            EliteDrumNote Head(Pad pad, double time) => new EliteDrumNote(pad, DrumNoteType.Neutral,
                EliteDrumsHatState.Indifferent, EliteDrumsHatPedalType.Stomp, false,
                DrumNoteFlags.None, NoteFlags.None, EliteDrumsChannelFlag.None, time, (uint)(960 * time), false);
            var chords = new[] { Head(Pad.HiHat, 1), Head(Pad.HiHat, 1.15), Head(Pad.HiHat, 1.3) };
            chords[0].AddChildNote(Head(Pad.Snare, 1));
            chords[1].AddChildNote(Head(Pad.Tom1, 1.15));
            chords[2].AddChildNote(Head(Pad.Snare, 1.3));
            chords[2].AddChildNote(Head(Pad.Tom1, 1.3));
            rows.GetType().GetMethod("PlanCollisions", FIELDS).Invoke(rows, new object[]
                { chords, (Func<EliteDrumNote,int>)(n => n.Pad), null, null, false });
            foreach (var chord in chords)
            {
                var hat = Slot(rows, Pad.HiHat, chord.Time);
                foreach (var child in chord.ChildNotes)
                {
                    var drum = Slot(rows, (Pad)child.Pad, chord.Time);
                    Assert.That(Math.Abs(drum.X - hat.X) + .00001f, Is.GreaterThanOrEqualTo((hat.Width + drum.Width) * .5f));
                }
                Assert.That(hat.Width, Is.GreaterThan(.8f * Slot(rows, Pad.HiHat).Width));
            }
            foreach (var a in chords)
            foreach (var b in chords)
            {
                var snare = Slot(rows, Pad.Snare, a.Time);
                var leftCrash = Slot(rows, Pad.LeftCrash, b.Time);
                Assert.That(snare.X + snare.Width * .5f, Is.LessThanOrEqualTo(leftCrash.X - leftCrash.Width * .5f + .00001f));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void StaggeredPedalIsCenteredAndOnlyNarrowsAtRoadEdge(bool lefty)
        {
            var rows = Make(EliteDrumsLayoutPreset.Compact, lefty, true);
            object[] args = { (int) Pad.HiHat, null };
            var lookup = rows.GetType().GetMethods(FIELDS).Single(m => m.Name == "TryGetHand" && m.GetParameters().Length == 2);
            Assert.That(lookup.Invoke(rows, args), Is.True);
            var (center, width) = ((float, float)) rows.GetType().GetMethod("GetPedalFootprint", FIELDS)
                .Invoke(rows, new[] { args[1] });
            var hat = Slot(rows, Pad.HiHat);
            Assert.That(center, Is.EqualTo(hat.X).Within(.00001f));
            Assert.That(width, Is.EqualTo(Math.Min(hat.Width * 3, 2 - 2 * Math.Abs(hat.X))).Within(.00001f));
            Assert.That(Math.Abs(center) + width * .5f, Is.LessThanOrEqualTo(1.00001f));
            Assert.That(Math.Abs(hat.X - center) + hat.Width * .5f, Is.LessThanOrEqualTo(width * .5f));
        }

        [Test]
        public void RepeatedChordKeepsItsPoseAcrossAnIsolatedSnare()
        {
            var rows = Make(EliteDrumsLayoutPreset.Compact, false, true);
            EliteDrumNote Head(Pad pad, double t) => new EliteDrumNote(pad, DrumNoteType.Neutral,
                EliteDrumsHatState.Indifferent, EliteDrumsHatPedalType.Stomp, false,
                DrumNoteFlags.None, NoteFlags.None, EliteDrumsChannelFlag.None, t, (uint)(960 * t), false);
            var chords = new[] { Head(Pad.HiHat, 1), Head(Pad.Snare, 1.4), Head(Pad.HiHat, 1.8) };
            chords[0].AddChildNote(Head(Pad.Snare, 1));
            chords[2].AddChildNote(Head(Pad.Snare, 1.8));
            rows.GetType().GetMethod("PlanCollisions", FIELDS).Invoke(rows, new object[]
                { chords, (Func<EliteDrumNote,int>)(n => n.Pad), null, null, false });
            var packed = Slot(rows, Pad.Snare, 1);
            Assert.That(packed, Is.Not.EqualTo(Slot(rows, Pad.Snare)));
            Assert.That(Slot(rows, Pad.Snare, 1.4), Is.EqualTo(packed));
            Assert.That(Slot(rows, Pad.Snare, 1.8), Is.EqualTo(packed));
            Assert.That(Slot(rows, Pad.Snare, 2.2), Is.EqualTo(Slot(rows, Pad.Snare)));
        }

        [TestCase(.25, false)]
        [TestCase(.625, true)]
        public void SoloHatsAtEitherEndShareTheCollisionPosition(double spacing, bool chained)
        {
            var rows = Make(EliteDrumsLayoutPreset.Compact, false, true);
            EliteDrumNote Head(Pad pad, double time) => new(pad, DrumNoteType.Neutral,
                chained ? EliteDrumsHatState.Open : EliteDrumsHatState.Closed, EliteDrumsHatPedalType.Stomp,
                false, DrumNoteFlags.None, NoteFlags.None, EliteDrumsChannelFlag.None, time, (uint)(960 * time), false);
            var notes = Enumerable.Range(0, 5).Select(i => Head(Pad.HiHat, 1 + i * spacing)).ToList();
            notes[2].AddChildNote(Head(Pad.Snare, notes[2].Time));
            var chart = new InstrumentDifficulty<EliteDrumNote>(YARG.Core.Instrument.EliteDrums, YARG.Core.Difficulty.Expert, notes, new(), new());
            var sync = new SyncTrack(480);
            sync.Tempos.Add(new TempoChange(120, 0, 0));
            rows.GetType().GetMethod("PlanCollisions", FIELDS).Invoke(rows, new object[]
                { notes, (Func<EliteDrumNote,int>)(n => n.Pad), null, EliteHiHatSustain.Generate(chart, sync), false });
            var packed = Slot(rows, Pad.HiHat, notes[2].Time);
            Assert.That(packed.X, Is.GreaterThan(Slot(rows, Pad.HiHat).X));
            foreach (var note in notes) Assert.That(Slot(rows, Pad.HiHat, note.Time), Is.EqualTo(packed));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ExpandedSnareFlamLeavesRoomForTheSimultaneousHat(bool lefty)
        {
            var rows = Make(EliteDrumsLayoutPreset.Compact, lefty, true);
            EliteDrumNote Head(Pad pad, bool flam) => new(pad, DrumNoteType.Neutral, EliteDrumsHatState.Indifferent,
                EliteDrumsHatPedalType.Stomp, flam, DrumNoteFlags.None, NoteFlags.None, EliteDrumsChannelFlag.None, 1, 960, false);
            var snare = Head(Pad.Snare, true);
            snare.AddChildNote(Head(Pad.HiHat, false));
            void Plan(bool expand) => rows.GetType().GetMethod("PlanCollisions", FIELDS).Invoke(rows, new object[]
                { new[] { snare }, (Func<EliteDrumNote, int>)(n => n.Pad), null, null, expand });
            Plan(false);
            var compact = Slot(rows, Pad.Snare, 1);
            Plan(true);
            var wide = Slot(rows, Pad.Snare, 1);
            var hat = Slot(rows, Pad.HiHat, 1);
            Assert.That(wide.Width, Is.GreaterThan(compact.Width));
            Assert.That(Math.Abs(wide.X - hat.X) + .00001f, Is.GreaterThanOrEqualTo((wide.Width + hat.Width) / 2));
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public void TrianglesReduceOnlySharedGemsAndSeparateTheChord(bool lefty, bool reduced)
        {
            var rows = Make(EliteDrumsLayoutPreset.Compact, lefty, thin: true, triangles: true, reduced: reduced);
            float pitch = 1.89f / 5.5f;
            Assert.That(Slot(rows, Pad.Snare).Width, Is.EqualTo(pitch).Within(.00001f));
            Assert.That(Slot(rows, Pad.HiHat).Width, Is.EqualTo(pitch).Within(.00001f));
            var tom = Slot(rows, Pad.Tom2);
            var ride = Slot(rows, Pad.Ride);
            Assert.That(tom.Width, Is.EqualTo(pitch * (reduced ? 5f / 6f : 1f)).Within(.00001f));
            Assert.That(Math.Abs(tom.X - ride.X), Is.EqualTo(pitch / 2).Within(.00001f));
            EliteDrumNote Hit(Pad pad) => new(pad, DrumNoteType.Neutral, EliteDrumsHatState.Indifferent,
                EliteDrumsHatPedalType.Stomp, false, DrumNoteFlags.None, NoteFlags.None, EliteDrumsChannelFlag.None, 1, 960, false);
            var chord = Hit(Pad.Tom2);
            chord.AddChildNote(Hit(Pad.Ride));
            rows.GetType().GetMethod("PlanCollisions", FIELDS).Invoke(rows, new object[]
                { new[] { chord }, (Func<EliteDrumNote, int>) (n => n.Pad), null, null, false });
            var a = Slot(rows, Pad.Tom2, 1);
            var b = Slot(rows, Pad.Ride, 1);
            Assert.That(Math.Abs(a.X - b.X) + .00001f, Is.GreaterThanOrEqualTo((a.Width + b.Width) / 2));
            var full = Make(EliteDrumsLayoutPreset.Full, lefty, thin: true, triangles: true, reduced: reduced);
            Assert.That(Slot(full, Pad.Ride).Width, Is.EqualTo(1.89f / 8).Within(.00001f));
        }

        [TestCase(false, false, true, true)]
        [TestCase(false, true, true, true)]
        [TestCase(true, false, true, true)]
        [TestCase(true, true, true, true)]
        [TestCase(false, true, true, false)]
        [TestCase(true, true, true, false)]
        [TestCase(false, false, false, false)]
        [TestCase(true, false, false, false)]
        public void SplitPairsKeepTheirWidthsEvenAtTheRail(bool lefty, bool reduced, bool triangles, bool moveFrets)
        {
            var rows = Make(EliteDrumsLayoutPreset.Compact, lefty, thin: true, both: true,
                triangles: triangles, reduced: reduced, moveFrets: moveFrets);
            var pads = new[] { Pad.Tom1, Pad.LeftCrash, Pad.Tom2, Pad.Ride, Pad.Tom3, Pad.RightCrash };
            EliteDrumNote Hit(Pad pad) => new(pad, DrumNoteType.Neutral, EliteDrumsHatState.Indifferent,
                EliteDrumsHatPedalType.Stomp, false, DrumNoteFlags.None, NoteFlags.None, EliteDrumsChannelFlag.None, 1, 960, false);
            for (int i = 1; i < pads.Length; i++)
            {
                var chord = Hit(pads[i - 1]);
                chord.AddChildNote(Hit(pads[i]));
                rows.GetType().GetMethod("PlanCollisions", FIELDS).Invoke(rows, new object[]
                    { new[] { chord }, (Func<EliteDrumNote, int>) (n => n.Pad), null, null, false });
                var a = Slot(rows, pads[i - 1], 1);
                var b = Slot(rows, pads[i], 1);
                Assert.That(a.Width, Is.EqualTo(Slot(rows, pads[i - 1]).Width).Within(.00001f), pads[i - 1].ToString());
                Assert.That(b.Width, Is.EqualTo(Slot(rows, pads[i]).Width).Within(.00001f));
                Assert.That(Math.Abs(a.X - b.X), Is.EqualTo((a.Width + b.Width) / 2).Within(.00001f));
                Assert.That(Math.Max(Math.Abs(a.X), Math.Abs(b.X)) + a.Width / 2, Is.LessThanOrEqualTo(.94501f));
            }
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(true, true)]
        public void SeparateTriangleRunsReserveBothEndCaps(bool lefty, bool reverse)
        {
            var layout = EliteDrumsLayoutPreset.Compact;
            layout.Slots[0].Cymbal = "left-crash";
            layout.Slots[2].Cymbal = null;
            var rows = Make(layout, lefty, thin: true, cymbalsLeft: reverse, triangles: true, reduced: true);
            const float PITCH = 1.89f / 6f;
            var pads = new[] { Pad.Snare, Pad.LeftCrash, Pad.HiHat, Pad.Tom1, Pad.Tom2, Pad.Ride, Pad.Tom3, Pad.RightCrash };
            var slots = pads.Select(pad => Slot(rows, pad)).OrderBy(slot => lefty ? -slot.X : slot.X).ToArray();
            var centers = new[] { .5f, 1f, 2f, 3f, 4f, 4.5f, 5f, 5.5f };
            for (int i = 0; i < slots.Length; i++)
            {
                float expected = (centers[i] - 3f) * PITCH * (lefty ? -1f : 1f);
                Assert.That(slots[i].X, Is.EqualTo(expected).Within(.00001f));
                Assert.That(slots[i].Width, Is.EqualTo(i is 2 or 3 ? PITCH : PITCH * 5 / 6).Within(.00001f));
            }
            Assert.That(Slot(rows, Pad.LeftCrash).X > Slot(rows, Pad.Snare).X, Is.EqualTo(!(lefty ^ reverse)));
        }

        [TestCase(6)]
        [TestCase(7)]
        public void TriangleWidthUsesResolvedColumnCount(int columns)
        {
            var layout = EliteDrumsLayoutPreset.Compact;
            layout.Slots[4].Cymbal = null;
            layout.Slots[5] = EliteDrumsLayoutSlot.Ordinary(null, "right-crash");
            if (columns == 7)
            {
                layout.Slots[3].Cymbal = null;
                layout.Slots[6] = EliteDrumsLayoutSlot.Ordinary(null, "ride");
            }
            var rows = Make(layout, false, thin: true, triangles: true, reduced: true);
            float pitch = 1.89f / (columns + .5f);
            Assert.That(Slot(rows, Pad.Tom1).Width, Is.EqualTo(pitch * columns / (columns + 1)).Within(.00001f));
            Assert.That(Slot(rows, Pad.RightCrash).Width, Is.EqualTo(pitch).Within(.00001f));
        }

        private static object Make(EliteDrumsLayoutPreset preset, bool lefty, bool thin = false, bool both = false, bool cymbalsLeft = false,
            bool triangles = false, bool reduced = false, bool moveFrets = true)
        {
            var assembly = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetType("YARG.Gameplay.Visuals.FretArray") != null);
            var info = assembly.GetType("YARG.Gameplay.Visuals.HighwayOrderingInfo", true);
            var ordering = (IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(int), info));
            var layout = EliteDrumsLayoutResolver.Resolve(preset);
            var sources = new[] { "hi-hat", "kick", "snare", "hi-hat", "left-crash", "tom1", "tom2", "tom3", "ride", "right-crash" };
            for (int i = 0; i < sources.Length; i++)
            {
                if (!layout.SourceToLane.TryGetValue(sources[i], out int logical)) continue;
                int position = lefty ? layout.Lanes.Count - 1 - logical : logical;
                ordering[i] = Activator.CreateInstance(info, position, logical + 1);
            }
            return Activator.CreateInstance(assembly.GetType("YARG.Gameplay.Visuals.EliteStaggeredRows", true),
                FIELDS, null, new object[] { ordering, 2f, lefty, thin, false, both, cymbalsLeft, triangles, reduced, moveFrets }, null);
        }

        private static (float X, float Z, float Width) Slot(object rows, Pad pad, double? time = null)
        {
            object[] args = time.HasValue ? new object[] { (int)pad, time.Value, null } : new object[] { (int)pad, null };
            Assert.That(rows.GetType().GetMethods(FIELDS).Single(m => m.Name == "TryGetHand" && m.GetParameters().Length == args.Length).Invoke(rows, args), Is.True);
            var slot = args[^1];
            float Get(string name) => (float) slot.GetType().GetField(name, FIELDS).GetValue(slot);
            return (Get("Center"), Get("ReceptorOffset"), Get("Width"));
        }
    }
}
