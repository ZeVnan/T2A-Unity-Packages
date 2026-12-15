using NUnit.Framework;

namespace T2A.Audio
{
    public class TrackOrderRuleTests
    {
        [Test]
        public void Next_NoTracks_ReturnsMinusOne()
        {
            Assert.AreEqual(-1, TrackOrderRule.Next(TrackOrder.Random, 0, -1, 0.5f));
        }

        [Test]
        public void Next_Sequential_WrapsAround()
        {
            Assert.AreEqual(0, TrackOrderRule.Next(TrackOrder.Sequential, 3, -1, 0.9f));
            Assert.AreEqual(2, TrackOrderRule.Next(TrackOrder.Sequential, 3, 1, 0.9f));
            Assert.AreEqual(0, TrackOrderRule.Next(TrackOrder.Sequential, 3, 2, 0.9f));
        }

        [Test]
        public void Next_RandomNoRepeat_NeverRepeatsLast()
        {
            for (float r = 0f; r < 1f; r += 0.05f)
            {
                Assert.AreNotEqual(1, TrackOrderRule.Next(TrackOrder.RandomNoRepeat, 3, 1, r));
            }
        }

        [Test]
        public void Next_RandomNoRepeat_ReachesEveryOtherTrack()
        {
            Assert.AreEqual(0, TrackOrderRule.Next(TrackOrder.RandomNoRepeat, 3, 1, 0f));
            Assert.AreEqual(2, TrackOrderRule.Next(TrackOrder.RandomNoRepeat, 3, 1, 0.99f));
        }

        [Test]
        public void Next_Random_StaysInRange()
        {
            Assert.AreEqual(3, TrackOrderRule.Next(TrackOrder.Random, 4, 3, 0.9999f));
            Assert.AreEqual(0, TrackOrderRule.Next(TrackOrder.Random, 4, 0, 0f));
        }
    }
}
