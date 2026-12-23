using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace NetGuard.Installer
{
    public sealed class NetworkComputer
    {
        public string Uid { get; set; }
        public string Name { get; set; }
        public string HostAddress { get; set; }
        public string MacAddress { get; set; }
        public string ParentUid { get; set; }
        public string Location { get; set; }
    }

    public static class VeyonNetworkObjects
    {
        private const string BuiltinDirectoryPluginUid = "14bacaaa-ebe5-449c-b881-5b382f952571";

        public static List<NetworkComputer> Load(string veyonDir, Action<string> log = null)
        {
            var result = new List<NetworkComputer>();
            if (string.IsNullOrWhiteSpace(veyonDir))
            {
                return result;
            }

            var raw = RunVeyonCli(veyonDir, "config get BuiltinDirectory/NetworkObjects", out var exitCode);
            if (exitCode != 0 || string.IsNullOrWhiteSpace(raw))
            {
                log?.Invoke("Не удалось прочитать BuiltinDirectory/NetworkObjects из Veyon.");
                return result;
            }

            var serializer = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
            var objects = serializer.DeserializeObject(raw) as object[];
            if (objects == null)
            {
                log?.Invoke("Veyon вернул неожиданный формат NetworkObjects.");
                return result;
            }

            var locations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in objects)
            {
                var dictionary = item as IDictionary<string, object>;
                if (dictionary == null || GetInt(dictionary, "Type") != 2)
                {
                    continue;
                }

                var uid = GetString(dictionary, "Uid");
                var name = GetString(dictionary, "Name");
                if (string.IsNullOrEmpty(uid) == false)
                {
                    locations[uid] = name;
                }
            }

            foreach (var item in objects)
            {
                var dictionary = item as IDictionary<string, object>;
                if (dictionary == null || GetInt(dictionary, "Type") != 3)
                {
                    continue;
                }

                var parentUid = GetString(dictionary, "ParentUid");
                result.Add(new NetworkComputer
                {
                    Uid = GetString(dictionary, "Uid"),
                    Name = GetString(dictionary, "Name"),
                    HostAddress = GetString(dictionary, "HostAddress"),
                    MacAddress = GetString(dictionary, "MacAddress"),
                    ParentUid = parentUid,
                    Location = locations.ContainsKey(parentUid) ? locations[parentUid] : string.Empty
                });
            }

            return result
                .OrderBy(computer => computer.Location, StringComparer.OrdinalIgnoreCase)
                .ThenBy(computer => computer.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public static string GetActiveDirectoryPluginUid(string veyonDir)
        {
            return RunVeyonCli(veyonDir, "config get NetworkObjectDirectory/Plugin", out _).Trim();
        }

        public static bool IsBuiltinDirectoryActive(string veyonDir)
        {
            var uid = GetActiveDirectoryPluginUid(veyonDir);
            return string.Equals(uid.Trim('{', '}'), BuiltinDirectoryPluginUid, StringComparison.OrdinalIgnoreCase);
        }

        public static int SaveMacAddresses(string veyonDir, IList<NetworkComputer> computers, Action<string> log)
        {
            if (computers == null || computers.Count == 0)
            {
                throw new InvalidOperationException("Нет компьютеров для сохранения MAC.");
            }

            var macByUid = computers
                .Where(computer => string.IsNullOrEmpty(computer.Uid) == false &&
                                   string.IsNullOrEmpty(computer.MacAddress) == false)
                .ToDictionary(computer => computer.Uid, computer => WolSender.NormalizeMac(computer.MacAddress),
                    StringComparer.OrdinalIgnoreCase);
            if (macByUid.Count == 0)
            {
                throw new InvalidOperationException("Нет заполненных MAC-адресов для сохранения.");
            }

            var tempDirectory = Path.Combine(Path.GetTempPath(), "NetGuard");
            Directory.CreateDirectory(tempDirectory);
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            var backupPath = Path.Combine(tempDirectory, "VeyonConfig-before-mac-" + stamp + ".json");
            var importedPath = Path.Combine(tempDirectory, "VeyonConfig-with-mac-" + stamp + ".json");

            RunVeyonCli(veyonDir, "config export \"" + backupPath + "\"", out var exportExitCode);
            if (exportExitCode != 0 || File.Exists(backupPath) == false)
            {
                throw new InvalidOperationException("Не удалось экспортировать текущую конфигурацию Veyon.");
            }

            log?.Invoke("Резервная копия конфигурации Veyon: " + backupPath);

            var serializer = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
            var currentJson = RunVeyonCli(veyonDir, "config get BuiltinDirectory/NetworkObjects", out var getExitCode);
            if (getExitCode != 0 || string.IsNullOrWhiteSpace(currentJson))
            {
                throw new InvalidOperationException("Не удалось прочитать каталог Veyon.");
            }

            var array = serializer.DeserializeObject(currentJson) as object[];
            if (array == null)
            {
                throw new InvalidOperationException("В конфигурации Veyon не найден BuiltinDirectory/NetworkObjects.");
            }

            var changed = 0;
            foreach (var item in array)
            {
                var dictionary = item as IDictionary<string, object>;
                if (dictionary == null || GetInt(dictionary, "Type") != 3)
                {
                    continue;
                }

                var uid = GetString(dictionary, "Uid");
                if (string.IsNullOrEmpty(uid) || macByUid.ContainsKey(uid) == false)
                {
                    continue;
                }

                dictionary["MacAddress"] = macByUid[uid];
                changed++;
            }

            if (changed == 0)
            {
                throw new InvalidOperationException("В Veyon не найдено подходящих компьютеров для записи MAC.");
            }

            var minimalRoot = new Dictionary<string, object>
            {
                ["BuiltinDirectory"] = new Dictionary<string, object>
                {
                    ["NetworkObjects"] = new Dictionary<string, object>
                    {
                        ["JsonStoreArray"] = array
                    }
                }
            };
            File.WriteAllText(importedPath, serializer.Serialize(minimalRoot), new UTF8Encoding(false));

            KillVeyonClients(log);
            RunVeyonCli(veyonDir, "config import \"" + importedPath + "\"", out var importExitCode);
            if (importExitCode != 0)
            {
                TryRestoreConfig(veyonDir, backupPath, log);
                throw new InvalidOperationException("Veyon не принял изменённую конфигурацию.");
            }

            var verification = Load(veyonDir);
            var savedUids = new HashSet<string>(
                verification.Where(c => string.IsNullOrEmpty(c.MacAddress) == false).Select(c => c.Uid),
                StringComparer.OrdinalIgnoreCase);
            var written = macByUid.Keys.Count(uid => savedUids.Contains(uid));
            log?.Invoke("MAC записан для " + written + " компьютеров из " + macByUid.Count + ".");
            if (written != macByUid.Count)
            {
                log?.Invoke("Внимание: не все MAC подтвердились после импорта - проверьте каталог Veyon.");
            }

            return written;
        }

        public static string RunVeyonCli(string veyonDir, string arguments, out int exitCode)
        {
            exitCode = -1;
            var cli = Path.Combine(veyonDir, "veyon-cli.exe");
            if (File.Exists(cli) == false)
            {
                return string.Empty;
            }

            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = cli,
                    Arguments = arguments,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };

                using var process = Process.Start(startInfo);
                if (process == null)
                {
                    return string.Empty;
                }

                var output = process.StandardOutput.ReadToEnd();
                var error = process.StandardError.ReadToEnd();
                process.WaitForExit(60000);
                exitCode = process.HasExited ? process.ExitCode : -1;
                return (output + Environment.NewLine + error).Trim();
            }
            catch
            {
                return string.Empty;
            }
        }

        private static void KillVeyonClients(Action<string> log)
        {
            foreach (var name in new[] { "veyon-master", "veyon-configurator" })
            {
                foreach (var process in Process.GetProcessesByName(name))
                {
                    try
                    {
                        process.Kill();
                        process.WaitForExit(5000);
                        log?.Invoke("Закрыт " + name + " для применения конфигурации.");
                    }
                    catch
                    {
                        // ignore
                    }
                }
            }
        }

        private static void TryRestoreConfig(string veyonDir, string backupPath, Action<string> log)
        {
            try
            {
                var output = RunVeyonCli(veyonDir, "config import \"" + backupPath + "\"", out var exitCode);
                log?.Invoke("Восстановление резервной копии Veyon: " + (exitCode == 0 ? "успешно" : "ошибка"));
            }
            catch
            {
                // ignore
            }
        }

        private static IDictionary<string, object> ReadDictionary(IDictionary<string, object> root, string key)
        {
            if (root.TryGetValue(key, out var value))
            {
                return value as IDictionary<string, object>;
            }

            return null;
        }

        private static object[] ReadArray(IDictionary<string, object> root, string key)
        {
            if (root.TryGetValue(key, out var value))
            {
                return value as object[];
            }

            return null;
        }

        private static string GetString(IDictionary<string, object> dictionary, string key)
        {
            return dictionary.TryGetValue(key, out var value) ? Convert.ToString(value) : string.Empty;
        }

        private static int GetInt(IDictionary<string, object> dictionary, string key)
        {
            if (dictionary.TryGetValue(key, out var value) == false || value == null)
            {
                return 0;
            }

            try
            {
                return Convert.ToInt32(value);
            }
            catch
            {
                return 0;
            }
        }
    }

    public static class WolSender
    {
        [DllImport("iphlpapi.dll", ExactSpelling = true)]
        private static extern int SendARP(uint destinationIp, uint sourceIp, byte[] macAddress, ref int macAddressLength);

        public static string NormalizeMac(string mac)
        {
            if (string.IsNullOrWhiteSpace(mac))
            {
                return string.Empty;
            }

            var hex = new string(mac.Where(Uri.IsHexDigit).ToArray());
            if (hex.Length != 12)
            {
                throw new ArgumentException("MAC-адрес должен содержать 12 шестнадцатеричных цифр.");
            }

            var bytes = Enumerable.Range(0, 6)
                .Select(index => Convert.ToByte(hex.Substring(index * 2, 2), 16))
                .ToArray();
            return string.Join(":", bytes.Select(value => value.ToString("X2")));
        }

        public static string ResolveMac(string hostAddress)
        {
            if (string.IsNullOrWhiteSpace(hostAddress) || IPAddress.TryParse(hostAddress, out var ip) == false ||
                ip.AddressFamily != AddressFamily.InterNetwork)
            {
                return string.Empty;
            }

            try
            {
                var address = BitConverter.ToUInt32(ip.GetAddressBytes(), 0);
                var mac = new byte[6];
                var length = mac.Length;
                if (SendARP(address, 0, mac, ref length) == 0 && length == mac.Length)
                {
                    return string.Join(":", mac.Select(value => value.ToString("X2")));
                }
            }
            catch
            {
                // ignore
            }

            return string.Empty;
        }

        public static int Send(string macAddress, string broadcastAddress, bool includeInterfaceBroadcasts, Action<string> log)
        {
            var mac = NormalizeMac(macAddress);
            var macBytes = mac.Split(':').Select(value => Convert.ToByte(value, 16)).ToArray();
            var packet = new byte[102];

            for (var i = 0; i < 6; i++)
            {
                packet[i] = 0xFF;
            }

            for (var i = 1; i < 17; i++)
            {
                Array.Copy(macBytes, 0, packet, i * 6, macBytes.Length);
            }

            var targets = new List<string> { "255.255.255.255" };
            if (string.IsNullOrWhiteSpace(broadcastAddress) == false)
            {
                targets.Add(broadcastAddress.Trim());
            }

            if (includeInterfaceBroadcasts)
            {
                foreach (var networkInterface in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (networkInterface.OperationalStatus != OperationalStatus.Up)
                    {
                        continue;
                    }

                    foreach (var unicast in networkInterface.GetIPProperties().UnicastAddresses)
                    {
                        if (unicast.Address.AddressFamily != AddressFamily.InterNetwork || unicast.IPv4Mask == null)
                        {
                            continue;
                        }

                        var ip = unicast.Address.GetAddressBytes();
                        var mask = unicast.IPv4Mask.GetAddressBytes();
                        var broadcast = new byte[4];
                        for (var i = 0; i < 4; i++)
                        {
                            broadcast[i] = (byte)(ip[i] | (byte)~mask[i]);
                        }

                        targets.Add(new IPAddress(broadcast).ToString());
                    }
                }
            }

            var uniqueTargets = targets.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var sent = 0;
            using var udp = new UdpClient();
            udp.EnableBroadcast = true;
            foreach (var target in uniqueTargets)
            {
                try
                {
                    udp.Send(packet, packet.Length, target, 9);
                    sent++;
                    log?.Invoke("Magic Packet отправлен на " + target + ":9");
                }
                catch (Exception exception)
                {
                    log?.Invoke("Ошибка отправки на " + target + ": " + exception.Message);
                }
            }

            return sent;
        }
    }
}
