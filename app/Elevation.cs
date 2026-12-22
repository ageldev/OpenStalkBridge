using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace OpenStalkBridge
{
    /// <summary>
    /// Windows blocks keys sent by a normal program to a program that runs as administrator (UIPI). AC EVO is driven by
    /// keys, so when the game runs as administrator, OpenStalk has to run as administrator too.
    /// </summary>
    public static class Elevation
    {
        private static bool? _self;

        /// <summary>OpenStalk itself runs as administrator.</summary>
        public static bool Self => _self ??= IsElevated(GetCurrentProcess(), out _) ?? false;

        /// <summary>
        /// The process runs as administrator: true / false, or null if unknown. A normal program may not open the
        /// token of an elevated one: "access denied" there also means elevated.
        /// </summary>
        public static bool? IsElevated(Process p)
        {
            IntPtr h = IntPtr.Zero;
            try
            {
                h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, p.Id);
                if (h == IntPtr.Zero) return null;
                bool? r = IsElevated(h, out int err);
                if (r == null && err == 5 && !Self) return true;   // access denied: elevated
                return r;
            }
            catch { return null; }
            finally { if (h != IntPtr.Zero) CloseHandle(h); }
        }

        private static bool? IsElevated(IntPtr process, out int error)
        {
            error = 0;
            if (!OpenProcessToken(process, TOKEN_QUERY, out IntPtr token)) { error = Marshal.GetLastWin32Error(); return null; }
            try
            {
                int size = Marshal.SizeOf<int>();
                IntPtr buf = Marshal.AllocHGlobal(size);
                try
                {
                    if (!GetTokenInformation(token, TokenElevation, buf, size, out _)) return null;
                    return Marshal.ReadInt32(buf) != 0;
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            finally { CloseHandle(token); }
        }

        /// <summary>Starts OpenStalk again as administrator (Windows asks). False if the user said no.</summary>
        public static bool RestartAsAdmin()
        {
            try
            {
                Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--restart")
                {
                    UseShellExecute = true,
                    Verb = "runas",
                });
                return true;
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return false; }   // UAC: No
            catch (Exception ex) { Log.Write("Restart as administrator failed: " + ex.Message); return false; }
        }

        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        private const uint TOKEN_QUERY = 0x0008;
        private const int TokenElevation = 20;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr h);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool GetTokenInformation(IntPtr token, int cls, IntPtr info, int length, out int returned);
    }
}
