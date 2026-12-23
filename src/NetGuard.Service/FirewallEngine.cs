using System;
using System.Collections.Generic;
using System.IO;

namespace NetGuard.Service
{
    public sealed class ApplyResult
    {
        public bool Ok { get; private set; }
        public string Message { get; private set; }

        public static ApplyResult Success()
        {
            return new ApplyResult { Ok = true, Message = string.Empty };
        }

        public static ApplyResult Failure(string message)
        {
            return new ApplyResult { Ok = false, Message = message ?? string.Empty };
        }
    }

    /// <summary>
    /// Creates/removes outbound block rules for public address ranges while
    /// leaving loopback, link-local and private (LAN) ranges untouched.
    ///
    /// Using explicit "block" rules instead of changing the default outbound
    /// action has two advantages:
    ///  - block rules win over the built-in "Core Networking" allow rules,
    ///    so DNS/Teredo/IPHTTPS cannot be used as an IPv6 tunnel to the internet;
    ///  - nothing global is modified, so reverting is just deleting two rules.
    /// </summary>
    public sealed class FirewallEngine
    {
        public const string RuleV4 = "NetGuard-Block-Internet-v4";
        public const string RuleV6 = "NetGuard-Block-Internet-v6";

        private const string LegacyV4 = "BlockInternet";
        private const string LegacyV6 = "BlockInternetV6";
        private const string Description = "NetGuard: block internet access, keep LAN";

        // All globally routable IPv4 unicast space. 127/8, 169.254/16,
        // 172.16/12, 192.168/16 and 10/8 stay reachable.
        private const string V4Ranges =
            "1.0.0.0-9.255.255.255," +
            "11.0.0.0-126.255.255.255," +
            "128.0.0.0-169.253.255.255," +
            "169.255.0.0-172.15.255.255," +
            "172.32.0.0-192.167.255.255," +
            "192.169.0.0-223.255.255.255";

        // Global unicast IPv6, NAT64 and Teredo/6to4 (2000::/3) are blocked.
        private const string V6Ranges = "2000::/3,64:ff9b::/96,64:ff9b:1::/48";

        private readonly ServiceConfig _config;
        private readonly Logger _log;
        private readonly bool _dryRun;
        private readonly string _netsh;
        private readonly HashSet<string> _simulatedRules = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public FirewallEngine(ServiceConfig config, Logger log, bool dryRun)
        {
            _config = config;
            _log = log;
            _dryRun = dryRun;

            // Overridable for diagnostics and automated tests only.
            string overridePath = Environment.GetEnvironmentVariable("NETGUARD_NETSH_PATH");
            _netsh = string.IsNullOrWhiteSpace(overridePath)
                ? Path.Combine(Environment.SystemDirectory, "netsh.exe")
                : overridePath;
        }

        public ApplyResult ApplyBlock()
        {
            RemoveRules();

            ApplyResult ipv4 = AddRule(RuleV4, BuildV4Ranges());
            if (!ipv4.Ok)
            {
                return ipv4;
            }

            ApplyResult ipv6 = AddRule(RuleV6, BuildV6Ranges());
            if (!ipv6.Ok)
            {
                return ipv6;
            }

            bool present;
            if (_dryRun)
            {
                present = _simulatedRules.Contains(RuleV4) && _simulatedRules.Contains(RuleV6);
            }
            else if (!TryRulesPresent(out present))
            {
                return ApplyResult.Failure("Firewall rules cannot be verified (is the Windows Firewall service running?)");
            }

            return present
                ? ApplyResult.Success()
                : ApplyResult.Failure("Windows Firewall did not create the expected rules");
        }

        public void RemoveRules()
        {
            DeleteRule(RuleV4);
            DeleteRule(RuleV6);
            DeleteRule(LegacyV4);
            DeleteRule(LegacyV6);
        }

        public bool TryRulesPresent(out bool present)
        {
            present = false;

            if (_dryRun)
            {
                present = _simulatedRules.Contains(RuleV4) && _simulatedRules.Contains(RuleV6);
                return true;
            }

            try
            {
                HashSet<string> names = FirewallCom.GetRuleNames();
                present = names.Contains(RuleV4) && names.Contains(RuleV6);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public bool[] GetFirewallEnabled()
        {
            if (_dryRun)
            {
                return new[] { true, true, true };
            }

            return FirewallCom.GetEnabled();
        }

        public void EnableAll()
        {
            RunNetsh("advfirewall set allprofiles state on");
        }

        public void RestoreFirewall(bool domain, bool privateProfile, bool publicProfile)
        {
            SetProfile("domainprofile", domain);
            SetProfile("privateprofile", privateProfile);
            SetProfile("publicprofile", publicProfile);
        }

        private void SetProfile(string profile, bool enabled)
        {
            RunNetsh("advfirewall set " + profile + " state " + (enabled ? "on" : "off"));
        }

        private string BuildV4Ranges()
        {
            var ranges = new List<string>(V4Ranges.Split(','));
            if (_config.ExtraBlockedRanges != null)
            {
                foreach (string extra in _config.ExtraBlockedRanges)
                {
                    if (!string.IsNullOrWhiteSpace(extra))
                    {
                        ranges.Add(extra.Trim());
                    }
                }
            }

            return string.Join(",", ranges.ToArray());
        }

        private string BuildV6Ranges()
        {
            return V6Ranges;
        }

        private ApplyResult AddRule(string name, string ranges)
        {
            string arguments = string.Format(
                "advfirewall firewall add rule name=\"{0}\" dir=out action=block profile=any enable=yes description=\"{1}\" remoteip={2}",
                name, Description, ranges);

            if (_dryRun)
            {
                _simulatedRules.Add(name);
                _log.Info("[dry-run] netsh " + arguments);
                return ApplyResult.Success();
            }

            string output;
            int exitCode = Shell.Run(_netsh, arguments, out output);
            if (exitCode != 0)
            {
                _log.Error("netsh add rule failed (" + exitCode + "): " + output);
                return ApplyResult.Failure(output);
            }

            return ApplyResult.Success();
        }

        private void DeleteRule(string name)
        {
            string arguments = "advfirewall firewall delete rule name=\"" + name + "\"";

            if (_dryRun)
            {
                _simulatedRules.Remove(name);
                return;
            }

            string output;
            int exitCode = Shell.Run(_netsh, arguments, out output);
            if (exitCode != 0)
            {
                // "no rules match" is not an error for us
                _log.Info("netsh delete rule \"" + name + "\" returned " + exitCode + ": " + Protocol.OneLine(output));
            }
        }

        private void RunNetsh(string arguments)
        {
            if (_dryRun)
            {
                _log.Info("[dry-run] netsh " + arguments);
                return;
            }

            string output;
            int exitCode = Shell.Run(_netsh, arguments, out output);
            if (exitCode != 0)
            {
                _log.Warn("netsh " + arguments + " failed (" + exitCode + "): " + Protocol.OneLine(output));
            }
        }
    }
}
