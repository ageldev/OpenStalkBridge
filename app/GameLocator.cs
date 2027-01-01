using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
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
        public const string InputsVersionMarker = "openstalk-inputs v6";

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

        /// <summary>
        /// Returns the game root folder (contains bin\win_x64\&lt;exe&gt;) or null. The exe has to be there: when Steam
        /// uninstalls a game it leaves the files it did not install (our plugin in bin\win_x64\plugins), so the folder alone
        /// would still look like an installed game.
        /// </summary>
        public static string? FindGame(string folderName)
        {
            string exe = folderName == AtsFolder ? "amtrucks.exe" : "eurotrucks2.exe";
            foreach (string lib in SteamLibraries())
            {
                string root = Path.Combine(lib, "steamapps", "common", folderName);
                if (File.Exists(Path.Combine(root, "bin", "win_x64", exe))) return root;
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

        // Compared byte by byte once, then only again when one of the two files was written.
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string Stamp, bool Same)> _same = new();
        private static bool SameFile(string one, string two)
        {
            var a = new FileInfo(one); var b = new FileInfo(two);
            if (a.Length != b.Length) return false;
            string key = one + "|" + two, stamp = a.Length + ":" + a.LastWriteTimeUtc.Ticks + ":" + a.CreationTimeUtc.Ticks + "|" + b.LastWriteTimeUtc.Ticks + ":" + b.CreationTimeUtc.Ticks;
            if (_same.TryGetValue(key, out var was) && was.Stamp == stamp) return was.Same;
            bool same = File.ReadAllBytes(one).AsSpan().SequenceEqual(File.ReadAllBytes(two));
            _same[key] = (stamp, same);
            return same;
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
                    st.Current = SameFile(dll, src);
                }
                else st.Current = st.Installed;   // nothing to compare with (portable dev build)
            }
            catch { /* locked or no access: treat as unknown = not current */ }
            return st;
        }

        // ---------------------------------------------------------------- BeamNG.drive
        public const string BeamNgModZip = "OpenStalkBridge_BeamNG.zip";

        /// <summary>BeamNG's user folder (the one with "mods" in it), or null when BeamNG was never started.</summary>
        public static string? BeamNgUserFolder()
        {
            try
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                // 0.38 and newer: %LOCALAPPDATA%\BeamNG\BeamNG.drive\current
                string cur = Path.Combine(local, "BeamNG", "BeamNG.drive", "current");
                if (Directory.Exists(cur)) return cur;
                // older: %LOCALAPPDATA%\BeamNG.drive\<version>
                string old = Path.Combine(local, "BeamNG.drive");
                if (Directory.Exists(old))
                {
                    var newest = Directory.GetDirectories(old)
                        .Select(d => (Dir: d, Ok: Version.TryParse(Path.GetFileName(d), out var v), V: v))
                        .Where(x => x.Ok && x.V != null).OrderByDescending(x => x.V).Select(x => x.Dir).FirstOrDefault();
                    if (newest != null) return newest;
                    if (Directory.Exists(Path.Combine(old, "mods"))) return old;
                }
                string docs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "BeamNG.drive");
                if (Directory.Exists(Path.Combine(docs, "mods"))) return docs;
            }
            catch (Exception ex) { Log.Write("BeamNG user folder: " + ex.Message); }
            return null;
        }

        public static string? BeamNgModsFolder() { var u = BeamNgUserFolder(); return u == null ? null : Path.Combine(u, "mods"); }

        /// <summary>BeamNG.drive is running (process name BeamNG.drive.x64 and similar).</summary>
        public static bool BeamNgRunning()
        {
            try
            {
                bool found = false;
                foreach (var p in Process.GetProcesses())
                {
                    try { if (p.ProcessName.StartsWith("BeamNG.drive", StringComparison.OrdinalIgnoreCase)) found = true; }
                    catch { }
                    finally { p.Dispose(); }
                }
                return found;
            }
            catch { return false; }
        }

        public static GameStatus CheckBeamNg()
        {
            var st = new GameStatus();
            string? mods = BeamNgModsFolder();
            if (mods == null) return st;
            st.Found = true;
            try
            {
                string dest = Path.Combine(mods, BeamNgModZip);
                string src = Path.Combine(PluginSourceDir, BeamNgModZip);
                st.Installed = File.Exists(dest);
                st.Current = st.Installed && (!File.Exists(src)
                    || SameFile(dest, src));
            }
            catch { }
            return st;
        }

        /// <summary>Copies the BeamNG mod zip into BeamNG's mods folder. Returns the path, or null when BeamNG was not found.</summary>
        public static string? InstallBeamNg()
        {
            string src = Path.Combine(PluginSourceDir, BeamNgModZip);
            if (!File.Exists(src)) throw new FileNotFoundException("BeamNG mod not found next to the app: " + src);
            string? mods = BeamNgModsFolder();
            if (mods == null) return null;
            Directory.CreateDirectory(mods);
            string dest = Path.Combine(mods, BeamNgModZip);
            File.Copy(src, dest, true);
            return dest;
        }

        // ---------------------------------------------------------------- OMSI 2 / openOMSI
        public const string OmsiFolder = "OMSI 2";
        public const string OmsiDll = "openstalk_omsi.dll";
        public const string OmsiOpl = "openstalk_omsi.opl";
        public static string OmsiSourceDir => Path.Combine(PluginSourceDir, "omsi");

        /// <summary>OMSI 2 folder: the one chosen by hand (openOMSI, non-Steam copies) or the Steam one.</summary>
        public static string? FindOmsi(string? chosen)
        {
            if (!string.IsNullOrEmpty(chosen) && Directory.Exists(chosen)) return chosen;
            foreach (string lib in SteamLibraries())
            {
                string root = Path.Combine(lib, "steamapps", "common", OmsiFolder);
                if (File.Exists(Path.Combine(root, "Omsi.exe"))) return root;
            }
            return null;
        }

        /// <summary>
        /// The .opl OMSI reads: the one shipped with the app, plus the trigger names the user typed for "Game control"
        /// in the OMSI layout and the keys and switches the installed buses use. OMSI only passes what is listed here to the plugin.
        /// </summary>
        public static string BuildOmsiOpl(IEnumerable<string> extraTriggers, int maxVars = OmsiMaxVars)
        {
            // with hundreds of buses this takes a while and it is asked for every few seconds: kept until something it depends on changes
            var extra = new List<string>(extraTriggers);
            var of = OmsiBusList;
            string key = maxVars + "|" + File.GetLastWriteTimeUtc(Path.Combine(OmsiSourceDir, OmsiOpl)).Ticks + "|" + string.Join("|", extra);
            lock (_opls)
            {
                if (!ReferenceEquals(of, _oplsOf)) { _opls.Clear(); _oplsOf = of; }
                if (_opls.TryGetValue(key, out string? had)) return had;
            }
            string made = MakeOmsiOpl(extra, maxVars);
            lock (_opls)
            {
                if (_opls.Count > 20) _opls.Clear();
                if (ReferenceEquals(of, _oplsOf) && ReferenceEquals(of, OmsiBusList)) _opls[key] = made;
            }
            return made;
        }
        private static readonly Dictionary<string, string> _opls = new();
        private static OmsiBuses? _oplsOf;

        private static string MakeOmsiOpl(IEnumerable<string> extraTriggers, int maxVars)
        {
            var lines = new List<string>(File.ReadAllLines(Path.Combine(OmsiSourceDir, OmsiOpl)));
            var buses = OmsiBusList;
            if (buses != null)
            {
                lines = OmsiOplVars(lines, buses.ExtraVars(), buses.AnyBusHas, buses.List.Count, maxVars, buses.HowMany);
            }
            int at = lines.FindIndex(l => l.Trim().Equals("[triggers]", StringComparison.OrdinalIgnoreCase));
            if (at < 0 || at + 1 >= lines.Count || !int.TryParse(lines[at + 1].Trim(), out int count)) return string.Join("\r\n", lines) + "\r\n";
            var have = new HashSet<string>(lines.GetRange(at + 2, Math.Min(count, lines.Count - at - 2)).ConvertAll(x => x.Trim()), StringComparer.OrdinalIgnoreCase);
            var add = new List<string>();
            foreach (string t in extraTriggers)
            {
                string n = (t ?? "").Trim();
                if (n.Length == 0 || n.Length > 64 || n.Contains(':') || n.Contains(';') || n.Contains(' ')) continue;
                if (have.Add(n)) add.Add(n);
                if (!n.EndsWith("_off", StringComparison.OrdinalIgnoreCase) && have.Add(n + "_off")) add.Add(n + "_off");   // what a held "Game control" runs when let go
            }
            if (buses != null) foreach (string n in buses.ExtraTriggers()) if (n.Length < 64 && n.IndexOf(':') < 0 && n.IndexOf(';') < 0 && n.IndexOf(' ') < 0 && have.Add(n)) add.Add(n);
            lines[at + 1] = (count + add.Count).ToString(System.Globalization.CultureInfo.InvariantCulture);
            lines.InsertRange(at + 2 + count, add);
            return string.Join("\r\n", lines).TrimEnd() + "\r\n";
        }

        /// <summary>The buses installed in the game (null until they have been read).</summary>
        internal static volatile OmsiBuses? OmsiBusList;
        /// <summary>What the running game loaded, when buses were read while it runs (null: the same as the list would be now).</summary>
        internal static volatile string? OmsiLoadedOpl;
        /// <summary>What was written for the next start of the game while it ran with OmsiLoadedOpl.</summary>
        internal static volatile string? OmsiNextOpl;
        /// <summary>The names in one section of a plugin list.</summary>
        internal static HashSet<string> OplNames(string opl, string section)
        {
            var lines = new List<string>(opl.Split('\n')).ConvertAll(x => x.Trim());
            int at = lines.IndexOf(section);
            return new HashSet<string>(at < 0 || at + 1 >= lines.Count || !int.TryParse(lines[at + 1], out int n) ? new List<string>() : lines.GetRange(at + 2, Math.Min(n, lines.Count - at - 2)), StringComparer.OrdinalIgnoreCase);
        }
        /// <summary>
        /// The app was started after the game: whether the running plugin has another list than the one that is in place now. It
        /// writes how many names it read into its log when it starts.
        /// </summary>
        internal static bool OmsiListIsOld(string root)
        {
            try
            {
                using var f = new FileStream(Path.Combine(root, "plugins", "openstalk_omsi.log"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var b = new byte[2048];
                var m = System.Text.RegularExpressions.Regex.Match(System.Text.Encoding.ASCII.GetString(b, 0, f.Read(b, 0, b.Length)), @"started \((\d+) variables, (\d+) triggers\)");
                if (!m.Success) return false;
                string opl = File.ReadAllText(Path.Combine(root, "plugins", OmsiOpl));
                string Count(string section) => System.Text.RegularExpressions.Regex.Match(opl, @"(?m)^\[" + section + @"\]\s*(\d+)\s*$").Groups[1].Value;
                string v = Count("varlist"), t = Count("triggers");
                return v.Length > 0 && t.Length > 0 && (v != m.Groups[1].Value || t != m.Groups[2].Value);
            }
            catch { return false; }
        }
        /// <summary>The variables the installed plugin asks the game for.</summary>
        public static List<string> OmsiAskedVars()
        {
            var lines = new List<string>((OmsiLoadedOpl ?? BuildOmsiOpl(Array.Empty<string>())).Split('\n')).ConvertAll(x => x.Trim());
            int at = lines.IndexOf("[varlist]");
            return at < 0 || !int.TryParse(lines[at + 1], out int n) ? new List<string>() : lines.GetRange(at + 2, Math.Min(n, lines.Count - at - 2));
        }
        /// <summary>The keys the installed plugin can press.</summary>
        public static List<string> OmsiAskedKeys()
        {
            var lines = new List<string>((OmsiLoadedOpl ?? BuildOmsiOpl(Array.Empty<string>())).Split('\n')).ConvertAll(x => x.Trim());
            int at = lines.IndexOf("[triggers]");
            return at < 0 || !int.TryParse(lines[at + 1], out int n) ? new List<string>() : lines.GetRange(at + 2, Math.Min(n, lines.Count - at - 2));
        }
        public const int OmsiMaxVars = 100;   // other plugin authors report that OMSI 2 ignores what comes after the 100th
        /// <summary>openOMSI has no such limit.</summary>
        private static int MaxVarsFor(string root)
        {
            try { return Array.Exists(Directory.GetFiles(root, "*.exe"), f => Path.GetFileName(f).StartsWith("openomsi", StringComparison.OrdinalIgnoreCase)) && !File.Exists(Path.Combine(root, "Omsi.exe")) ? 400 : OmsiMaxVars; }
            catch { return OmsiMaxVars; }
        }

        private static readonly System.Text.RegularExpressions.Regex StartLock = new System.Text.RegularExpressions.Regex("^(?!cp_).*fahr(ts?)?sperre$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        private static readonly System.Text.RegularExpressions.Regex OmsiCore = new System.Text.RegularExpressions.Regex("^(Velocity|elec_|bremse_|door|PAX_|lights_|haltewunsch|cockpit_gang|antrieb_getr|cp_schluessel)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        private static readonly string[] OmsiMust = { "Throttle", "door_20h_sw", "C2_Bremse_Haltestellenbremse", "vis_Tuersteuerung", "door_freigabe" };
        private static readonly string[] OmsiSpare = { "haltewunsch_4", "PAX_Exit5_Req", "PAX_Entry1_Open", "in_front_door_lock_button" };

        /// <summary>
        /// Adds the lamps and switches the installed buses need to the variable list. When it gets longer than OMSI allows, the
        /// names none of the installed buses has make room (a bus installed later is read at the next start).
        /// </summary>
        internal static List<string> OmsiOplVars(List<string> lines, List<string> extra, Func<string, bool> used, int buses, int max, Func<string, int>? many = null)
        {
            int at = lines.FindIndex(l => l.Trim().Equals("[varlist]", StringComparison.OrdinalIgnoreCase));
            if (at < 0 || at + 1 >= lines.Count || !int.TryParse(lines[at + 1].Trim(), out int count) || buses == 0) return lines;
            var vars = lines.GetRange(at + 2, Math.Min(count, lines.Count - at - 2)).ConvertAll(x => x.Trim());
            var have = new HashSet<string>(vars, StringComparer.OrdinalIgnoreCase);
            var add = extra.FindAll(v => v.Length < 64 && v.IndexOf(';') < 0 && v.IndexOf('=') < 0 && have.Add(v));
            for (int i = vars.Count - 1; i >= 0 && vars.Count + add.Count > max; i--) if (!used(vars[i])) vars.RemoveAt(i);
            // still full: what the stop brake needs goes before what only few buses have a use for
            var must = add.FindAll(v => Array.IndexOf(OmsiMust, v) >= 0 || StartLock.IsMatch(v));
            foreach (string s in OmsiSpare) if (vars.Count + must.Count > max) vars.RemoveAll(v => v.Equals(s, StringComparison.OrdinalIgnoreCase));
            while (many != null && must.Count > 0 && vars.Count + must.Count > max)
            {
                string rare = must[0]; foreach (string v in must) if (many(v) <= many(rare)) rare = v;
                string? weak = null; foreach (string v in vars) if (!OmsiCore.IsMatch(v) && (weak == null || many(v) < many(weak))) weak = v;
                if (weak != null && many(weak) < many(rare)) vars.Remove(weak); else must.Remove(rare);
            }
            add.RemoveAll(must.Contains); add.InsertRange(0, must);
            if (vars.Count + add.Count > max) add.RemoveRange(Math.Max(0, max - vars.Count), add.Count - Math.Max(0, max - vars.Count));
            vars.AddRange(add);
            var o = lines.GetRange(0, at + 1);
            o.Add(vars.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
            o.AddRange(vars);
            o.AddRange(lines.GetRange(at + 2 + count, lines.Count - at - 2 - count));
            return o;
        }

        /// <summary>
        /// Every place the plugin has to go: OMSI 2 (chosen or Steam) and openOMSI, which loads plugins from its own
        /// folder (found while it runs, see OpenOmsiFolder).
        /// </summary>
        public static List<string> OmsiRoots(string? chosen, string? openOmsi)
        {
            var l = new List<string>();
            string? o = FindOmsi(chosen);
            if (o != null) l.Add(o);
            void Add(string? dir)
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
                if (!l.Exists(x => string.Equals(Path.GetFullPath(x).TrimEnd('\\'), Path.GetFullPath(dir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)))
                    l.Add(dir);
            }
            Add(openOmsi);
            Add(OpenOmsiDefaultFolder);   // where the openOMSI installer puts it
            return l;
        }

        /// <summary>openOMSI's standard install folder (%LOCALAPPDATA%\\Programs\\openOMSI); plugins go to its Plugins folder.</summary>
        public static string OpenOmsiDefaultFolder =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "openOMSI");

        /// <summary>The folder of a running openOMSI, or null.</summary>
        public static string? OpenOmsiFolder()
        {
            try
            {
                foreach (var p in Process.GetProcesses())
                {
                    try
                    {
                        if (p.ProcessName.StartsWith("openomsi", StringComparison.OrdinalIgnoreCase))
                        {
                            string? exe = p.MainModule?.FileName;
                            if (!string.IsNullOrEmpty(exe)) return Path.GetDirectoryName(exe);
                        }
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
            }
            catch { }
            return null;
        }

        /// <summary>Plugin state over every OMSI folder: found if any, installed / current only if all are.</summary>
        public static GameStatus CheckOmsi(string? chosen, string? openOmsi, IEnumerable<string> extraTriggers)
        {
            var roots = OmsiRoots(chosen, openOmsi);
            var st = new GameStatus { Found = roots.Count > 0, Installed = roots.Count > 0, Current = roots.Count > 0 };
            foreach (string r in roots)
            {
                var one = CheckOmsiAt(r, extraTriggers);
                st.Installed &= one.Installed;
                st.Current &= one.Current;
            }
            return st;
        }

        internal static GameStatus CheckOmsiAt(string root, IEnumerable<string> extraTriggers)
        {
            var st = new GameStatus { Found = true };
            try
            {
                string dll = Path.Combine(root, "plugins", OmsiDll);
                string opl = Path.Combine(root, "plugins", OmsiOpl);
                string src = Path.Combine(OmsiSourceDir, OmsiDll);
                st.Installed = File.Exists(dll) && File.Exists(opl);
                st.Current = st.Installed && (!File.Exists(src)
                    || (SameFile(dll, src)
                        && File.ReadAllText(opl) == BuildOmsiOpl(extraTriggers, MaxVarsFor(root))));
            }
            catch { }
            return st;
        }

        /// <summary>
        /// Brings only the plugin's list (which variables and keys it uses) up to date, where the plugin itself is the right one.
        /// The game reads that file once when it starts and does not keep it open, so this also works while it runs. Returns what
        /// the list was before, null when nothing had to be written.
        /// </summary>
        public static string? UpdateOmsiList(string root, IEnumerable<string> extraTriggers)
        {
            string dll = Path.Combine(root, "plugins", OmsiDll), opl = Path.Combine(root, "plugins", OmsiOpl), src = Path.Combine(OmsiSourceDir, OmsiDll);
            if (!File.Exists(dll) || !File.Exists(opl) || !File.Exists(src)) return null;
            if (!SameFile(dll, src)) return null;
            string was = File.ReadAllText(opl), now = BuildOmsiOpl(extraTriggers, MaxVarsFor(root));
            if (was == now) return null;
            File.WriteAllText(opl, now);
            return was;
        }

        /// <summary>Copies the plugin (dll + opl) into OMSI 2\plugins. Returns that folder.</summary>
        public static string InstallOmsi(string root, IEnumerable<string> extraTriggers)
        {
            string src = Path.Combine(OmsiSourceDir, OmsiDll);
            if (!File.Exists(src)) throw new FileNotFoundException("OMSI plugin not found next to the app: " + src);
            string dest = Path.Combine(root, "plugins");
            Directory.CreateDirectory(dest);
            File.Copy(src, Path.Combine(dest, OmsiDll), true);
            File.WriteAllText(Path.Combine(dest, OmsiOpl), BuildOmsiOpl(extraTriggers, MaxVarsFor(root)));
            return dest;
        }

        /// <summary>The plugin in this folder is missing or not the one that belongs to this version of the app.</summary>
        public static bool OmsiDllIsOld(string root)
        {
            try
            {
                string dll = Path.Combine(root, "plugins", OmsiDll), src = Path.Combine(OmsiSourceDir, OmsiDll);
                if (!File.Exists(src)) return false;
                return !File.Exists(dll) || !SameFile(dll, src);
            }
            catch { return false; }
        }

        public static bool OpenOmsiRunning()
        {
            try
            {
                bool found = false;
                foreach (var p in Process.GetProcesses())
                {
                    try { if (p.ProcessName.StartsWith("openomsi", StringComparison.OrdinalIgnoreCase)) found = true; }
                    catch { }
                    finally { p.Dispose(); }
                }
                return found;
            }
            catch { return false; }
        }

        public static bool OmsiRunning()
        {
            try
            {
                bool found = false;
                foreach (var p in Process.GetProcesses())
                {
                    try { string n = p.ProcessName; if (n.Equals("Omsi", StringComparison.OrdinalIgnoreCase) || n.Equals("openomsi", StringComparison.OrdinalIgnoreCase)) found = true; }   // (not openOMSI's launcher: it does not load the plugin)
                    catch { }
                    finally { p.Dispose(); }
                }
                return found;
            }
            catch { return false; }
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
