using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using YARG.Core;
using YARG.Core.Chart;
using YARG.Core.Engine;
using YARG.Core.Engine.Drums;
using YARG.Core.Engine.Drums.Engines;
using YARG.Core.Game;
using YARG.Core.Input;
using static YARG.Core.Chart.EliteDrumNote;

namespace YARG.Tests.EditMode
{
    public sealed class EliteUnisonDisplayTests
    {
        private const BindingFlags INSTANCE = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        private static Type Hud(string name) => Type.GetType("YARG.Gameplay.HUD." + name + ", Assembly-CSharp", true);

        private static EliteDrumNote Gem(EliteDrumPad pad, uint tick,
            EliteDrumsHatPedalType pedal = EliteDrumsHatPedalType.Stomp) =>
            new((int) pad, DrumNoteType.Neutral, EliteDrumsHatState.Open, pedal,
                false, DrumNoteFlags.None, NoteFlags.None, EliteDrumsChannelFlag.None, tick / 960d, tick, false);

        [TestCase(null, 2)]
        [TestCase(EliteDrumsHatPedalType.Stomp, 3)]
        [TestCase(EliteDrumsHatPedalType.InvisibleTerminator, 2)]
        public void EliteChordAdvancesIconAndMissingNextNoteShowsFailure(EliteDrumsHatPedalType? pedal, int hits)
        {
            var chart = new SongChart(480);
            chart.SyncTrack.Tempos.Add(new TempoChange(120, 0, 0));
            var drums = new InstrumentDifficulty<EliteDrumNote>(Instrument.EliteDrums, Difficulty.Expert);
            var chord = Gem(EliteDrumPad.Snare, 960);
            chord.AddChildNote(Gem(EliteDrumPad.HiHat, 960));
            if (pedal.HasValue)
                chord.AddChildNote(Gem(EliteDrumPad.HatPedal, 960, pedal.Value));
            drums.Notes.Add(chord);
            drums.Notes.Add(Gem(EliteDrumPad.Kick, 1920));
            drums.Phrases.Add(new Phrase(PhraseType.StarPower, 1, 1.5, 960, 1440));
            DrumPlaybackPreparer.Rebuild(drums);
            var guitar = new InstrumentDifficulty<GuitarNote>(Instrument.FiveFretGuitar, Difficulty.Expert);
            guitar.Phrases.Add(drums.Phrases[0].Clone());
            guitar.Phrases.Add(new Phrase(PhraseType.StarPower, 4, 1, 3840, 960));
            chart.FiveFretGuitar.AddDifficulty(Difficulty.Expert, guitar);
            float[] thresholds = { 1, 2, 3, 4, 5, 6 };
            var parameters = EnginePreset.Default.Drums.Create(thresholds, thresholds, DrumsEngineParameters.DrumMode.Elite);
            var engine = new EliteDrumsEngine(drums, chart.SyncTrack, parameters, false, true, autoHiHatPedal: pedal.HasValue);
            var manager = new EngineManager();
            var player = manager.Register(engine, drums, chart, RockMeterPreset.Normal);
            var owner = new GameObject("Elite unison");
            owner.SetActive(false);
            try
            {
                var type = Hud("UnisonDisplay");
                var display = owner.AddComponent(type);
                var group = owner.AddComponent(Hud("UnisonIconGroup"));
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Assets/Prefabs/Gameplay/HUD/UnisonBonus/Unison Icon.prefab");
                var icon = UnityEngine.Object.Instantiate(prefab, owner.transform).GetComponent(Hud("UnisonIcon"));
                ((IDictionary) group.GetType().GetField("_icons", INSTANCE).GetValue(group))[0] = icon;
                group.GetType().GetMethod("Initialize").Invoke(group, new object[] { 1 });
                group.GetType().GetMethod("AddParticipant").Invoke(group, new object[] { 0, player.UnisonPhrases[0].NoteCount });
                type.GetField("_activeUnisonObject", INSTANCE).SetValue(display, group);
                foreach (string name in new[] { "_headerText", "_backgroundImage" })
                {
                    var field = type.GetField(name, INSTANCE);
                    var child = new GameObject(name, typeof(RectTransform));
                    child.transform.SetParent(owner.transform);
                    field.SetValue(display, child.AddComponent(field.FieldType));
                }
                var data = Activator.CreateInstance(type.GetNestedType("UnisonPhraseData", BindingFlags.NonPublic));
                data.GetType().GetField("Event").SetValue(data, manager.UnisonEvents[0]);
                ((IList) type.GetField("_phrases", INSTANCE).GetValue(display)).Add(data);
                var states = (IDictionary) type.GetField("_unisonState", INSTANCE).GetValue(display);
                states[0] = Activator.CreateInstance(type.GetNestedType("EngineUnisonState", BindingFlags.NonPublic));
                var priorHits = engine.OnNoteHit;
                type.GetMethod("SubscribeToEngineEvents", INSTANCE).Invoke(display, new object[] { player });

                foreach (var action in new[] { EliteDrumsAction.EliteSnare, EliteDrumsAction.EliteOpenHiHat })
                {
                    var input = GameInput.Create(1, action, .8f);
                    engine.QueueInput(ref input);
                }
                engine.Update(1.3);
                Assert.That(icon.GetType().GetField("_progress", INSTANCE).GetValue(icon), Is.EqualTo((float) hits / (hits + 1)).Within(.001));
                engine.Update(2.4);
                Assert.That(icon.GetType().GetField("_hasFailed", INSTANCE).GetValue(icon), Is.True);
                type.GetMethod("GameplayDestroy", INSTANCE).Invoke(display, null);
                Assert.That(engine.OnNoteHit, Is.EqualTo(priorHits));
                Assert.That(engine.OnPedalAssisted, Is.Null);
                Assert.That(engine.OnStarPowerPhraseMissed, Is.Null);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(owner);
            }
        }
    }
}
