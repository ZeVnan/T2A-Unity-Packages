using System.Collections.Generic;
using NUnit.Framework;

namespace T2A.BuildVersioning
{
    public class VersionCalculatorTests
    {
        private static readonly string[] Keywords = { "TDD", "GDD", "Plan", "Cheat", "Tool", "Refactor", "Build" };

        private static BuildRecord Record(int major, int minor, int patch, BuildChannel channel, int prerelease,
            string fingerprint, string localHash = "", string commit = "c1") => new()
        {
            version = new BuildVersion(major, minor, patch, channel, prerelease).ToString(),
            major = major,
            minor = minor,
            patch = patch,
            channel = channel,
            prerelease = channel == BuildChannel.Release ? 0 : prerelease,
            commit = commit,
            contentFingerprint = fingerprint,
            localChangeHash = localHash,
        };

        private static ChangeSnapshot Snapshot(string fingerprint, string localHash = "", bool ancestor = true, params string[] subjects) => new()
        {
            HeadCommit = "head",
            ContentFingerprint = fingerprint,
            LocalChangeHash = localHash,
            LastBuildIsAncestor = ancestor,
            SubjectsSinceLastBuild = new List<string>(subjects),
        };

        private static VersionDecision Calc(int major, int minor, List<BuildRecord> history, BuildChannel channel, ChangeSnapshot snapshot) =>
            VersionCalculator.Calculate(major, minor, Keywords, history, channel, channel != BuildChannel.Release, snapshot);

        private static void AssertVersion(VersionDecision decision, string expected, VersionReason reason)
        {
            Assert.IsFalse(decision.IsBlocked, decision.BlockMessage);
            Assert.AreEqual(expected, decision.Version.ToString());
            Assert.AreEqual(reason, decision.Reason);
        }

        #region X and Y

        [Test]
        public void FirstBuild_IsXY0()
        {
            AssertVersion(Calc(0, 3, new List<BuildRecord>(), BuildChannel.Alpha, Snapshot("a")), "0.3.0-alpha.1", VersionReason.FirstBuild);
        }

        [Test]
        public void PhaseChange_RestartsZ()
        {
            var history = new List<BuildRecord> { Record(0, 2, 14, BuildChannel.Alpha, 1, "a") };
            AssertVersion(Calc(0, 3, history, BuildChannel.Alpha, Snapshot("a")), "0.3.0-alpha.1", VersionReason.MajorOrPhaseChanged);
        }

        [Test]
        public void MajorChange_RestartsZ()
        {
            var history = new List<BuildRecord> { Record(0, 3, 4, BuildChannel.Beta, 2, "a") };
            AssertVersion(Calc(1, 3, history, BuildChannel.Beta, Snapshot("b")), "1.3.0-beta.1", VersionReason.MajorOrPhaseChanged);
        }

        [Test]
        public void ReturningToBuiltPhase_ContinuesAfterItsHighestZ()
        {
            var history = new List<BuildRecord>
            {
                Record(0, 3, 2, BuildChannel.Alpha, 1, "a"),
                Record(0, 4, 0, BuildChannel.Alpha, 1, "b"),
            };
            AssertVersion(Calc(0, 3, history, BuildChannel.Alpha, Snapshot("c")), "0.3.3-alpha.1", VersionReason.MajorOrPhaseChanged);
        }

        #endregion

        #region Z

        [Test]
        public void GameplayCommit_WithChangedContent_RaisesZ()
        {
            var history = new List<BuildRecord> { Record(0, 3, 1, BuildChannel.Alpha, 3, "a") };
            AssertVersion(Calc(0, 3, history, BuildChannel.Alpha, Snapshot("b", "", true, "[Tool] x", "[Phase 3] Towers #2")),
                "0.3.2-alpha.1", VersionReason.GameplayChange);
        }

        [Test]
        public void GameplayCommit_WithoutContentChange_KeepsVersion()
        {
            var history = new List<BuildRecord> { Record(0, 3, 1, BuildChannel.Alpha, 1, "a") };
            AssertVersion(Calc(0, 3, history, BuildChannel.Alpha, Snapshot("a", "", true, "[Fix] only ignored files")),
                "0.3.1-alpha.1", VersionReason.IdenticalRebuild);
        }

        [Test]
        public void PreviousBuildNotAncestor_RaisesZ()
        {
            var history = new List<BuildRecord> { Record(0, 3, 1, BuildChannel.Alpha, 1, "a") };
            AssertVersion(Calc(0, 3, history, BuildChannel.Alpha, Snapshot("b", "", false)), "0.3.2-alpha.1", VersionReason.PreviousBuildNotInHistory);
        }

        #endregion

        #region N

        [Test]
        public void ExemptCommitsOnly_WithChangedContent_RaisesN()
        {
            var history = new List<BuildRecord> { Record(0, 3, 1, BuildChannel.Alpha, 2, "a") };
            AssertVersion(Calc(0, 3, history, BuildChannel.Alpha, Snapshot("b", "", true, "[Cheat] god mode", "[Tool] Build Versioning #1: x")),
                "0.3.1-alpha.3", VersionReason.ExemptCommitsOnly);
        }

        [Test]
        public void ExemptCommitsOnly_WithoutContentChange_KeepsVersion()
        {
            var history = new List<BuildRecord> { Record(0, 3, 1, BuildChannel.Alpha, 2, "a") };
            AssertVersion(Calc(0, 3, history, BuildChannel.Alpha, Snapshot("a", "", true, "[TDD] Doc", "[Plan] Mark M3 done", "[Build] 0.3.1-alpha.2")),
                "0.3.1-alpha.2", VersionReason.IdenticalRebuild);
        }

        [Test]
        public void LocalChangesOnly_RaiseN_AndSameLocalChangesKeepIt()
        {
            var history = new List<BuildRecord> { Record(0, 3, 1, BuildChannel.Alpha, 1, "a") };
            AssertVersion(Calc(0, 3, history, BuildChannel.Alpha, Snapshot("a", "L1")), "0.3.1-alpha.2", VersionReason.LocalChangesOnly);

            history.Add(Record(0, 3, 1, BuildChannel.Alpha, 2, "a", "L1"));
            AssertVersion(Calc(0, 3, history, BuildChannel.Alpha, Snapshot("a", "L1")), "0.3.1-alpha.2", VersionReason.IdenticalRebuild);
        }

        [Test]
        public void NCountsPerChannel()
        {
            var history = new List<BuildRecord>
            {
                Record(0, 3, 1, BuildChannel.Alpha, 1, "a"),
                Record(0, 3, 1, BuildChannel.Alpha, 2, "a", "L1"),
            };
            AssertVersion(Calc(0, 3, history, BuildChannel.Beta, Snapshot("a")), "0.3.1-beta.1", VersionReason.FirstOfChannel);
        }

        #endregion

        #region Release

        [Test]
        public void Release_WithLocalChanges_IsBlocked()
        {
            var history = new List<BuildRecord> { Record(0, 3, 1, BuildChannel.Alpha, 1, "a") };
            Assert.IsTrue(Calc(0, 3, history, BuildChannel.Release, Snapshot("a", "L1")).IsBlocked);
        }

        [Test]
        public void Release_AfterAlphaOfSameContent_IsXYZ()
        {
            var history = new List<BuildRecord> { Record(0, 3, 1, BuildChannel.Alpha, 1, "a") };
            AssertVersion(Calc(0, 3, history, BuildChannel.Release, Snapshot("a")), "0.3.1", VersionReason.FirstOfChannel);
        }

        [Test]
        public void ReleasedVersion_IsClosedForOtherContent()
        {
            var history = new List<BuildRecord> { Record(0, 3, 1, BuildChannel.Release, 0, "a") };
            AssertVersion(Calc(0, 3, history, BuildChannel.Alpha, Snapshot("b", "", true, "[Cheat] x")), "0.3.2-alpha.1", VersionReason.ReleasedVersionClosed);
            AssertVersion(Calc(0, 3, history, BuildChannel.Release, Snapshot("b", "", true, "[Cheat] x")), "0.3.2", VersionReason.ReleasedVersionClosed);
        }

        [Test]
        public void ReleasedVersion_SameContentRelease_IsSameVersion()
        {
            var history = new List<BuildRecord> { Record(0, 3, 1, BuildChannel.Release, 0, "a") };
            AssertVersion(Calc(0, 3, history, BuildChannel.Release, Snapshot("a")), "0.3.1", VersionReason.IdenticalRebuild);
        }

        [Test]
        public void ReleasedVersion_PrereleaseOfSameContent_MovesToNextZ()
        {
            var history = new List<BuildRecord> { Record(0, 3, 1, BuildChannel.Release, 0, "a") };
            AssertVersion(Calc(0, 3, history, BuildChannel.Beta, Snapshot("a")), "0.3.2-beta.1", VersionReason.ReleasedVersionClosed);
        }

        #endregion

        #region Exempt keywords

        [TestCase("[TDD] Build Versioning", true)]
        [TestCase("[GDD & TDD] Tutorial", true)]
        [TestCase("[tool] Build Versioning #2: window", true)]
        [TestCase("[Plan] Mark M2.5 done", true)]
        [TestCase("[Build] 0.3.1-alpha.2", true)]
        [TestCase("  [Cheat] In-app dev log", true)]
        [TestCase("[Phase 3] Towers #1", false)]
        [TestCase("[Refactor] Split enemy brain", true)]
        [TestCase("[Fix] Gather bug", false)]
        [TestCase("No tag at all", false)]
        [TestCase("Fix [TDD] typo", false)]
        public void IsExempt_ReadsOnlyTheLeadingTag(string subject, bool expected)
        {
            Assert.AreEqual(expected, VersionCalculator.IsExempt(subject, Keywords));
        }

        #endregion
    }
}
