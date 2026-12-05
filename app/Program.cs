using System;
using System.Threading;
using System.Windows.Forms;

namespace OpenStalkBridge
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            using var mutex = new Mutex(true, "OpenStalkBridge.SingleInstance", out bool first);
            if (!first)
            {
                MessageBox.Show("OpenStalk Bridge is already running (check the system tray).", "OpenStalk Bridge");
                return;
            }

            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += (s, e) => Log.Write("UI error: " + e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Write("Fatal: " + e.ExceptionObject);
            Application.Run(new MainForm());
        }
    }
}
