using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEngine;

namespace T2A.BuildVersioning
{
    // Internal Build Versioning: runs git in the project root and returns its raw output.
    public static class GitClient
    {
        private const int TimeoutMs = 30000;

        public readonly struct Result
        {
            public readonly int ExitCode;
            public readonly byte[] Output;
            public readonly string Error;

            public Result(int exitCode, byte[] output, string error)
            {
                ExitCode = exitCode;
                Output = output;
                Error = error;
            }

            public bool Succeeded => ExitCode == 0;
            public string Text => Encoding.UTF8.GetString(Output ?? Array.Empty<byte>());
        }

        // The folder that holds Assets, where every git command runs.
        public static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

        // False with a reason when git is missing or the project isn't in a repository.
        public static bool IsAvailable(out string error)
        {
            Result result;
            try
            {
                result = Run("rev-parse", "--is-inside-work-tree");
            }
            catch (Exception exception)
            {
                error = $"git could not be started ({exception.Message}). Install git and make sure it is on PATH.";
                return false;
            }

            if (!result.Succeeded || result.Text.Trim() != "true")
            {
                error = "The project isn't inside a git repository.";
                return false;
            }
            error = null;
            return true;
        }

        public static Result Run(params string[] arguments)
        {
            var startInfo = new ProcessStartInfo("git", BuildArguments(arguments))
            {
                WorkingDirectory = ProjectRoot,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            using var process = Process.Start(startInfo);
            if (process == null)
            {
                throw new InvalidOperationException("git process did not start.");
            }

            var output = new MemoryStream();
            var outputCopy = process.StandardOutput.BaseStream.CopyToAsync(output);
            var errorRead = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(TimeoutMs))
            {
                process.Kill();
                throw new TimeoutException($"git {string.Join(" ", arguments)} timed out.");
            }
            outputCopy.Wait();

            return new Result(process.ExitCode, output.ToArray(), errorRead.Result);
        }

        // Each argument quoted, so pathspecs with spaces or ':(exclude)' magic reach git intact.
        private static string BuildArguments(IEnumerable<string> arguments)
        {
            var builder = new StringBuilder("-c core.quotepath=false");
            foreach (string argument in arguments)
            {
                builder.Append(' ');
                AppendQuoted(builder, argument);
            }
            return builder.ToString();
        }

        // Command-line quoting: backslashes only escape when they precede a quote.
        private static void AppendQuoted(StringBuilder builder, string argument)
        {
            builder.Append('"');
            int backslashes = 0;
            foreach (char character in argument)
            {
                if (character == '\\')
                {
                    backslashes++;
                    continue;
                }
                if (character == '"')
                {
                    builder.Append('\\', backslashes * 2 + 1).Append('"');
                }
                else
                {
                    builder.Append('\\', backslashes).Append(character);
                }
                backslashes = 0;
            }
            builder.Append('\\', backslashes * 2).Append('"');
        }
    }
}
