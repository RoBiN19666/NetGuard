using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace NetGuard.Cli
{
    /// <summary>
    /// Command line front-end for the Veyon buttons.
    ///
    ///   NetGuardCli.exe off [minutes]  - block internet access
    ///   NetGuardCli.exe on &lt;token&gt;    - unblock internet access
    ///   NetGuardCli.exe status         - print current status to the log
    ///
    /// The executable is a WinExe on purpose: Veyon starts it in the student
    /// session and no console window must flash on the screen.
    /// </summary>
    internal static class Program
    {
        private const int ExitOk = 0;
        private const int ExitUnavailable = 2;
        private const int ExitBadToken = 3;
        private const int ExitError = 4;
        private const int ExitUsage = 64;

        private static int Main(string[] args)
        {
            string logPath = GetLogPath();
            try
            {
                // Veyon passes an empty argument when the configured program
                // path is quoted, so ignore empty leading arguments.
                List<string> cleanArgs = (args ?? new string[0])
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .Select(value => value.Trim())
                    .ToList();

                if (cleanArgs.Count == 0)
                {
                    Log(logPath, "ERROR", "No arguments supplied");
                    return ExitUsage;
                }

                string verb = cleanArgs[0].ToLowerInvariant();
                string command;
                string token = null;

                switch (verb)
                {
                    case "off":
                    case "block":
                        int minutes = 0;
                        if (cleanArgs.Count > 1)
                        {
                            int.TryParse(cleanArgs[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out minutes);
                        }

                        command = minutes > 0
                            ? Protocol.CmdBlock + " " + minutes.ToString(CultureInfo.InvariantCulture)
                            : Protocol.CmdBlock;
                        break;

                    case "on":
                    case "unblock":
                        if (cleanArgs.Count < 2)
                        {
                            Log(logPath, "ERROR", "Unblock command requires a token");
                            return ExitUsage;
                        }

                        token = cleanArgs[1];
                        command = Protocol.CmdUnblock;
                        break;

                    case "status":
                        command = Protocol.CmdStatus;
                        break;

                    case "ping":
                        command = Protocol.CmdPing;
                        break;

                    default:
                        Log(logPath, "ERROR", "Unknown command: " + cleanArgs[0]);
                        return ExitUsage;
                }

                Log(logPath, "INFO", "Sending " + command);

                string response = PipeClient.Send(command, token, 5000);
                Log(logPath, "INFO", "Response: " + (response ?? "<none>"));

                if (response == null)
                {
                    return ExitUnavailable;
                }

                if (response.StartsWith(Protocol.OkPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    return ExitOk;
                }

                if (response.IndexOf("bad-token", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return ExitBadToken;
                }

                return ExitError;
            }
            catch (TimeoutException exception)
            {
                Log(logPath, "ERROR", "NetGuard service did not answer: " + exception.Message);
                return ExitUnavailable;
            }
            catch (Exception exception)
            {
                Log(logPath, "ERROR", exception.ToString());
                return ExitUnavailable;
            }
        }

        private static string GetLogPath()
        {
            try
            {
                string directory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "NetGuard");
                Directory.CreateDirectory(directory);
                return Path.Combine(directory, "cli.log");
            }
            catch
            {
                return null;
            }
        }

        private static void Log(string path, string level, string message)
        {
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            try
            {
                var info = new FileInfo(path);
                if (info.Exists && info.Length > 256 * 1024)
                {
                    File.Delete(path);
                }

                string line = string.Format(CultureInfo.InvariantCulture, "{0:yyyy-MM-dd HH:mm:ss} [{1}] {2}",
                    DateTime.Now, level, message);
                File.AppendAllText(path, line + Environment.NewLine, Encoding.UTF8);
            }
            catch
            {
                // logging must never break the command
            }
        }
    }
}
