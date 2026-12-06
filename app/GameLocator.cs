using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace OpenStalkBridge
{
    /// <summary>Finds ETS2 / ATS in all Steam libraries and installs the plugin.</summary>
    public static class GameLocator
    {
        public const string Ets2Folder = "Euro Truck Simulator 2";
        public const string AtsFolder = "American Truck Simulator";
        public const string PluginDll = "openstalk_plugin.dll";
        public const string InputsFile = "openstalk_inputs.txt";
        public const string InputsVersionMarker = "openstalk-inputs v4";

        public static List<string> SteamLibraries()
        {
            var libs = new List<string>();
            string? steam = null;
            try
            {
                steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string
                        ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string;
            }
            catch { }
            if (string.IsNullOrEmpty(steam)) return libs;
            steam = steam.Replace('/', '\\');
            libs.Add(steam);

            string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
            try
            {
                if (File.Exists(vdf))
                {
                    foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                    {
                        string p = m.Groups[1].Value.Replace("\\\\", "\\");
                        if (!libs.Exists(x => string.Equals(x.TrimEnd('\\'), p.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)))
                            libs.Add(p);
                    }
                }
            }
            catch (Exception ex) { Log.Write("libraryfolders.vdf: " + ex.Message); }
            return libs;
        }

        /// <summary>Returns the game root folder (contains bin\win_x64) or null.</summary>
        public static string? FindGame(string folderName)
        {
            foreach (string lib in SteamLibraries())
            {
                string root = Path.Combine(lib, "steamapps", "common", folderName);
                if (Directory.Exists(Path.Combine(root, "bin", "win_x64"))) return root;
            }
            return null;
        }

        /// <summary>Accepts a game root or the path of eurotrucks2.exe / amtrucks.exe.</summary>
        public static string? RootFromExe(string path)
        {
            if (File.Exists(path))
            {
                // <root>\bin\win_x64\eurotrucks2.exe
                var dir = new DirectoryInfo(Path.GetDirectoryName(path) ?? "");
                if (dir.Parent?.Parent != null) return dir.Parent.Parent.FullName;
            }
            return Directory.Exists(Path.Combine(path, "bin", "win_x64")) ? path : null;
        }

        public static string PluginSourceDir => Path.Combine(AppContext.BaseDirectory, "plugin");

        /// <summary>Plugin state of one game, for the setup card on the dashboard.</summary>
        public sealed class GameStatus
        {
            public bool Found { get; set; }        // game folder known
            public bool Installed { get; set; }    // our DLL is in its plugins folder
            public bool Current { get; set; }      // ...and it is the same DLL this app ships
        }

        /// <summary>Finds the game (Steam libraries, then the last folder the user picked) and checks the plugin.</summary>
        public static GameStatus Check(string folderName, string exeName, string? lastGamePath)
        {
            var st = new GameStatus();
            string? root = FindGame(folderName);
            if (root == null && !string.IsNullOrEmpty(lastGamePath)
                && File.Exists(Path.Combine(lastGamePath, "bin", "win_x64", exeName)))
                root = lastGamePath;
            if (root == null) return st;
            st.Found = true;
            try
            {
                string dll = Path.Combine(root, "bin", "win_x64", "plugins", PluginDll);
                st.Installed = File.Exists(dll);
                string src = Path.Combine(PluginSourceDir, PluginDll);
                if (st.Installed && File.Exists(src))
                {
                    var a = new FileInfo(dll);
                    var b = new FileInfo(src);
                    st.Current = a.Length == b.Length && File.ReadAllBytes(dll).AsSpan().SequenceEqual(File.ReadAllBytes(src));
                }
                else st.Current = st.Installed;   // nothing to compare with (portable dev build)
            }
            catch { /* locked or no access: treat as unknown = not current */ }
            return st;
        }

        public static string Install(string gameRoot)
        {
            string src = Path.Combine(PluginSourceDir, PluginDll);
            if (!File.Exists(src)) throw new FileNotFoundException("Plugin DLL not found next to the app: " + src);
            string dest = Path.Combine(gameRoot, "bin", "win_x64", "plugins");
            Directory.CreateDirectory(dest);
            File.Copy(src, Path.Combine(dest, PluginDll), true);

            string inputsSrc = Path.Combine(PluginSourceDir, InputsFile);
            string inputsDest = Path.Combine(dest, InputsFile);
            // keep a user-edited inputs file, but upgrade files written by an older version
            if (File.Exists(inputsSrc))
            {
                bool outdated = File.Exists(inputsDest) && !File.ReadAllText(inputsDest).Contains(InputsVersionMarker);
                if (outdated) File.Copy(inputsDest, inputsDest + ".bak", true);
                if (!File.Exists(inputsDest) || outdated) File.Copy(inputsSrc, inputsDest, true);
            }
            return dest;
        }
    }
}
