using System;
using System.Collections;
using System.Collections.Generic;

namespace NetGuard.Service
{
    /// <summary>
    /// Read-only access to the Windows Firewall COM API.
    /// Rules are created/removed via netsh (see FirewallEngine); this class is
    /// only used to verify state without parsing localized console output.
    /// </summary>
    internal static class FirewallCom
    {
        private static readonly Type PolicyType = Type.GetTypeFromProgID("HNetCfg.FwPolicy2");

        public static bool IsAvailable
        {
            get { return PolicyType != null; }
        }

        public static bool[] GetEnabled()
        {
            if (PolicyType == null)
            {
                throw new InvalidOperationException("Windows Firewall COM API is not available");
            }

            dynamic policy = Activator.CreateInstance(PolicyType);
            return new[]
            {
                (bool)policy.FirewallEnabled[1], // domain
                (bool)policy.FirewallEnabled[2], // private
                (bool)policy.FirewallEnabled[4]  // public
            };
        }

        public static HashSet<string> GetRuleNames()
        {
            if (PolicyType == null)
            {
                throw new InvalidOperationException("Windows Firewall COM API is not available");
            }

            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            dynamic policy = Activator.CreateInstance(PolicyType);
            foreach (dynamic rule in (IEnumerable)policy.Rules)
            {
                try
                {
                    string name = (string)rule.Name;
                    if (!string.IsNullOrEmpty(name))
                    {
                        names.Add(name);
                    }
                }
                catch
                {
                    // ignore individual rule access errors
                }
            }

            return names;
        }
    }
}
