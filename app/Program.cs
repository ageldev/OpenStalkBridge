using System;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace OpenStalkBridge
{
    internal static class Program
    {
        /// <summary>Signaled by a second launch so the running instance shows its window.</summary>
        internal const string ShowEventName = "OpenStalkBridge.ShowWindow";

        [STAThread]
        private static void Main(string[] args)
        {
            // "--restart": started by the running copy (e.g. as administrator), which is closing: wait for it
            bool restart = args.Any(a => string.Equals(a, "--restart", StringComparison.OrdinalIgnoreCase));
            Mutex mutex;
            bool first;
            try
            {
                mutex = new Mutex(false, "OpenStalkBridge.SingleInstance");
                try { first = mutex.WaitOne(restart ? 15000 : 0); }
                catch (AbandonedMutexException) { first = true; }   // the old copy closed without letting go
            }
            catch (UnauthorizedAccessException)
            {
                // the running copy is an administrator one: a normal copy may not even open its mutex
                MessageBox.Show("OpenStalk Bridge is already running as administrator (check the system tray).", "OpenStalk Bridge");
                return;
            }
            using var mutexScope = mutex;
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
