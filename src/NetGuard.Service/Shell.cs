using System;
using System.Diagnostics;
using System.Text;

namespace NetGuard.Service
{
    internal static class Shell
    {
        /// <summary>
        /// Runs a console program and returns its exit code and combined output.
        /// </summary>
        public static int Run(string executable, string arguments, out string output)
        {
            var startInfo = new ProcessStartInfo(executable, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };

            try
            {
                startInfo.StandardOutputEncoding = Encoding.GetEncoding(866);
                startInfo.StandardErrorEncoding = Encoding.GetEncoding(866);
            }
            catch
            {
                // keep default encoding
            }

            using (Process process = Process.Start(startInfo))
            {
                if (process == null)
                {
                    output = "Process could not be started";
                    return -1;
                }

                string standardOutput = process.StandardOutput.ReadToEnd();
                string standardError = process.StandardError.ReadToEnd();

                if (!process.WaitForExit(30000))
                {
                    try
                    {
                        process.Kill();
                    }
                    catch
                    {
                        // ignore
                    }

                    output = "Process timed out";
                    return -2;
                }

                output = (standardOutput + Environment.NewLine + standardError).Trim();
                return process.ExitCode;
            }
        }
    }
}
