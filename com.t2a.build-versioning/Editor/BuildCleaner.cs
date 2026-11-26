using System;
using System.Collections.Generic;
using System.IO;

namespace T2A.BuildVersioning
{
    // Internal Build Versioning: disk usage of the output folder, and Clean old builds — deletes the folders of all but the
    // newest builds of each channel. Only folders resolved from history records are ever touched; the records stay.
    public static class BuildCleaner
    {
        public sealed class Candidate
        {
            public BuildRecord Record;
            public string Folder;
            public long SizeBytes;
        }

        // Size of a file or a whole folder; 0 when it doesn't exist.
        public static long SizeOf(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return 0;
            }
            if (File.Exists(path))
            {
                return new FileInfo(path).Length;
            }
            if (!Directory.Exists(path))
            {
                return 0;
            }

            long total = 0;
            foreach (string file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
            {
                try
                {
                    total += new FileInfo(file).Length;
                }
                catch (IOException)
                {
                    // A file removed while counting doesn't count.
                }
            }
            return total;
        }

        // Existing build folders beyond the newest KeepBuildsPerChannel of their channel, oldest first.
        public static List<Candidate> PlanCleanup(BuildVersioningProfile profile)
        {
            var kept = new Dictionary<BuildChannel, int>();
            var seenFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var candidates = new List<Candidate>();

            for (int i = profile.History.Count - 1; i >= 0; i--)
            {
                BuildRecord record = profile.History[i];
                string folder = VersionedBuildRunner.ResolveFolder(profile, record);
                if (folder == null || !seenFolders.Add(folder) || !Directory.Exists(folder))
                {
                    continue;
                }

                kept.TryGetValue(record.channel, out int count);
                if (count < profile.KeepBuildsPerChannel)
                {
                    kept[record.channel] = count + 1;
                    continue;
                }
                candidates.Add(new Candidate { Record = record, Folder = folder, SizeBytes = SizeOf(folder) });
            }

            candidates.Reverse();
            return candidates;
        }

        public static void Delete(IEnumerable<Candidate> candidates)
        {
            foreach (Candidate candidate in candidates)
            {
                if (Directory.Exists(candidate.Folder))
                {
                    Directory.Delete(candidate.Folder, recursive: true);
                }
            }
        }

        public static string FormatSize(long bytes)
        {
            if (bytes >= 1L << 30)
            {
                return $"{bytes / (double)(1L << 30):0.0} GB";
            }
            if (bytes >= 1L << 20)
            {
                return $"{bytes / (double)(1L << 20):0.0} MB";
            }
            return bytes >= 1L << 10 ? $"{bytes / 1024.0:0} KB" : $"{bytes} B";
        }
    }
}
