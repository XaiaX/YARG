using Minis;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using YARG.Core.Input;
using YARG.Core.Game;

namespace YARG.Input
{
    internal sealed class HiHatPedalStateBinding : HiHatPositionBinding
    {
        public HiHatPedalStateBinding() : base("EliteDrums.HiHatPedalState", EliteDrumsAction.EliteHiHatPedalState)
        {
        }

        public override bool IsControlCompatible(InputControl control, out InputControl<float> typedControl)
        {
            typedControl = control as InputControl<float>;
            return control is ButtonControl or MidiValueControl;
        }

        internal static bool UsesBinding(EliteHiHatMapping? mode, EliteDrumsAction action) => action switch
        {
            EliteDrumsAction.EliteClosedHiHat or EliteDrumsAction.EliteOpenHiHat or
                EliteDrumsAction.EliteSizzleHiHat or EliteDrumsAction.EliteHiHatPosition =>
                mode is not (EliteHiHatMapping.StrikeAndPedalReport or EliteHiHatMapping.StrikeAndLivePedal),
            EliteDrumsAction.EliteHiHat or EliteDrumsAction.EliteHiHatPedalState =>
                mode != EliteHiHatMapping.SeparateNotes,
            _ => true
        };

        internal bool ReadStateAtStrike(bool useCurrentCc = false)
        {
            foreach (var binding in _bindings)
            {
                if (!binding.Control.device.added || (useCurrentCc && binding.Control is not MidiValueControl))
                    continue;
                // MIDI CC messages already arrive in order through their calibrated,
                // debounced state. Keep an unobserved inverted CC open after resolution.
                if (binding.Control is MidiValueControl && !useCurrentCc)
                {
                    if (binding.IsPressed) return true;
                    continue;
                }

                // One HID packet may change the button and strike together. The device
                // state is current even if its pedal monitor has not run yet.
                float value = binding.Control.value;
                if ((binding.Inverted ? 1f - value : value) >= binding.PressPoint) return true;
            }
            return false;
        }
    }
}
