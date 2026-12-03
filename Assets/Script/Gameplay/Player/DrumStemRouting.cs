using System;
using System.Collections.Generic;
using System.Linq;
using YARG.Core.Audio;
using YARG.Core.Chart;

namespace YARG.Gameplay.Player
{
    internal static class DrumStemRouting
    {
        public static IReadOnlyList<SongStem> AllStems { get; } = Array.AsReadOnly(new[]
        {
            SongStem.Drums1, SongStem.Drums2, SongStem.Drums3, SongStem.Drums4
        });

        public static IReadOnlyList<SongStem> GetAvailableStems(StemMixer mixer)
        {
            // Tests and tooling can initialize a player without an audio mixer.
            return mixer == null ? AllStems : mixer.Channels.Select(channel => channel.Stem)
                .Where(stem => stem >= SongStem.Drums1 && stem <= SongStem.Drums4).Distinct().ToArray();
        }

        public static SongStem Resolve(DrumStem role, IReadOnlyList<SongStem> available)
        {
            var requested = role switch
            {
                DrumStem.Kick => SongStem.Drums1,
                DrumStem.Snare => SongStem.Drums2,
                DrumStem.Toms => SongStem.Drums3,
                DrumStem.Else => SongStem.Drums4,
                _ => throw new ArgumentOutOfRangeException(nameof(role), role, null)
            };

            // Lower-numbered stems contain the missing following kit pieces.
            for (var candidate = requested; candidate >= SongStem.Drums1; candidate--)
                if (available.Contains(candidate)) return candidate;

            return requested;
        }
    }
}