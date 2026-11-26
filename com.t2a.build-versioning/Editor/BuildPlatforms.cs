using UnityEditor;

namespace T2A.BuildVersioning
{
    // Internal Build Versioning: which of the profile's platforms can be built here, and which one this machine has
    // picked. The pick is kept in UserSettings (per machine, not committed), so choosing a platform never changes the repo.
    public static class BuildPlatforms
    {
        private const string SelectionKey = "T2A.BuildVersioning.SelectedTarget";

        // False when the platform's Build Support module isn't installed in this Editor.
        public static bool IsAvailable(BuildTarget target) =>
            BuildPipeline.IsBuildTargetSupported(BuildPipeline.GetBuildTargetGroup(target), target);

        // The picked entry; falls back to the entry for the active target, then to the first entry.
        public static BuildPlatformEntry Selected(BuildVersioningProfile profile)
        {
            if (profile.Platforms.Count == 0)
            {
                return null;
            }

            string saved = EditorUserSettings.GetConfigValue(SelectionKey);
            BuildPlatformEntry active = null;
            foreach (BuildPlatformEntry entry in profile.Platforms)
            {
                if (entry.target.ToString() == saved)
                {
                    return entry;
                }
                if (active == null && entry.target == EditorUserBuildSettings.activeBuildTarget)
                {
                    active = entry;
                }
            }
            return active ?? profile.Platforms[0];
        }

        public static void Select(BuildPlatformEntry entry) =>
            EditorUserSettings.SetConfigValue(SelectionKey, entry?.target.ToString());
    }
}
