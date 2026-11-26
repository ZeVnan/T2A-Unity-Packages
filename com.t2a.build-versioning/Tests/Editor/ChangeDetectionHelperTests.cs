using NUnit.Framework;

namespace T2A.BuildVersioning
{
    public class ChangeDetectionHelperTests
    {
        private const string Settings =
            "PlayerSettings:\n" +
            "  productName: Game\n" +
            "  bundleVersion: 0.3.1-alpha.2\n" +
            "  buildNumber:\n" +
            "    Standalone: 0\n" +
            "    iPhone: 7\n" +
            "  AndroidBundleVersionCode: 7\n" +
            "  applicationIdentifier:\n" +
            "    iPhone: com.t2a.game\n";

        #region Player Settings version lines

        [Test]
        public void Strip_RemovesOnlyTheToolsOwnLines()
        {
            string stripped = ProjectSettingsVersionLines.Strip(Settings);

            StringAssert.DoesNotContain("bundleVersion", stripped);
            StringAssert.DoesNotContain("AndroidBundleVersionCode", stripped);
            StringAssert.DoesNotContain("iPhone: 7", stripped);
            StringAssert.Contains("Standalone: 0", stripped);
            StringAssert.Contains("iPhone: com.t2a.game", stripped);
            StringAssert.Contains("productName: Game", stripped);
        }

        [Test]
        public void Strip_VersionOnlyChange_IsEqual_OtherChange_IsNot()
        {
            string versionChanged = Settings.Replace("0.3.1-alpha.2", "0.3.2-editor").Replace("iPhone: 7", "iPhone: 8").Replace("Code: 7", "Code: 8");
            string settingChanged = Settings.Replace("productName: Game", "productName: Other");

            Assert.AreEqual(ProjectSettingsVersionLines.Strip(Settings), ProjectSettingsVersionLines.Strip(versionChanged));
            Assert.AreNotEqual(ProjectSettingsVersionLines.Strip(Settings), ProjectSettingsVersionLines.Strip(settingChanged));
        }

        [Test]
        public void Strip_IgnoresLineEndings()
        {
            Assert.AreEqual(ProjectSettingsVersionLines.Strip(Settings), ProjectSettingsVersionLines.Strip(Settings.Replace("\n", "\r\n")));
        }

        #endregion

        #region Ignored paths

        [TestCase("Assets/Settings/BuildVersioningProfile.asset", "Assets/Settings/BuildVersioningProfile.asset", true)]
        [TestCase("Assets/Generated/a/b.cs", "Assets/Generated", true)]
        [TestCase("Assets/Generated/a/b.cs", "Assets/Generated/", true)]
        [TestCase("Assets/GeneratedOther/b.cs", "Assets/Generated", false)]
        [TestCase("Assets/Art/Mat_Rock.mat", "Assets/Art/*.mat", true)]
        [TestCase("Assets/Art/Sub/Mat_Rock.mat", "Assets/*.mat", true)]
        [TestCase("Assets/Art/Mat_Rock.png", "Assets/Art/*.mat", false)]
        public void PathMatcher_FollowsPathspecRules(string path, string pattern, bool expected)
        {
            Assert.AreEqual(expected, PathMatcher.Matches(path, pattern));
        }

        #endregion

        #region Version parsing

        [TestCase("0.2.14-alpha.1", "0.2.14-alpha.1")]
        [TestCase("1.0.0", "1.0.0")]
        [TestCase("0.3.2-beta.4", "0.3.2-beta.4")]
        public void TryParse_RoundTrips(string text, string expected)
        {
            Assert.IsTrue(BuildVersion.TryParse(text, out BuildVersion version));
            Assert.AreEqual(expected, version.ToString());
        }

        [TestCase("0.2")]
        [TestCase("0.2.14-gamma.1")]
        [TestCase("0.2.14-alpha.0")]
        [TestCase("v0.2.14")]
        public void TryParse_RejectsOtherFormats(string text)
        {
            Assert.IsFalse(BuildVersion.TryParse(text, out _));
        }

        #endregion
    }
}
