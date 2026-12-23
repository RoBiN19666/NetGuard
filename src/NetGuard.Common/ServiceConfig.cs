using System;
using System.IO;
using System.Text;

namespace NetGuard
{
    /// <summary>
    /// Agent configuration stored in %ProgramData%\NetGuard\config.json.
    /// The file contains the pre-shared token and therefore must only be
    /// readable by SYSTEM and local administrators.
    /// </summary>
    public sealed class ServiceConfig
    {
        public string Token { get; set; }
        public int ControlPort { get; set; }
        public int DiscoveryPort { get; set; }
        public bool EnableTcp { get; set; }
        public string[] ExtraBlockedRanges { get; set; }

        public ServiceConfig()
        {
            ControlPort = Protocol.ControlPort;
            DiscoveryPort = Protocol.DiscoveryPort;
            EnableTcp = true;
            ExtraBlockedRanges = new string[0];
        }

        public static ServiceConfig Load(string path)
        {
            var config = Json.Deserialize<ServiceConfig>(File.ReadAllText(path, Encoding.UTF8)) ?? new ServiceConfig();
            config.Normalize();
            return config;
        }

        public void Save(string path)
        {
            Normalize();
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(path, Json.Serialize(this), Encoding.UTF8);
        }

        public void Normalize()
        {
            if (ControlPort <= 0 || ControlPort > 65535)
            {
                ControlPort = Protocol.ControlPort;
            }

            if (DiscoveryPort <= 0 || DiscoveryPort > 65535)
            {
                DiscoveryPort = Protocol.DiscoveryPort;
            }

            if (ExtraBlockedRanges == null)
            {
                ExtraBlockedRanges = new string[0];
            }
        }
    }
}
