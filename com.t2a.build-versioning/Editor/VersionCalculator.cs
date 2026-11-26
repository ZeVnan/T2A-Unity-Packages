using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace T2A.BuildVersioning
{
    // Internal Build Versioning: the version rules as a pure function of the settings, the history and a change snapshot.
    // No git, file or Editor calls, so every rule is covered by EditMode tests.
    public static class VersionCalculator
    {
        private static readonly Regex LeadingTag = new(@"^\s*\[([^\]]*)\]", RegexOptions.Compiled);

        public static VersionDecision Calculate(BuildVersioningProfile profile, BuildChannel channel, ChangeSnapshot snapshot) =>
            Calculate(profile.Major, profile.Minor, profile.ExemptTagKeywords, profile.History,
                channel, profile.GetChannel(channel).allowLocalChanges, snapshot);

        public static VersionDecision Calculate(int major, int minor, IReadOnlyList<string> exemptTagKeywords,
            IReadOnlyList<BuildRecord> history, BuildChannel channel, bool allowLocalChanges, ChangeSnapshot snapshot)
        {
            if (!allowLocalChanges && snapshot.HasLocalChanges)
            {
                return Blocked(major, minor, channel, $"{channel} builds need a clean working tree: commit or discard local changes first.");
            }

            BuildRecord last = history.Count > 0 ? history[history.Count - 1] : null;
            int patch;
            VersionReason reason;

            if (last == null)
            {
                return Decided(major, minor, 0, channel, 1, VersionReason.FirstBuild);
            }
            if (last.major != major || last.minor != minor)
            {
                // Coming back to an X.Y built before continues after its highest Z instead of reusing 0.
                int highestPatch = HighestPatch(history, major, minor);
                return Decided(major, minor, highestPatch + 1, channel, 1, VersionReason.MajorOrPhaseChanged);
            }

            bool contentChanged = snapshot.ContentFingerprint != last.contentFingerprint;
            if (contentChanged && !snapshot.LastBuildIsAncestor)
            {
                patch = last.patch + 1;
                reason = VersionReason.PreviousBuildNotInHistory;
            }
            else if (contentChanged && HasGameplayCommit(snapshot.SubjectsSinceLastBuild, exemptTagKeywords))
            {
                patch = last.patch + 1;
                reason = VersionReason.GameplayChange;
            }
            else
            {
                patch = last.patch;
                reason = contentChanged ? VersionReason.ExemptCommitsOnly : VersionReason.LocalChangesOnly;
            }

            if (patch == last.patch && IsReleased(history, major, minor, patch, snapshot, channel, out bool sameRelease))
            {
                if (sameRelease)
                {
                    return Decided(major, minor, patch, channel, 0, VersionReason.IdenticalRebuild);
                }
                return Decided(major, minor, patch + 1, channel, 1, VersionReason.ReleasedVersionClosed);
            }

            if (patch != last.patch)
            {
                return Decided(major, minor, patch, channel, 1, reason);
            }

            return DecidePrerelease(history, major, minor, patch, channel, snapshot, reason);
        }

        // A subject is exempt when its leading [tag] contains one of the keywords, case-insensitive.
        public static bool IsExempt(string subject, IReadOnlyList<string> exemptTagKeywords)
        {
            Match match = LeadingTag.Match(subject ?? string.Empty);
            if (!match.Success)
            {
                return false;
            }

            string tag = match.Groups[1].Value;
            foreach (string keyword in exemptTagKeywords)
            {
                if (!string.IsNullOrWhiteSpace(keyword) && tag.IndexOf(keyword.Trim(), StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        // -1 when this X.Y has no build yet, so the first one gets Z = 0.
        private static int HighestPatch(IReadOnlyList<BuildRecord> history, int major, int minor)
        {
            int highest = -1;
            foreach (BuildRecord record in history)
            {
                if (record.major == major && record.minor == minor)
                {
                    highest = Math.Max(highest, record.patch);
                }
            }
            return highest;
        }

        private static bool HasGameplayCommit(IReadOnlyList<string> subjects, IReadOnlyList<string> exemptTagKeywords)
        {
            foreach (string subject in subjects)
            {
                if (!IsExempt(subject, exemptTagKeywords))
                {
                    return true;
                }
            }
            return false;
        }

        // A released X.Y.Z is closed: only a release with the very same content may reuse it.
        private static bool IsReleased(IReadOnlyList<BuildRecord> history, int major, int minor, int patch,
            ChangeSnapshot snapshot, BuildChannel channel, out bool sameRelease)
        {
            sameRelease = false;
            for (int i = history.Count - 1; i >= 0; i--)
            {
                BuildRecord record = history[i];
                if (record.channel == BuildChannel.Release && record.major == major && record.minor == minor && record.patch == patch)
                {
                    sameRelease = channel == BuildChannel.Release && record.HasSameContent(snapshot.ContentFingerprint, snapshot.LocalChangeHash);
                    return true;
                }
            }
            return false;
        }

        // Z stays: N follows this channel's previous builds of the same X.Y.Z.
        private static VersionDecision DecidePrerelease(IReadOnlyList<BuildRecord> history, int major, int minor, int patch,
            BuildChannel channel, ChangeSnapshot snapshot, VersionReason changeReason)
        {
            BuildRecord newest = null;
            int highest = 0;
            foreach (BuildRecord record in history)
            {
                if (record.channel == channel && record.major == major && record.minor == minor && record.patch == patch)
                {
                    newest = record;
                    highest = Math.Max(highest, record.prerelease);
                }
            }

            if (newest == null)
            {
                return Decided(major, minor, patch, channel, 1, VersionReason.FirstOfChannel);
            }
            if (newest.HasSameContent(snapshot.ContentFingerprint, snapshot.LocalChangeHash))
            {
                return Decided(major, minor, patch, channel, newest.prerelease, VersionReason.IdenticalRebuild);
            }
            if (channel == BuildChannel.Release)
            {
                return Decided(major, minor, patch + 1, channel, 0, VersionReason.ReleasedVersionClosed);
            }
            return Decided(major, minor, patch, channel, highest + 1, changeReason);
        }

        private static VersionDecision Decided(int major, int minor, int patch, BuildChannel channel, int prerelease, VersionReason reason) => new()
        {
            Version = new BuildVersion(major, minor, patch, channel, prerelease),
            Reason = reason,
        };

        private static VersionDecision Blocked(int major, int minor, BuildChannel channel, string message) => new()
        {
            Version = new BuildVersion(major, minor, 0, channel, 0),
            IsBlocked = true,
            BlockMessage = message,
        };
    }
}
