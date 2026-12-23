using System;
using System.Globalization;
using System.Text;

namespace NetGuard
{
    /// <summary>
    /// Wire protocol shared by the service, the CLI and the teacher console.
    /// All messages are single UTF-8 lines.
    /// </summary>
    public static class Protocol
    {
        public const string Version = "1.0.0";

        public const string PipeName = "NetGuard";
        public const int DiscoveryPort = 47001;
        public const int ControlPort = 47002;

        public const string DiscoveryRequest = "NETGUARD?";
        public const string DiscoveryReplyPrefix = "NETGUARD!";

        public const string ChallengePrefix = "CHALLENGE ";
        public const string AuthPrefix = "AUTH ";

        public const string OkPrefix = "OK";
        public const string ErrPrefix = "ERR";

        public const string CmdPing = "PING";
        public const string CmdStatus = "STATUS";
        public const string CmdBlock = "BLOCK";
        public const string CmdUnblock = "UNBLOCK";

        public static string Iso(DateTime? value)
        {
            return value.HasValue
                ? value.Value.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)
                : string.Empty;
        }

        public static DateTime? ParseIso(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            DateTime parsed;
            if (DateTime.TryParseExact(value, "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out parsed))
            {
                return parsed;
            }

            if (DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
            {
                return parsed;
            }

            return null;
        }

        public static string FirstToken(string line)
        {
            if (string.IsNullOrEmpty(line))
            {
                return string.Empty;
            }

            int index = line.IndexOf(' ');
            return index < 0 ? line : line.Substring(0, index);
        }

        public static string SecondToken(string line)
        {
            if (string.IsNullOrEmpty(line))
            {
                return string.Empty;
            }

            int first = line.IndexOf(' ');
            if (first < 0)
            {
                return string.Empty;
            }

            int start = first;
            while (start < line.Length && line[start] == ' ')
            {
                start++;
            }

            int end = line.IndexOf(' ', start);
            return end < 0 ? line.Substring(start) : line.Substring(start, end - start);
        }

        public static string OneLine(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            return text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        }
    }

    /// <summary>
    /// State of one agent, as reported by STATUS / discovery.
    /// </summary>
    public sealed class AgentStatus
    {
        public bool Blocked { get; set; }
        public DateTime? Since { get; set; }
        public DateTime? Until { get; set; }
        public string Host { get; set; }
        public string Version { get; set; }
        public bool FirewallOn { get; set; }
        public int Rules { get; set; }
        public bool DryRun { get; set; }

        public AgentStatus()
        {
            Host = string.Empty;
            Version = Protocol.Version;
        }

        public string ToWire()
        {
            string host = (Host ?? string.Empty).Replace(' ', '_').Replace(';', '_');
            var builder = new StringBuilder(160);
            builder.Append(Protocol.OkPrefix);
            builder.Append(" blocked=").Append(Blocked ? "1" : "0");
            builder.Append(" since=").Append(Protocol.Iso(Since));
            builder.Append(" until=").Append(Protocol.Iso(Until));
            builder.Append(" host=").Append(host);
            builder.Append(" version=").Append(Version ?? string.Empty);
            builder.Append(" fw=").Append(FirewallOn ? "1" : "0");
            builder.Append(" rules=").Append(Rules.ToString(CultureInfo.InvariantCulture));
            builder.Append(" dry=").Append(DryRun ? "1" : "0");
            return builder.ToString();
        }

        public static AgentStatus Parse(string line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                return null;
            }

            string text = line.Trim();
            if (!text.StartsWith(Protocol.OkPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var status = new AgentStatus();
            string[] parts = text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                int equals = parts[i].IndexOf('=');
                if (equals <= 0)
                {
                    continue;
                }

                string key = parts[i].Substring(0, equals).ToLowerInvariant();
                string value = parts[i].Substring(equals + 1);
                switch (key)
                {
                    case "blocked":
                        status.Blocked = value == "1";
                        break;
                    case "since":
                        status.Since = Protocol.ParseIso(value);
                        break;
                    case "until":
                        status.Until = Protocol.ParseIso(value);
                        break;
                    case "host":
                        status.Host = value;
                        break;
                    case "version":
                        status.Version = value;
                        break;
                    case "fw":
                        status.FirewallOn = value == "1";
                        break;
                    case "rules":
                        int rules;
                        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out rules);
                        status.Rules = rules;
                        break;
                    case "dry":
                        status.DryRun = value == "1";
                        break;
                }
            }

            return status;
        }
    }
}
