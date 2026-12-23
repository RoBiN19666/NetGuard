using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace NetGuard.ConsoleApp
{
    public sealed class ConsoleSettings
    {
        public string Token { get; set; }
        public int ControlPort { get; set; }
        public int DiscoveryPort { get; set; }
        public int ScanIntervalSeconds { get; set; }
        public List<string> KnownHosts { get; set; }
        public bool MinimizeToTray { get; set; }

        public ConsoleSettings()
        {
            ControlPort = Protocol.ControlPort;
            DiscoveryPort = Protocol.DiscoveryPort;
            ScanIntervalSeconds = 5;
            KnownHosts = new List<string>();
            MinimizeToTray = true;
            Token = string.Empty;
        }

        public static string ConfigDirectory
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "NetGuard");
            }
        }

        public static string ConfigPath
        {
            get { return Path.Combine(ConfigDirectory, "console.json"); }
        }

        public static ConsoleSettings Load()
        {
            ConsoleSettings settings = null;

            try
            {
                if (File.Exists(ConfigPath))
                {
                    settings = Json.Deserialize<ConsoleSettings>(File.ReadAllText(ConfigPath, Encoding.UTF8));
                }
            }
            catch
            {
                settings = null;
            }

            if (settings == null)
            {
                settings = new ConsoleSettings();
            }

            settings.Normalize();

            if (string.IsNullOrEmpty(settings.Token))
            {
                settings.Token = TryReadTokenFile();
            }

            return settings;
        }

        public void Save()
        {
            Normalize();
            Directory.CreateDirectory(ConfigDirectory);
            File.WriteAllText(ConfigPath, Json.Serialize(this), Encoding.UTF8);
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

            if (ScanIntervalSeconds < 2)
            {
                ScanIntervalSeconds = 2;
            }

            if (ScanIntervalSeconds > 60)
            {
                ScanIntervalSeconds = 60;
            }

            if (KnownHosts == null)
            {
                KnownHosts = new List<string>();
            }

            if (Token == null)
            {
                Token = string.Empty;
            }
        }

        public ConsoleSettings Clone()
        {
            var clone = new ConsoleSettings
            {
                Token = Token,
                ControlPort = ControlPort,
                DiscoveryPort = DiscoveryPort,
                ScanIntervalSeconds = ScanIntervalSeconds,
                MinimizeToTray = MinimizeToTray,
                KnownHosts = new List<string>(KnownHosts ?? new List<string>())
            };

            clone.Normalize();
            return clone;
        }

        public void CopyFrom(ConsoleSettings other)
        {
            if (other == null)
            {
                return;
            }

            Token = other.Token;
            ControlPort = other.ControlPort;
            DiscoveryPort = other.DiscoveryPort;
            ScanIntervalSeconds = other.ScanIntervalSeconds;
            MinimizeToTray = other.MinimizeToTray;
            KnownHosts = new List<string>(other.KnownHosts ?? new List<string>());
            Normalize();
        }

        private static string TryReadTokenFile()
        {
            try
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "token.txt");
                if (File.Exists(path))
                {
                    return File.ReadAllText(path, Encoding.UTF8).Trim();
                }
            }
            catch
            {
                // ignore
            }

            return string.Empty;
        }
    }
}
