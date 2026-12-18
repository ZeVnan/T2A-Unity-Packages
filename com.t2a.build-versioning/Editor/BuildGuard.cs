using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace T2A.BuildVersioning
{
    // Internal Build Versioning: catches builds not started by this tool (File > Build, Build And Run, other scripts) so
    // none leaves with a hand-typed or stale version. What it does follows the profile's OutsideBuildMode.
    public class BuildGuard : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        private const string LogPrefix = "[T2A.BuildVersioning]";

        // An outside build in flight: what the preprocess step decided. Recorded once the build is over, since assets
        // aren't saved mid-build; reaching postprocessing is what marks it as succeeded.
        // The profile itself isn't held: the build unloads assets, so it is looked up again afterwards.
        private static VersionDecision pendingDecision;
        private static ChangeSnapshot pendingSnapshot;
        private static bool pendingReachedPostprocess;
        private static BuildTarget pendingTarget;
        private static string pendingOutputPath;
        private static DateTime pendingStartedAt;

        // Early, so later preprocessors already see the version.
        public int callbackOrder => -1000;

        public void OnPreprocessBuild(BuildReport report)
        {
            if (VersionedBuildRunner.IsRunning)
            {
                return;
            }
            ClearPending();

            BuildVersioningProfile profile = BuildVersioningProfile.Find(out string profileError);
            if (profile == null)
            {
                Debug.LogWarning($"{LogPrefix} {profileError} This build keeps the version in Player Settings.");
                return;
            }

            switch (profile.OutsideBuildMode)
            {
                case OutsideBuildMode.Off:
                    return;
                case OutsideBuildMode.Block:
                    throw new BuildFailedException("Build through Window > T2A > Build Versioning (outside builds are blocked by the profile).");
            }

            if (!GitClient.IsAvailable(out string gitError))
            {
                throw new BuildFailedException($"{LogPrefix} {gitError}");
            }

            // Release only ever comes from the window, the API or the command line.
            BuildChannel channel = (report.summary.options & BuildOptions.Development) != 0 ? BuildChannel.Alpha : BuildChannel.Beta;
            ChangeSnapshot snapshot = ChangeDetector.Capture(profile);
            VersionDecision decision = VersionCalculator.Calculate(profile, channel, snapshot);
            if (decision.IsBlocked)
            {
                throw new BuildFailedException($"{LogPrefix} {decision.BlockMessage}");
            }

            PlayerVersionWriter.ApplyBuildVersion(profile, decision.Version, report.summary.platform);
            pendingDecision = decision;
            pendingSnapshot = snapshot;
            pendingStartedAt = DateTime.UtcNow;
            Debug.Log($"{LogPrefix} Outside build versioned as {decision.Version} ({decision.Describe()})");

            EditorApplication.delayCall += FinishOutsideBuild;
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            if (pendingDecision == null)
            {
                return;
            }
            pendingReachedPostprocess = true;
            pendingTarget = report.summary.platform;
            pendingOutputPath = report.summary.outputPath;
        }

        // Runs once the build is over: records a finished build, and puts the Editor version back either way.
        private static void FinishOutsideBuild()
        {
            BuildVersioningProfile profile = BuildVersioningProfile.Find(out _);
            if (pendingDecision == null || profile == null)
            {
                ClearPending();
                return;
            }

            if (pendingReachedPostprocess)
            {
                VersionedBuildRunner.Record(profile, pendingDecision, pendingSnapshot, pendingTarget, pendingOutputPath,
                    (float)(DateTime.UtcNow - pendingStartedAt).TotalSeconds);
                Debug.Log($"{LogPrefix} Version: {pendingDecision.Version}");
            }
            else
            {
                EditorVersionSync.Apply(profile);
            }
            ClearPending();
        }

        private static void ClearPending()
        {
            pendingDecision = null;
            pendingSnapshot = null;
            pendingReachedPostprocess = false;
            pendingOutputPath = null;
        }
    }
}
