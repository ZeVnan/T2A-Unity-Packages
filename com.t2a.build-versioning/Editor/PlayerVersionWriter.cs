using UnityEditor;

namespace T2A.BuildVersioning
{
    // Internal Build Versioning: the only code that writes the version into Player Settings. Change detection ignores
    // exactly these lines (see ProjectSettingsVersionLines).
    public static class PlayerVersionWriter
    {
        // The version a player build carries, plus the store build number of the platform being built only.
        public static void ApplyBuildVersion(BuildVersioningProfile profile, BuildVersion version, BuildTarget target)
        {
            PlayerSettings.bundleVersion = version.ToString();
            if (!profile.SyncPlatformBuildNumbers)
            {
                return;
            }

            switch (target)
            {
                case BuildTarget.Android:
                    PlayerSettings.Android.bundleVersionCode = profile.GetNextStoreBuildNumber(target);
                    break;
                case BuildTarget.iOS:
                    PlayerSettings.iOS.buildNumber = profile.GetNextStoreBuildNumber(target).ToString();
                    break;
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
