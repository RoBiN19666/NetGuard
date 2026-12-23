using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Security.Principal;
using System.Windows.Forms;

namespace NetGuard.Installer
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            var preview = args.Any(a => string.Equals(a, "--preview", StringComparison.OrdinalIgnoreCase));

            if (!preview && !IsAdministrator())
            {
                Elevate(args);
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(preview));
        }

        private static bool IsAdministrator()
        {
            try
            {
                using var identity = WindowsIdentity.GetCurrent();
                var principal = new WindowsPrincipal(identity);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }

        private static void Elevate(string[] args)
        {
            try
            {
                var arguments = string.Join(" ", args.Select(a => a.Contains(" ") ? "\"" + a + "\"" : a));
                var startInfo = new ProcessStartInfo
                {
                    FileName = Application.ExecutablePath,
                    UseShellExecute = true,
                    Verb = "runas",
                    Arguments = arguments
                };
                Process.Start(startInfo);
            }
            catch (Win32Exception exception) when (exception.NativeErrorCode == 1223)
            {
                MessageBox.Show("Запуск от имени администратора отменён.", "NetGuard",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception exception)
            {
                MessageBox.Show("Не удалось запросить права администратора:\r\n" + exception.Message,
                    "NetGuard", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
