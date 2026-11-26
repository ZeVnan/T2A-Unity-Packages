using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;

namespace T2A.BuildVersioning
{
    // Internal Build Versioning: turns the repository's state into a ChangeSnapshot. Content is compared by what the
    // files hold, never by commit identity, so committing the profile or the tool's own Player Settings writes
    // doesn't look like a change.
    public static class ChangeDetector
    {
        public static ChangeSnapshot Capture(BuildVersioningProfile profile)
        {
            List<string> excludes = Excludes(profile);
            var snapshot = new ChangeSnapshot
            {
                HeadCommit = Require(GitClient.Run("rev-parse", "HEAD"), "read HEAD").Text.Trim(),
                ContentFingerprint = HashCommittedContent(ExcludedPaths(profile)),
                LocalChangeHash = HashLocalChanges(excludes),
            };
            ReadBranch(snapshot);
            snapshot.UncommittedRecords = CountUncommittedRecords(profile);

            BuildRecord last = profile.LastRecord;
            if (last == null || string.IsNullOrEmpty(last.commit))
            {
                return snapshot;
            }

            snapshot.LastBuildIsAncestor = GitClient.Run("merge-base", "--is-ancestor", last.commit, "HEAD").ExitCode == 0;
            if (snapshot.LastBuildIsAncestor)
            {
                snapshot.SubjectsSinceLastBuild = Lines(GitClient.Run("log", "--no-merges", "--format=%s", $"{last.commit}..HEAD"));
            }

            GitClient.Result changed = GitClient.Run(WithPathspec(new List<string> { "diff", "--name-only", last.commit }, excludes));
            if (changed.Succeeded)
            {
                snapshot.ChangedPaths = Lines(changed);
            }
            snapshot.ChangedPaths.AddRange(UntrackedFiles(excludes));

            var ignoredDiff = new List<string> { "diff", "--name-only", last.commit, "--" };
            ignoredDiff.AddRange(ExcludedPaths(profile));
            GitClient.Result ignored = GitClient.Run(ignoredDiff.ToArray());
            if (ignored.Succeeded)
            {
                snapshot.IgnoredChangedPaths = Lines(ignored);
            }
            PlaceProjectSettings(snapshot, last.commit);
            return snapshot;
        }

        // Player Settings is left out by path but read without its version lines: a real setting change counts, a
        // version-only change (the tool's own writes) doesn't. The lists say which one this is.
        private static void PlaceProjectSettings(ChangeSnapshot snapshot, string lastCommit)
        {
            string path = ProjectSettingsVersionLines.AssetPath;
            if (!snapshot.IgnoredChangedPaths.Remove(path))
            {
                return;
            }

            GitClient.Result then = GitClient.Run("show", $"{lastCommit}:{path}");
            string fullPath = Path.Combine(GitClient.ProjectRoot, path);
            string now = File.Exists(fullPath) ? File.ReadAllText(fullPath) : string.Empty;
            bool settingChanged = !then.Succeeded || ProjectSettingsVersionLines.Strip(then.Text) != ProjectSettingsVersionLines.Strip(now);

            if (settingChanged)
            {
                snapshot.ChangedPaths.Add(path);
            }
            else
            {
                snapshot.IgnoredChangedPaths.Add(path + "  (version lines only)");
            }
        }

        #region Branch and profile

        // Branch, upstream and ahead/behind as of the last fetch; nothing here touches the network.
        private static void ReadBranch(ChangeSnapshot snapshot)
        {
            snapshot.Branch = GitClient.Run("rev-parse", "--abbrev-ref", "HEAD").Text.Trim();

            GitClient.Result upstream = GitClient.Run("rev-parse", "--abbrev-ref", "--symbolic-full-name", "@{u}");
            if (!upstream.Succeeded)
            {
                return;
            }
            snapshot.Upstream = upstream.Text.Trim();

            string[] counts = GitClient.Run("rev-list", "--left-right", "--count", "HEAD...@{u}").Text.Trim().Split('\t', ' ');
            if (counts.Length >= 2)
            {
                int.TryParse(counts[0], out snapshot.Ahead);
                int.TryParse(counts[counts.Length - 1], out snapshot.Behind);
            }
        }

        // Records in the profile on disk minus those in HEAD's committed profile (all of them when it was never committed).
        private static int CountUncommittedRecords(BuildVersioningProfile profile)
        {
            string path = AssetDatabase.GetAssetPath(profile);
            GitClient.Result committed = GitClient.Run("show", $"HEAD:{path}");
            int committedCount = committed.Succeeded ? CountOccurrences(committed.Text.Replace("\r\n", "\n"), "\n  - version: ") : 0;
            return Math.Max(0, profile.History.Count - committedCount);
        }

        private static int CountOccurrences(string text, string token)
        {
            int count = 0;
            for (int index = text.IndexOf(token, StringComparison.Ordinal); index >= 0; index = text.IndexOf(token, index + token.Length, StringComparison.Ordinal))
            {
                count++;
            }
            return count;
        }

        #endregion

        // The uncommitted diff against HEAD, saved next to a build made with local changes.
        public static byte[] LocalChangesPatch(BuildVersioningProfile profile) =>
            GitClient.Run(WithPathspec(new List<string> { "diff", "HEAD", "--binary" }, Excludes(profile))).Output;

        public static List<string> UntrackedFiles(BuildVersioningProfile profile) => UntrackedFiles(Excludes(profile));

        #region Fingerprints

        // Path and blob hash of every tracked file in HEAD, plus Player Settings without the version lines.
        // ls-tree takes no ':(exclude)' pathspecs, so its lines are filtered here.
        private static string HashCommittedContent(List<string> excludedPaths)
        {
            string tree = Require(GitClient.Run("ls-tree", "-r", "HEAD"), "list HEAD").Text;
            GitClient.Result settings = GitClient.Run("show", $"HEAD:{ProjectSettingsVersionLines.AssetPath}");
            string strippedSettings = settings.Succeeded ? ProjectSettingsVersionLines.Strip(settings.Text) : string.Empty;

            var kept = new StringBuilder();
            foreach (string line in tree.Replace("\r\n", "\n").Split('\n'))
            {
                int tab = line.IndexOf('\t');
                if (tab >= 0 && !PathMatcher.MatchesAny(line.Substring(tab + 1), excludedPaths))
                {
                    kept.Append(line).Append('\n');
                }
            }

            using var sha = SHA256.Create();
            Append(sha, Encoding.UTF8.GetBytes(kept.ToString()));
            Append(sha, Encoding.UTF8.GetBytes("\n#settings\n" + strippedSettings));
            return Finish(sha);
        }

        // Empty when nothing differs from HEAD; otherwise a hash of the diff, the untracked files and Player Settings.
        private static string HashLocalChanges(List<string> excludes)
        {
            byte[] diff = GitClient.Run(WithPathspec(new List<string> { "diff", "HEAD", "--binary" }, excludes)).Output;
            List<string> untracked = UntrackedFiles(excludes);

            GitClient.Result headSettings = GitClient.Run("show", $"HEAD:{ProjectSettingsVersionLines.AssetPath}");
            string settingsPath = Path.Combine(GitClient.ProjectRoot, ProjectSettingsVersionLines.AssetPath);
            string workingSettings = File.Exists(settingsPath) ? ProjectSettingsVersionLines.Strip(File.ReadAllText(settingsPath)) : string.Empty;
            string committedSettings = headSettings.Succeeded ? ProjectSettingsVersionLines.Strip(headSettings.Text) : string.Empty;
            bool settingsChanged = workingSettings != committedSettings;

            if (diff.Length == 0 && untracked.Count == 0 && !settingsChanged)
            {
                return string.Empty;
            }

            using var sha = SHA256.Create();
            Append(sha, diff);
            foreach (string path in untracked)
            {
                string fullPath = Path.Combine(GitClient.ProjectRoot, path);
                Append(sha, Encoding.UTF8.GetBytes("\n#untracked " + path + "\n"));
                if (File.Exists(fullPath))
                {
                    Append(sha, File.ReadAllBytes(fullPath));
                }
            }
            if (settingsChanged)
            {
                Append(sha, Encoding.UTF8.GetBytes("\n#settings\n" + workingSettings));
            }
            return Finish(sha);
        }

        private static void Append(HashAlgorithm sha, byte[] bytes) => sha.TransformBlock(bytes, 0, bytes.Length, null, 0);

        private static string Finish(HashAlgorithm sha)
        {
            sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            return BitConverter.ToString(sha.Hash).Replace("-", string.Empty).ToLowerInvariant();
        }

        #endregion

        #region Pathspecs

        // The profile and the ignored paths; ProjectSettings.asset too, since it is read separately without the version lines.
        public static List<string> ExcludedPaths(BuildVersioningProfile profile)
        {
            var paths = new List<string> { AssetDatabase.GetAssetPath(profile), ProjectSettingsVersionLines.AssetPath };
            foreach (string path in profile.IgnoredPaths)
            {
                if (!string.IsNullOrWhiteSpace(path))
                {
                    paths.Add(path.Trim().Replace('\\', '/'));
                }
            }
            return paths;
        }

        private static List<string> Excludes(BuildVersioningProfile profile) =>
            ExcludedPaths(profile).ConvertAll(path => ":(exclude)" + path);

        private static string[] WithPathspec(List<string> command, List<string> excludes)
        {
            command.Add("--");
            command.Add(".");
            command.AddRange(excludes);
            return command.ToArray();
        }

        private static List<string> UntrackedFiles(List<string> excludes)
        {
            GitClient.Result result = GitClient.Run(WithPathspec(new List<string> { "ls-files", "--others", "--exclude-standard", "-z" }, excludes));
            var files = new List<string>();
            foreach (string path in result.Text.Split('\0'))
            {
                if (path.Length > 0)
                {
                    files.Add(path);
                }
            }
            return files;
        }

        private static List<string> Lines(GitClient.Result result)
        {
            var lines = new List<string>();
            foreach (string line in result.Text.Replace("\r\n", "\n").Split('\n'))
            {
                if (line.Length > 0)
                {
                    lines.Add(line);
                }
            }
            return lines;
        }

        private static GitClient.Result Require(GitClient.Result result, string action)
        {
            if (!result.Succeeded)
            {
                throw new InvalidOperationException($"git failed to {action}: {result.Error.Trim()}");
            }
            return result;
        }

        #endregion
    }
}
