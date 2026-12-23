using System;
using System.Windows.Forms;

namespace NetGuard.ConsoleApp
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            }
            catch (Exception exception)
            {
                MessageBox.Show(
                    "Не удалось запустить консоль NetGuard:\r\n\r\n" + exception,
                    "NetGuard",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }
    }
}
