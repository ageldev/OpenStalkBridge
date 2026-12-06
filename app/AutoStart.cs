using System;
using System.Windows.Forms;
using Microsoft.Win32;

namespace OpenStalkBridge
{
    /// <summary>"Start with Windows" via HKCU\...\Run (same value the installer writes).</summary>
    public static class AutoStart
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "OpenStalkBridge";

        public static bool IsEnabled()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey, false);
                return key?.GetValue(ValueName) is string;
            }
            catch
            {
                return false;
            }
        }

        public static void Set(bool enabled)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RunKey, true) ?? Registry.CurrentUser.CreateSubKey(RunKey);
                if (enabled) key.SetValue(ValueName, "\"" + Application.ExecutablePath + "\" --minimized");
                else key.DeleteValue(ValueName, false);
                Log.Write("Start with Windows: " + (enabled ? "on" : "off"));
            }
            catch (Exception ex)
            {
                Log.Write("Could not change start with Windows: " + ex.Message);
            }
        }

        /// <summary>Language picked in the installer (en / tr / de / zh), or "" if not installed with Setup.</summary>
        public static string InstallerLanguage()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\OpenStalkBridge", false);
                return key?.GetValue("Language") as string ?? "";
            }
            catch
            {
                return "";
            }
        }
    }
}
