using UnityEditor;

namespace T2A.BuildVersioning
{
    // Internal Build Versioning: keeps Player Settings' version at the profile's X.Y.Z-editor between builds — after a
    // build, after X or the phase changes, and on Editor load (another machine's history may have been pulled).
    [InitializeOnLoad]
    public static class EditorVersionSync
    {
        static EditorVersionSync()
        {
            EditorApplication.delayCall += SyncOnLoad;
        }

        public static void Apply(BuildVersioningProfile profile)
        {
            if (profile != null && profile.SyncEditorVersion && !VersionedBuildRunner.IsRunning)
            {
                PlayerVersionWriter.ApplyEditorVersion(profile.EditorVersion);
            }
        }

        private static void SyncOnLoad()
        {
            if (BuildPipeline.isBuildingPlayer)
            {
                return;
            }
            Apply(BuildVersioningProfile.Find(out _));
        }
    }
}
