// pattern: Imperative Shell
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using YARG.Core.Chart;
using YARG.Core.Game;
using static YARG.Core.Chart.EliteDrumNote;

namespace YARG.Tests.PlayMode
{
    public sealed partial class EliteCymbalLaneUnionPlayModeTests
    {
        [UnityTest]
        public IEnumerator AnchoredCollisionsOnlyHonorsDisabledProfileSizing()
        {
            var profile = Profile();
            profile.AnchorFrets = true;
            profile.DynamicFretWidths = false;
            profile.FretActivityMode = EliteFretActivityMode.Off;
            profile.AlwaysShowFretDots = false;
            profile.MarkExpandingFrets = true;
            var first = Note(EliteDrumPad.Tom3, 3);
            first.AddChildNote(Note(EliteDrumPad.Snare, 3));
            first.AddChildNote(Note(EliteDrumPad.HatPedal, 3));
            var collision = Note(EliteDrumPad.Tom3, 8);
            collision.AddChildNote(Note(EliteDrumPad.RightCrash, 8));
            Fixture = new InitializedElitePlayerFixture();
            yield return Fixture.Initialize(PreparedElitePlayerFixture.CreateChart(first, collision),
                profile, EliteDrumsLayoutPreset.Compact, noFail: true);
            var player = Fixture.Player;
            var pads = new[] { EliteDrumPad.Snare, EliteDrumPad.HiHat, EliteDrumPad.Tom1,
                EliteDrumPad.Tom2, EliteDrumPad.Tom3 };
            var receptors = pads.Select(pad => Receptor(player, pad).transform).ToArray();
            var widths = receptors.Select(r => r.localScale.x).ToArray();
            var centers = receptors.Select(r => r.localPosition.x).ToArray();
            foreach (var time in new[] { 2.5, 3, 7.5, 8 })
            {
                player.GetType().GetMethod("UpdateRollFrets", INSTANCE).Invoke(player, new object[] { time });
                Assert.That(receptors.Select(r => r.localScale.x), Is.EqualTo(widths).Within(.0001f));
                Assert.That(receptors.Select(r => r.localPosition.x), Is.EqualTo(centers).Within(.0001f));
                Assert.That(player.transform.Find("Elite fret boundary dots"), Is.Null);
            }
            profile.MarkerFrequency = EliteMarkerFrequency.Always;
            Assert.That(GetBoundaryDotsAtStrikeLine(player, 2.5), Has.Length.EqualTo(5));
            profile.MarkerFrequency = EliteMarkerFrequency.Never;
            player.GetType().GetMethod("UpdateRollFrets", INSTANCE).Invoke(player, new object[] { 8d });
            Assert.That(player.transform.Find("Elite fret boundary dots").gameObject.activeSelf, Is.False);
        }

        [UnityTest]
        public IEnumerator ActiveFretsAtRestDoNotForceDotsOnInFiesta()
        {
            var profile = Profile();
            var fiesta = Production("YARG.Themes.ThemePreset").GetField("FourteenNightFiesta").GetValue(null);
            profile.ThemePreset = (Guid)fiesta.GetType().GetField("Id").GetValue(fiesta);
            profile.MarkExpandingFrets = true;
            profile.AlwaysShowFretDots = false;
            profile.FretActivityMode = EliteFretActivityMode.FullyDynamic;
            var chord = Note(EliteDrumPad.Snare, 3);
            foreach (var pad in new[] { EliteDrumPad.HiHat, EliteDrumPad.Tom1, EliteDrumPad.Tom2, EliteDrumPad.Tom3 })
                chord.AddChildNote(Note(pad, 3));
            Fixture = new InitializedElitePlayerFixture();
            yield return Fixture.Initialize(PreparedElitePlayerFixture.CreateChart(chord, Note(EliteDrumPad.Snare, 10)),
                profile, EliteDrumsLayoutPreset.Compact, noFail: true);
            Assert.That(GetBoundaryDotsAtStrikeLine(Fixture.Player, 2.5), Is.Empty,
                "All five frets are active at their ordinary widths.");
            Assert.That(GetBoundaryDotsAtStrikeLine(Fixture.Player, 9.5), Has.Length.EqualTo(1),
                "An isolated expanding snare still gets a cue.");
            profile.AlwaysShowFretDots = true;
            Assert.That(GetBoundaryDotsAtStrikeLine(Fixture.Player, 2.5), Has.Length.EqualTo(5));
        }

        [UnityTest]
        public IEnumerator BoundaryDotsArriveOnEveryPhysicalSeamDuringMergedTransitions(
            [ValueSource(nameof(MirroredLayouts))] bool lefty)
        {
            var chart = CreateBoundaryDotTransitionChart();
            var profile = Profile();
            profile.LeftyFlip = lefty;
            profile.MarkExpandingFrets = false;
            Fixture = new InitializedElitePlayerFixture();
            yield return Fixture.Initialize(chart, profile, EliteDrumsLayoutPreset.Compact,
                noFail: true, enableLanes: false);

            var player = Fixture.Player;
            var update = player.GetType().GetMethod("UpdateRollFrets", INSTANCE);
            var dots = player.transform.Find("Elite fret boundary dots");
            Assert.That(dots, Is.Not.Null);
            var mesh = dots.GetComponent<MeshFilter>().sharedMesh;
            var noteSpeed = (float)player.GetType().GetProperty("NoteSpeed").GetValue(player);

            profile.AlwaysShowFretDots = false;
            foreach (int denominator in new[] { 32, 16, 64, 128, 8 })
            {
                profile.FretDotSubdivision = denominator;
                update.Invoke(player, new object[] { 1d });
                var vertices = mesh.vertices;
                float[] centers = Enumerable.Range(0, vertices.Length / 4)
                    .Select(i => (vertices[4 * i].z + vertices[4 * i + 2].z) * .5f)
                    .Where(z => z <= -2f + .5f * noteSpeed + .0001f).Distinct().ToArray();
                var expected = Enumerable.Range(0, denominator / 4 + 1)
                    .Select(i => -2f + (float)i * 2 / denominator * noteSpeed);
                Assert.That(centers, Is.EqualTo(expected).Within(.0001f), $"Rows at 1/{denominator}");
            }

            // The first ramp starts at 1 s and is fully expanded at 2 s.
            // Its quarter point distinguishes linear sizing from the fret geometry's easing.
            profile.DynamicMarkerSize = true;
            profile.SmallFretDotPercent = 25;
            foreach (var (time, fraction) in new[] { (1d, .25f), (1.25, .4375f), (2d, 1f),
                (4.5, 1f), (5.25, .8125f), (5.625, .25f) })
            {
                update.Invoke(player, new object[] { time });
                var vertices = mesh.vertices;
                float width = vertices[2].x - vertices[0].x;
                Assert.That(width, Is.EqualTo(.068f * fraction).Within(.0001f), $"Dot width at {time}s");
            }

            foreach (bool centers in new[] { false, true })
            {
                profile.MarkExpandingFrets = centers;
                foreach (bool dynamicSize in new[] { false, true })
                {
                    profile.DynamicMarkerSize = dynamicSize;
                    update.Invoke(player, new object[] { 1.25 });
                    var vertices = mesh.vertices;
                    var widths = Enumerable.Range(0, vertices.Length / 4)
                        .Where(i => Mathf.Abs((vertices[4 * i].z + vertices[4 * i + 2].z) * .5f + 2f) < .0001f)
                        .Select(i => vertices[4 * i + 2].x - vertices[4 * i].x).ToArray();
                    Assert.That(widths, Has.Length.EqualTo(centers ? 2 : 4));
                    Assert.That(widths, Is.All.EqualTo(.068f * (dynamicSize ? .4375f : 1f)).Within(.0001f));
                }
            }
            profile.SmallFretDotPercent = 0;
            foreach (bool centers in new[] { false, true })
            {
                profile.MarkExpandingFrets = centers;
                profile.DynamicMarkerSize = true;
                Assert.That(CentersAt(1d, 1d), Is.Empty, "A dynamic marker starts at zero with Small Dot set to None.");
                Assert.That(CentersAt(1.25, 1.25), Has.Count.EqualTo(centers ? 2 : 4));
                profile.DynamicMarkerSize = false;
                Assert.That(CentersAt(1d, 1d), Has.Count.EqualTo(centers ? 2 : 4));
            }
            profile.MarkExpandingFrets = false;

            var frets = new[] { EliteDrumPad.Snare, EliteDrumPad.HiHat, EliteDrumPad.Tom1,
                EliteDrumPad.Tom2, EliteDrumPad.Tom3 };
            if (lefty) Array.Reverse(frets);
            var columns = Array.ConvertAll(frets, pad => Receptor(player, pad).transform);

            // Check the sparsest setting across both overlapping and merged ramps.
            // The tempo change halves the interval between the final rows.
            foreach (double time in new[] { 1d, 1.25, 1.5, 1.75, 2d, 3d, 3.5, 4d, 5d, 5.25, 5.375, 5.5, 5.625 })
            {
                AssertSeamsAt(time, new[] { 1, 2, 3, 4 });
            }
            foreach (double time in new[] { 2.25, 2.5, 2.75, 4.25, 4.5, 4.75 })
                AssertSeamsAt(time, new[] { 1, 2, 3, 4 });
            foreach (double time in new[] { .75, 1.125, 2.125, 5.125, 5.75 })
                Assert.That(CentersAt(time, time), Is.Empty, $"No dot row at {time}s");
            Assert.That(CentersAt(1, 1), Has.Count.EqualTo(4), "A backward seek restores previous rows.");

            profile.AlwaysShowFretDots = true;
            AssertSeamsAt(2.5, new[] { 1, 2, 3, 4 });
            AssertSeamsAt(3.5, new[] { 1, 2, 3, 4 });

            void AssertSeamsAt(double time, int[] seams)
            {
                var approaching = CentersAt(time, time - .0625);
                var arriving = CentersAt(time, time);
                Assert.That(arriving, Has.Count.EqualTo(seams.Length), $"At {time}s");
                Assert.That(approaching, Is.EqualTo(arriving).Within(.0001f), $"In flight toward {time}s");
                for (int i = 0; i < seams.Length; i++)
                {
                    int seam = seams[i];
                    float expected = seam == 0 ? -1f :
                        columns[seam - 1].localPosition.x + .2f * columns[seam - 1].localScale.x;
                    Assert.That(arriving[i], Is.EqualTo(expected).Within(.0001f), $"Seam {seam} at {time}s");
                }
            }

            List<float> CentersAt(double rowTime, double visualTime)
            {
                update.Invoke(player, new object[] { visualTime });
                var vertices = mesh.vertices;
                var centers = new List<float>();
                float z = -2f + (float)(rowTime - visualTime) * noteSpeed;
                for (int i = 0; i < vertices.Length; i += 4)
                {
                    var center = (vertices[i] + vertices[i + 2]) * .5f;
                    if (Mathf.Abs(center.z - z) < .0001f) centers.Add(center.x);
                }
                return centers;
            }
        }

        [UnityTest]
        public IEnumerator HeldCenterDotsUseSavedFretColorsAndPreserveAlwaysOnGrid(
            [ValueSource(nameof(MirroredLayouts))] bool lefty)
        {
            var profile = Profile();
            profile.LeftyFlip = lefty;
            var layout = (EliteDrumsLayoutPreset)EliteDrumsLayoutPreset.Compact.CopyWithNewName("Sparse held color slots");
            layout = EliteDrumsLayoutEditor.MoveColumn(layout, 3, 7);
            layout = EliteDrumsLayoutEditor.MoveColumn(layout, 4, 9);
            var occupied = Note(EliteDrumPad.Tom3, 2.75);
            // A converted off-grid head can share the MIDI tick and have a distinct arrival.
            occupied.AddChildNote(new EliteDrumNote(EliteDrumPad.Tom2, DrumNoteType.Neutral,
                EliteDrumsHatState.Indifferent, EliteDrumsHatPedalType.Stomp, false, DrumNoteFlags.None,
                NoteFlags.None, EliteDrumsChannelFlag.None, 2.7504, occupied.Tick, false));
            profile.MarkExpandingFrets = false;
            profile.AlwaysShowFretDots = false;
            Fixture = new InitializedElitePlayerFixture();
            yield return Fixture.Initialize(CreateBoundaryDotTransitionChart(occupied), profile, layout,
                noFail: true, enableLanes: false);

            var colors = new ColorProfile("Distinct saved fret tints");
            var orange = new Color32(212, 66, 26, 255);
            var green = new Color32(25, 171, 190, 255);
            colors.EliteDrums.Fret8 = System.Drawing.Color.FromArgb(orange.r, orange.g, orange.b);
            colors.EliteDrums.Fret10 = System.Drawing.Color.FromArgb(green.r, green.g, green.b);
            Fixture.Session.GetType().GetProperty("ColorProfile").SetValue(Fixture.Session, colors);
            var player = Fixture.Player;
            var tom2 = Receptor(player, EliteDrumPad.Tom2).transform;
            var tom3 = Receptor(player, EliteDrumPad.Tom3).transform;

            var defaultDots = AtStrikeLine(2.5);
            Assert.That(defaultDots, Has.Length.EqualTo(4));
            Assert.That(defaultDots.Select(dot => dot.Tint.a), Is.All.EqualTo((byte)0));
            profile.MarkExpandingFrets = true;

            var held = AtStrikeLine(2.5);
            Assert.That(held.Select(dot => dot.Tint), Is.EqualTo(lefty ? new[] { green, orange } : new[] { orange, green }));
            Assert.That(held.Single(dot => dot.Tint.Equals(orange)).X, Is.EqualTo(tom2.localPosition.x).Within(.0001f));
            Assert.That(held.Single(dot => dot.Tint.Equals(green)).X, Is.EqualTo(tom3.localPosition.x).Within(.0001f));
            Assert.That(AtStrikeLine(2.75).Select(dot => dot.Tint), Is.EqualTo(new[] { orange }));
            var transitioning = AtStrikeLine(3.5);
            Assert.That(transitioning.Select(dot => dot.Tint), Is.EqualTo(lefty ? new[] { green, orange } : new[] { orange, green }));
            Assert.That(AtStrikeLine(4.5).Select(dot => dot.Tint), Is.EqualTo(new[] { green }));

            profile.AlwaysShowFretDots = true;
            var combined = AtStrikeLine(2.5);
            Assert.That(combined, Has.Length.EqualTo(5));
            Assert.That(combined, Does.Contain(held[0]));
            Assert.That(combined, Does.Contain(held[1]));
            Assert.That(AtStrikeLine(2.75), Has.Length.EqualTo(4));
            Assert.That(AtStrikeLine(.5).Select(dot => dot.Tint.a), Is.EqualTo(new byte[] { 255, 255, 255, 255, 255 }));
            Assert.That(AtStrikeLine(3.5), Has.Length.EqualTo(5));
            var mesh = player.transform.Find("Elite fret boundary dots").GetComponent<MeshFilter>().sharedMesh;
            foreach (bool dynamicSize in new[] { true, false })
            {
                profile.DynamicMarkerSize = dynamicSize;
                profile.SmallFretDotPercent = 50;
                AtStrikeLine(1.25);
                var vertices = mesh.vertices;
                var widths = Enumerable.Range(0, vertices.Length / 4)
                    .Where(i => Mathf.Abs((vertices[4 * i].z + vertices[4 * i + 2].z) * .5f + 2f) < .0001f)
                    .Select(i => vertices[4 * i + 2].x - vertices[4 * i].x).OrderBy(w => w).ToArray();
                Assert.That(widths, Is.EqualTo(new[] { .034f, .034f, .034f,
                    dynamicSize ? .0425f : .068f, dynamicSize ? .0425f : .068f }).Within(.0001f));
                profile.SmallFretDotPercent = 0;
                Assert.That(AtStrikeLine(2.5), Has.Length.EqualTo(2));
            }

            (float X, Color32 Tint)[] AtStrikeLine(double time) => GetBoundaryDotsAtStrikeLine(player, time);
        }

        [UnityTest]
        public IEnumerator AllFretCenterDotsRespectProjectedChordAndFootNoteFootprints(
            [ValueSource(nameof(MirroredLayouts))] bool lefty)
        {
            var profile = Profile();
            profile.LeftyFlip = lefty;
            var layout = (EliteDrumsLayoutPreset)EliteDrumsLayoutPreset.Compact.CopyWithNewName("Projected center dots");
            layout = EliteDrumsLayoutEditor.Place(layout, 3, "ride>left-crash");
            var projectedChord = Note(EliteDrumPad.Snare, 1.25);
            projectedChord.AddChildNote(Note(EliteDrumPad.LeftCrash, 1.25));
            projectedChord.AddChildNote(Note(EliteDrumPad.Ride, 1.25));
            var terminator = Note(EliteDrumPad.HatPedal, .5);
            terminator.HatPedalType = EliteDrumsHatPedalType.InvisibleTerminator;
            var chart = CreateBoundaryDotTransitionChart(terminator, Note(EliteDrumPad.HatPedal, .75),
                projectedChord, Note(EliteDrumPad.Kick, 1.5));
            profile.ColoredFretDots = true;
            profile.MarkExpandingFrets = true;
            profile.AlwaysShowFretDots = false;
            Fixture = new InitializedElitePlayerFixture();
            yield return Fixture.Initialize(chart, profile, layout, noFail: true, enableLanes: false);

            AssertColoredCenters(1.25, EliteDrumPad.Tom3);
            Assert.That(Row(1.5), Is.Empty, "A full-width kick owns every center on its subdivision.");
            AssertColoredCenters(2.5, EliteDrumPad.Tom2, EliteDrumPad.Tom3);
            profile.AlwaysShowFretDots = true;
            AssertColoredCenters(.5, EliteDrumPad.Snare, EliteDrumPad.HiHat, EliteDrumPad.Tom1,
                EliteDrumPad.Tom2, EliteDrumPad.Tom3);
            AssertColoredCenters(.75, EliteDrumPad.Tom2, EliteDrumPad.Tom3);
            AssertColoredCenters(2.5, EliteDrumPad.Snare, EliteDrumPad.HiHat, EliteDrumPad.Tom1, EliteDrumPad.Tom2, EliteDrumPad.Tom3);
            Assert.That(Row(1.5), Is.Empty, "Always Show must not replace a completely occupied row.");

            (float X, Color32 Tint)[] Row(double time) => GetBoundaryDotsAtStrikeLine(Fixture.Player, time);

            void AssertColoredCenters(double time, params EliteDrumPad[] pads)
            {
                var row = Row(time);
                var expected = pads.Select(pad => Receptor(Fixture.Player, pad).transform.localPosition.x)
                    .OrderBy(x => x).ToArray();
                Assert.That(row.Select(dot => dot.X), Is.EqualTo(expected).Within(.0001f), $"Head footprints at {time}s");
                Assert.That(row.Select(dot => dot.Tint.a), Is.All.EqualTo((byte)255));
            }
        }

        [UnityTest]
        public IEnumerator AutomaticFretColorsFollowCollisionSlots([ValueSource(nameof(MirroredLayouts))] bool lefty)
        {
            var profile = Profile();
            profile.AutomaticFretColors = true;
            profile.LeftyFlip = lefty;
            profile.MarkExpandingFrets = true;
            profile.AlwaysShowFretDots = false;
            profile.ColoredFretDots = false;
            Fixture = new InitializedElitePlayerFixture();
            yield return Fixture.Initialize(CreateBoundaryDotTransitionChart(), profile, EliteDrumsLayoutPreset.Compact,
                noFail: true, enableLanes: false);

            var dots = GetBoundaryDotsAtStrikeLine(Fixture.Player, 2.5);
            Assert.That(dots.Length, Is.EqualTo(4));
            var fret = Receptor(Fixture.Player, EliteDrumPad.Tom3).transform;
            float center = fret.localPosition.x;
            float offset = .1f * fret.localScale.x;
            var pair = dots.Where(dot => Mathf.Abs(dot.X - center) < .2f * fret.localScale.x).ToArray();
            Assert.That(pair.Select(dot => dot.X), Is.EqualTo(new[] { center - offset, center + offset }).Within(.0001f));
            var palette = ((ColorProfile)Fixture.Session.GetType().GetProperty("ColorProfile").GetValue(Fixture.Session)).EliteDrums;
            var expected = lefty ? new[] { palette.RightCrashNote, palette.Tom3Note }
                : new[] { palette.Tom3Note, palette.RightCrashNote };
            Assert.That(pair.Select(dot => dot.Tint), Is.EqualTo(expected.Select(c => new Color32(c.R, c.G, c.B, 255))));
            var material = fret.GetComponentsInChildren<MeshRenderer>(true).SelectMany(r => r.sharedMaterials)
                .First(m => m != null && m.HasProperty("_EliteFretCymbal") && m.GetVector("_EliteFretCymbal").w != 0);
            Assert.That(material.GetVector("_EliteFretCymbal").w, Is.EqualTo(lefty ? -1f : 1f));
            Assert.That(material.GetFloat("_EliteFretExpansion"), Is.EqualTo(1f));
            GetBoundaryDotsAtStrikeLine(Fixture.Player, 5.625);
            Assert.That(material.GetFloat("_EliteFretExpansion"), Is.Zero);
        }

        private static (float X, Color32 Tint)[] GetBoundaryDotsAtStrikeLine(Component player, double time)
        {
            player.GetType().GetMethod("UpdateRollFrets", INSTANCE).Invoke(player, new object[] { time });
            var mesh = player.transform.Find("Elite fret boundary dots").GetComponent<MeshFilter>().sharedMesh;
            var vertices = mesh.vertices;
            var tints = mesh.colors32;
            return Enumerable.Range(0, vertices.Length / 4)
                .Select(i => (Center: (vertices[4 * i] + vertices[4 * i + 2]) * .5f, Tint: tints[4 * i]))
                .Where(dot => Mathf.Abs(dot.Center.z + 2f) < .0001f)
                .Select(dot => (dot.Center.x, dot.Tint)).ToArray();
        }

        private static SongChart CreateBoundaryDotTransitionChart(params EliteDrumNote[] additional)
        {
            var tom3 = Stream("tom3", EliteDrumPad.Tom3, 3, 5);
            var crash = Stream("right-crash", EliteDrumPad.RightCrash, 3, 5);
            var tom2 = Stream("tom2", EliteDrumPad.Tom2, 3)[0];
            var ride = Stream("ride", EliteDrumPad.Ride, 3)[0];
            for (int i = 0; i < tom3.Length; i++)
                tom3[i].AddChildNote(crash[i]);
            tom3[0].AddChildNote(tom2);
            tom3[0].AddChildNote(ride);
            var chart = PreparedElitePlayerFixture.CreateChart(tom3.Concat(additional).OrderBy(note => note.Time).ToArray());
            chart.SyncTrack.Tempos.Add(new TempoChange(240, 5.25, 5040));
            foreach (double time in new[] { 2d, 3d, 4d, 5d })
                chart.SyncTrack.Beatlines.Add(new Beatline(BeatlineType.Strong, time, (uint)(time * 960)));
            chart.SyncTrack.Beatlines.Add(new Beatline(BeatlineType.Weak, 12, chart.SyncTrack.TimeToTick(12)));
            chart.SyncTrack.FinishLoading(chart.SyncTrack.TimeToTick(12));
            return chart;
        }

        [UnityTest]
        public IEnumerator AlwaysShowBoundaryDotsAddsTheVisibleGridToANonExpandingLayout()
        {
            var chart = PreparedElitePlayerFixture.CreateChart(Stream("snare", EliteDrumPad.Snare, 2, 6));
            var profile = Profile();
            profile.MarkExpandingFrets = false;
            profile.AlwaysShowFretDots = false;
            Fixture = new InitializedElitePlayerFixture();
            yield return Fixture.Initialize(chart, profile, EliteDrumsLayoutPreset.Full, noFail: true);
            var player = Fixture.Player;
            var update = player.GetType().GetMethod("UpdateRollFrets", INSTANCE);
            update.Invoke(player, new object[] { 1d });
            Assert.That(player.transform.Find("Elite fret boundary dots"), Is.Null);

            profile.AlwaysShowFretDots = true;
            update.Invoke(player, new object[] { 3d });
            var dots = player.transform.Find("Elite fret boundary dots");
            Assert.That(dots, Is.Not.Null);
            var mesh = dots.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(MarkersAtStrikeLine(mesh), Has.Length.EqualTo(7));
            update.Invoke(player, new object[] { 1d });
            Assert.That(MarkersAtStrikeLine(mesh), Is.EqualTo(new[] { -.75f, -.5f, -.25f, 0f, .25f, .5f, .75f })
                .Within(.0001f));
            profile.NoteSpeed = .005f;
            update.Invoke(player, new object[] { 1d });
            Assert.That(mesh.vertexCount, Is.InRange(28, 512 * 7 * 4), "Dense normal rows stay bounded.");
            profile.AlwaysShowFretDots = false;
            update.Invoke(player, new object[] { 1d });
            Assert.That(mesh.vertexCount, Is.Zero);

            static float[] MarkersAtStrikeLine(Mesh mesh)
            {
                var vertices = mesh.vertices;
                return Enumerable.Range(0, vertices.Length / 4)
                    .Select(i => (vertices[4 * i] + vertices[4 * i + 2]) * .5f)
                    .Where(center => Mathf.Abs(center.z + 2f) < .0001f).Select(center => center.x).ToArray();
            }
        }
    }
}
