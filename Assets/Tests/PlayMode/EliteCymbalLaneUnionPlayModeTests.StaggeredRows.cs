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
        [UnityTest]
        public IEnumerator StaggeredRowNoteHeadsAndRollsMatchTheirReceptorsAndRestoreTheCodaBoard()
        {
            var settings = Production("YARG.Settings.SettingsManager").GetProperty("Settings").GetValue(null);
            var selector = settings.GetType().GetProperty("EliteFretStudy").GetValue(settings);
            var value = selector.GetType().GetProperty("Value");
            var saved = value.GetValue(selector);
            var set = selector.GetType().GetMethod("SetValueWithoutNotify");
            try
            {
                set.Invoke(selector, new[] { Enum.Parse(value.PropertyType, "StaggeredRows") });
                yield return ShowStaggeredRolls(
                    (EliteDrumPad.Tom3, PhraseType.EliteDrums_Tom3Lane, .125, .875),
                    (EliteDrumPad.RightCrash, PhraseType.EliteDrums_RightCrashLane, .25, 1));

                var player = Fixture.Player;
                var type = player.GetType();
                var row = (Component)type.GetField("_staggeredFrets", INSTANCE).GetValue(player);
                var receptors = (IDictionary)row.GetType().GetField("_frets", INSTANCE).GetValue(row);
                var front = ((Component)receptors[(int)EliteDrumPad.Tom3]).transform.localPosition;
                var rear = ((Component)receptors[(int)EliteDrumPad.RightCrash]).transform.localPosition;
                Assert.That(rear.x, Is.GreaterThan(front.x));
                Assert.That(rear.z, Is.GreaterThan(front.z));
                float speed = (float)type.GetProperty("NoteSpeed").GetValue(player);
                double now = (double)Fixture.Manager.GetType().GetProperty("VisualTime").GetValue(Fixture.Manager);
                float strike = (float)Production("YARG.Gameplay.Player.TrackPlayer").GetField("STRIKE_LINE_POS").GetValue(null);
                foreach (var lane in SpawnedLanes())
                {
                    double time = StartOf(lane);
                    var target = time == .125 ? front : rear;
                    Assert.That(lane.transform.localPosition.x, Is.EqualTo(target.x).Within(.003f));
                    Assert.That(lane.transform.localPosition.z, Is.EqualTo(strike + target.z + (time - now) * speed).Within(.003f));
                }
                foreach (var parent in Playable.Notes)
                foreach (var note in parent.AllNotes)
                    type.GetMethod("SpawnNote", INSTANCE).Invoke(player, new object[] { note });
                var elements = player.GetComponentsInChildren(Production("YARG.Gameplay.Visuals.EliteDrumsNoteElement"))
                    .Where(element => element.GetType().GetProperty("NoteRef").GetValue(element) != null).ToArray();
                Assert.That(elements, Has.Length.EqualTo(4));
                foreach (var element in elements)
                {
                    var note = (EliteDrumNote)element.GetType().GetProperty("NoteRef").GetValue(element);
                    var target = note.Pad == (int)EliteDrumPad.Tom3 ? front : rear;
                    var renderers = element.GetComponentsInChildren<MeshRenderer>().Where(renderer => renderer.enabled).ToArray();
                    var bounds = renderers[0].bounds;
                    foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
                    Assert.That(player.transform.InverseTransformPoint(bounds.center).x, Is.EqualTo(target.x).Within(.025f));
                    Assert.That(element.transform.localPosition.z, Is.EqualTo(strike + target.z + (note.Time - now) * speed).Within(.003f));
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
            finally
            {
                set.Invoke(selector, new[] { saved });
            }
        }
    }
}
