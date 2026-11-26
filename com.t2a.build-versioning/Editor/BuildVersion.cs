using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEditor;

namespace T2A.BuildVersioning
{
    public enum BuildChannel
    {
        Alpha,
        Beta,
        Release,
    }

    // What happens to a build started outside this tool (File > Build, another script).
    public enum OutsideBuildMode
    {
        AutoVersion,
        Block,
        Off,
    }

    // One computed version: X.Y.Z for release, X.Y.Z-alpha.N / X.Y.Z-beta.N otherwise.
    public readonly struct BuildVersion
    {
        public readonly int Major;
        public readonly int Minor;
        public readonly int Patch;
        public readonly BuildChannel Channel;
        public readonly int Prerelease;

        public BuildVersion(int major, int minor, int patch, BuildChannel channel, int prerelease)
        {
            Major = major;
            Minor = minor;
            Patch = patch;
            Channel = channel;
            Prerelease = channel == BuildChannel.Release ? 0 : prerelease;
        }

        public string Core => $"{Major}.{Minor}.{Patch}";

        // Never equal to a built version, so an Editor session can't pass a build's version check.
        public string EditorLabel => $"{Core}-editor";

        public override string ToString() => Channel switch
        {
            BuildChannel.Alpha => $"{Core}-alpha.{Prerelease}",
            BuildChannel.Beta => $"{Core}-beta.{Prerelease}",
            _ => Core,
        };

        // Accepts X.Y.Z, X.Y.Z-alpha.N and X.Y.Z-beta.N.
        public static bool TryParse(string text, out BuildVersion version)
        {
            version = default;
            Match match = Pattern.Match(text?.Trim() ?? string.Empty);
            if (!match.Success)
            {
                return false;
            }

            BuildChannel channel = match.Groups[4].Value switch
            {
                "alpha" => BuildChannel.Alpha,
                "beta" => BuildChannel.Beta,
                _ => BuildChannel.Release,
            };
            int prerelease = match.Groups[5].Success ? int.Parse(match.Groups[5].Value) : 0;
            version = new BuildVersion(int.Parse(match.Groups[1].Value), int.Parse(match.Groups[2].Value),
                int.Parse(match.Groups[3].Value), channel, prerelease);
            return channel == BuildChannel.Release || prerelease > 0;
        }

        private static readonly Regex Pattern = new(@"^(\d+)\.(\d+)\.(\d+)(?:-(alpha|beta)\.(\d+))?$");
    }

    // Why the calculator picked a version; the window shows it next to the version.
    public enum VersionReason
    {
        FirstBuild,
        MajorOrPhaseChanged,
        GameplayChange,
        PreviousBuildNotInHistory,
        ReleasedVersionClosed,
        ExemptCommitsOnly,
        LocalChangesOnly,
        FirstOfChannel,
        IdenticalRebuild,
    }

    public sealed class VersionDecision
    {
        public BuildVersion Version;
        public VersionReason Reason;
        public bool IsBlocked;
        public string BlockMessage;

        public string Describe() => Reason switch
        {
            VersionReason.FirstBuild => "First build in the history.",
            VersionReason.MajorOrPhaseChanged => "X or the phase changed: Z restarts at 0.",
            VersionReason.GameplayChange => "Non-exempt commits changed the built content: Z + 1.",
            VersionReason.PreviousBuildNotInHistory => "The previous build's commit isn't in HEAD's history (branch switch or rebase): Z + 1.",
            VersionReason.ReleasedVersionClosed => "This X.Y.Z is already released: Z + 1.",
            VersionReason.ExemptCommitsOnly => "Only exempt commits changed the built content: N + 1.",
            VersionReason.LocalChangesOnly => "Uncommitted changes differ from this channel's previous build: N + 1.",
            VersionReason.FirstOfChannel => "First build of this channel for this X.Y.Z: N = 1.",
            VersionReason.IdenticalRebuild => "Same content as this channel's previous build: same version.",
            _ => string.Empty,
        };
    }

    [Serializable]
    public class PhaseEntry
    {
        public string name;
        public int minor;

        public PhaseEntry(string name, int minor)
        {
            this.name = name;
            this.minor = minor;
        }
    }

    [Serializable]
    public class BuildPlatformEntry
    {
        public string name;
        public BuildTarget target;

        public BuildPlatformEntry(string name, BuildTarget target)
        {
            this.name = name;
            this.target = target;
        }
    }

    [Serializable]
    public class ChannelConfig
    {
        public string suffix;
        public BuildOptions options;

        // Passed per build only; Player Settings' define symbols are never touched.
        public string[] extraScriptingDefines = Array.Empty<string>();

        public bool allowLocalChanges;

        public ChannelConfig(string suffix, BuildOptions options, bool allowLocalChanges)
        {
            this.suffix = suffix;
            this.options = options;
            this.allowLocalChanges = allowLocalChanges;
        }
    }

    [Serializable]
    public class BuildRecord
    {
        public string version;
        public int major;
        public int minor;
        public int patch;
        public BuildChannel channel;
        public int prerelease;
        public string commit;
        public string contentFingerprint;
        public string localChangeHash;
        public string builtAtUtc;
        public string target;

        // Filled for builds made by this tool; 0 / empty for a seeded record.
        public float durationSeconds;
        public long sizeBytes;
        public string unityVersion;

        public bool HasSameContent(string otherContentFingerprint, string otherLocalChangeHash) =>
            contentFingerprint == otherContentFingerprint && (localChangeHash ?? string.Empty) == (otherLocalChangeHash ?? string.Empty);
    }

    // What changed since the newest build, gathered from git; the calculator's only view of the repository.
    public sealed class ChangeSnapshot
    {
        public string HeadCommit;
        public string ContentFingerprint;

        // Empty when the working tree matches HEAD.
        public string LocalChangeHash = string.Empty;

        // False when the newest build's commit isn't reachable from HEAD, or there is no build yet.
        public bool LastBuildIsAncestor;

        // Non-merge commit subjects from the newest build's commit to HEAD.
        public List<string> SubjectsSinceLastBuild = new();

        // Files differing from the newest build's commit, for the window only: those that count, and those left out by
        // the profile's ignored paths (the profile itself and Player Settings included).
        public List<string> ChangedPaths = new();
        public List<string> IgnoredChangedPaths = new();

        // Where HEAD stands: branch ("HEAD" when detached), and against its upstream as of the last fetch.
        public string Branch = string.Empty;
        public string Upstream = string.Empty;
        public int Ahead;
        public int Behind;

        // History records in the profile that HEAD's committed profile doesn't have yet.
        public int UncommittedRecords;

        public bool HasLocalChanges => !string.IsNullOrEmpty(LocalChangeHash);
    }
}
