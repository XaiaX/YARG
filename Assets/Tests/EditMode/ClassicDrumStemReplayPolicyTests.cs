using System;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using NUnit.Framework;
using YARG.Core.Engine.Drums;

namespace YARG.Tests.EditMode
{
    public sealed class ClassicDrumStemReplayPolicyTests
    {
        [TestCase(false, false, true)]
        [TestCase(false, true, true)]
        [TestCase(true, false, false)]
        [TestCase(true, true, true)]
        public void PlayerUsesLiveRoutingOrTheRecordedReplayPolicy(bool isReplay, bool recordedValue, bool expected)
        {
            var resolve = Resolver();
            var recorded = (DrumsEngineParameters) FormatterServices.GetUninitializedObject(typeof(DrumsEngineParameters));
            var policy = typeof(DrumsEngineParameters).GetField("CorrectedDrumStemRouting");
            Assert.That(policy, Is.Not.Null, "Replay parameters must retain the selected drum routing policy.");
            policy.SetValue(recorded, recordedValue);
            Assert.That(resolve.Invoke(null, new object[] { isReplay, recorded }), Is.EqualTo(expected));
        }

        [TestCase(false, true)]
        [TestCase(true, false)]
        public void MissingRecordedPolicyUsesTheAppropriateLiveOrLegacyDefault(bool isReplay, bool expected)
        {
            Assert.That(Resolver().Invoke(null, new object[] { isReplay, null }), Is.EqualTo(expected));
        }

        private static MethodInfo Resolver()
        {
            var player = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("YARG.Gameplay.Player.DrumsPlayer"))
                .First(type => type != null);
            var resolve = player.GetMethod("ResolveCorrectedDrumStemRouting", BindingFlags.Public | BindingFlags.Static);
            Assert.That(resolve, Is.Not.Null, "Live drum selection must preserve recorded routing for legacy replays.");
            return resolve;
        }
    }
}