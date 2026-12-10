using System;
using System.Reflection;
using NUnit.Framework;

namespace YARG.Tests.EditMode
{
    public sealed class FiestaKickPlacementTests
    {
        private static (float left, float right)? Gap(int lanes, bool lefty = false, int mask = 0,
            bool pedal = false, float pedalLeft = 0f, float pedalRight = 0f, float[] edges = null)
        {
            var planner = Type.GetType("YARG.Gameplay.Visuals.FiestaKickPlacement, Assembly-CSharp", true);
            var method = planner.GetMethod("FindFlamGap", BindingFlags.NonPublic | BindingFlags.Static);
            object[] args = { lanes, edges, 2f, lefty, mask, pedal, pedalLeft, pedalRight, 0f, 0f };
            return (bool)method.Invoke(null, args) ? ((float)args[8], (float)args[9]) : null;
        }

        [TestCase(5, false)]
        [TestCase(8, true)]
        public void SoloFlamSplitsHighwayIntoEqualThirds(int lanes, bool lefty)
        {
            var gap = Gap(lanes, lefty).Value;
            Assert.That(gap.left, Is.EqualTo(-1f / 3f).Within(.00001f));
            Assert.That(gap.right, Is.EqualTo(1f / 3f).Within(.00001f));
        }

        [TestCase(false, -.375f, -.125f)]
        [TestCase(true, .125f, .375f)]
        public void EvenCountMirrorsTheLowerIndexTie(bool lefty, float left, float right)
        {
            var gap = Gap(4, lefty, mask: 1).Value;
            Assert.That(gap.left, Is.EqualTo(left).Within(.00001f));
            Assert.That(gap.right, Is.EqualTo(right).Within(.00001f));
        }

        [Test]
        public void CenterPedalUsesHandFretsOnlyAfterEveryExposedFretIsOccupied()
        {
            var one = Gap(5, mask: 1, pedal: true, pedalLeft: -.6f, pedalRight: .6f).Value;
            var overlap = Gap(5, mask: 3, pedal: true, pedalLeft: -.6f, pedalRight: .6f).Value;
            var two = Gap(5, mask: 17, pedal: true, pedalLeft: -.6f, pedalRight: .6f).Value;
            Assert.That(one.left, Is.EqualTo(.7f).Within(.00001f));
            Assert.That(overlap.left, Is.EqualTo(.7f).Within(.00001f));
            Assert.That(two.left, Is.EqualTo(-.9f).Within(.00001f));
        }

        [Test]
        public void WeightedFretUsesItsActualWidthForTheHalfFretGap()
        {
            var gap = Gap(4, mask: 1, edges: new[] { 0f, .1f, .2f, .7f, 1f }).Value;
            Assert.That(gap.left, Is.EqualTo(-.35f).Within(.00001f));
            Assert.That(gap.right, Is.EqualTo(.15f).Within(.00001f));
        }

        [Test]
        public void FullyCoveredRoadHasNoVisibleFlamGap()
        {
            Assert.That(Gap(2, pedal: true, pedalLeft: -1f, pedalRight: 1f), Is.Null);
        }
    }
}
