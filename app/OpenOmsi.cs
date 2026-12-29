using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace OpenStalkBridge
{
    /// <summary>
    /// openOMSI starts without any plugin until the player allows them: a new installation has "Disable plugins"
    /// (Settings, General, Online) on. The stalk then does nothing in the game and nothing says why, so the app reads that
    /// setting, warns, and can switch it for the player - only when asked, because it is openOMSI's setting and it applies
    /// to all of its plugins.
    /// </summary>
    public static class OpenOmsi
    {
        public sealed class State
        {
            public bool Found { get; set; }
            /// <summary>openOMSI would start without our plugin.</summary>
            public bool PluginsOff { get; set; }
            /// <summary>There is a settings file to change. Without one (openOMSI never set up) the file is left alone:
            /// openOMSI takes a missing file as its first start and then sets itself up for the PC.</summary>
            public bool CanFix { get; set; }
        }

        private const string Key = "disable_plugins";
        private static readonly string[] OwnNames = { "openstalk_omsi.opl", "openstalk_omsi" };

        /// <summary>folder = where openOMSI is installed (null: not known).</summary>
        public static State Check(string? folder)
        {
            var st = new State();
            try
            {
                if (string.IsNullOrEmpty(folder) || !IsInstalled(folder)) return st;
                st.Found = true;
                string? dir = SettingsFolder(folder);
                if (dir == null) return st;
                string cfg = Path.Combine(dir, "settings.cfg"), off = Path.Combine(dir, "plugins-off.txt");
                bool have = File.Exists(cfg);
                bool all = !have || PluginsDisabled(File.ReadAllLines(cfg));
                bool own = File.Exists(off) && Array.Exists(File.ReadAllLines(off), IsOwn);
                st.PluginsOff = all || own;
                st.CanFix = st.PluginsOff && have;
            }
            catch { }   // the file is being written, or no access: say nothing rather than something wrong
            return st;
        }

        /// <summary>Allows plugins in openOMSI's settings. openOMSI and its launcher must be closed: they would write the old value back.</summary>
        public static void AllowPlugins(string folder)
        {
            string dir = SettingsFolder(folder) ?? throw new IOException("openOMSI's settings folder was not found");
            string cfg = Path.Combine(dir, "settings.cfg"), off = Path.Combine(dir, "plugins-off.txt");
            var utf8 = new UTF8Encoding(false);
            if (File.Exists(cfg))
            {
                string old = File.ReadAllText(cfg);
                var lines = old.Split('\n');
                bool changed = false;
                for (int i = 0; i < lines.Length; i++)
                    if (IsKey(lines[i], out string value) && IsOn(value)) { lines[i] = Key + "=0" + (lines[i].EndsWith("\r", StringComparison.Ordinal) ? "\r" : ""); changed = true; }
                if (changed) Replace(cfg, string.Join("\n", lines), utf8);
            }
            if (File.Exists(off))
            {
                var lines = new List<string>(File.ReadAllLines(off));
                if (lines.RemoveAll(IsOwn) > 0) Replace(off, string.Join("\n", lines) + "\n", utf8);
            }
        }

        /// <summary>Written beside the file first, so a crash never leaves half a settings file.</summary>
        private static void Replace(string path, string text, Encoding enc)
        {
            string tmp = path + ".openstalk.tmp";
            File.WriteAllText(tmp, text, enc);
            File.Move(tmp, path, true);
        }

        private static bool IsInstalled(string folder) =>
            Directory.Exists(folder) && Directory.GetFiles(folder, "*.exe").Length > 0
            && Array.Exists(Directory.GetFiles(folder, "*.exe"), f => Path.GetFileName(f).StartsWith("openomsi", StringComparison.OrdinalIgnoreCase));

        // the last line of the file counts, as in openOMSI; a file without the line is an older one: plugins on
        private static bool PluginsDisabled(string[] lines)
        {
            bool off = false;
            foreach (string l in lines) if (IsKey(l, out string v)) off = IsOn(v);
            return off;
        }

        private static bool IsKey(string line, out string value)
        {
            value = "";
            string l = line.Trim().TrimStart('\uFEFF');
            int i = l.IndexOf('=');
            if (i < 0 || l.StartsWith("#", StringComparison.Ordinal) || l.StartsWith(";", StringComparison.Ordinal)) return false;
            if (!l.Substring(0, i).Trim().Equals(Key, StringComparison.OrdinalIgnoreCase)) return false;
            value = l.Substring(i + 1).Trim();
            return true;
        }

        private static bool IsOn(string v) => v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase)
            || v.Equals("on", StringComparison.OrdinalIgnoreCase) || v.Equals("yes", StringComparison.OrdinalIgnoreCase);

        private static bool IsOwn(string line) => Array.Exists(OwnNames, n => n.Equals(line.Trim(), StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Folders whose "Vehicles" openOMSI also reads: the OMSI 2 folder it was set up with, and its own content folder
        /// (mods). folder = where openOMSI is installed.
        /// </summary>
        public static List<string> ContentFolders(string? folder)
        {
            var l = new List<string>();
            if (string.IsNullOrEmpty(folder)) return l;
            try
            {
                string? own = Environment.GetEnvironmentVariable("OMSI_CONTENT");
                string cfg = Path.Combine(folder, "openomsi-folders.cfg");
                if (string.IsNullOrEmpty(own) && File.Exists(cfg)) own = FolderLine(cfg, "content") is string c ? Path.Combine(folder, c) : null;
                l.Add(string.IsNullOrEmpty(own) ? Path.Combine(folder, "content") : own);
                string? dir = SettingsFolder(folder);
                string set = dir == null ? "" : Path.Combine(dir, "launcher.json");
                if (File.Exists(set))
                {
                    using var j = System.Text.Json.JsonDocument.Parse(File.ReadAllText(set));
                    if (j.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object && j.RootElement.TryGetProperty("root", out var r)
                        && r.ValueKind == System.Text.Json.JsonValueKind.String && r.GetString() is string root && root.Length > 0) l.Add(root);
                }
            }
            catch { }
            return l;
        }

        private static string? FolderLine(string cfg, string key)
        {
            foreach (string raw in File.ReadAllLines(cfg))
            {
                string t = raw.Split('#')[0].Trim();
                int i = t.IndexOf('=');
                if (i < 0 || !t.Substring(0, i).Trim().Equals(key, StringComparison.OrdinalIgnoreCase)) continue;
                string v = t.Substring(i + 1).Trim().Trim('"');
                if (v.Length > 0) return v;
            }
            return null;
        }

        /// <summary>Like openOMSI: OMSI_USER_DIR, then "settings = ..." in openomsi-folders.cfg beside the program, then ~/.openomsi.</summary>
        private static string? SettingsFolder(string folder)
        {
            string? env = Environment.GetEnvironmentVariable("OMSI_USER_DIR");
            if (!string.IsNullOrEmpty(env)) return env;
            string cfg = Path.Combine(folder, "openomsi-folders.cfg");
            if (File.Exists(cfg) && FolderLine(cfg, "settings") is string own) return Path.Combine(folder, own);
            string? home = Environment.GetEnvironmentVariable("HOME") ?? Environment.GetEnvironmentVariable("USERPROFILE");
            return string.IsNullOrEmpty(home) ? null : Path.Combine(home, ".openomsi");
        }
    }
}
