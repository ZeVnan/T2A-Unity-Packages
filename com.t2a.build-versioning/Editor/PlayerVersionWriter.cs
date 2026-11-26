using UnityEditor;

namespace T2A.BuildVersioning
{
    // Internal Build Versioning: the only code that writes the version into Player Settings. Change detection ignores
    // exactly these lines (see ProjectSettingsVersionLines).
    public static class PlayerVersionWriter
    {
        // The version a player build carries, plus store build numbers that only ever grow.
        public static void ApplyBuildVersion(BuildVersioningProfile profile, BuildVersion version)
        {
            PlayerSettings.bundleVersion = version.ToString();
            if (profile.SyncPlatformBuildNumbers)
            {
                int buildNumber = profile.History.Count + 1;
                PlayerSettings.Android.bundleVersionCode = buildNumber;
                PlayerSettings.iOS.buildNumber = buildNumber.ToString();
            }
        }

        // Saved at once, so the committed Player Settings carry the Editor version instead of the last build's.
        public static void ApplyEditorVersion(string editorVersion)
        {
            if (PlayerSettings.bundleVersion == editorVersion)
            {
                return;
            }
            PlayerSettings.bundleVersion = editorVersion;
            AssetDatabase.SaveAssets();
        }
    }
}
