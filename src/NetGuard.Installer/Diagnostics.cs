using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using Microsoft.Win32;

namespace NetGuard.Installer
{
    internal sealed class CheckResult
    {
        public string Report { get; set; }
        public string LogPath { get; set; }
    }

    internal static class Diagnostics
    {
        private static readonly Dictionary<string, long> ExpectedPluginSizes = new Dictionary<string, long>
        {
            { "NetGuardVeyonPlugin.dll", 156083 },
            { "NetGuardFilesPlugin.dll", 291615 },
            { "NetGuardMasterLockPlugin.dll", 169750 }
        };

        public static CheckResult Run(string veyonDir)
        {
            var report = BuildReport(veyonDir ?? string.Empty);
            var path = SaveReport(report, "NetGuard-check");
            return new CheckResult { Report = report, LogPath = path };
        }

        public static CheckResult RunWol(string veyonDir)
        {
            var sb = new StringBuilder();
            AddWolReport(sb, veyonDir ?? string.Empty);
            var report = sb.ToString();
            var path = SaveReport(report, "NetGuard-wol");
            return new CheckResult { Report = report, LogPath = path };
        }

        private static string BuildReport(string veyonDir)
        {
            var sb = new StringBuilder();
            void Line(string text = "") { sb.AppendLine(text); }

            Line("=== NetGuard: проверка ===");
            Line("Дата: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            Line("ПК: " + Environment.MachineName);
            Line("Пользователь: " + Environment.UserName);
            Line("ОС: " + Environment.OSVersion.VersionString + (Environment.Is64BitOperatingSystem ? " x64" : " x86"));
            Line("Права администратора: " + (IsAdministrator() ? "да" : "нет"));
            Line("Veyon: " + (string.IsNullOrWhiteSpace(veyonDir) ? "не найдена" : veyonDir));
            Line();

            Line("--- Версия Veyon ---");
            try
            {
                var core = Path.Combine(veyonDir, "veyon-core.dll");
                if (File.Exists(core))
                {
                    var coreInfo = new FileInfo(core);
                    var versionInfo = FileVersionInfo.GetVersionInfo(core);
                    Line(string.Format("veyon-core.dll: {0} байт; FileVersion={1}; ProductVersion={2}; архитектура={3}",
                        coreInfo.Length,
                        string.IsNullOrEmpty(versionInfo.FileVersion) ? "нет" : versionInfo.FileVersion,
                        string.IsNullOrEmpty(versionInfo.ProductVersion) ? "нет" : versionInfo.ProductVersion,
                        GetPeArchitecture(core)));
                }
                else
                {
                    Line("veyon-core.dll не найден.");
                }

                var qtCore = Path.Combine(veyonDir, "Qt6Core.dll");
                if (File.Exists(qtCore))
                {
                    var qtInfo = new FileInfo(qtCore);
                    var qtVersion = FileVersionInfo.GetVersionInfo(qtCore);
                    Line(string.Format("Qt6Core.dll: {0} байт; FileVersion={1}; архитектура={2}",
                        qtInfo.Length,
                        string.IsNullOrEmpty(qtVersion.FileVersion) ? "нет" : qtVersion.FileVersion,
                        GetPeArchitecture(qtCore)));
                }

                var cli = Path.Combine(veyonDir, "veyon-cli.exe");
                if (File.Exists(cli))
                {
                    var cliInfo = new FileInfo(cli);
                    var cliVersion = FileVersionInfo.GetVersionInfo(cli);
                    Line(string.Format("veyon-cli.exe: {0} байт; FileVersion={1}; архитектура={2}",
                        cliInfo.Length,
                        string.IsNullOrEmpty(cliVersion.FileVersion) ? "нет" : cliVersion.FileVersion,
                        GetPeArchitecture(cli)));
                    var versionOutput = RunVeyonCli(veyonDir, "--version").Replace("\r", " ").Replace("\n", " ").Trim();
                    Line("veyon-cli --version: " + (string.IsNullOrEmpty(versionOutput) ? "нет вывода" : versionOutput));
                }
            }
            catch (Exception exception)
            {
                Line("Не удалось определить версию: " + exception.Message);
            }
            Line();

            Line("--- DLL в plugins ---");
            if (string.IsNullOrWhiteSpace(veyonDir))
            {
                Line("Папка Veyon не выбрана.");
            }
            else
            {
                foreach (var expected in ExpectedPluginSizes)
                {
                    var file = Path.Combine(veyonDir, "plugins", expected.Key);
                    if (File.Exists(file) == false)
                    {
                        Line(expected.Key + "  ОТСУТСТВУЕТ");
                        continue;
                    }

                    var info = new FileInfo(file);
                    var status = info.Length == expected.Value ? "НОВАЯ" : "СТАРАЯ / НЕ ТА";
                    Line(string.Format("{0}  {1} байт  {2:yyyy-MM-dd HH:mm:ss}  {3}",
                        expected.Key, info.Length, info.LastWriteTime, status));
                }
            }
            Line();

            if (string.IsNullOrWhiteSpace(veyonDir) == false)
            {
                Line("--- Плагины Veyon (plugin show) ---");
                var pluginOutput = RunVeyonCli(veyonDir, "plugin show");
                Line(string.IsNullOrWhiteSpace(pluginOutput) ? "(вывод пустой)" : pluginOutput);
                Line("--- Функции Veyon (feature show) ---");
                var featureOutput = RunVeyonCli(veyonDir, "feature show");
                Line(string.IsNullOrWhiteSpace(featureOutput) ? "(вывод пустой)" : featureOutput);
            }
            Line();

            Line("--- Служба и процессы Veyon ---");
            try
            {
                using var service = new ServiceController("VeyonService");
                Line("VeyonService: " + service.Status + " (" + service.StartType + ")");
            }
            catch (Exception exception)
            {
                Line("VeyonService: " + exception.Message);
            }

            foreach (var name in new[] { "veyon-service", "veyon-server", "veyon-worker", "veyon-master", "veyon-configurator" })
            {
                foreach (var process in Process.GetProcessesByName(name))
                {
                    try
                    {
                        Line(string.Format("{0}  PID {1}  запущен {2:yyyy-MM-dd HH:mm:ss}",
                            name, process.Id, process.StartTime));
                    }
                    catch
                    {
                        Line(name + "  PID " + process.Id);
                    }
                }
            }
            Line();

            Line("--- Состояние блокировки ---");
            try
            {
                using var netguard = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\NetGuard");
                var blocked = netguard?.GetValue("Blocked");
                Line("Blocked = " + (blocked == null ? "не найдено" : blocked.ToString()));
            }
            catch (Exception exception)
            {
                Line("Не удалось прочитать состояние: " + exception.Message);
            }
            Line();

            AddFirewallReport(sb);
            AddThirdPartyFirewalls(sb);
            AddProxyReport(sb);
            AddNetworkReport(sb);
            AddWolReport(sb, veyonDir);

            Line();
            Line("--- Проверка внешнего доступа ---");
            Line("IPv4 1.1.1.1:443: " + (TestTcp("1.1.1.1", 443) ? "доступен" : "недоступен"));
            Line("IPv6 2606:4700:4700::1111:443: " + (TestTcp("2606:4700:4700::1111", 443) ? "доступен" : "недоступен"));
            Line();

            Line("--- Порт 47010 ---");
            try
            {
                var listening = IPGlobalProperties.GetIPGlobalProperties()
                    .GetActiveTcpListeners()
                    .Any(endPoint => endPoint.Port == 47010);
                Line(listening
                    ? "Порт 47010 сейчас слушается."
                    : "Порт 47010 сейчас не слушается (он открывается только на время передачи).");
            }
            catch (Exception exception)
            {
                Line("Не удалось проверить порт: " + exception.Message);
            }

            sb.AppendLine();
            sb.AppendLine("Подсказка: если правила NetGuard есть, но интернет работает — проверьте профили брандмауэра, сторонний фаервол и прокси.");
            sb.AppendLine("Если плагинов нет в plugin show — переустановите их и перезапустите VeyonService.");
            return sb.ToString();
        }

        private static void AddFirewallReport(StringBuilder sb)
        {
            sb.AppendLine("--- Брандмауэр Windows ---");
            try
            {
                var policyType = Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
                if (policyType == null)
                {
                    sb.AppendLine("COM-объект брандмауэра недоступен.");
                    return;
                }

                var policy = Activator.CreateInstance(policyType);
                sb.AppendLine("Domain: " + ComProperty(policy, "FirewallEnabled", 1));
                sb.AppendLine("Private: " + ComProperty(policy, "FirewallEnabled", 2));
                sb.AppendLine("Public: " + ComProperty(policy, "FirewallEnabled", 4));
                sb.AppendLine("Правила NetGuard:");

                var rules = ComProperty(policy, "Rules") as IEnumerable;
                var found = false;
                if (rules != null)
                {
                    foreach (var rule in rules)
                    {
                        var name = Convert.ToString(ComProperty(rule, "Name"));
                        if (name == null || name.StartsWith("NetGuard", StringComparison.OrdinalIgnoreCase) == false)
                        {
                            continue;
                        }

                        found = true;
                        sb.AppendLine(string.Format("{0}: Enabled={1}, Direction={2}, Action={3}",
                            name,
                            ComProperty(rule, "Enabled"),
                            ComProperty(rule, "Direction"),
                            ComProperty(rule, "Action")));
                    }
                }

                if (found == false)
                {
                    sb.AppendLine("Правил NetGuard нет.");
                }
            }
            catch (Exception exception)
            {
                sb.AppendLine("Не удалось прочитать брандмауэр: " + exception.Message);
            }
        }

        private static object ComProperty(object target, string property, params object[] arguments)
        {
            return target.GetType().InvokeMember(property, BindingFlags.GetProperty, null, target, arguments);
        }

        private static void AddThirdPartyFirewalls(StringBuilder sb)
        {
            sb.AppendLine();
            sb.AppendLine("--- Сторонние брандмауэры ---");
            try
            {
                using var searcher = new ManagementObjectSearcher("root\\SecurityCenter2", "SELECT DisplayName, ProductState FROM FirewallProduct");
                var found = false;
                foreach (ManagementObject item in searcher.Get())
                {
                    found = true;
                    sb.AppendLine(Convert.ToString(item["DisplayName"]) + "  ProductState=" + Convert.ToString(item["ProductState"]));
                }

                if (found == false)
                {
                    sb.AppendLine("Сторонние брандмауэры не зарегистрированы.");
                }
            }
            catch (Exception exception)
            {
                sb.AppendLine("Не удалось получить список: " + exception.Message);
            }
        }

        private static void AddProxyReport(StringBuilder sb)
        {
            sb.AppendLine();
            sb.AppendLine("--- Прокси ---");
            sb.AppendLine("WinHTTP:");
            sb.AppendLine(DecodeNetsh(RunProcess("netsh.exe", "winhttp show proxy", Encoding.GetEncoding(28591))));

            sb.AppendLine("Пользовательский прокси (Internet Settings):");
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings");
                if (key == null)
                {
                    sb.AppendLine("Ключ Internet Settings не найден.");
                }
                else
                {
                    sb.AppendLine("ProxyEnable=" + Convert.ToString(key.GetValue("ProxyEnable")));
                    sb.AppendLine("ProxyServer=" + Convert.ToString(key.GetValue("ProxyServer")));
                    sb.AppendLine("AutoConfigURL=" + Convert.ToString(key.GetValue("AutoConfigURL")));
                }
            }
            catch (Exception exception)
            {
                sb.AppendLine("Не удалось прочитать прокси: " + exception.Message);
            }
        }

        private static void AddNetworkReport(StringBuilder sb)
        {
            sb.AppendLine();
            sb.AppendLine("--- Сетевые адаптеры ---");
            try
            {
                foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (adapter.OperationalStatus != OperationalStatus.Up)
                    {
                        continue;
                    }

                    var properties = adapter.GetIPProperties();
                    var addresses = properties.UnicastAddresses
                        .Where(address => address.Address.AddressFamily == AddressFamily.InterNetwork)
                        .Select(address => address.Address.ToString());
                    var gateways = properties.GatewayAddresses
                        .Select(gateway => gateway.Address.ToString());
                    sb.AppendLine(string.Format("{0}: MAC={1}; IPv4={2}; Gateway={3}; Speed={4}",
                        adapter.Name,
                        adapter.GetPhysicalAddress(),
                        string.Join(",", addresses),
                        string.Join(",", gateways),
                        adapter.Speed));
                }
            }
            catch (Exception exception)
            {
                sb.AppendLine("Не удалось получить сетевые адаптеры: " + exception.Message);
            }
        }

        private static void AddWolReport(StringBuilder sb, string veyonDir)
        {
            sb.AppendLine();
            sb.AppendLine("--- Wake-on-LAN ---");
            try
            {
                var computers = VeyonNetworkObjects.Load(veyonDir);
                var missing = computers.Where(computer => string.IsNullOrEmpty(computer.MacAddress)).ToList();
                sb.AppendLine(string.Format("Компьютеров в Veyon: {0}; без MAC: {1}", computers.Count, missing.Count));

                if (string.IsNullOrEmpty(veyonDir) == false &&
                    VeyonNetworkObjects.IsBuiltinDirectoryActive(veyonDir) == false)
                {
                    sb.AppendLine("Внимание: активный каталог Veyon - не BuiltinDirectory. MAC в BuiltinDirectory может не использоваться.");
                }

                if (missing.Count > 0)
                {
                    sb.AppendLine("Veyon не сможет разбудить эти компьютеры, пока MAC не заполнен в каталоге:");
                    foreach (var computer in missing.Take(80))
                    {
                        sb.AppendLine(string.Format("  {0} / {1} {2}",
                            computer.Location, computer.Name, computer.HostAddress));
                    }
                }
                else if (computers.Count > 0)
                {
                    sb.AppendLine("MAC заполнены для всех компьютеров каталога.");
                }
            }
            catch (Exception exception)
            {
                sb.AppendLine("Не удалось прочитать объекты Veyon: " + exception.Message);
            }

            try
            {
                var powerSettings = Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Control\Session Manager\Power");
                var hibernateBoot = powerSettings?.GetValue("HiberbootEnabled");
                sb.AppendLine("Fast Startup (HiberbootEnabled): " +
                              (hibernateBoot == null ? "не найдено" : Convert.ToString(hibernateBoot)));
            }
            catch (Exception exception)
            {
                sb.AppendLine("Не удалось прочитать Fast Startup: " + exception.Message);
            }

            sb.AppendLine("powercfg /a:");
            sb.AppendLine(DecodeNetsh(RunProcess("powercfg.exe", "/a", Encoding.GetEncoding(28591))));
            sb.AppendLine("powercfg /devicequery wake_armed:");
            sb.AppendLine(DecodeNetsh(RunProcess("powercfg.exe", "/devicequery wake_armed", Encoding.GetEncoding(28591))));
            sb.AppendLine("powercfg /devicequery wake_programmable:");
            sb.AppendLine(DecodeNetsh(RunProcess("powercfg.exe", "/devicequery wake_programmable", Encoding.GetEncoding(28591))));

            try
            {
                var veyonMasterLog = Path.Combine(Path.GetTempPath(), "VeyonMaster.log");
                if (File.Exists(veyonMasterLog))
                {
                    string[] logLines;
                    using (var stream = new FileStream(veyonMasterLog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (var reader = new StreamReader(stream))
                    {
                        logLines = reader.ReadToEnd().Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
                    }

                    var allMatches = logLines
                        .Where(line => line.IndexOf("no MAC address", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                       line.IndexOf("WOL", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                       line.IndexOf("Wake", StringComparison.OrdinalIgnoreCase) >= 0)
                        .ToArray();
                    var matches = allMatches.Skip(Math.Max(0, allMatches.Length - 40)).ToArray();
                    sb.AppendLine("Строки VeyonMaster.log про WoL/MAC:");
                    sb.AppendLine(matches.Length == 0 ? "  не найдены." : string.Join(Environment.NewLine, matches));
                }
                else
                {
                    sb.AppendLine("VeyonMaster.log не найден в " + Path.GetTempPath());
                }
            }
            catch (Exception exception)
            {
                sb.AppendLine("Не удалось прочитать VeyonMaster.log: " + exception.Message);
            }
        }

        private static string RunVeyonCli(string veyonDir, string arguments)
        {
            var cli = Path.Combine(veyonDir, "veyon-cli.exe");
            if (File.Exists(cli) == false)
            {
                return "veyon-cli.exe не найден.";
            }

            return RunProcess(cli, arguments, Encoding.UTF8);
        }

        private static string FilterLines(string text, params string[] needles)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return "Нет вывода.";
            }

            var lines = text
                .Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries)
                .Where(line => needles.Any(needle => line.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0))
                .ToArray();
            return lines.Length == 0 ? "Совпадений нет." : string.Join(Environment.NewLine, lines);
        }

        private static string RunProcess(string fileName, string arguments, Encoding encoding)
        {
            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = encoding,
                    StandardErrorEncoding = encoding
                };

                using var process = Process.Start(startInfo);
                if (process == null)
                {
                    return "Не удалось запустить процесс.";
                }

                var stdout = process.StandardOutput.ReadToEndAsync();
                var stderr = process.StandardError.ReadToEndAsync();
                if (process.WaitForExit(15000) == false)
                {
                    try { process.Kill(); } catch { }
                    return "Таймаут выполнения: " + fileName;
                }

                process.WaitForExit();
                return (stdout.Result + stderr.Result).Trim();
            }
            catch (Exception exception)
            {
                return "Ошибка запуска " + fileName + ": " + exception.Message;
            }
        }

        private static bool TestTcp(string host, int port)
        {
            try
            {
                using var client = new TcpClient();
                var task = client.ConnectAsync(host, port);
                return task.Wait(3000) && client.Connected;
            }
            catch
            {
                return false;
            }
        }

        private static string DecodeNetsh(string latin1Text)
        {
            try
            {
                var bytes = Encoding.GetEncoding(28591).GetBytes(latin1Text);
                return new UTF8Encoding(false, true).GetString(bytes);
            }
            catch
            {
                var bytes = Encoding.GetEncoding(28591).GetBytes(latin1Text);
                return Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage).GetString(bytes);
            }
        }

        private static string GetPeArchitecture(string path)
        {
            try
            {
                using var stream = File.OpenRead(path);
                using var reader = new BinaryReader(stream);
                if (stream.Length < 0x40)
                {
                    return "неизвестно";
                }

                stream.Position = 0x3C;
                var peOffset = reader.ReadInt32();
                if (peOffset < 0 || peOffset + 6 > stream.Length)
                {
                    return "неизвестно";
                }

                stream.Position = peOffset;
                if (reader.ReadUInt32() != 0x00004550)
                {
                    return "неизвестно";
                }

                var machine = reader.ReadUInt16();
                if (machine == 0x8664)
                {
                    return "x64";
                }

                if (machine == 0x014C)
                {
                    return "x86";
                }

                return "0x" + machine.ToString("X4");
            }
            catch
            {
                return "неизвестно";
            }
        }

        private static bool IsAdministrator()
        {
            try
            {
                using var identity = WindowsIdentity.GetCurrent();
                return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }

        private static string SaveReport(string report, string prefix)
        {
            var fileName = prefix + "-" + Environment.MachineName + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt";
            var directories = new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Path.GetTempPath()
            };

            foreach (var directory in directories)
            {
                if (string.IsNullOrWhiteSpace(directory) || Directory.Exists(directory) == false)
                {
                    continue;
                }

                var path = Path.Combine(directory, fileName);
                try
                {
                    File.WriteAllText(path, report, new UTF8Encoding(true));
                    return path;
                }
                catch
                {
                    // try next location
                }
            }

            return string.Empty;
        }
    }
}
