using Minis;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using YARG.Core.Input;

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

        internal bool ReadStateAtStrike()
        {
            foreach (var binding in _bindings)
            {
                if (!binding.Control.device.added) continue;
                // MIDI CC messages already arrive in order through their calibrated,
                // debounced state. Keep an unobserved inverted CC open after resolution.
                if (binding.Control is MidiValueControl)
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
