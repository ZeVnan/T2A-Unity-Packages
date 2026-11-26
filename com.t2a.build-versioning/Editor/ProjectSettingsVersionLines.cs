using System.Text;
using System.Text.RegularExpressions;

namespace T2A.BuildVersioning
{
    // Internal Build Versioning: the Player Settings lines this tool writes itself (the version string and the platform
    // build numbers). Change detection reads ProjectSettings.asset without them, so the tool's own writes never count
    // as a change while every other setting still does.
    public static class ProjectSettingsVersionLines
    {
        public const string AssetPath = "ProjectSettings/ProjectSettings.asset";

        private static readonly Regex FlatVersionLine = new(@"^\s*(bundleVersion|AndroidBundleVersionCode):", RegexOptions.Compiled);
        private static readonly Regex BuildNumberBlock = new(@"^(\s*)buildNumber:\s*$", RegexOptions.Compiled);
        private static readonly Regex IosBuildNumberEntry = new(@"^\s*iPhone:", RegexOptions.Compiled);

        public static string Strip(string text)
        {
            string[] lines = (text ?? string.Empty).Replace("\r\n", "\n").Split('\n');
            var builder = new StringBuilder();
            int blockIndent = -1;

            foreach (string line in lines)
            {
                int indent = line.Length - line.TrimStart().Length;
                if (blockIndent >= 0 && (indent <= blockIndent || line.Trim().Length == 0))
                {
                    blockIndent = -1;
                }

                if (FlatVersionLine.IsMatch(line))
                {
                    continue;
                }
                if (blockIndent >= 0 && IosBuildNumberEntry.IsMatch(line))
                {
                    continue;
                }

                Match block = BuildNumberBlock.Match(line);
                if (block.Success)
                {
                    blockIndent = block.Groups[1].Value.Length;
                }
                builder.Append(line).Append('\n');
            }
            return builder.ToString();
        }
    }
}
