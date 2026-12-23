using System;
using System.IO;
using System.Text;

namespace NetGuard.Service
{
    /// <summary>
    /// Persistent state of the agent. It survives service restarts and
    /// reboots so that a blocked computer cannot regain internet access by
    /// simply rebooting.
    /// </summary>
    public sealed class PersistedState
    {
        public bool Blocked { get; set; }
        public string Since { get; set; }
        public string Until { get; set; }
        public string LastActor { get; set; }
        public bool FirewallTouched { get; set; }
        public bool FwDomain { get; set; }
        public bool FwPrivate { get; set; }
        public bool FwPublic { get; set; }

        public PersistedState()
        {
            FwDomain = true;
            FwPrivate = true;
            FwPublic = true;
            Since = string.Empty;
            Until = string.Empty;
            LastActor = string.Empty;
        }

        public static PersistedState Load(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    var state = Json.Deserialize<PersistedState>(File.ReadAllText(path, Encoding.UTF8));
                    if (state != null)
                    {
                        return state;
                    }
                }
            }
            catch
            {
                // corrupted state must not prevent the service from starting
            }

            return new PersistedState();
        }

        public void Save(string path)
        {
            try
            {
                string directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.WriteAllText(path, Json.Serialize(this), Encoding.UTF8);
            }
            catch
            {
                // ignore persistence errors
            }
        }
    }
}
