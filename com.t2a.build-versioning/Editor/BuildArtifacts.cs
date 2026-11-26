using System;
using System.IO;
using UnityEngine;

namespace T2A.BuildVersioning
{
    // Internal Build Versioning: the files written next to a build — a manifest mapping the version back to its code,
    // and for a build with uncommitted changes the patch and untracked files needed to rebuild it.
    public static class BuildArtifacts
    {
        public const string ManifestFileName = "build-manifest.json";
        public const string PatchFileName = "local-changes.patch";
        public const string UntrackedFolderName = "local-changes-untracked";

        [Serializable]
        private class Manifest
        {
            public string version;
            public string channel;
            public string commit;
            public string contentFingerprint;
            public string localChangeHash;
            public string builtAtUtc;
            public string target;
            public string unityVersion;
        }

        public static void Write(BuildVersioningProfile profile, BuildRecord record, ChangeSnapshot snapshot, string folder)
        {
            if (string.IsNullOrEmpty(folder))
            {
                return;
            }
            Directory.CreateDirectory(folder);

            var manifest = new Manifest
            {
                version = record.version,
                channel = record.channel.ToString(),
                commit = record.commit,
                contentFingerprint = record.contentFingerprint,
                localChangeHash = record.localChangeHash,
                builtAtUtc = record.builtAtUtc,
                target = record.target,
                unityVersion = Application.unityVersion,
            };
            File.WriteAllText(Path.Combine(folder, ManifestFileName), JsonUtility.ToJson(manifest, prettyPrint: true));

            if (!snapshot.HasLocalChanges)
            {
                return;
            }

            File.WriteAllBytes(Path.Combine(folder, PatchFileName), ChangeDetector.LocalChangesPatch(profile));
            foreach (string path in ChangeDetector.UntrackedFiles(profile))
            {
                string source = Path.Combine(GitClient.ProjectRoot, path);
                if (!File.Exists(source))
                {
                    continue;
                }
                string destination = Path.Combine(folder, UntrackedFolderName, path);
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                File.Copy(source, destination, overwrite: true);
            }
        }
    }
}
