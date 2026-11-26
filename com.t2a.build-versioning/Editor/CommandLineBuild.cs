using System;
using UnityEditor;
using UnityEngine;

namespace T2A.BuildVersioning
{
    // Batch-mode entry point for CI:
    // Unity -batchmode -quit -projectPath <path> -executeMethod T2A.BuildVersioning.CommandLineBuild.Run
    //       -channel <alpha|beta|release> [-buildTarget <target>] [-output <path>]
    public static class CommandLineBuild
    {
        public static void Run()
        {
            string[] args = Environment.GetCommandLineArgs();
            string channelText = Argument(args, "-channel");
            if (!Enum.TryParse(channelText, ignoreCase: true, out BuildChannel channel))
            {
                Debug.LogError($"[T2A.BuildVersioning] -channel must be alpha, beta or release (got '{channelText}').");
                EditorApplication.Exit(2);
                return;
            }

            // -buildTarget is applied by Unity at startup, so the active target is the requested one.
            VersionedBuildRunner.Result result = VersionedBuildRunner.Build(channel, EditorUserBuildSettings.activeBuildTarget, Argument(args, "-output"));
            EditorApplication.Exit(result.Succeeded ? 0 : 1);
        }

        private static string Argument(string[] args, string name)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                {
                    return args[i + 1];
                }
            }
            return null;
        }
    }
}
