using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using YARG.Core;
using YARG.Core.Audio;
using YARG.Core.Chart;
using YARG.Core.Game;
using YARG.Core.Engine;
using YARG.Core.Engine.Drums;
using YARG.Core.Engine.Drums.Engines;
using YARG.Core.Input;
using static YARG.Core.Chart.EliteDrumNote;

namespace YARG.Tests.EditMode
{
    public sealed class DrumStemMutingTests
    {
        private const BindingFlags INSTANCE = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags STATIC = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly SongStem[] AllStems =
            { SongStem.Drums1, SongStem.Drums2, SongStem.Drums3, SongStem.Drums4 };
        private readonly List<GameObject> _hosts = new();
        private readonly List<Component> _players = new();
        private readonly List<IDisposable> _sessions = new();
        private readonly Dictionary<SongStem, double> _oldVolumes = new();
        private PropertyInfo _settingsProperty;
        private object _oldSettings;
        private Component _manager;
        private IDictionary _stemStates;
        private StemMixer _mixer;
        private bool _ownsAudio;

        private static Type Production(string name) => AppDomain.CurrentDomain.GetAssemblies()
            .Select(assembly => assembly.GetType(name)).First(type => type != null);

        [SetUp]
        public void SetUp()
        {
            var settingsType = Production("YARG.Settings.SettingsManager");
            _settingsProperty = settingsType.GetProperty("Settings", STATIC);
            _oldSettings = _settingsProperty.GetValue(null);
            foreach (var stem in AllStems) _oldVolumes.Add(stem, GlobalAudioHandler.GetVolumeSetting(stem));

            _ownsAudio = typeof(GlobalAudioHandler).GetField("_instance", STATIC).GetValue(null) == null;
            if (_ownsAudio)
            {
                Production("YARG.Helpers.PathHelper").GetMethod("Init").Invoke(null, null);
                typeof(GlobalAudioHandler).GetMethod("Initialize")
                    .MakeGenericMethod(Production("YARG.Audio.BASS.BassAudioManager")).Invoke(null, null);
            }

            var settings = Activator.CreateInstance(settingsType.GetNestedType("SettingContainer"));
            _settingsProperty.GetSetMethod(true).Invoke(null, new[] { settings });
            var mute = settings.GetType().GetProperty("MuteOnMiss").GetValue(settings);
            mute.GetType().GetProperty("Value").SetValue(mute, AudioFxMode.On);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var player in _players)
                Production("YARG.Gameplay.GameplayBehaviour").GetField("<GameManager>k__BackingField", INSTANCE)
                    .SetValue(player, null);
            foreach (var host in _hosts) UnityEngine.Object.DestroyImmediate(host);
            foreach (var session in _sessions) session.Dispose();
            _mixer?.Dispose();
            foreach (var (stem, volume) in _oldVolumes) GlobalAudioHandler.SetVolumeSetting(stem, volume);
            if (_ownsAudio) GlobalAudioHandler.Close();
            _settingsProperty?.GetSetMethod(true).Invoke(null, new[] { _oldSettings });
            _hosts.Clear();
            _players.Clear();
            _sessions.Clear();
            _oldVolumes.Clear();
            _manager = null;
            _mixer = null;
        }

        [TestCase(FourLaneDrumPad.YellowDrum)]
        [TestCase(FourLaneDrumPad.BlueDrum)]
        [TestCase(FourLaneDrumPad.GreenDrum)]
        public void StandardColoredMissMutesBothTomAndCymbalAudio(FourLaneDrumPad pad)
        {
            var player = Player(Instrument.FourLaneDrums);
            var note = ClassicNote(pad, DrumStem.Toms);
            Mute(player, note, true);
            AssertAudible(1, 1, 0, 0);
            Mute(player, note, false);
            AssertAudible(1, 1, 1, 1);
        }

        [TestCase(DrumStem.Toms)]
        [TestCase(DrumStem.Else)]
        public void StandardDisplacedRedPairsNonSnareRoles(DrumStem role)
        {
            var player = Player(Instrument.FourLaneDrums);
            Mute(player, ClassicNote(FourLaneDrumPad.RedDrum, role), true);
            AssertAudible(1, 1, 0, 0);
        }

        [TestCase(Instrument.FourLaneDrums)]
        [TestCase(Instrument.ProDrums)]
        [TestCase(Instrument.FiveLaneDrums)]
        public void SnareRoleOnlyMutesSnareEvenOnAColoredPad(Instrument output)
        {
            var player = Player(output);
            Mute(player, ClassicNote(FourLaneDrumPad.YellowDrum, DrumStem.Snare), true);
            AssertAudible(1, 0, 1, 1);
        }

        [TestCase(Instrument.ProDrums, DrumStem.Toms, 3)]
        [TestCase(Instrument.ProDrums, DrumStem.Else, 4)]
        [TestCase(Instrument.FiveLaneDrums, DrumStem.Toms, 3)]
        [TestCase(Instrument.FiveLaneDrums, DrumStem.Else, 4)]
        public void ProAndFiveLaneKeepSingleRoleMuting(Instrument output, DrumStem role, int stemNumber)
        {
            var player = Player(output);
            Mute(player, ClassicNote(FourLaneDrumPad.BlueDrum, role), true);
            AssertOnlyMuted(stemNumber);
        }

        [TestCase(EliteDrumPad.Kick, 1)]
        [TestCase(EliteDrumPad.Snare, 2)]
        [TestCase(EliteDrumPad.Tom1, 3)]
        [TestCase(EliteDrumPad.Tom2, 3)]
        [TestCase(EliteDrumPad.Tom3, 3)]
        [TestCase(EliteDrumPad.HiHat, 4)]
        [TestCase(EliteDrumPad.LeftCrash, 4)]
        [TestCase(EliteDrumPad.Ride, 4)]
        [TestCase(EliteDrumPad.RightCrash, 4)]
        [TestCase(EliteDrumPad.HatPedal, 4)]
        public void EliteMissOnlyMutesItsKitPiece(EliteDrumPad pad, int stemNumber)
        {
            var player = Player(Instrument.EliteDrums);
            var note = EliteNote(pad);
            Mute(player, note, true);
            AssertOnlyMuted(stemNumber);
            Mute(player, note, false);
            AssertAudible(1, 1, 1, 1);
        }

        [Test]
        public void EliteHitDoesNotRestoreAnotherMissedPiece()
        {
            var player = Player(Instrument.EliteDrums);
            Mute(player, EliteNote(EliteDrumPad.Snare), true);
            Mute(player, EliteNote(EliteDrumPad.Kick), false);
            AssertAudible(1, 0, 1, 1);
        }

        [TestCase(EliteDrumPad.Snare, DrumStem.Else, 4)]
        [TestCase(EliteDrumPad.Tom1, DrumStem.Snare, 2)]
        public void EliteUpconversionUsesTheResolvedAudioRoleInsteadOfTheVisualPad(
            EliteDrumPad pad, DrumStem role, int stemNumber)
        {
            var player = Player(Instrument.EliteDrums);
            var note = new EliteDrumNote(pad, DrumNoteType.Neutral, EliteDrumsHatState.Indifferent,
                EliteDrumsHatPedalType.Stomp, false, DrumNoteFlags.None, NoteFlags.None,
                EliteDrumsChannelFlag.None, 1, 480, false, drumStem: role);
            Mute(player, note, true);
            AssertOnlyMuted(stemNumber);
        }

        [Test]
        public void EliteEasyKickJudgmentRestoresTomAndCymbalAudioButNotSnare()
        {
            var player = Player(Instrument.EliteDrums, difficulty: Difficulty.Easy);
            Mute(player, EliteNote(EliteDrumPad.Tom1), true);
            Mute(player, EliteNote(EliteDrumPad.HiHat), true);
            Mute(player, EliteNote(EliteDrumPad.Snare), true);
            Mute(player, EliteNote(EliteDrumPad.Kick), true);
            AssertAudible(0, 0, 1, 1);
        }

        [TestCase(EliteDrumPad.Tom1, 3)]
        [TestCase(EliteDrumPad.HiHat, 4)]
        public void EliteEasyNonSnareJudgmentRestoresKickButNotSnare(EliteDrumPad pad, int stemNumber)
        {
            var player = Player(Instrument.EliteDrums, difficulty: Difficulty.Easy);
            Mute(player, EliteNote(EliteDrumPad.Kick), true);
            Mute(player, EliteNote(EliteDrumPad.Snare), true);
            Mute(player, EliteNote(pad), true);
            var expected = new[] { 1, 0, 1, 1 };
            expected[stemNumber - 1] = 0;
            AssertAudible(expected);
        }

        [Test]
        public void EliteEasyCombinedKitMissIsNotUndoneByAlternatingRoleRecovery()
        {
            var player = Player(Instrument.EliteDrums, new[] { SongStem.Drums1 }, difficulty: Difficulty.Easy);
            Mute(player, EliteNote(EliteDrumPad.Tom1), true);
            AssertAudible(0);
        }

        [TestCase(Instrument.FourLaneDrums)]
        [TestCase(Instrument.ProDrums)]
        [TestCase(Instrument.EliteDrums)]
        public void SharedStemFallbackDoesNotDoubleCountMuteTransitions(Instrument output)
        {
            var player = Player(output, new[] { SongStem.Drums1 }, total: 2);
            object note = output == Instrument.EliteDrums
                ? EliteNote(EliteDrumPad.Tom1) : ClassicNote(FourLaneDrumPad.YellowDrum, DrumStem.Toms);
            Mute(player, note, true);
            Mute(player, note, true);
            AssertAudible(1);
            player.GetType().GetMethod("SetStemMuteState").Invoke(player, new object[] { false });
            AssertAudible(2);
        }

        [TestCase(Instrument.ProDrums)]
        [TestCase(Instrument.EliteDrums)]
        public void MissingMiddleStemFallsBackToTheAvailableCombinedLowerStem(Instrument output)
        {
            var player = Player(output, new[] { SongStem.Drums1, SongStem.Drums4 });
            object note = output == Instrument.EliteDrums
                ? EliteNote(EliteDrumPad.Snare) : ClassicNote(FourLaneDrumPad.RedDrum, DrumStem.Snare);
            Mute(player, note, true);
            AssertAudible(0, 1);
        }

        [Test]
        public void StandardPairedRolesShareOneTransitionWithoutDedicatedCymbalStem()
        {
            var player = Player(Instrument.FourLaneDrums,
                new[] { SongStem.Drums1, SongStem.Drums2, SongStem.Drums3 }, total: 2);
            Mute(player, ClassicNote(FourLaneDrumPad.BlueDrum, DrumStem.Toms), true);
            AssertAudible(2, 2, 1);
        }

        [Test]
        public void ClassicEasyFallbackRecoveryDoesNotUndoTheKickMiss()
        {
            var player = Player(Instrument.ProDrums, new[] { SongStem.Drums1, SongStem.Drums4 },
                difficulty: Difficulty.Easy);
            var note = ClassicNote(FourLaneDrumPad.Kick, DrumStem.Kick);
            Mute(player, note, true);
            player.GetType().GetMethod("OnNoteHitOrMissed", INSTANCE).Invoke(player, new object[] { note });
            AssertAudible(0, 1);
        }

        [TestCase(Instrument.ProDrums)]
        [TestCase(Instrument.EliteDrums)]
        public void NullMixerInitializationRetainsFullSplitRoutingForTooling(Instrument output)
        {
            var player = Player(output, noMixer: true);
            object note = output == Instrument.EliteDrums
                ? EliteNote(EliteDrumPad.Tom1) : ClassicNote(FourLaneDrumPad.BlueDrum, DrumStem.Toms);
            Mute(player, note, true);
            AssertAudible(1, 1, 0, 1);
        }

        [TestCase(Instrument.FourLaneDrums)]
        [TestCase(Instrument.EliteDrums)]
        public void BeginnerWildcardRetainsWholeKitMuting(Instrument output)
        {
            var player = Player(output, difficulty: Difficulty.Beginner);
            object note = output == Instrument.EliteDrums
                ? EliteNote(EliteDrumPad.Wildcard) : ClassicNote(FourLaneDrumPad.Wildcard, DrumStem.Else);
            Mute(player, note, true);
            AssertAudible(0, 0, 0, 0);
            Mute(player, note, false);
            AssertAudible(1, 1, 1, 1);
        }

        [TestCase(EliteDrumsHatPedalType.Stomp)]
        [TestCase(EliteDrumsHatPedalType.Splash)]
        public void ElitePedalMissUsesCymbalAudio(EliteDrumsHatPedalType articulation)
        {
            var player = Player(Instrument.EliteDrums);
            var note = new EliteDrumNote(EliteDrumPad.HatPedal, DrumNoteType.Neutral,
                EliteDrumsHatState.Indifferent, articulation, false, DrumNoteFlags.None,
                NoteFlags.None, EliteDrumsChannelFlag.None, 1, 960, false);
            Mute(player, note, true);
            AssertOnlyMuted(4);
        }

        [TestCase(1, EliteDrumPad.HiHat)]
        [TestCase(1, EliteDrumPad.HatPedal)]
        [TestCase(2, EliteDrumPad.HiHat)]
        [TestCase(2, EliteDrumPad.HatPedal)]
        public void BrokenRingMutesCymbalsAndNextCymbalHitRestoresOnlyCymbals(int mode, EliteDrumPad generator)
        {
            var player = Player(Instrument.EliteDrums);
            var engine = RingEngine(player, generator, mode);
            PressRing(engine, generator);
            Mute(player, EliteNote(EliteDrumPad.Snare), true);
            Press(engine, 1.2, EliteDrumsAction.EliteStomp);
            Assert.That(engine.ActiveHiHatSustain, Is.Null);
            Assert.That(engine.EngineStats.Overhits, Is.EqualTo(mode == 1 ? 1 : 0));
            AssertAudible(1, 0, 1, 0);
            Press(engine, 4, EliteDrumsAction.EliteClosedHiHat);
            AssertAudible(1, 0, 1, 1);
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        public void BrokenRingUsesAvailableStemHierarchyWithoutDoubleCounting(int lastStem)
        {
            var player = Player(Instrument.EliteDrums, AllStems.Take(lastStem).ToArray(), total: 2);
            var engine = RingEngine(player);
            PressRing(engine, EliteDrumPad.HiHat);
            var sustain = engine.ActiveHiHatSustain;
            Press(engine, 1.2, EliteDrumsAction.EliteStomp);
            player.GetType().GetMethod("OnHiHatSustainEnded", INSTANCE)
                .Invoke(player, new object[] { sustain, true });
            var expected = Enumerable.Repeat(2, lastStem).ToArray();
            expected[lastStem - 1] = 1;
            AssertAudible(expected);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CleanRingEndingLeavesExistingMuteStateUnchanged(bool alreadyMuted)
        {
            var player = Player(Instrument.EliteDrums);
            var engine = RingEngine(player);
            PressRing(engine, EliteDrumPad.HiHat);
            Mute(player, EliteNote(EliteDrumPad.Ride), alreadyMuted);
            engine.Update(3.01);
            Assert.That(engine.ActiveHiHatSustain, Is.Null);
            AssertAudible(1, 1, 1, alreadyMuted ? 0 : 1);
        }

        [Test]
        public void BrokenRingDoesNotChangeAudioDuringReplaySeeking()
        {
            var player = Player(Instrument.EliteDrums);
            var engine = RingEngine(player);
            PressRing(engine, EliteDrumPad.HiHat);
            _manager.GetType().GetField("IsSeekingReplay").SetValue(_manager, true);
            Press(engine, 1.2, EliteDrumsAction.EliteStomp);
            Assert.That(engine.ActiveHiHatSustain, Is.Null);
            AssertAudible(1, 1, 1, 1);
        }

        [Test]
        public void BrokenRingUsesEasyHandRecoveryWithoutRestoringSnare()
        {
            var player = Player(Instrument.EliteDrums, difficulty: Difficulty.Easy);
            var engine = RingEngine(player);
            PressRing(engine, EliteDrumPad.HiHat);
            Mute(player, EliteNote(EliteDrumPad.Kick), true);
            Mute(player, EliteNote(EliteDrumPad.Snare), true);
            Press(engine, 1.2, EliteDrumsAction.EliteStomp);
            AssertAudible(1, 0, 1, 0);
        }

        [Test]
        public void BrokenRingDoesNotUndoItsMissWhenEasyRolesShareOneStem()
        {
            var player = Player(Instrument.EliteDrums, new[] { SongStem.Drums1 }, difficulty: Difficulty.Easy);
            var engine = RingEngine(player);
            PressRing(engine, EliteDrumPad.HiHat);
            Press(engine, 1.2, EliteDrumsAction.EliteStomp);
            AssertAudible(0);
        }

        [TestCase(Instrument.FourLaneDrums, false)]
        [TestCase(Instrument.FourLaneDrums, true)]
        [TestCase(Instrument.ProDrums, false)]
        [TestCase(Instrument.ProDrums, true)]
        [TestCase(Instrument.FiveLaneDrums, false)]
        [TestCase(Instrument.FiveLaneDrums, true)]
        public void PreparedSnareAssignmentsFollowHandedColumnsAndMuteTheirResolvedRoles(Instrument output, bool lefty)
        {
            var notes = ReassignmentNotes(output);
            var player = Player(output, lefty: lefty);
            player.GetType().GetMethod("MakeHighwayOrdering", INSTANCE).Invoke(player, null);
            int[] columns = output == Instrument.FiveLaneDrums
                ? new[] { 2, 2, 0, 0, 2, 2, 1, 3, 3, 0, 2, 2, 0, 0, 3, 0, 3, 2, 2, 0 }
                : new[] { 1, 1, 0, 0, 1, 1, 1, 3, 3, 0, 1, 2, 0, 0, 3, 0, 3, 2, 2, 0 };
            DrumStem[] roles = { DrumStem.Snare, DrumStem.Snare, DrumStem.Toms, DrumStem.Snare,
                DrumStem.Toms, DrumStem.Snare, DrumStem.Snare, DrumStem.Snare, DrumStem.Snare,
                DrumStem.Snare, DrumStem.Toms, DrumStem.Snare, DrumStem.Toms, DrumStem.Snare,
                DrumStem.Snare, DrumStem.Snare, DrumStem.Toms, DrumStem.Snare, DrumStem.Snare, DrumStem.Snare };
            if (output == Instrument.FiveLaneDrums) roles[5] = DrumStem.Toms;
            int[] colors = output == Instrument.FiveLaneDrums
                ? lefty ? new[] { (int)ColorProfile.FiveLaneDrumsFret.Green, (int)ColorProfile.FiveLaneDrumsFret.Orange,
                    (int)ColorProfile.FiveLaneDrumsFret.Blue, (int)ColorProfile.FiveLaneDrumsFret.Red }
                    : new[] { (int)ColorProfile.FiveLaneDrumsFret.Red, (int)ColorProfile.FiveLaneDrumsFret.Yellow,
                        (int)ColorProfile.FiveLaneDrumsFret.Blue, (int)ColorProfile.FiveLaneDrumsFret.Green }
                : lefty ? new[] { (int)ColorProfile.FourLaneDrumsFret.GreenDrum, (int)ColorProfile.FourLaneDrumsFret.BlueDrum,
                    (int)ColorProfile.FourLaneDrumsFret.YellowDrum, (int)ColorProfile.FourLaneDrumsFret.RedDrum }
                    : new[] { (int)ColorProfile.FourLaneDrumsFret.RedDrum, (int)ColorProfile.FourLaneDrumsFret.YellowDrum,
                        (int)ColorProfile.FourLaneDrumsFret.BlueDrum, (int)ColorProfile.FourLaneDrumsFret.GreenDrum };
            int[] pads = output == Instrument.FiveLaneDrums
                ? new[] { (int)FiveLaneDrumPad.Red, (int)FiveLaneDrumPad.Yellow, (int)FiveLaneDrumPad.Blue, (int)FiveLaneDrumPad.Green }
                : new[] { (int)FourLaneDrumPad.RedDrum, (int)FourLaneDrumPad.YellowDrum, (int)FourLaneDrumPad.BlueDrum, (int)FourLaneDrumPad.GreenDrum };
            Assert.That(notes, Has.Length.EqualTo(columns.Length));
            for (int i = 0; i < notes.Length; i++)
            {
                var note = notes[i];
                string context = $"{output}, lefty={lefty}, tick={note.Tick}";
                bool proCymbal = output == Instrument.ProDrums && i == 6;
                int expectedPad = proCymbal ? (int)FourLaneDrumPad.YellowCymbal : pads[columns[i]];
                int expectedColor = proCymbal
                    ? (int)(lefty ? ColorProfile.FourLaneDrumsFret.BlueCymbal : ColorProfile.FourLaneDrumsFret.YellowCymbal)
                    : colors[columns[i]];
                Assert.That(note.Pad, Is.EqualTo(expectedPad), context);
                Assert.That(note.Stem, Is.EqualTo(roles[i]), context);
                var ordering = player.GetType().GetMethod("GetHighwayOrderingInfo").Invoke(player, new object[] { note.Pad });
                Assert.That(ordering.GetType().GetProperty("ColorIndex").GetValue(ordering), Is.EqualTo(expectedColor), context);
                int laneCount = (int)player.GetType().GetProperty("LaneCount").GetValue(player);
                int position = output == Instrument.FiveLaneDrums && columns[i] == 3 ? 4 : columns[i];
                Assert.That(ordering.GetType().GetProperty("Position").GetValue(ordering),
                    Is.EqualTo(lefty ? laneCount - position - 1 : position), context);
                Mute(player, note, true);
                AssertAudible(1, roles[i] == DrumStem.Snare ? 0 : 1,
                    roles[i] == DrumStem.Toms ? 0 : 1,
                    roles[i] == DrumStem.Toms && output == Instrument.FourLaneDrums ? 0 : 1);
                Mute(player, note, false);
                AssertAudible(1, 1, 1, 1);
            }
        }

        private static EliteDrumsEngine RingEngine(Component player, EliteDrumPad generator = EliteDrumPad.HiHat, int mode = 1)
        {
            var start = new EliteDrumNote(generator, DrumNoteType.Neutral,
                generator == EliteDrumPad.HiHat ? EliteDrumsHatState.Open : EliteDrumsHatState.Indifferent,
                EliteDrumsHatPedalType.Splash, false, DrumNoteFlags.None, NoteFlags.None,
                EliteDrumsChannelFlag.None, 1, 960, false,
                new EliteDrumSourceDefinition("ring-start", 0, (int)generator, 960, 1920, 1, 2));
            var end = new EliteDrumNote(EliteDrumPad.HiHat, DrumNoteType.Neutral, EliteDrumsHatState.Closed,
                EliteDrumsHatPedalType.Stomp, false, DrumNoteFlags.None, NoteFlags.None,
                EliteDrumsChannelFlag.None, 4, 3840, false);
            start.NextNote = end;
            end.PreviousNote = start;
            var chart = new InstrumentDifficulty<EliteDrumNote>(Instrument.EliteDrums, Difficulty.Expert,
                new List<EliteDrumNote> { start, end }, new(), new());
            var sync = new SyncTrack(480);
            sync.Tempos.Add(new TempoChange(120, 0, 0));
            var window = new HitWindowSettings(.2, .2, 1, false, 0, 1, 1, .1, .1);
            float[] thresholds = { 1, 2, 3, 4, 5, 6 };
            var parameters = new DrumsEngineParameters(window, 4, thresholds, thresholds,
                DrumsEngineParameters.DrumMode.Elite, false, true, eliteHiHatSustains: (byte)mode);
            var engine = new EliteDrumsEngine(chart, sync, parameters, false, true);
            engine.OnNoteHit += (_, note) => Mute(player, note, false);
            engine.OnHiHatSustainEnded += (Action<EliteHiHatSustain, bool>)Delegate.CreateDelegate(
                typeof(Action<EliteHiHatSustain, bool>), player, player.GetType().GetMethod("OnHiHatSustainEnded", INSTANCE));
            return engine;
        }

        private static void PressRing(EliteDrumsEngine engine, EliteDrumPad generator)
        {
            Press(engine, 1, generator == EliteDrumPad.HiHat ? EliteDrumsAction.EliteOpenHiHat : EliteDrumsAction.EliteSplash);
            Assert.That(engine.ActiveHiHatSustain, Is.Not.Null);
        }

        private static void Press(EliteDrumsEngine engine, double time, EliteDrumsAction action)
        {
            var input = GameInput.Create(time, action, .8f);
            engine.QueueInput(ref input);
            engine.Update(time);
        }

        private static DrumNote[] ReassignmentNotes(Instrument output)
        {
            var chart = new SongChart(480);
            chart.SyncTrack.Tempos.Add(new TempoChange(120, 0, 0));
            chart.SyncTrack.TimeSignatures.Add(new TimeSignatureChange(4, 4, 0, 0, 0, 0, 16, 4));
            var source = new InstrumentDifficulty<EliteDrumNote>(Instrument.EliteDrums, Difficulty.Expert);
            (EliteDrumPad Pad, EliteDrumsChannelFlag Flag)[] authored = {
                (EliteDrumPad.Snare, EliteDrumsChannelFlag.Yellow), (EliteDrumPad.Tom1, EliteDrumsChannelFlag.None),
                (EliteDrumPad.Tom1, EliteDrumsChannelFlag.Red), (EliteDrumPad.Snare, EliteDrumsChannelFlag.None),
                (EliteDrumPad.Tom1, EliteDrumsChannelFlag.None), (EliteDrumPad.Tom1, EliteDrumsChannelFlag.None),
                (EliteDrumPad.HiHat, EliteDrumsChannelFlag.None), (EliteDrumPad.Snare, EliteDrumsChannelFlag.Green), (EliteDrumPad.Tom3, EliteDrumsChannelFlag.None),
                (EliteDrumPad.Snare, EliteDrumsChannelFlag.None), (EliteDrumPad.Tom1, EliteDrumsChannelFlag.None),
                (EliteDrumPad.Tom2, EliteDrumsChannelFlag.None), (EliteDrumPad.Tom1, EliteDrumsChannelFlag.Red),
                (EliteDrumPad.Tom1, EliteDrumsChannelFlag.Red), (EliteDrumPad.Tom3, EliteDrumsChannelFlag.None),
                (EliteDrumPad.Snare, EliteDrumsChannelFlag.None), (EliteDrumPad.Tom3, EliteDrumsChannelFlag.None),
                (EliteDrumPad.Snare, EliteDrumsChannelFlag.Blue), (EliteDrumPad.Tom2, EliteDrumsChannelFlag.None),
                (EliteDrumPad.Snare, EliteDrumsChannelFlag.None) };
            for (int i = 0; i < authored.Length; i++)
            {
                uint tick = (uint)((i + 1) * 960);
                source.Notes.Add(new EliteDrumNote(authored[i].Pad, DrumNoteType.Neutral, EliteDrumsHatState.Indifferent,
                    EliteDrumsHatPedalType.Stomp, false, DrumNoteFlags.None, NoteFlags.None, authored[i].Flag,
                    i + 1, tick, false, new EliteDrumSourceDefinition($"lefty-snare-{i}", i, (int)authored[i].Pad, tick, 0, i + 1)));
            }
            foreach (var (time, text) in new[] { (6, "snare_stem 1"), (8, "snare_stem 1"), (10, "snare_stem 3"),
                (12, "snare_stem 2"), (14, "snare_stem 0"), (15, "snare_stem 3"), (18, "snare_stem 1") })
                source.TextEvents.Add(new TextEvent(text, time, (uint)(time * 960)));
            var sources = new AuthoredDrumSourceCollection();
            var constructor = typeof(AuthoredDrumSourceTier).GetConstructor(INSTANCE, null, new[] {
                typeof(DrumSourceTierFacts), typeof(InstrumentDifficulty<DrumNote>),
                typeof(InstrumentDifficulty<EliteDrumNote>), typeof(IEnumerable<uint>) }, null);
            var tier = constructor.Invoke(new object[] {
                new DrumSourceTierFacts(DrumSourceFormat.Elite, Difficulty.Expert, true, true, true, false, true),
                null, source, Array.Empty<uint>() });
            typeof(AuthoredDrumSourceCollection).GetMethod("Add", INSTANCE).Invoke(sources, new[] { tier });
            typeof(SongChart).GetProperty(nameof(SongChart.AuthoredDrumSources), INSTANCE)
                .GetSetMethod(true).Invoke(chart, new object[] { sources });
            var resolved = new ResolvedDrumPlayback(output, DrumSourceFormat.Elite, Difficulty.Expert,
                Difficulty.Expert, DrumExtraKickPolicy.Include, true, ResolvedDrumPlayback.CategoryFor(output, DrumSourceFormat.Elite));
            var prepared = DrumPlaybackPreparer.Prepare(chart, resolved).Classic;
            Assert.That(prepared, Is.Not.Null);
            return prepared.Notes.SelectMany(note => note.ChildNotes.Prepend(note)).ToArray();
        }

        private Component Player(Instrument output, SongStem[] available = null, int total = 1,
            Difficulty difficulty = Difficulty.Expert, bool noMixer = false, bool lefty = false)
        {
            available ??= AllStems;
            _mixer = GlobalAudioHandler.CreateMixer("Drum stem routing fixture", 1, 1,
                clampStemVolume: false, normalize: false);
            Assert.That(_mixer, Is.Not.Null);
            foreach (var stem in available) Assert.That(_mixer.AddChannel(Silence(), stem), Is.True, stem.ToString());

            var host = new GameObject("Inactive drum stem fixture");
            host.SetActive(false);
            _hosts.Add(host);
            _manager = host.AddComponent(Production("YARG.Gameplay.GameManager"));
            _manager.GetType().GetField("_isExternallyInitialized", INSTANCE).SetValue(_manager, true);
            _stemStates = (IDictionary) _manager.GetType().GetField("_stemStates", INSTANCE).GetValue(_manager);
            var stateType = _manager.GetType().GetNestedType("StemState");
            foreach (var stem in available)
            {
                var state = Activator.CreateInstance(stateType, stem);
                stateType.GetField("Total").SetValue(state, total);
                stateType.GetField("Audible").SetValue(state, total);
                _stemStates.Add(stem, state);
            }

            var profile = new YargProfile { GameMode = output == Instrument.EliteDrums ? GameMode.EliteDrums :
                output == Instrument.FiveLaneDrums ? GameMode.FiveLaneDrums : GameMode.FourLaneDrums,
                CurrentInstrument = output, CurrentDifficulty = difficulty, LeftyFlip = lefty };
            var session = Activator.CreateInstance(Production("YARG.Player.YargPlayer"), profile, null);
            _sessions.Add((IDisposable) session);
            var player = host.AddComponent(Production(output == Instrument.EliteDrums
                ? "YARG.Gameplay.Player.EliteDrumsPlayer" : "YARG.Gameplay.Player.DrumsPlayer"));
            _players.Add(player);
            var baseType = Production("YARG.Gameplay.Player.BasePlayer");
            baseType.GetField("<Player>k__BackingField", INSTANCE).SetValue(player, session);
            baseType.GetField("<IsInitialized>k__BackingField", INSTANCE).SetValue(player, true);
            Production("YARG.Gameplay.GameplayBehaviour").GetField("<GameManager>k__BackingField", INSTANCE)
                .SetValue(player, _manager);
            // Skip scene/HUD initialization but execute the player's production audio-mixer setup.
            var initialize = player.GetType().GetMethods(INSTANCE).Single(method =>
                method.Name == "Initialize" && method.GetParameters().Length == 6);
            initialize.Invoke(player, new object[] { 0, session, null, null, noMixer ? null : _mixer, null });
            return player;
        }

        private static DrumNote ClassicNote(FourLaneDrumPad pad, DrumStem stem) => new(pad,
            DrumNoteType.Neutral, DrumNoteFlags.None, NoteFlags.None, 1, 480, drumStem: stem);

        private static EliteDrumNote EliteNote(EliteDrumPad pad) => new(pad, DrumNoteType.Neutral,
            EliteDrumsHatState.Indifferent, EliteDrumsHatPedalType.Stomp, false, DrumNoteFlags.None,
            NoteFlags.None, EliteDrumsChannelFlag.None, 1, 480, false);

        private static void Mute(Component player, object note, bool muted)
        {
            var method = player.GetType().GetMethod("UpdateMuteState", INSTANCE);
            method.Invoke(player, new[] { note, (object) muted });
        }

        private void AssertOnlyMuted(int stemNumber)
        {
            var expected = new[] { 1, 1, 1, 1 };
            expected[stemNumber - 1] = 0;
            AssertAudible(expected);
        }

        private void AssertAudible(params int[] expected)
        {
            var actual = _stemStates.Keys.Cast<SongStem>().OrderBy(stem => stem)
                .Select(stem => (int) _stemStates[stem].GetType().GetField("Audible").GetValue(_stemStates[stem]));
            Assert.That(actual, Is.EqualTo(expected));
        }

        private static MemoryStream Silence()
        {
            const int SAMPLE_COUNT = 4410;
            var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, System.Text.Encoding.ASCII, true))
            {
                writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36 + SAMPLE_COUNT * 2);
                writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16);
                writer.Write((short) 1);
                writer.Write((short) 1);
                writer.Write(44100);
                writer.Write(88200);
                writer.Write((short) 2);
                writer.Write((short) 16);
                writer.Write(System.Text.Encoding.ASCII.GetBytes("data"));
                writer.Write(SAMPLE_COUNT * 2);
                writer.Write(new byte[SAMPLE_COUNT * 2]);
            }
            stream.Position = 0;
            return stream;
        }
    }
}