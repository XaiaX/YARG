using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using YARG.Core.Chart;
using YARG.Core.Game;
using YARG.Core.Input;
using static YARG.Core.Chart.EliteDrumNote;

namespace YARG.Tests.PlayMode
{
    public sealed class ElitePedalControlledHatPlayModeTests : EliteFlamRuntimeTestBase
    {
        private Gamepad _device;
        private InputDevice _midiDevice;
        private InputControl _ccControl;

        [UnityTest, Timeout(90000)]
        public IEnumerator ButtonPressScoresStompAndHeldSnapshotsAndReleaseDoNotHit() => VerifyPedalHits(false, false);

        [UnityTest, Timeout(90000)]
        public IEnumerator ButtonPressScoresSplashAndHeldSnapshotsAndReleaseDoNotHit() => VerifyPedalHits(false, true);

        [UnityTest, Timeout(90000)]
        public IEnumerator CcClosureScoresStompAndHeldSnapshotsAndReleaseDoNotHit() => VerifyPedalHits(true, false);

        [UnityTest, Timeout(90000)]
        public IEnumerator CcClosureScoresSplashAndHeldSnapshotsAndReleaseDoNotHit() => VerifyPedalHits(true, true);

        [UnityTest, Timeout(90000)]
        public IEnumerator LegacyCcClosureScoresStompWithoutClosureForgiveness() => VerifyPedalHits(true, false, true);

        [UnityTest, Timeout(90000)]
        public IEnumerator LegacyCcClosureScoresSplashWithoutClosureForgiveness() => VerifyPedalHits(true, true, true);

        private IEnumerator VerifyPedalHits(bool useCc, bool splash, bool legacyCc = false)
        {
            var first = Pedal(1, splash);
            first.AddChildNote(Hat(1, EliteDrumsHatState.Closed));
            var second = Pedal(2, splash);
            second.AddChildNote(Hat(2, EliteDrumsHatState.Closed));
            var profile = ImmediatePedalProfile();
            profile.AutoHiHatPedal = false;
            Fixture = new InitializedElitePlayerFixture();
            yield return Fixture.Initialize(PreparedElitePlayerFixture.CreateChart(first, second), profile,
                EliteDrumsLayoutPreset.Full, noFail: true);
            ConfigureBindings(profile.GameMode, useCc, legacyCc);
            double start = InputState.currentTime;
            profile.InputCalibrationSeconds = start - 1d;
            if (useCc)
            {
                SendCc(80);
                Assert.That(Playable.Notes[0].WasHit, Is.False, "Partly open is below the closed threshold.");
                SendCc(127);
            }
            else Send(0, 1);
            Assert.That(Playable.Notes[0].WasHit, Is.True, "A real closure must score either pedal articulation.");
            Send(1, 1);
            Send(0, 1);
            if (useCc) SendCc(125);
            while (InputState.currentTime - start < 1d) yield return null;
            Send(1, 1);
            Assert.That(Playable.Notes[1].WasHit, Is.False, "A held-state snapshot must not generate a second pedal hit.");
            if (useCc)
            {
                SendCc(80);
                SendCc(0);
            }
            else Send(0, 0);
            Assert.That(Playable.Notes[1].WasHit, Is.False, "Opening the pedal cannot hit the waiting pedal note.");
            if (useCc) SendCc(127);
            else Send(0, 1);
            Assert.That(Playable.Notes[1].WasHit, Is.True, "Closing again supplies exactly one new hit.");
            Assert.That(Convert.ToInt32(Stat(Engine(Fixture.Player), "NotesHit")), Is.EqualTo(4));
            Assert.That(Convert.ToInt32(Stat(Engine(Fixture.Player), "Overhits")), Is.Zero);
            var recorded = ((IEnumerable<GameInput>)Fixture.Player.GetType().GetProperty("ReplayInputs")
                .GetValue(Fixture.Player)).ToArray();
            int pedalAction = legacyCc ? 14 : 17;
            Assert.That(recorded.Count(input => input.Action == pedalAction && input.Button), Is.EqualTo(2));
            Assert.That(recorded.Any(input => input.Action == pedalAction && !input.Button), Is.False);
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator PedalAndStrikeInTheSamePacketUseTheNewState() => VerifyInitialState(false);

        [UnityTest, Timeout(90000)]
        public IEnumerator PedalHeldBeforeSongStartIsUsedByTheFirstStrike() => VerifyInitialState(true);

        private IEnumerator VerifyInitialState(bool beforeStart)
        {
            var profile = ImmediatePedalProfile();
            profile.AutoHiHatPedal = false;
            Fixture = new InitializedElitePlayerFixture();
            var hat = Hat(1, EliteDrumsHatState.Closed);
            if (!beforeStart) hat.AddChildNote(Pedal(1, false));
            yield return Fixture.Initialize(PreparedElitePlayerFixture.CreateChart(hat),
                profile, EliteDrumsLayoutPreset.Full, noFail: true);
            ConfigureBindings(profile.GameMode);
            profile.InputCalibrationSeconds = InputState.currentTime - 1d;
            if (beforeStart)
            {
                SetStarted(false);
                Send(0, 1);
                SetStarted(true);
            }
            Send(1, 1);
            Assert.That(Playable.Notes[0].WasHit, Is.True, "Use the pedal's state at the actual strike.");
            Assert.That(Convert.ToInt32(Stat(Engine(Fixture.Player), "Overhits")), Is.Zero);
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator HeldButtonAndReleaseDetermineHatArticulationAndBothReachReplay()
        {
            var closed = Hat(1, EliteDrumsHatState.Closed);
            closed.AddChildNote(Pedal(1, false));
            var open = Hat(2, EliteDrumsHatState.Open);
            var profile = ImmediatePedalProfile();
            profile.AutoHiHatPedal = false;
            Fixture = new InitializedElitePlayerFixture();
            yield return Fixture.Initialize(PreparedElitePlayerFixture.CreateChart(closed, open), profile,
                EliteDrumsLayoutPreset.Full, noFail: true);
            ConfigureBindings(profile.GameMode);

            double start = InputState.currentTime;
            profile.InputCalibrationSeconds = start - 1d;
            Send(0, 1);
            Send(1, 1);
            Assert.That(Playable.Notes[0].WasHit, Is.True, "Held pedal selects Closed.");
            Send(0, 1);
            SetStarted(false);
            Send(0, 0);
            SetStarted(true);
            while (InputState.currentTime - start < 1d) yield return null;
            Send(1, 0);
            Assert.That(Playable.Notes[1].WasHit, Is.True, "Released pedal selects Open.");
            Assert.That(Convert.ToInt32(Stat(Engine(Fixture.Player), "Overhits")), Is.Zero);
            Assert.That(Convert.ToInt32(Stat(Engine(Fixture.Player), "NotesHit")), Is.EqualTo(3));
            var recorded = ((IEnumerable<GameInput>)Fixture.Player.GetType().GetProperty("ReplayInputs")
                .GetValue(Fixture.Player)).Where(input => input.Action == 16).ToArray();
            Assert.That(recorded.First().Button, Is.True);
            Assert.That(recorded.Last().Button, Is.False,
                "A release while gameplay is gated must be restored before the next strike and recorded.");
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator TurboCcBeforeNote46SelectsArticulationWithoutAddingPedalHits()
        {
            var profile = ImmediatePedalProfile();
            profile.AutoHiHatPedal = false;
            profile.HiHatInputMapping = EliteHiHatMapping.StrikeAndPedalReport;
            Fixture = new InitializedElitePlayerFixture();
            yield return Fixture.Initialize(PreparedElitePlayerFixture.CreateChart(
                Hat(1, EliteDrumsHatState.Closed), Hat(2, EliteDrumsHatState.Open)),
                profile, EliteDrumsLayoutPreset.Full, noFail: true);
            ConfigureBindings(profile.GameMode, useCc: true);
            var bindings = Fixture.Session.GetType().GetProperty("Bindings").GetValue(Fixture.Session);
            var collection = bindings.GetType().GetProperty("Item").GetValue(bindings, new object[] { profile.GameMode });
            var note = (InputControl)_midiDevice.GetType().GetMethod("GetNote").Invoke(_midiDevice, new object[] { 46 });
            Bind(collection, "EliteDrums.HiHat", note);
            Bind(collection, "EliteDrums.OpenHiHat", note); // An assignment saved under the other mode.
            double start = InputState.currentTime;
            profile.InputCalibrationSeconds = start - 1d;
            foreach (byte position in new byte[] { 127, 0 })
            {
                if (position == 0)
                    while (InputState.currentTime - start < 1d) yield return null;
                double time = InputState.currentTime;
                QueueMidiByte(_ccControl, position, time);
                QueueMidiByte(note, 100, time);
                QueueMidiByte(note, 0, time);
                UpdateInputs(time);
            }
            Assert.That(Playable.Notes.All(n => n.WasHit), Is.True);
            Assert.That(Convert.ToInt32(Stat(Engine(Fixture.Player), "Overhits")), Is.Zero);
            var recorded = (IEnumerable<GameInput>)Fixture.Player.GetType().GetProperty("ReplayInputs")
                .GetValue(Fixture.Player);
            Assert.That(recorded.Where(i => i.Action == (int)EliteDrumsAction.EliteHiHatPedalState)
                .Select(i => i.Button), Is.EqualTo(new[] { true, false }));
            Assert.That(recorded.Any(i => i.Action == (int)EliteDrumsAction.EliteHiHatPedalHit ||
                i.Action == (int)EliteDrumsAction.EliteOpenHiHat), Is.False);
        }

        private void ConfigureBindings(YARG.Core.GameMode mode, bool useCc = false, bool legacyCc = false)
        {
            _device = InputSystem.AddDevice<Gamepad>();
            var bindings = Fixture.Session.GetType().GetProperty("Bindings").GetValue(Fixture.Session);
            var collection = bindings.GetType().GetProperty("Item").GetValue(bindings, new object[] { mode });
            Bind(collection, legacyCc ? "EliteDrums.ClosedHiHat" : "EliteDrums.HiHat", _device.leftTrigger);
            if (useCc)
            {
                _midiDevice = InputSystem.AddDevice(new InputDeviceDescription
                    { interfaceName = "Minis", product = "Pedal regression", capabilities = "{\"channel\":9}" });
                _ccControl = (InputControl)_midiDevice.GetType().GetMethod("GetControl").Invoke(_midiDevice, new object[] { 4 });
            }
            Bind(collection, legacyCc ? "EliteDrums.HiHatPosition" : "EliteDrums.HiHatPedalState",
                useCc ? _ccControl : _device.rightTrigger);
            collection.GetType().GetMethod("EnableInputs").Invoke(collection, null);
        }

        // These checks assert immediately after each virtual device packet.
        private static YargProfile ImmediatePedalProfile()
        {
            var profile = Profile();
            profile.HiHatClosureForgiveness = false;
            return profile;
        }

        private void SetStarted(bool started) => Fixture.Manager.GetType().GetProperty("IsSongStarted")
            .GetSetMethod(true).Invoke(Fixture.Manager, new object[] { started });

        private static EliteDrumNote Hat(double time, EliteDrumsHatState state) =>
            new(EliteDrumPad.HiHat, DrumNoteType.Neutral, state, EliteDrumsHatPedalType.Stomp,
                false, DrumNoteFlags.None, NoteFlags.None, EliteDrumsChannelFlag.None,
                time, (uint)(time * 960), false);

        private static EliteDrumNote Pedal(double time, bool splash) =>
            new(EliteDrumPad.HatPedal, DrumNoteType.Neutral, EliteDrumsHatState.Indifferent,
                splash ? EliteDrumsHatPedalType.Splash : EliteDrumsHatPedalType.Stomp,
                false, DrumNoteFlags.None, NoteFlags.None, EliteDrumsChannelFlag.None,
                time, (uint)(time * 960), false);

        private static void Bind(object collection, string key, InputControl control)
        {
            var binding = collection.GetType().GetMethod("TryGetBindingByKey").Invoke(collection, new object[] { key });
            Assert.That(binding, Is.Not.Null, key);
            Assert.That(binding.GetType().GetMethod("AddControl", new[] { typeof(InputControl) })
                .Invoke(binding, new object[] { control }), Is.True);
            binding.GetType().GetProperty("DebounceThreshold").SetValue(binding, 0L);
            foreach (var single in (IEnumerable)binding.GetType().GetProperty("Bindings").GetValue(binding))
                single.GetType().GetProperty("DebounceThreshold").SetValue(single, 0L);
        }

        private void Send(float strike, float pedal)
        {
            double time = InputState.currentTime;
            InputSystem.QueueStateEvent(_device, new GamepadState { leftTrigger = strike, rightTrigger = pedal }, time);
            UpdateInputs(time);
        }

        private void SendCc(byte value)
        {
            double time = InputState.currentTime;
            QueueMidiByte(_ccControl, value, time);
            UpdateInputs(time);
        }

        private static void QueueMidiByte(InputControl control, byte value, double time) =>
            typeof(InputSystem).GetMethod("QueueDeltaStateEvent").MakeGenericMethod(typeof(byte))
                .Invoke(null, new object[] { control, value, time });

        private void UpdateInputs(double time)
        {
            typeof(InputSystem).GetMethod("Update", System.Reflection.BindingFlags.Static |
                System.Reflection.BindingFlags.NonPublic, null, new[] { typeof(InputUpdateType) }, null)
                .Invoke(null, new object[] { InputUpdateType.Dynamic });
            Production("YARG.Gameplay.Player.BasePlayer").GetMethod("UpdateInputs", INSTANCE)
                .Invoke(Fixture.Player, new object[] { time });
        }

        [TearDown]
        public void RemoveVirtualDevice()
        {
            if (_device != null) InputSystem.RemoveDevice(_device);
            if (_midiDevice != null) InputSystem.RemoveDevice(_midiDevice);
            _device = null;
            _midiDevice = null;
            _ccControl = null;
        }
    }
}
