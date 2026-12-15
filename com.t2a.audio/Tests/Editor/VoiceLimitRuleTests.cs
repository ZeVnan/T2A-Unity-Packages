using System.Collections.Generic;
using NUnit.Framework;

namespace T2A.Audio
{
    public class VoiceLimitRuleTests
    {
        private const int NoCap = 100;

        private static readonly object Arrow = new object();
        private static readonly object Horn = new object();
        private static readonly object Step = new object();
        private static readonly object Loop = new object();
        private static readonly object CombatLayer = new object();
        private static readonly object WorldLayer = new object();

        private static VoiceInfo Voice(object definition, SoundPriority priority, float distance, float startTime,
            bool isLoop = false, object layer = null)
        {
            return new VoiceInfo(definition, layer ?? CombatLayer, priority, distance, startTime, isLoop);
        }

        private static VoiceRequest Request(object definition, SoundPriority priority, float distance, int maxInstances,
            int layerCap = NoCap, object layer = null)
        {
            return new VoiceRequest(definition, layer ?? CombatLayer, priority, distance, maxInstances, layerCap);
        }

        [Test]
        public void Decide_UnderAllCaps_Plays()
        {
            var active = new List<VoiceInfo> { Voice(Arrow, SoundPriority.Normal, 5f, 0f) };

            Assert.AreEqual(VoiceDecision.Play, VoiceLimitRule.Decide(Request(Arrow, SoundPriority.Normal, 5f, 4), active, 8, out _, out _));
        }

        [Test]
        public void Decide_OverDefinitionCap_NearerPlayStealsFarthest()
        {
            var active = new List<VoiceInfo>
            {
                Voice(Arrow, SoundPriority.Normal, 5f, 2f),
                Voice(Arrow, SoundPriority.Normal, 20f, 1f),
                Voice(Step, SoundPriority.Low, 5f, 0f)
            };

            Assert.AreEqual(VoiceDecision.Steal, VoiceLimitRule.Decide(Request(Arrow, SoundPriority.Normal, 3f, 2), active, 8, out int stealIndex, out _));
            Assert.AreEqual(1, stealIndex);
        }

        [Test]
        public void Decide_OverDefinitionCap_FartherPlayIsDropped()
        {
            var active = new List<VoiceInfo>
            {
                Voice(Arrow, SoundPriority.Normal, 5f, 0f),
                Voice(Arrow, SoundPriority.Normal, 6f, 1f)
            };

            Assert.AreEqual(VoiceDecision.Reject, VoiceLimitRule.Decide(Request(Arrow, SoundPriority.Normal, 25f, 2), active, 8, out _, out _));
        }

        [Test]
        public void Decide_OverDefinitionCap_Same2DStealsOldest()
        {
            var active = new List<VoiceInfo>
            {
                Voice(Arrow, SoundPriority.Normal, 0f, 2f),
                Voice(Arrow, SoundPriority.Normal, 0f, 1f)
            };

            Assert.AreEqual(VoiceDecision.Steal, VoiceLimitRule.Decide(Request(Arrow, SoundPriority.Normal, 0f, 2), active, 8, out int stealIndex, out _));
            Assert.AreEqual(1, stealIndex);
        }

        [Test]
        public void Decide_CriticalOverCap_RejectsInsteadOfCuttingAnAlert()
        {
            var active = new List<VoiceInfo>
            {
                Voice(Horn, SoundPriority.Critical, 0f, 0f),
                Voice(Horn, SoundPriority.Critical, 0f, 1f)
            };

            Assert.AreEqual(VoiceDecision.Reject, VoiceLimitRule.Decide(Request(Horn, SoundPriority.Critical, 0f, 2), active, 8, out _, out _));
        }

        [Test]
        public void Decide_LayerFull_StealsWeakestOfThatLayerOnly()
        {
            var active = new List<VoiceInfo>
            {
                Voice(Step, SoundPriority.Low, 30f, 0f, layer: WorldLayer),
                Voice(Arrow, SoundPriority.Normal, 20f, 0f),
                Voice(Arrow, SoundPriority.Normal, 10f, 1f)
            };

            Assert.AreEqual(VoiceDecision.Steal, VoiceLimitRule.Decide(Request(Horn, SoundPriority.Normal, 3f, 4, 2), active, 8, out int stealIndex, out VoiceLimit limit));
            Assert.AreEqual(1, stealIndex);
            Assert.AreEqual(VoiceLimit.Layer, limit);
        }

        [Test]
        public void Decide_BudgetFull_StealsLowestPriorityThenFarthest()
        {
            var active = new List<VoiceInfo>
            {
                Voice(Arrow, SoundPriority.Normal, 25f, 0f),
                Voice(Step, SoundPriority.Low, 4f, 0f),
                Voice(Step, SoundPriority.Low, 12f, 1f)
            };

            Assert.AreEqual(VoiceDecision.Steal, VoiceLimitRule.Decide(Request(Horn, SoundPriority.Normal, 3f, 4), active, 3, out int stealIndex, out _));
            Assert.AreEqual(2, stealIndex);
        }

        [Test]
        public void Decide_BudgetFull_RejectsLowerPriorityRequest()
        {
            var active = new List<VoiceInfo>
            {
                Voice(Arrow, SoundPriority.Normal, 20f, 0f),
                Voice(Arrow, SoundPriority.Normal, 20f, 1f)
            };

            Assert.AreEqual(VoiceDecision.Reject, VoiceLimitRule.Decide(Request(Step, SoundPriority.Low, 1f, 4), active, 2, out _, out VoiceLimit limit));
            Assert.AreEqual(VoiceLimit.Budget, limit);
        }

        [Test]
        public void Decide_BudgetFull_NeverStealsCriticalOrLoops()
        {
            var active = new List<VoiceInfo>
            {
                Voice(Horn, SoundPriority.Critical, 0f, 0f),
                Voice(Loop, SoundPriority.Low, 0f, 0f, true)
            };

            Assert.AreEqual(VoiceDecision.Reject, VoiceLimitRule.Decide(Request(Horn, SoundPriority.Critical, 0f, 4), active, 2, out _, out _));
        }

        [Test]
        public void Decide_LoopsDoNotCountAgainstDefinitionCap()
        {
            var active = new List<VoiceInfo> { Voice(Loop, SoundPriority.High, 0f, 0f, true) };

            Assert.AreEqual(VoiceDecision.Play, VoiceLimitRule.Decide(Request(Loop, SoundPriority.High, 0f, 1), active, 8, out _, out _));
        }
    }
}
