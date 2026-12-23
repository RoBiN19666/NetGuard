using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace NetGuard.Installer
{
    public enum PluginKind
    {
        Block,
        Files,
        MasterLock
    }

    public sealed class PluginInfo
    {
        public PluginKind Kind { get; set; }
        public string Name { get; set; }
        public string FileName { get; set; }
        public string Description { get; set; }
        public string ResourceName { get; set; }
        public string PluginShowName { get; set; }
    }

    public sealed class VeyonInfo
    {
        public bool Found { get; set; }
        public string VersionText { get; set; } = string.Empty;
        public Version Version { get; set; }
        public bool Is64Bit { get; set; }

        public bool IsOlder
        {
            get
            {
                return Version != null &&
                       Installer.CompareVersions(Version, Installer.RequiredVeyonVersion) < 0;
            }
        }

        public bool IsExact
        {
            get
            {
                return Version != null &&
                       Installer.CompareVersions(Version, Installer.RequiredVeyonVersion) == 0 &&
                       Is64Bit;
            }
        }

        public bool IsNewer
        {
            get
            {
                return Version != null &&
                       Installer.CompareVersions(Version, Installer.RequiredVeyonVersion) > 0;
            }
        }
    }

    public static class Installer
    {
        public const string VeyonServiceName = "VeyonService";
        public const string NetGuardRegistryPath = @"SOFTWARE\NetGuard";
        public const int FilesPort = 47010;
        public const string VeyonSetupResourceName = "VeyonSetup.exe";
        public static readonly Version RequiredVeyonVersion = new Version(4, 9, 7);

        public static readonly IReadOnlyList<PluginInfo> Plugins = new[]
        {
            new PluginInfo
            {
                Kind = PluginKind.Block,
                Name = "Блокировка интернета",
                FileName = "NetGuardVeyonPlugin.dll",
                Description = "Кнопки «Выключить интернет» / «Включить интернет» в Veyon Master",
                ResourceName = "NetGuardVeyonPlugin.dll",
                PluginShowName = "NetGuard"
            },
            new PluginInfo
            {
                Kind = PluginKind.Files,
                Name = "Передача файлов",
                FileName = "NetGuardFilesPlugin.dll",
                Description = "Кнопка «Передать файлы» и приёмник в службе Veyon (TCP 47010)",
                ResourceName = "NetGuardFilesPlugin.dll",
                PluginShowName = "NetGuardFiles"
            },
            new PluginInfo
            {
                Kind = PluginKind.MasterLock,
                Name = "Пароль Veyon Master",
                FileName = "NetGuardMasterLockPlugin.dll",
                Description = "Запрос пароля при запуске Veyon Master",
                ResourceName = "NetGuardMasterLockPlugin.dll",
                PluginShowName = "NetGuardMasterLock"
            }
        };

        public static string FindVeyonDirectory()
        {
            var candidates = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Veyon"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Veyon")
            };

            foreach (var candidate in candidates)
            {
                if (File.Exists(Path.Combine(candidate, "veyon-core.dll")))
                {
                    return candidate;
                }
            }

            return null;
        }

        public static VeyonInfo DetectVeyon(string veyonDir)
        {
            var info = new VeyonInfo();
            if (string.IsNullOrWhiteSpace(veyonDir))
            {
                return info;
            }

            var core = Path.Combine(veyonDir, "veyon-core.dll");
            if (File.Exists(core))
            {
                info.Found = true;
                info.Is64Bit = GetPeArchitecture(core) == "x64";
            }

            var versionText = string.Empty;

            var cli = Path.Combine(veyonDir, "veyon-cli.exe");
            if (File.Exists(cli))
            {
                versionText = FindVersionText(RunProcessForOutput(cli, "--version"));
            }

            if (string.IsNullOrEmpty(versionText) && File.Exists(core))
            {
                var fileVersion = FileVersionInfo.GetVersionInfo(core);
                versionText = FindVersionText(fileVersion.FileVersion);
                if (string.IsNullOrEmpty(versionText))
                {
                    versionText = FindVersionText(fileVersion.ProductVersion);
                }
            }

            if (string.IsNullOrEmpty(versionText))
            {
                versionText = GetVeyonVersionFromUninstallRegistry();
            }

            info.VersionText = versionText;
            info.Version = ParseVersion(versionText);
            return info;
        }

        public static int CompareVersions(Version left, Version right)
        {
            if (left == null || right == null)
            {
                return 0;
            }

            var result = left.Major.CompareTo(right.Major);
            if (result != 0)
            {
                return result;
            }

            result = left.Minor.CompareTo(right.Minor);
            if (result != 0)
            {
                return result;
            }

            var leftBuild = left.Build < 0 ? 0 : left.Build;
            var rightBuild = right.Build < 0 ? 0 : right.Build;
            return leftBuild.CompareTo(rightBuild);
        }

        public static void UpdateVeyon(string veyonDir, Action<string> log)
        {
            var before = DetectVeyon(veyonDir);
            if (before.IsExact)
            {
                log("Veyon уже 4.9.7 x64 — обновление не требуется.");
                return;
            }

            var setup = ReadManifestResource(VeyonSetupResourceName);
            var tempDirectory = Path.Combine(Path.GetTempPath(), "NetGuard");
            Directory.CreateDirectory(tempDirectory);
            var setupPath = Path.Combine(tempDirectory, "veyon-4.9.7.0-win64-setup.exe");
            File.WriteAllBytes(setupPath, setup);

            StopVeyon(log);
            log("Устанавливаю Veyon 4.9.7 x64...");

            var startInfo = new ProcessStartInfo
            {
                FileName = setupPath,
                Arguments = "/S /D=" + veyonDir,
                UseShellExecute = true
            };

            using var process = Process.Start(startInfo);
            if (process == null)
            {
                throw new InvalidOperationException("Не удалось запустить установщик Veyon.");
            }

            if (process.WaitForExit(600000) == false)
            {
                try { process.Kill(); } catch { }
                throw new System.TimeoutException("Установщик Veyon не завершился за 10 минут.");
            }

            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException("Установщик Veyon завершился с кодом " + process.ExitCode + ".");
            }

            var after = DetectVeyon(veyonDir);
            if (after.IsExact == false)
            {
                throw new InvalidOperationException(
                    "Veyon не обновился до 4.9.7 x64. Обнаружено: " +
                    (string.IsNullOrEmpty(after.VersionText) ? "версия не определена" : after.VersionText) +
                    (after.Is64Bit ? " x64" : " (не x64)"));
            }

            StartVeyon(log);
            log("Veyon обновлён до 4.9.7 x64.");
        }

        public static string PluginTargetPath(string veyonDir, PluginInfo plugin)
        {
            return Path.Combine(veyonDir, "plugins", plugin.FileName);
        }

        public static string GetStatus(string veyonDir, PluginInfo plugin)
        {
            if (string.IsNullOrWhiteSpace(veyonDir))
            {
                return "Папка Veyon не выбрана";
            }

            var target = PluginTargetPath(veyonDir, plugin);
            if (!File.Exists(target))
            {
                return "Не установлен";
            }

            if (plugin.Kind == PluginKind.MasterLock)
            {
                try
                {
                    using var key = Registry.LocalMachine.OpenSubKey(NetGuardRegistryPath);
                    var hasPassword = !string.IsNullOrEmpty(key?.GetValue("MasterPassword") as string);
                    var enabled = key?.GetValue("MasterPasswordEnabled") is int value ? value != 0 : true;

                    if (!hasPassword)
                    {
                        return enabled ? "Установлен, пароль не задан" : "Установлен, защита выключена";
                    }

                    return enabled ? "Установлен, защита включена" : "Установлен, защита выключена";
                }
                catch
                {
                    return "Установлен";
                }
            }

            var expectedLength = GetResourceLength(plugin);
            var actualLength = new FileInfo(target).Length;
            return actualLength == expectedLength
                ? "Установлен, актуальная версия"
                : "Установлен, другая версия";
        }

        public static byte[] GetResource(PluginInfo plugin)
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(plugin.ResourceName);
            if (stream == null)
            {
                throw new InvalidOperationException("В установщике отсутствует встроенный файл " + plugin.ResourceName);
            }

            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return memory.ToArray();
        }

        public static long GetResourceLength(PluginInfo plugin)
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(plugin.ResourceName);
            if (stream == null)
            {
                return -1;
            }

            return stream.Length;
        }

        public static void Install(string veyonDir, IReadOnlyList<PluginInfo> plugins, string masterPassword,
            Action<string> log)
        {
            ValidateVeyonDirectory(veyonDir);
            if (plugins == null || plugins.Count == 0)
            {
                throw new InvalidOperationException("Не выбрано ни одного плагина.");
            }

            var contents = plugins.ToDictionary(p => p, GetResource);
            if (plugins.Any(p => p.Kind == PluginKind.MasterLock) && !string.IsNullOrEmpty(masterPassword) &&
                masterPassword.Length < 4)
            {
                throw new InvalidOperationException("Пароль должен быть не короче 4 символов.");
            }

            StopVeyon(log);
            try
            {
                foreach (var plugin in plugins)
                {
                    var target = PluginTargetPath(veyonDir, plugin);
                    File.WriteAllBytes(target, contents[plugin]);

                    if (new FileInfo(target).Length != contents[plugin].Length)
                    {
                        throw new IOException("Файл " + target + " скопирован не полностью.");
                    }

                    log("Установлен: " + plugin.Name);
                }

                if (plugins.Any(p => p.Kind == PluginKind.Files))
                {
                    ConfigureFilesFirewall(true, log);
                }

                if (plugins.Any(p => p.Kind == PluginKind.MasterLock))
                {
                    ApplyMasterPassword(masterPassword, log);
                }

                VerifyPlugins(veyonDir, plugins, log);
            }
            finally
            {
                StartVeyon(log);
            }
        }

        public static void Uninstall(string veyonDir, IReadOnlyList<PluginInfo> plugins, Action<string> log)
        {
            ValidateVeyonDirectory(veyonDir);
            if (plugins == null || plugins.Count == 0)
            {
                throw new InvalidOperationException("Не выбрано ни одного плагина.");
            }

            StopVeyon(log);
            try
            {
                foreach (var plugin in plugins)
                {
                    var target = PluginTargetPath(veyonDir, plugin);
                    if (File.Exists(target))
                    {
                        File.Delete(target);
                        log("Удалён: " + plugin.Name);
                    }
                    else
                    {
                        log("Уже отсутствует: " + plugin.Name);
                    }
                }

                if (plugins.Any(p => p.Kind == PluginKind.Files))
                {
                    ConfigureFilesFirewall(false, log);
                }

                if (plugins.Any(p => p.Kind == PluginKind.MasterLock))
                {
                    RemoveMasterPassword(log);
                }
            }
            finally
            {
                StartVeyon(log);
            }
        }

        private static void ValidateVeyonDirectory(string veyonDir)
        {
            if (string.IsNullOrWhiteSpace(veyonDir) ||
                !File.Exists(Path.Combine(veyonDir, "veyon-core.dll")) ||
                !Directory.Exists(Path.Combine(veyonDir, "plugins")))
            {
                throw new InvalidOperationException("Не найдена папка Veyon. Укажите каталог с veyon-core.dll.");
            }
        }

        private static void StopVeyon(Action<string> log)
        {
            try
            {
                using var service = new ServiceController(VeyonServiceName);
                if (service.Status != ServiceControllerStatus.Stopped)
                {
                    log("Останавливаю VeyonService...");
                    service.Stop();
                    service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(25));
                }
            }
            catch (InvalidOperationException)
            {
                // VeyonService не установлен — это нормально для ПК только с Master.
            }
            catch (System.ServiceProcess.TimeoutException)
            {
                log("Служба VeyonService не остановилась за 25 секунд.");
            }

            foreach (var name in new[] { "veyon-master", "veyon-configurator", "veyon-worker", "veyon-server" })
            {
                foreach (var process in Process.GetProcessesByName(name))
                {
                    try
                    {
                        process.Kill();
                        process.WaitForExit(3000);
                    }
                    catch
                    {
                        // процесс уже завершился или недоступен
                    }
                    finally
                    {
                        process.Dispose();
                    }
                }
            }

            Thread.Sleep(1000);
        }

        private static void StartVeyon(Action<string> log)
        {
            try
            {
                using var service = new ServiceController(VeyonServiceName);
                if (service.Status == ServiceControllerStatus.Stopped)
                {
                    log("Запускаю VeyonService...");
                    service.Start();
                    service.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(25));
                }
            }
            catch (InvalidOperationException)
            {
                // служба не установлена
            }
            catch (System.ServiceProcess.TimeoutException)
            {
                log("Служба VeyonService не запустилась за 25 секунд.");
            }
        }

        private static void ConfigureFilesFirewall(bool add, Action<string> log)
        {
            RunNetsh("advfirewall firewall delete rule name=\"NetGuardFiles-TCP\"", false);
            if (add)
            {
                RunNetsh($"advfirewall firewall add rule name=\"NetGuardFiles-TCP\" dir=in action=allow protocol=TCP localport={FilesPort} remoteip=localsubnet profile=any", true);
                log($"Правило брандмауэра TCP {FilesPort} создано.");
            }
            else
            {
                log("Правило брандмауэра TCP 47010 удалено.");
            }
        }

        private static void RunNetsh(string arguments, bool throwOnError)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "netsh.exe",
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };

            using var process = Process.Start(startInfo);
            if (process == null)
            {
                if (throwOnError)
                {
                    throw new InvalidOperationException("Не удалось запустить netsh.exe.");
                }
                return;
            }

            process.WaitForExit(15000);
            if (throwOnError && process.ExitCode != 0)
            {
                throw new InvalidOperationException("netsh завершился с ошибкой " + process.ExitCode);
            }
        }

        private static void ApplyMasterPassword(string password, Action<string> log)
        {
            using var key = Registry.LocalMachine.CreateSubKey(NetGuardRegistryPath);
            if (key == null)
            {
                throw new InvalidOperationException("Не удалось открыть HKLM\\SOFTWARE\\NetGuard.");
            }

            if (!string.IsNullOrEmpty(password))
            {
                key.SetValue("MasterPassword", EncodePassword(password), RegistryValueKind.String);
                key.SetValue("MasterPasswordEnabled", 1, RegistryValueKind.DWord);
                log("Пароль Veyon Master сохранён, защита включена.");
                return;
            }

            var existing = key.GetValue("MasterPassword") as string;
            if (string.IsNullOrEmpty(existing))
            {
                key.SetValue("MasterPasswordEnabled", 0, RegistryValueKind.DWord);
                log("Пароль не задан — защита Master выключена до настройки в конфигураторе.");
            }
            else
            {
                log("Существующий пароль Veyon Master сохранён.");
            }
        }

        private static void RemoveMasterPassword(Action<string> log)
        {
            using var key = Registry.LocalMachine.OpenSubKey(NetGuardRegistryPath, writable: true);
            if (key == null)
            {
                return;
            }

            key.DeleteValue("MasterPassword", false);
            key.DeleteValue("MasterPasswordEnabled", false);
            key.DeleteValue("MasterPasswordMaxAttempts", false);
            log("Пароль Veyon Master удалён.");
        }

        private static void VerifyPlugins(string veyonDir, IReadOnlyList<PluginInfo> plugins, Action<string> log)
        {
            var cli = Path.Combine(veyonDir, "veyon-cli.exe");
            if (!File.Exists(cli))
            {
                return;
            }

            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = cli,
                    Arguments = "plugin show",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };

                using var process = Process.Start(startInfo);
                if (process == null)
                {
                    return;
                }

                var output = process.StandardOutput.ReadToEnd();
                process.WaitForExit(10000);

                foreach (var plugin in plugins)
                {
                    if (output.IndexOf(plugin.PluginShowName, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        log("Внимание: Veyon не показал плагин " + plugin.PluginShowName + ".");
                    }
                }
            }
            catch
            {
                // проверка необязательна
            }
        }

        private static string EncodePassword(string password)
        {
            var salt = new byte[16];
            using (var random = new RNGCryptoServiceProvider())
            {
                random.GetBytes(salt);
            }

            var passwordBytes = Encoding.UTF8.GetBytes(password);
            var value = new byte[salt.Length + passwordBytes.Length];
            Buffer.BlockCopy(salt, 0, value, 0, salt.Length);
            Buffer.BlockCopy(passwordBytes, 0, value, salt.Length, passwordBytes.Length);

            using (var sha = SHA256.Create())
            {
                for (var i = 0; i < 100000; ++i)
                {
                    var input = new byte[value.Length + salt.Length];
                    Buffer.BlockCopy(value, 0, input, 0, value.Length);
                    Buffer.BlockCopy(salt, 0, input, value.Length, salt.Length);
                    value = sha.ComputeHash(input);
                }
            }

            return ToHex(salt) + ":" + ToHex(value);
        }

        private static byte[] ReadManifestResource(string name)
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
            if (stream == null)
            {
                throw new InvalidOperationException("В установщике отсутствует встроенный файл " + name);
            }

            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return memory.ToArray();
        }

        private static string RunProcessForOutput(string fileName, string arguments)
        {
            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = fileName,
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
                if (process.WaitForExit(10000) == false)
                {
                    try { process.Kill(); } catch { }
                    return string.Empty;
                }

                return output + " " + error;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string FindVersionText(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            var match = Regex.Match(text, @"(?<!\d)(\d+)\.(\d+)\.(\d+)(?:\.(\d+))?");
            return match.Success ? match.Value : string.Empty;
        }

        private static Version ParseVersion(string text)
        {
            var versionText = FindVersionText(text);
            if (string.IsNullOrEmpty(versionText))
            {
                return null;
            }

            return Version.TryParse(versionText, out var version) ? version : null;
        }

        private static string GetVeyonVersionFromUninstallRegistry()
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                    using var uninstall = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                    if (uninstall == null)
                    {
                        continue;
                    }

                    foreach (var subKeyName in uninstall.GetSubKeyNames())
                    {
                        using var subKey = uninstall.OpenSubKey(subKeyName);
                        var displayName = Convert.ToString(subKey?.GetValue("DisplayName"));
                        if (displayName == null ||
                            displayName.IndexOf("Veyon", StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            continue;
                        }

                        var version = FindVersionText(Convert.ToString(subKey.GetValue("DisplayVersion")));
                        if (string.IsNullOrEmpty(version) == false)
                        {
                            return version;
                        }
                    }
                }
                catch
                {
                    // try next registry view
                }
            }

            return string.Empty;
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

        private static string ToHex(byte[] bytes)
        {
            return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
        }
    }
}
