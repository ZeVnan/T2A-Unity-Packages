using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace T2A.BuildVersioning
{
    // Internal Build Versioning: matches a repository path against ignored paths the way a git pathspec does —
    // an exact file, a folder and everything under it, or a wildcard pattern where * also crosses folders.
    public static class PathMatcher
    {
        public static bool MatchesAny(string path, IReadOnlyList<string> patterns)
        {
            foreach (string pattern in patterns)
            {
                if (Matches(path, pattern))
                {
                    return true;
                }
            }
            return false;
        }

        public static bool Matches(string path, string pattern)
        {
            if (string.IsNullOrEmpty(pattern))
            {
                return false;
            }

            path = path.Replace('\\', '/');
            pattern = pattern.Replace('\\', '/').TrimEnd('/');
            if (pattern.IndexOfAny(new[] { '*', '?' }) < 0)
            {
                return path == pattern || path.StartsWith(pattern + "/");
            }

            string regex = "^" + Regex.Escape(pattern).Replace(@"\*", ".*").Replace(@"\?", ".") + "(/.*)?$";
            return Regex.IsMatch(path, regex);
        }
    }
}
