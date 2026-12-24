using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using YARG.Core.Chart;
using YARG.Core.Engine;
using static YARG.Core.Chart.EliteDrumNote;

namespace YARG.Tests.PlayMode
{
    public sealed partial class EliteCymbalLaneUnionPlayModeTests
    {
        private static readonly bool[] MoveSplitFrets = { false, true };

        [UnityTest]
        public IEnumerator LegacyStaggeredProfileUsesThinBandsAndRestoresTheCodaBoard(
            [ValueSource(nameof(MoveSplitFrets))] bool moveFrets)
        {
            var profile = Profile();
            profile.MoveThinBands = moveFrets;
            profile.EliteRows = YARG.Core.Game.EliteRowArrangement.Staggered;
            yield return ShowStaggeredRolls(profile,
                (EliteDrumPad.Tom3, PhraseType.EliteDrums_Tom3Lane, .125, .875),
                (EliteDrumPad.RightCrash, PhraseType.EliteDrums_RightCrashLane, .25, 1));

            var player = Fixture.Player;
            var type = player.GetType();
            var row = (Component)type.GetField("_staggeredFrets", INSTANCE).GetValue(player);
            var receptors = (IDictionary)row.GetType().GetField("_frets", INSTANCE).GetValue(row);
            var update = type.GetMethod("UpdateRollFrets", INSTANCE);
            update.Invoke(player, new object[] { -1d });
            var tomFret = ((Component)receptors[(int)EliteDrumPad.Tom3]).transform;
            var crashFret = ((Component)receptors[(int)EliteDrumPad.RightCrash]).transform;
            var front = tomFret.localPosition;
            var rear = crashFret.localPosition;
            Assert.That(rear.x, Is.GreaterThan(front.x));
            Assert.That(rear.z, Is.GreaterThan(front.z));
            float speed = (float)type.GetProperty("NoteSpeed").GetValue(player);
            double now = (double)Fixture.Manager.GetType().GetProperty("VisualTime").GetValue(Fixture.Manager);
            float strike = (float)Production("YARG.Gameplay.Player.TrackPlayer").GetField("STRIKE_LINE_POS").GetValue(null);
            var lanes = SpawnedLanes().OrderBy(StartOf).ToArray();
            Assert.That(lanes, Has.Length.EqualTo(2));
            foreach (var lane in lanes)
            {
                double time = StartOf(lane);
                Assert.That(lane.transform.localPosition.z, Is.EqualTo(strike + (time - now) * speed).Within(.003f));
            }
            var tom = LaneCrossSection(lanes[0], .5);
            var crash = LaneCrossSection(lanes[1], .5);
            Assert.That(tom.Center + tom.Width / 2, Is.LessThanOrEqualTo(crash.Center - crash.Width / 2 + .003f));
            Assert.That(crash.Center - tom.Center, Is.GreaterThan(rear.x - front.x + .025f));
            update.Invoke(player, new object[] { .5d });
            Assert.That(tomFret.localPosition.x,
                Is.EqualTo(moveFrets ? tom.Center : front.x).Within(.012f));
            Assert.That(crashFret.localPosition.x,
                Is.EqualTo(moveFrets ? crash.Center : rear.x).Within(.012f));
            foreach (var parent in Playable.Notes)
            foreach (var note in parent.AllNotes)
                type.GetMethod("SpawnNote", INSTANCE).Invoke(player, new object[] { note });
            var elements = player.GetComponentsInChildren(Production("YARG.Gameplay.Visuals.EliteDrumsNoteElement"))
                .Where(element => element.GetType().GetProperty("NoteRef").GetValue(element) != null).ToArray();
            Assert.That(elements, Has.Length.EqualTo(4));
            foreach (var element in elements)
            {
                var note = (EliteDrumNote)element.GetType().GetProperty("NoteRef").GetValue(element);
                update.Invoke(player, new object[] { note.Time });
                bool isTom = note.Pad == (int)EliteDrumPad.Tom3;
                float target = LaneCrossSection(lanes[isTom ? 0 : 1], note.Time).Center;
                Assert.That((isTom ? tomFret : crashFret).localPosition.x,
                    Is.EqualTo(moveFrets ? target : (isTom ? front.x : rear.x)).Within(.012f));
                var renderers = element.GetComponentsInChildren<MeshRenderer>().Where(renderer => renderer.enabled).ToArray();
                var bounds = renderers[0].bounds;
                foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
                Assert.That(player.transform.InverseTransformPoint(bounds.center).x, Is.EqualTo(target).Within(.025f));
                Assert.That(element.transform.localPosition.z, Is.EqualTo(strike + (note.Time - now) * speed).Within(.003f));
            }

            var stock = Receptor(player, EliteDrumPad.Tom3).gameObject;
            Assert.That(stock.activeSelf, Is.False);
            var coda = new CodaSection(8, 2, 3);
            type.GetMethod("OnCodaStart", INSTANCE).Invoke(player, new object[] { coda });
            Assert.That(row.gameObject.activeSelf, Is.False);
            Assert.That(stock.activeSelf, Is.True);
            type.GetMethod("OnCodaEnd", INSTANCE).Invoke(player, new object[] { coda });
            Assert.That(stock.activeSelf, Is.False);
            Assert.That(row.gameObject.activeSelf, Is.True);
        }
    }
}
