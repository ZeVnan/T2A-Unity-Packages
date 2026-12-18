using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace T2A.BuildVersioning
{
    // Builds the player with a computed version and records it. Used by build scripts and CI through Build / Preview,
    // and internally by the window, the command line and the outside-build guard.
    public static class VersionedBuildRunner
    {
        private const string LogPrefix = "[T2A.BuildVersioning]";

        public sealed class Result
        {
            public bool Succeeded;
            public string Message;
            public VersionDecision Decision;
            public BuildReport Report;

            // Where the build and its manifest landed; null when nothing was built.
            public string OutputFolder;
        }

        // True while Build runs, so the guard leaves this build alone.
        internal static bool IsRunning { get; private set; }

        #region Public API

        // The version a build of this channel would get now, without building.
        public static VersionDecision Preview(BuildChannel channel)
        {
            BuildVersioningProfile profile = RequireProfile();
            return VersionCalculator.Calculate(profile, channel, ChangeDetector.Capture(profile));
        }

        // Builds the platform picked in the window (falling back to the active target).
        public static Result Build(BuildChannel channel)
        {
            BuildVersioningProfile profile = BuildVersioningProfile.Find(out _);
            BuildPlatformEntry platform = profile != null ? BuildPlatforms.Selected(profile) : null;
            return Build(channel, platform?.target ?? EditorUserBuildSettings.activeBuildTarget, null);
        }

        // A target other than the active one switches the Editor to it first (assets reimport for that platform).
        public static Result Build(BuildChannel channel, BuildTarget target, string outputPath)
        {
            if (EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return Fail("Leave Play Mode and wait for compilation before building.");
            }
            if (!BuildPlatforms.IsAvailable(target))
            {
                return Fail($"{target} is not available: install its Build Support module through Unity Hub.");
            }

            BuildVersioningProfile profile = BuildVersioningProfile.Find(out string profileError);
            if (profile == null)
            {
                return Fail(profileError);
            }
            if (!GitClient.IsAvailable(out string gitError))
            {
                return Fail(gitError);
            }

            AssetDatabase.SaveAssets();
            ChangeSnapshot snapshot = ChangeDetector.Capture(profile);
            VersionDecision decision = VersionCalculator.Calculate(profile, channel, snapshot);
            if (decision.IsBlocked)
            {
                return Fail(decision.BlockMessage, decision);
            }

            string[] scenes = EnabledScenes();
            if (scenes.Length == 0)
            {
                return Fail("No scene is enabled in Build Settings.", decision);
            }

            ChannelConfig channelConfig = profile.GetChannel(channel);
            string location = outputPath ?? ResolveLocation(profile, decision.Version, target);
            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = location,
                target = target,
                targetGroup = BuildPipeline.GetBuildTargetGroup(target),
                options = channelConfig.options,
                extraScriptingDefines = channelConfig.extraScriptingDefines,
            };

            BuildReport report;
            DateTime startedAt = DateTime.UtcNow;
            IsRunning = true;
            try
            {
                PlayerVersionWriter.ApplyBuildVersion(profile, decision.Version, target);
                Debug.Log($"{LogPrefix} Building {decision.Version} ({decision.Describe()})");
                report = BuildPipeline.BuildPlayer(options);
            }
            finally
            {
                IsRunning = false;
                // The build unloads assets, so the profile instance from before it may be destroyed.
                profile = BuildVersioningProfile.Find(out _);
                EditorVersionSync.Apply(profile);
            }

            if (report.summary.result != BuildResult.Succeeded)
            {
                return Fail($"Build {decision.Version} failed: {report.summary.result}.", decision, report);
            }
            if (profile == null)
            {
                return Fail($"Built {decision.Version}, but the profile could not be found again to record it.", decision, report);
            }

            Record(profile, decision, snapshot, target, report.summary.outputPath, (float)(DateTime.UtcNow - startedAt).TotalSeconds);
            Debug.Log($"{LogPrefix} Version: {decision.Version}");
            return new Result
            {
                Succeeded = true,
                Message = $"Built {decision.Version}.",
                Decision = decision,
                Report = report,
                OutputFolder = ArtifactFolder(report.summary.outputPath),
            };
        }

        // Starts an empty history at a version made by hand before this tool, tied to the current state, so the first
        // computed build continues from it.
        public static void SeedHistory(BuildVersion version)
        {
            BuildVersioningProfile profile = RequireProfile();
            if (profile.History.Count > 0)
            {
                throw new InvalidOperationException("The history already has records; only an empty history can be seeded.");
            }

            AssetDatabase.SaveAssets();
            var decision = new VersionDecision { Version = version, Reason = VersionReason.FirstBuild };
            Record(profile, decision, ChangeDetector.Capture(profile), EditorUserBuildSettings.activeBuildTarget, null, 0f);
            Debug.Log($"{LogPrefix} History started at {version}.");
        }

        #endregion

        #region Recording

        // Appends the record, writes the manifest (and the patch for local changes), then moves the Editor version.
        // A seeded record has no output path, so no size, duration or Unity version.
        internal static void Record(BuildVersioningProfile profile, VersionDecision decision, ChangeSnapshot snapshot,
            BuildTarget target, string outputPath, float durationSeconds)
        {
            BuildVersion version = decision.Version;
            bool built = !string.IsNullOrEmpty(outputPath);
            var record = new BuildRecord
            {
                version = version.ToString(),
                major = version.Major,
                minor = version.Minor,
                patch = version.Patch,
                channel = version.Channel,
                prerelease = version.Prerelease,
                commit = snapshot.HeadCommit,
                contentFingerprint = snapshot.ContentFingerprint,
                localChangeHash = snapshot.LocalChangeHash,
                builtAtUtc = DateTime.UtcNow.ToString("o"),
                target = target.ToString(),
                durationSeconds = built ? durationSeconds : 0f,
                sizeBytes = built ? BuildCleaner.SizeOf(ArtifactFolder(outputPath)) : 0,
                unityVersion = built ? Application.unityVersion : string.Empty,
            };
            profile.AppendRecord(record);
            profile.Save();

            BuildArtifacts.Write(profile, record, snapshot, ArtifactFolder(outputPath));
            EditorVersionSync.Apply(profile);
        }

        #endregion

        #region Paths

        internal static string ResolveLocation(BuildVersioningProfile profile, BuildVersion version, BuildTarget target)
        {
            string folder = ResolveFolder(profile, version, target);
            string fileName = ExecutableName(target);
            return string.IsNullOrEmpty(fileName) ? folder : Path.Combine(folder, fileName);
        }

        // The folder a build of this version and target goes to, from the profile's output pattern.
        public static string ResolveFolder(BuildVersioningProfile profile, BuildVersion version, BuildTarget target)
        {
            string folder = profile.OutputPathPattern
                .Replace("{version}", version.ToString())
                .Replace("{channel}", version.Channel.ToString().ToLowerInvariant())
                .Replace("{target}", target.ToString());
            return Path.GetFullPath(Path.Combine(GitClient.ProjectRoot, folder));
        }

        // A recorded build's folder on this machine, or null when it can't be resolved (unknown target, old version text).
        public static string ResolveFolder(BuildVersioningProfile profile, BuildRecord record)
        {
            if (!BuildVersion.TryParse(record.version, out BuildVersion version) || !Enum.TryParse(record.target, out BuildTarget target))
            {
                return null;
            }
            return ResolveFolder(profile, version, target);
        }

        // The part of the output pattern before its first token, e.g. Builds/ — where every build lands.
        public static string OutputRoot(BuildVersioningProfile profile)
        {
            string pattern = profile.OutputPathPattern;
            int token = pattern.IndexOf('{');
            string root = token >= 0 ? pattern.Substring(0, token) : pattern;
            return Path.GetFullPath(Path.Combine(GitClient.ProjectRoot, root));
        }

        // Folder-based targets (iOS, WebGL, ...) build into the folder itself.
        private static string ExecutableName(BuildTarget target)
        {
            string product = SanitizeFileName(PlayerSettings.productName);
            return target switch
            {
                BuildTarget.StandaloneWindows or BuildTarget.StandaloneWindows64 => product + ".exe",
                BuildTarget.StandaloneOSX => product + ".app",
                BuildTarget.StandaloneLinux64 => product + ".x86_64",
                BuildTarget.Android => product + (EditorUserBuildSettings.buildAppBundle ? ".aab" : ".apk"),
                _ => string.Empty,
            };
        }

        private static string SanitizeFileName(string name)
        {
            foreach (char invalid in Path.GetInvalidFileNameChars())
            {
                name = name.Replace(invalid, '_');
            }
            return string.IsNullOrWhiteSpace(name) ? "Game" : name;
        }

        // The build output is a file for standalone and Android, a folder for the rest.
        private static string ArtifactFolder(string outputPath)
        {
            if (string.IsNullOrEmpty(outputPath))
            {
                return null;
            }
            return Directory.Exists(outputPath) && !outputPath.EndsWith(".app") ? outputPath : Path.GetDirectoryName(outputPath);
        }

        private static string[] EnabledScenes()
        {
            var scenes = new List<string>();
            foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
            {
                if (scene.enabled)
                {
                    scenes.Add(scene.path);
                }
            }
            return scenes.ToArray();
        }

        #endregion

        private static BuildVersioningProfile RequireProfile()
        {
            BuildVersioningProfile profile = BuildVersioningProfile.Find(out string error);
            if (profile == null)
            {
                throw new InvalidOperationException(error);
            }
            return profile;
        }

        private static Result Fail(string message, VersionDecision decision = null, BuildReport report = null)
        {
            Debug.LogError($"{LogPrefix} {message}");
            return new Result { Succeeded = false, Message = message, Decision = decision, Report = report };
        }
    }
}
