using System;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace OpenStalkBridge
{
    internal static class Program
    {
        /// <summary>Signalled by a second launch so the running instance shows its window.</summary>
        internal const string ShowEventName = "OpenStalkBridge.ShowWindow";

        [STAThread]
        private static void Main(string[] args)
        {
            using var mutex = new Mutex(true, "OpenStalkBridge.SingleInstance", out bool first);
            if (!first)
            {
                // already running (maybe hidden in the tray): ask it to show itself
                try
                {
                    using var ev = EventWaitHandle.OpenExisting(ShowEventName);
                    ev.Set();
                }
                catch
                {
                    MessageBox.Show("OpenStalk Bridge is already running (check the system tray).", "OpenStalk Bridge");
                }
                return;
            }

            bool minimized = args.Any(a => string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));

            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += (s, e) => Log.Write("UI error: " + e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Write("Fatal: " + e.ExceptionObject);
            Application.Run(new MainForm(minimized));
        }
    }
}
