using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenStalkBridge
{
    /// <summary>One way to switch a lamp: a key of the bus (T) or a switch position (a variable set to a value).</summary>
    internal sealed class OmsiStep
    {
        public string Var = "";          // the switch
        public string? Trigger;          // its key; null = there is no key, only the knob: set Var to On
        public double On = 1;
        /// <summary>Where the knob goes back to: a light switch turned or pulled past low beam returns to low beam.</summary>
        public double Off => On <= 1 ? 0 : LightKey.IsMatch(Var) ? 1 : On >= 3 ? 2 : 0;
        private static readonly Regex LightKey = new Regex(@"schluessel_rot$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        public static bool IsLightKey(string v) => LightKey.IsMatch(v);
        public override string ToString() => Trigger != null ? "key " + Trigger + " (" + Var + ")" : Var + " = " + On.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>A lamp the bus has, and every way its own scripts know to light it.</summary>
    internal sealed class OmsiLamp
    {
        public readonly List<string> Vars = new List<string>();
        public readonly List<OmsiStep> Steps = new List<OmsiStep>();
        public bool Seen;                // the scripts have such a lamp, whether or not its switch was found
    }

    /// <summary>What a bus's own files say about its controls.</summary>
    internal sealed class OmsiBus
    {
        public string File = "", Maker = "", Model = "";
        public HashSet<string> Vars = new HashSet<string>(StringComparer.OrdinalIgnoreCase);       // from its variable lists
        public HashSet<string> Triggers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public OmsiLamp FrontFog = new OmsiLamp(), RearFog = new OmsiLamp();
        public readonly List<string> KneelKeys = new List<string>();
        public readonly List<string> WiperKeys = new List<string>(), WiperVars = new List<string>();     // the keys of its wipers and what they switch
        // ---- for running its scripts (OmsiVm)
        public string ModelFile = "";    // the model: it names the lamps inside
        public string[] Scripts = Array.Empty<string>(), VarLists = Array.Empty<string>(), StrLists = Array.Empty<string>(), Consts = Array.Empty<string>();
        public readonly List<string> LightKeys = new List<string>();        // every key that moves something the lamps hang on
        public readonly Dictionary<string, string> KnobTwins = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // a switch -> the variable the bus always sets with it
        public readonly List<OmsiStep> LightKnobs = new List<OmsiStep>();   // positions of switches the lamps ask for (some only have a knob for the mouse)
        public readonly List<string> LightSwitches = new List<string>();    // what those keys and knobs move
        public readonly Dictionary<string, double> LightNeeds = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);   // what else the lamps ask for
        /// <summary>Stop requests this bus works out by itself because the game does not tell its rear exits: variable -> door (1 = the second one).</summary>
        public readonly Dictionary<string, int> StopVars = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        /// <summary>The stop brake has a switch of its own (bremse_halte alone is also on while a door is open).</summary>
        public bool StopSwitch;
        /// <summary>The variables of door leaf 0 .. 7. Ikarus and a few others name the rear ones door_2L, door_2R, door_3L ...</summary>
        public readonly string[] LeafNames = { "door_0", "door_1", "door_2", "door_3", "door_4", "door_5", "door_6", "door_7" };
        public static int LeafOf(string name)
        {
            var m = Regex.Match(name, @"^door_?(\d)([LR]?)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (!m.Success) return -1;
            int n = m.Groups[1].Value[0] - '0';
            return m.Groups[2].Length == 0 ? n : n < 1 ? -1 : 2 * (n - 1) + (m.Groups[2].Value.Equals("R", StringComparison.OrdinalIgnoreCase) ? 1 : 0);
        }
        /// <summary>Options of the bus its door keys ask for.</summary>
        /// <summary>What has a say in whether the doors move and the stop brake lets go, the nearest first (see OmsiTwin).</summary>
        public readonly List<string> Guards = new List<string>();
        public readonly HashSet<string> DoorNeeds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public void TakeLights(OmsiBus o)
        {
            StopSwitch = o.StopSwitch; DoorNeeds.UnionWith(o.DoorNeeds); Guards.AddRange(o.Guards); Array.Copy(o.LeafNames, LeafNames, 8);
            foreach (var kv in o.StopVars) StopVars[kv.Key] = kv.Value;
            WiperKeys.Clear(); WiperKeys.AddRange(o.WiperKeys); WiperVars.Clear(); WiperVars.AddRange(o.WiperVars);
            LightKeys.AddRange(o.LightKeys); LightKnobs.AddRange(o.LightKnobs); foreach (var kv in o.KnobTwins) KnobTwins[kv.Key] = kv.Value; LightSwitches.AddRange(o.LightSwitches);
            foreach (var kv in o.LightNeeds) LightNeeds[kv.Key] = kv.Value;
        }

        private static readonly Regex Machinery = new Regex(@"elec|engine|motor|getriebe|antrieb|gearbox|matrix|ibis|heiz|drucker|ticket|display|auspuff|spray|rain|collision|sound", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        /// <summary>
        /// Its scripts, ready to run. Engine, electrics and displays stay out unless they hold keys the stalk needs: the bus is
        /// taken as switched on and running.
        /// </summary>
        public OmsiProgram Program(Regex? alsoKeys = null)
        {
            var use = new List<string>();
            foreach (string f in Scripts)
            {
                if (Machinery.IsMatch(Path.GetFileName(f)))
                {
                    string t;
                    try { t = System.IO.File.ReadAllText(f, Encoding.Latin1); } catch { continue; }
                    if (use.Count > 0 && t.IndexOf("{trigger:kw_scheinwerfer", StringComparison.OrdinalIgnoreCase) < 0 && t.IndexOf("{trigger:automatic_", StringComparison.OrdinalIgnoreCase) < 0
                        && t.IndexOf("{frame}", StringComparison.OrdinalIgnoreCase) < 0 && (alsoKeys == null || !alsoKeys.IsMatch(t))) continue;
                }
                if (System.IO.File.Exists(f)) use.Add(f);
            }
            return new OmsiProgram(use, VarLists, StrLists, Consts);
        }
        private List<string>? _cockpitKeys, _cockpitVars;
        /// <summary>The keys and switches of its other functions (OmsiCockpit).</summary>
        public List<string> CockpitKeys => _cockpitKeys ??= OmsiCockpit.Wanted(Triggers);
        public List<string> CockpitVars => _cockpitVars ??= OmsiCockpit.WantedVars(Vars);
        /// <summary>Exit number -> the door leaf that has to be open for it (door_0, door_1 ...).</summary>
        public readonly Dictionary<int, int> ExitLeaf = new Dictionary<int, int>();
        /// <summary>What door leaf 1 is: 'E' the second half of the front door (a way in), 'X' the rear door (only a way out), 0 not known.</summary>
        public char Leaf1;
        public int Exits = -1;           // places passengers get off at, in the whole bus; -1 = not known (or it has a second part)
    }

    /// <summary>
    /// Reads the buses installed in the game (Vehicles\*\*.bus and the scripts they name). Every add-on names its switches as it
    /// likes; the files tell which key and which switch each bus really has, so a bus the app was never tested with works too.
    /// Only reads, nothing is changed. Runs on a background thread.
    /// </summary>
    internal sealed class OmsiBuses
    {
        public readonly List<OmsiBus> List = new List<OmsiBus>();
        public int Unread;               // .bus files that could not be read, and why the first one could not
        public string UnreadWhy = "", Slowest = "";
        public long SlowestMs;
        private readonly Dictionary<string, Script> _scripts = new Dictionary<string, Script>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Script> _byText = new Dictionary<string, Script>();
        private readonly Dictionary<string, List<string>> _varlists = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, OmsiBus> _same = new Dictionary<string, OmsiBus>(StringComparer.OrdinalIgnoreCase);

        private static readonly Encoding Latin1 = Encoding.Latin1;

        // ---------------------------------------------------------------- reading
        public static OmsiBuses Scan(IEnumerable<string> gameRoots, Func<bool>? stop = null)
        {
            var all = new OmsiBuses();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string root in gameRoots)
            {
                string vehicles = Path.Combine(root, "Vehicles");
                if (!Directory.Exists(vehicles)) continue;
                string[] dirs;
                try { dirs = Directory.GetDirectories(vehicles); } catch { continue; }
                Array.Sort(dirs, StringComparer.OrdinalIgnoreCase);
                foreach (string dir in dirs)
                {
                    if (stop != null && stop()) return all;
                    string[] files;
                    try { files = Directory.GetFiles(dir, "*.bus"); } catch { continue; }
                    foreach (string f in files)
                    {
                        if (!seen.Add(f)) continue;
                        long t0 = Environment.TickCount64;
                        try { all.AddBus(f); } catch (Exception ex) { all.Unread++; if (all.UnreadWhy.Length == 0) all.UnreadWhy = Path.GetFileName(f) + ": " + ex.Message; }
                        if (Environment.TickCount64 - t0 > all.SlowestMs) { all.SlowestMs = Environment.TickCount64 - t0; all.Slowest = Path.GetFileName(f); }
                    }
                }
            }
            all._scripts.Clear(); all._varlists.Clear(); all._same.Clear();
            return all;
        }

        private void AddBus(string file)
        {
            var lines = File.ReadAllLines(file, Latin1);
            string dir = Path.GetDirectoryName(file) ?? "";
            string maker = "", model = "", cabin = "", look = "";
            bool friendly = false, second = false;
            var scripts = new List<string>(); var varlists = new List<string>(); var strlists = new List<string>(); var consts = new List<string>();
            for (int i = 0; i < lines.Length; i++)
            {
                string k = lines[i].Trim().ToLowerInvariant();
                if (k == "[friendlyname]" && i + 2 < lines.Length) { maker = lines[i + 1].Trim(); model = lines[i + 2].Trim(); friendly = true; }
                else if (k == "[model]" && look.Length == 0 && i + 1 < lines.Length) look = lines[i + 1].Trim();
                else if (k == "[passengercabin]" && i + 1 < lines.Length) cabin = lines[i + 1].Trim();
                else if (k == "[couple_back]") second = true;
                else if ((k == "[script]" || k == "[varnamelist]" || k == "[stringvarnamelist]" || k == "[constfile]") && i + 1 < lines.Length && int.TryParse(lines[i + 1].Trim(), out int n))
                {
                    var to = k == "[script]" ? scripts : k == "[varnamelist]" ? varlists : k == "[constfile]" ? consts : strlists;
                    for (int j = 0; j < n && i + 2 + j < lines.Length; j++)
                    {
                        string rel = lines[i + 2 + j].Trim();
                        if (rel.Length == 0 || rel[0] == '[') break;
                        to.Add(Full(dir, rel));
                    }
                }
            }
            if (!friendly || scripts.Count == 0) return;   // AI buses and trailers have no name

            // most repaints share the same scripts: work them out once
            string key = string.Join("|", scripts) + "||" + string.Join("|", varlists);
            if (!_same.TryGetValue(key, out var known))
            {
                known = new OmsiBus();
                foreach (string v in varlists) foreach (string name in VarList(v)) known.Vars.Add(name);
                var parts = new List<Script>();
                foreach (string s in scripts) { var p = Load(s); if (p != null) parts.Add(p); }
                Analyse(known, parts);
                _same[key] = known;
            }
            var bus = new OmsiBus { File = file, Maker = maker, Model = model, FrontFog = known.FrontFog, RearFog = known.RearFog };
            if (!second && cabin.Length > 0) bus.Exits = ExitCount(Full(dir, cabin));
            bus.Leaf1 = known.Leaf1; foreach (var kv in known.ExitLeaf) bus.ExitLeaf[kv.Key] = kv.Value;
            bus.Vars = known.Vars; bus.Triggers = known.Triggers; bus.KneelKeys.AddRange(known.KneelKeys);
            if (look.Length > 0) bus.ModelFile = Full(dir, look);
            bus.Scripts = scripts.ToArray(); bus.VarLists = varlists.ToArray(); bus.StrLists = strlists.ToArray(); bus.Consts = consts.ToArray();
            bus.TakeLights(known);
            List.Add(bus);
        }

        private static string Full(string dir, string rel) => Path.GetFullPath(Path.Combine(dir, rel.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar)));
        private static int ExitCount(string file)
        {
            try { int n = 0; foreach (string l in File.ReadAllLines(file, Latin1)) if (l.Trim().Equals("[exit]", StringComparison.OrdinalIgnoreCase)) n++; return n > 0 ? n : -1; }
            catch { return -1; }
        }

        private List<string> VarList(string file)
        {
            if (_varlists.TryGetValue(file, out var l)) return l;
            l = new List<string>();
            try { foreach (string s in File.ReadAllLines(file, Latin1)) { string n = s.Trim(); if (n.Length > 0 && n.Length < 80 && n.IndexOf(' ') < 0) l.Add(n); } } catch { }
            return _varlists[file] = l;
        }

        // ---------------------------------------------------------------- scripts
        /// <summary>A variable a statement looks at, and how it has to stand for the statement to run.</summary>
        private sealed class Dep
        {
            public string Var = "";
            public char Op;            // 0: just used (on), '=', '<' (below Num), '>' (Num or above), '!' (off)
            public double Num;
            /// <summary>The switch position that fits: null = no particular one, 0 = off.</summary>
            public double? Value => Op == '=' || Op == '>' ? Num : Op == '!' || Op == '<' ? 0 : (double?)null;
            /// <summary>The other way round, for {else}.</summary>
            public Dep Not() => new Dep { Var = Var, Num = Num, Op = Op == '<' ? '>' : Op == '>' ? '<' : Op == '!' ? '\0' : Op == '\0' ? '!' : '?' };
        }
        private sealed class Block
        {
            public bool Trigger, Init;
            public string Name = "";
            public readonly List<(string Var, List<Dep> Why, double? Const)> Stores = new List<(string, List<Dep>, double?)>();
            public readonly List<string> Calls = new List<string>();
            public readonly List<(string Name, List<Dep> Why)> CallWhy = new List<(string, List<Dep>)>();
        }
        private sealed class Script { public readonly List<Block> Blocks = new List<Block>(); public List<Block> Whole = new List<Block>(); }

        private static readonly Regex Token = new Regex(@"\{(macro|trigger):([^}\r\n]*)\}|\{(\w+)\}|\(([LSMCFT])\.([LSVF$])\.([^)\r\n]*)\)|""[^""\r\n]*""|[^\s(){}]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        private static readonly Regex LightWord = new Regex(@"nebel|fog|przeciwm|przeciwp|przeciwt|mgieln|kw_(scheinwerfer|standlicht|fernlicht)|lights_(abbl|stand|fern|sw_)|light_?(mode|switch)|licht(dreh|schalter)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
        private static readonly Regex KeyName = new Regex(@"\{trigger:([^}\r\n]*)\}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>Some add-ons save their scripts as Unicode (Ikarus).</summary>
        private static string Decode(byte[] raw)
        {
            using var r = new StreamReader(new MemoryStream(raw), Latin1, detectEncodingFromByteOrderMarks: true);
            return r.ReadToEnd();
        }
        private Script? Load(string file)
        {
            if (_scripts.TryGetValue(file, out var done)) return done;
            Script? s = null;
            try
            {
                if (new FileInfo(file).Length < 8_000_000)
                {
                    // many add-ons carry a copy of the same script
                    byte[] raw = File.ReadAllBytes(file);
                    string id = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(raw));
                    if (!_byText.TryGetValue(id, out s)) _byText[id] = s = Read(Decode(raw));
                }
            }
            catch { }
            if (s != null) _scripts[file] = s;
            return s;
        }

        /// <summary>
        /// A rough reading of an OMSI script: which variables each statement looks at before it stores something (its own operands
        /// and the {if} conditions around it), and which number they are compared with. No calculation is done.
        /// </summary>
        private static readonly Regex BrakeWord = new Regex(@"\(S\.L\.(bremse_halte|C2_Bremse_Haltestellenbremse|haltestellenbremse|door_?target)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static Script Read(string text)
        {
            // comments: from ' to the end of the line
            var clean = new StringBuilder(text.Length);
            foreach (string raw in text.Split('\n')) { int c = raw.IndexOf('\''); clean.Append(c < 0 ? raw : raw.Substring(0, c)).Append('\n'); }

            var s = new Script();
            string code = clean.ToString();
            bool known = LightWord.IsMatch(code) || code.IndexOf("(S.L.PAX_E", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!known && !BrakeWord.IsMatch(code))
            {
                // nothing about fog lights or passenger doors in this file: the names of its keys are enough
                foreach (Match m in KeyName.Matches(code)) s.Blocks.Add(new Block { Trigger = true, Name = m.Groups[1].Value.Trim() });
                return s;
            }
            Block? b = null;
            var pending = new List<Dep>();
            var ifs = new List<List<Dep>>();
            var regs = new List<Dep>[8];
            Dep? last = null; double? num = null; bool stored = false;
            void Fresh() { if (stored) { pending = new List<Dep>(); stored = false; } }
            foreach (Match m in Token.Matches(code))
            {
                if (m.Groups[1].Success || m.Groups[3].Success)
                {
                    string k = (m.Groups[1].Success ? m.Groups[1].Value : m.Groups[3].Value).ToLowerInvariant();
                    switch (k)
                    {
                        case "macro": case "trigger": case "frame": case "init": case "frame_ai":
                            b = new Block { Trigger = k == "trigger", Init = k == "init" || k == "frame_ai", Name = m.Groups[2].Value.Trim() };
                            s.Blocks.Add(b);
                            ifs.Clear(); pending = new List<Dep>(); regs = new List<Dep>[8]; last = null; num = null; stored = false;
                            break;
                        case "end": b = null; break;
                        case "if": ifs.Add(pending); pending = new List<Dep>(); stored = false; last = null; num = null; break;
                        case "else":
                            if (ifs.Count > 0) ifs[ifs.Count - 1] = Negate(ifs[ifs.Count - 1]);
                            pending = new List<Dep>(); stored = false; last = null; break;
                        case "endif": if (ifs.Count > 0) ifs.RemoveAt(ifs.Count - 1); pending = new List<Dep>(); stored = false; last = null; break;
                    }
                    continue;
                }
                if (b == null) continue;
                if (m.Groups[4].Success)
                {
                    char op = char.ToUpperInvariant(m.Groups[4].Value[0]);
                    char kind = char.ToUpperInvariant(m.Groups[5].Value[0]);
                    string name = m.Groups[6].Value.Trim();
                    if (op == 'L' && kind == 'L') { Fresh(); last = new Dep { Var = name }; num = null; pending.Add(last); }
                    else if (op == 'S' && kind == 'L')
                    {
                        var why = new List<Dep>(pending);
                        foreach (var c in ifs) why.AddRange(c);
                        b.Stores.Add((name, why, pending.Count == 0 ? num : null));
                        stored = true;
                    }
                    else if (op == 'M') { b.Calls.Add(name); var cw = new List<Dep>(); foreach (var c in ifs) cw.AddRange(c); b.CallWhy.Add((name, cw)); }
                    else if (op == 'C') { Fresh(); num = null; }
                    continue;
                }
                string t = m.Value;
                if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double x)) { Fresh(); num = x; continue; }
                switch (t)
                {
                    case "=": if (last != null && num != null) { last.Op = num == 0 ? '!' : '='; last.Num = num.Value; } last = null; break;
                    case ">": if (last != null && num != null) { last.Op = '>'; last.Num = Math.Floor(num.Value) + 1; } last = null; break;
                    case ">=": if (last != null && num != null) { last.Op = '>'; last.Num = Math.Ceiling(num.Value); } last = null; break;
                    case "<": if (last != null && num != null) { last.Op = '<'; last.Num = Math.Ceiling(num.Value); } last = null; break;
                    case "<=": if (last != null && num != null) { last.Op = '<'; last.Num = Math.Floor(num.Value) + 1; } last = null; break;
                    case "!": if (last != null) { var not = last.Not(); last.Op = not.Op; last = null; } break;
                    default:
                        if (t.Length == 2 && (t[0] == 's' || t[0] == 'l') && t[1] >= '0' && t[1] <= '7')
                        {
                            if (t[0] == 's') regs[t[1] - '0'] = Once(pending);
                            else { Fresh(); if (regs[t[1] - '0'] is List<Dep> r) pending.AddRange(r); last = null; }
                        }
                        break;
                }
            }
            s.Whole.AddRange(s.Blocks);
            if (!known) { var names = s.Blocks.FindAll(x => x.Trigger).ConvertAll(x => new Block { Trigger = true, Name = x.Name }); s.Blocks.Clear(); s.Blocks.AddRange(names); }      // (only the brake script: nothing in it is of use to the rest)
            return s;
        }

        /// <summary>Each condition once: values that go from register to register would double them every time.</summary>
        private static List<Dep> Once(List<Dep> l)
        {
            var o = new List<Dep>(); var seen = new HashSet<(string, char, double)>();
            foreach (var d in l) if (seen.Add((d.Var, d.Op, d.Num)) && o.Count < 200) o.Add(d);
            return o;
        }

        /// <summary>
        /// {else} of a condition. One comparison turns round; of several joined ones only those that say something either way are
        /// kept (which of them failed is not known).
        /// </summary>
        private static List<Dep> Negate(List<Dep> l) => l.FindAll(d => l.Count == 1 || d.Op == '<' || d.Op == '>').ConvertAll(d => d.Not());

        // ---------------------------------------------------------------- what the scripts say
        private static readonly Regex FogName = new Regex(@"nebel|fog|przeciwm|przeciwp|przeciwt|mgieln", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex RearName = new Regex(@"schluss|schl(_|$)|rear|tyl|hinten|back|heck", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex NoLamp = new Regex(@"cockpit|dash|^cp_|_cp_|vis_|vis$|icon|indic|button|check|status|cti|loadvar|callback|_sw$|_sw_|target|ft_|_req$|switch|_rear.*block|circle|block|taster|anim|timer|bulb|birne|defekt|variable|^sv_|_sv_|v_rear", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Knob = new Regex(@"(licht|light|lamp|swiat|lichth)\w*(dreh|schalter|switch|mode|rot|knob|knopf|pull|pos|sw)|(dreh|switch|knob)\w*(licht|light|mode)|(dreh|licht)schalter|light_?mode|schluessel\w*trans|zieh|pull|y_pos|gezogen", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Pulled = new Regex(@"trans$|zieh|pull|y_pos|gezogen", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);   // the knob pulled out: only ever for fog lights
        private static readonly Regex KneelName = new Regex(@"kneel|absenk|ecas_", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static readonly Regex NotKneel = new Regex(@"notl|auto|mode|_not$|light|sound", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static bool IsHelper(string trigger) => trigger.EndsWith("_off", StringComparison.OrdinalIgnoreCase) || trigger.EndsWith("_drag", StringComparison.OrdinalIgnoreCase)
                                                       || trigger.EndsWith("_external", StringComparison.OrdinalIgnoreCase);

        private static readonly Regex NotGuard = new Regex(@"timer|zeit|speed|_acc|snd|sound|velocity|^AI|collision|mouse|busbar|klang|random|zufall|_anim|ton$|warn|piep|licht_|light|rand_|_rnd|damper|kennwert|count|volume|^PAX_|^elec|^engine|throttle|^brake$|setpoint|height|_trans|_rot$|schliesspiep|dragacc|lastopen|_debug|display", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex GuardGoal = new Regex(@"^(bremse_halte|C2_Bremse_Haltestellenbremse|haltestellenbremse|door_?target_?\d*|door_?\d[LR]?)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        /// <summary>From the brake and the doors backwards through the conditions, three steps deep.</summary>
        private static void FindGuards(OmsiBus bus, List<Script> parts)
        {
            var asks = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            var calls = new Dictionary<string, List<Dep>>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in parts) foreach (var b in p.Whole) foreach (var c in b.CallWhy) { if (!calls.TryGetValue(c.Name, out var l)) calls[c.Name] = l = new List<Dep>(); if (l.Count < 60) l.AddRange(c.Why); }
            foreach (var p in parts)
                foreach (var b in p.Whole)
                    foreach (var st in b.Stores)
                    {
                        if (!asks.TryGetValue(st.Var, out var l)) asks[st.Var] = l = new List<string>();
                        if (l.Count > 200) continue;
                        foreach (var d in st.Why) l.Add(d.Var);
                        if (b.Name.Length > 0 && calls.TryGetValue(b.Name, out var cw)) foreach (var d in cw) l.Add(d.Var);
                    }
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var now = new List<string>(); foreach (string v in asks.Keys) if (GuardGoal.IsMatch(v)) { now.Add(v); seen.Add(v); }
            for (int depth = 0; depth < 3 && bus.Guards.Count < 24; depth++)
            {
                var times = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                foreach (string v in now) if (asks.TryGetValue(v, out var l)) foreach (string g in l) if (!seen.Contains(g) && !NotGuard.IsMatch(g)) { times.TryGetValue(g, out int n); times[g] = n + 1; }
                now = new List<string>(times.Keys);
                now.Sort((x, y) => times[y] != times[x] ? times[y].CompareTo(times[x]) : string.CompareOrdinal(x, y));
                foreach (string g in now) { seen.Add(g); if (bus.Guards.Count < 24) bus.Guards.Add(g); }
            }
            foreach (string v in asks.Keys) if (v.StartsWith("doorTarget", StringComparison.OrdinalIgnoreCase) && bus.Guards.Count < 30) bus.Guards.Add(v);
        }

        private static void Analyse(OmsiBus bus, List<Script> parts)
        {
            var frame = new Dictionary<string, List<(string, List<Dep>, double?)>>(StringComparer.OrdinalIgnoreCase);   // stored outside keys
            var byKey = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);                         // variable -> keys that store it
            var macros = new Dictionary<string, Block>(StringComparer.OrdinalIgnoreCase);
            var called = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var keyOnly = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var byMouse = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in parts) foreach (var b in p.Blocks) if (!b.Trigger && b.Name.Length > 0 && !macros.ContainsKey(b.Name)) macros[b.Name] = b;
            foreach (var p in parts) foreach (var b in p.Blocks) if (!b.Trigger) foreach (string c in b.Calls) called.Add(c);
            foreach (var p in parts)
                foreach (var b in p.Blocks)
                {
                    if (b.Trigger)
                    {
                        bus.Triggers.Add(b.Name);
                        if (IsHelper(b.Name)) { foreach (var st in b.Stores) byMouse.Add(st.Var); continue; }
                        if (KneelName.IsMatch(b.Name) && !NotKneel.IsMatch(b.Name) && !bus.KneelKeys.Contains(b.Name)) bus.KneelKeys.Add(b.Name);
                        void Took(Block x) { foreach (var st in x.Stores) { if (!byKey.TryGetValue(st.Var, out var l)) byKey[st.Var] = l = new List<string>(); if (!l.Contains(b.Name)) l.Add(b.Name); } }
                        Took(b);
                        foreach (string c in b.Calls) if (macros.TryGetValue(c, out var mb) && !called.Contains(c)) { Took(mb); keyOnly.Add(c); }
                    }
                }
            foreach (string t in bus.Triggers) if (OmsiWipers.Name.IsMatch(t) && !OmsiWipers.NotKey.IsMatch(t) && !IsHelper(t)) bus.WiperKeys.Add(t);
            bus.WiperKeys.Sort((x, y) => WiperRank(x) != WiperRank(y) ? WiperRank(x) - WiperRank(y) : string.CompareOrdinal(x, y));
            if (bus.WiperKeys.Count > 6) bus.WiperKeys.RemoveRange(6, bus.WiperKeys.Count - 6);
            foreach (var kv in byKey) if (kv.Value.Exists(t => bus.WiperKeys.Contains(t)) && !OmsiWipers.NotSwitch.IsMatch(kv.Key)) bus.WiperVars.Add(kv.Key);
            // (beside "x_mode" the "x" is only how far the lever is drawn)
            bus.WiperVars.RemoveAll(v => bus.WiperVars.Exists(o => o.Equals(v + "_mode", StringComparison.OrdinalIgnoreCase)));
            bus.WiperVars.Sort((x, y) => OmsiWipers.VarRank(x) != OmsiWipers.VarRank(y) ? OmsiWipers.VarRank(x) - OmsiWipers.VarRank(y) : string.CompareOrdinal(x, y));
            if (bus.WiperVars.Count > 8) bus.WiperVars.RemoveRange(8, bus.WiperVars.Count - 8);
            foreach (var p in parts)
                foreach (var b in p.Blocks)
                {
                    if (b.Trigger || b.Init || keyOnly.Contains(b.Name) || b.Name.EndsWith("_init", StringComparison.OrdinalIgnoreCase)) continue;
                    foreach (var st in b.Stores)
                    {
                        if (!frame.TryGetValue(st.Var, out var l)) frame[st.Var] = l = new List<(string, List<Dep>, double?)>();
                        l.Add(st);
                    }
                }

            Doors(bus, frame);
            FindGuards(bus, parts);

            var front = new List<string>(); var rear = new List<string>();
            foreach (string v in frame.Keys)
                if (FogName.IsMatch(v) && !NoLamp.IsMatch(v)) (RearName.IsMatch(v) ? rear : front).Add(v);
            bus.FrontFog = Lamp(front, frame, byKey, false);
            bus.RearFog = Lamp(rear, frame, byKey, true);
            var all = new List<string>(front); all.AddRange(rear); all.AddRange(OmsiLights.LampNames);
            Lights(bus, all, frame, byKey, byMouse);
            Twins(bus, parts);
            foreach (var p in parts) foreach (var b in p.Blocks) foreach (var st in b.Stores)
            {
                char last = st.Var[st.Var.Length - 1];
                int lf = last == 'L' || last == 'R' ? OmsiBus.LeafOf(st.Var) : -1;
                if (lf >= 0 && lf < 8) bus.LeafNames[lf] = st.Var;
            }
            bus.StopSwitch = parts.Exists(p => p.Blocks.Exists(b => b.Stores.Exists(x => x.Var.Equals("bremse_halte_sw", StringComparison.OrdinalIgnoreCase))));
            foreach (var p in parts) foreach (var b in p.Blocks)
                if (b.Trigger && b.Name.StartsWith("bus_door", StringComparison.OrdinalIgnoreCase))
                    foreach (var st in b.Stores) foreach (var d in st.Why)
                        if ((Option.IsMatch(d.Var) || d.Var.EndsWith("s_type", StringComparison.OrdinalIgnoreCase)) && !Request.IsMatch(d.Var) && bus.DoorNeeds.Count < 6) bus.DoorNeeds.Add(d.Var);
            // (how the doors are worked can be an option of the bus, handed on through a variable of its own)
            foreach (string v in new[] { "vis_Tuersteuerung" }) if (bus.Vars.Contains(v)) bus.DoorNeeds.Add(v);
            foreach (var (v, door) in new[] { ("haltewunsch", 1), ("haltewunsch_2", 2), ("haltewunsch_3", 3) })
                if (bus.Triggers.Contains("door_haltewunsch_2") && !bus.Triggers.Contains("int_haltewunsch") && frame.TryGetValue(v, out var hw)
                    && !hw.Exists(x => x.Item2.Exists(d => d.Var.StartsWith("PAX_Exit", StringComparison.OrdinalIgnoreCase)))) bus.StopVars[v] = door;
            // "lights_nebel" can be either: its key tells
            if (bus.RearFog.Steps.Count == 0 && bus.FrontFog.Steps.Exists(x => x.Trigger != null) && bus.FrontFog.Steps.TrueForAll(x => x.Trigger == null || RearName.IsMatch(x.Trigger)))
                (bus.FrontFog, bus.RearFog) = (bus.RearFog, bus.FrontFog);
        }

        private static readonly Regex Request = new Regex("_req$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Power = new Regex(@"^elec|^engine|^kl_?\d|bulb|birne|lifetime|livetime|^wear|^AI$|^AI_|^velocity|batter|^PAX_|debug|error|timer|_anim|sound|brightness|helligkeit|^spot_|bremse|^door|schedule", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Ignition = new Regex(@"schluessel|zuend|zünd|ignit|key|klucz", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        /// <summary>What a bus is equipped with, not a switch.</summary>
        public static readonly Regex Option = new Regex(@"^(vis|sv|opt|setvar|var|has)_|visible|repaint|_req$|vorhanden|einbau|option", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Fitted = new Regex(@"^(vis|var|opt)_|visible|repaint|vorhanden|einbau|option", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        public static bool IsFog(string v) => FogName.IsMatch(v);
        public static bool IsIgnition(string v) => Ignition.IsMatch(v);
        public static bool FogOrIgnition(string v) => FogName.IsMatch(v) || Ignition.IsMatch(v);
        private static readonly Regex NoSwitch = new Regex(@"blink|schulfahr|antrieb|getr|motor|count|ibis|^pad_|warn|throttle|^brake|axle|klima|heat|heiz|startstop", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex LampTest = new Regex(@"test", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex NoLightKey = new Regex(@"batt|trennsch|engine|motor|start|zuend|ignit|blink|warnbl|hazard|brems|door|tuer|mov$|_ext$|setvar", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static int WiperRank(string t) => t.StartsWith("kw_wipermode", StringComparison.OrdinalIgnoreCase) || t.EndsWith("intervall_toggle", StringComparison.OrdinalIgnoreCase) || t.EndsWith("schnell_toggle", StringComparison.OrdinalIgnoreCase) ? 0 : 1;

        private static void Twins(OmsiBus bus, List<Script> parts)
        {
            // "1 (S.L.lights_nebel) (S.L.lights_nebelschluss)": a switch written by the app takes its twin along, or the bus's own button gets out of step
            var lampNames = new HashSet<string>(OmsiLights.LampNames, StringComparer.OrdinalIgnoreCase); lampNames.UnionWith(bus.FrontFog.Vars); lampNames.UnionWith(bus.RearFog.Vars);
            foreach (var kn in bus.LightKnobs)
            {
                if (bus.KnobTwins.ContainsKey(kn.Var) || !FogName.IsMatch(kn.Var)) continue;
                HashSet<string>? twins = null;
                foreach (var part in parts) foreach (var b in part.Blocks)
                {
                    var on = new HashSet<double>(); foreach (var st in b.Stores) if (st.Const > 0 && st.Var.Equals(kn.Var, StringComparison.OrdinalIgnoreCase)) on.Add(st.Const.Value);
                    if (on.Count == 0) continue;
                    var with = new Dictionary<string, HashSet<double>>(StringComparer.OrdinalIgnoreCase);
                    foreach (var st in b.Stores) if (st.Const > 0 && FogName.IsMatch(st.Var) && !lampNames.Contains(st.Var) && !st.Var.Equals(kn.Var, StringComparison.OrdinalIgnoreCase)) { if (!with.TryGetValue(st.Var, out var c)) with[st.Var] = c = new HashSet<double>(); c.Add(st.Const.Value); }
                    var same = new HashSet<string>(StringComparer.OrdinalIgnoreCase); foreach (var kv in with) if (kv.Value.SetEquals(on) && !bus.LightKnobs.Exists(x => x.Var.Equals(kv.Key, StringComparison.OrdinalIgnoreCase)) && !bus.LightSwitches.Exists(x => x.Equals(kv.Key, StringComparison.OrdinalIgnoreCase))) same.Add(kv.Key);
                    if (twins == null) twins = same; else twins.IntersectWith(same);
                }
                if (twins != null && twins.Count == 1) foreach (string t in twins) bus.KnobTwins[kn.Var] = t;
            }
        }

        /// <summary>Everything the outside lamps hang on: the switches with their keys, knobs only the mouse can turn, and what else they need.</summary>
        private static void Lights(OmsiBus bus, List<string> lamps, Dictionary<string, List<(string, List<Dep>, double?)>> frame, Dictionary<string, List<string>> byKey, HashSet<string> byMouse)
        {
            var been = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var todo = new Queue<(string, int)>();
            foreach (string l in lamps) if (frame.ContainsKey(l) && been.Add(l)) todo.Enqueue((l, 0));
            void Knob(string v, double on) { if (!bus.LightKnobs.Exists(x => x.Var.Equals(v, StringComparison.OrdinalIgnoreCase) && x.On == on)) bus.LightKnobs.Add(new OmsiStep { Var = v, On = on }); }
            void Switch(string v) { if (!bus.LightSwitches.Exists(x => x.Equals(v, StringComparison.OrdinalIgnoreCase))) bus.LightSwitches.Add(v); }
            while (todo.Count > 0)
            {
                var (v, depth) = todo.Dequeue();
                foreach (var st in frame[v])
                    foreach (var d in st.Item2)
                    {
                        if (Power.IsMatch(d.Var) || (NoSwitch.IsMatch(d.Var) && d.Var.IndexOf("licht", StringComparison.OrdinalIgnoreCase) < 0) || LampTest.IsMatch(d.Var)) continue;
                        bool light = FogName.IsMatch(d.Var) || Regex.IsMatch(d.Var, "licht|light|lamp|swiat|fern|abbl", RegexOptions.IgnoreCase);
                        // "cp_schluessel" is the light switch on some buses and the ignition key on others: what do the light keys turn?
                        bool ignition = Ignition.IsMatch(d.Var) && !light && !(byKey.TryGetValue(d.Var, out var lk) && lk.Exists(k => k.StartsWith("kw_scheinwerfer", StringComparison.OrdinalIgnoreCase) || k.StartsWith("kw_standlicht", StringComparison.OrdinalIgnoreCase)));
                        double on = d.Value ?? 1;
                        if (ignition && !(FogName.IsMatch(v) && d.Var.Equals("cp_schluessel_trans", StringComparison.OrdinalIgnoreCase))) { if (d.Op != '?' && (!bus.LightNeeds.TryGetValue(d.Var, out double h) || on > h)) bus.LightNeeds[d.Var] = on; continue; }
                        if (Fitted.IsMatch(d.Var))
                        {
                            // what the bus is fitted with: as the game has it, whatever sets it
                            if (d.Op != '?' && (!bus.LightNeeds.TryGetValue(d.Var, out double h) || on > h)) bus.LightNeeds[d.Var] = on;
                            continue;
                        }
                        var keys = byKey.TryGetValue(d.Var, out var by) ? by.FindAll(k => !NoLightKey.IsMatch(k)) : new List<string>();
                        if (keys.Count > 0 && !Option.IsMatch(d.Var))
                        {
                            Switch(d.Var);
                            foreach (string k in keys) if (!bus.LightKeys.Contains(k) && bus.LightKeys.Count < 30) bus.LightKeys.Add(k);
                            if (!ignition && on > 0 && on == Math.Floor(on) && bus.LightKnobs.Count < 14 && (light || FogName.IsMatch(v))) Knob(d.Var, on);
                        }
                        else if (!frame.ContainsKey(d.Var))
                        {
                            if (byMouse.Contains(d.Var) && !ignition) { Switch(d.Var); if (on > 0 && bus.LightKnobs.Count < 14) Knob(d.Var, on); }
                            else if ((FogName.IsMatch(d.Var) || (FogName.IsMatch(v) && d.Var.Equals("cp_schluessel_trans", StringComparison.OrdinalIgnoreCase))) && !Option.IsMatch(d.Var)) { Switch(d.Var); if (on > 0) Knob(d.Var, on); }   // a fog light switch without a key
                            else if (d.Op != '?') { if (!bus.LightNeeds.TryGetValue(d.Var, out double had) || on > had) bus.LightNeeds[d.Var] = on; }
                        }
                        if (frame.ContainsKey(d.Var) && depth < 4 && been.Add(d.Var)) todo.Enqueue((d.Var, depth + 1));
                    }
            }
            foreach (string s in bus.LightSwitches) bus.LightNeeds.Remove(s);
            foreach (string k in OmsiLights.LightKeyNames) if (bus.Triggers.Contains(k) && !bus.LightKeys.Exists(x => x.Equals(k, StringComparison.OrdinalIgnoreCase))) bus.LightKeys.Add(k);
        }

        private static readonly Regex Exit = new Regex(@"^PAX_(Exit|Entry)(\d+)_Open$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>Which door leaf lets passengers out at which exit: the door script opens an exit once its leaf is open.</summary>
        private static void Doors(OmsiBus bus, Dictionary<string, List<(string, List<Dep>, double?)>> frame)
        {
            bool in1 = false, out1 = false;
            foreach (var kv in frame)
            {
                var m = Exit.Match(kv.Key);
                if (!m.Success) continue;
                bool exit = m.Groups[1].Value.Equals("Exit", StringComparison.OrdinalIgnoreCase);
                int n = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), best = 99;
                foreach (var st in kv.Value)
                {
                    bool has1 = false, has0 = false;
                    foreach (var d in st.Item2)
                    {
                        int leaf = OmsiBus.LeafOf(d.Var);
                        if (leaf < 0 || d.Op == '<' || d.Op == '!') continue;
                        if (leaf == 1) has1 = true;
                        if (leaf == 0) has0 = true;
                        if (leaf < best) best = leaf;
                    }
                    if (has1 && !has0) { if (exit) out1 = true; else in1 = true; }
                }
                if (exit && best < 99) bus.ExitLeaf[n] = best;
            }
            bus.Leaf1 = in1 ? 'E' : out1 ? 'X' : '\0';
        }

        private static OmsiLamp Lamp(List<string> lamps, Dictionary<string, List<(string, List<Dep>, double?)>> frame, Dictionary<string, List<string>> byKey, bool isRear)
        {
            var o = new OmsiLamp { Seen = lamps.Count > 0 };
            lamps.Sort((a, b) => Rank(a).CompareTo(Rank(b)));
            var keys = new List<OmsiStep>(); var knobs = new List<OmsiStep>();
            foreach (string lamp in lamps)
            {
                var steps = new List<OmsiStep>();
                Follow(lamp, frame, byKey, isRear, steps, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { lamp }, 0);
                if (steps.Count == 0) continue;   // always dark: listed, but nothing switches it
                o.Vars.Add(lamp);
                foreach (var s in steps)
                {
                    var to = s.Trigger != null ? keys : knobs;
                    if (!to.Exists(x => string.Equals(x.Var, s.Var, StringComparison.OrdinalIgnoreCase) && string.Equals(x.Trigger, s.Trigger, StringComparison.OrdinalIgnoreCase) && x.On == s.On)) to.Add(s);
                }
            }
            if (o.Vars.Count == 0) o.Vars.AddRange(lamps);   // the lamp still tells whether a switch works
            keys.Sort((a, b) => Fit(b, isRear).CompareTo(Fit(a, isRear)));
            o.Steps.AddRange(keys);
            o.Steps.AddRange(knobs);
            if (o.Steps.Count > 8) o.Steps.RemoveRange(8, o.Steps.Count - 8);
            if (o.Vars.Count > 2) o.Vars.RemoveRange(2, o.Vars.Count - 2);
            return o;
        }
        private static int Rank(string v) => v.StartsWith("lights_", StringComparison.OrdinalIgnoreCase) ? v.Length : 100 + v.Length;
        private static int Fit(OmsiStep s, bool rear) => (FogName.IsMatch(s.Trigger ?? "") ? 2 : 0) + (RearName.IsMatch(s.Trigger ?? "") == rear ? 1 : 0);

        private static void Follow(string v, Dictionary<string, List<(string, List<Dep>, double?)>> frame, Dictionary<string, List<string>> byKey, bool rear,
                                   List<OmsiStep> steps, HashSet<string> been, int depth)
        {
            if (depth > 4 || !frame.TryGetValue(v, out var stores)) return;
            foreach (var st in stores)
            {
                if (st.Item3 == 0) continue;            // "0 (S.L.lamp)": how it goes out
                foreach (var d in st.Item2)
                {
                    if (d.Value == 0 || d.Op == '?') continue;         // must be off
                    if (d.Op != '=' && st.Item2.Exists(x => x != d && x.Var.Equals(d.Var, StringComparison.OrdinalIgnoreCase) && (x.Op == '=' || (x.Op == '>' && x.Num > (d.Value ?? 1))))) continue;   // another condition on it says more
                    bool fog = FogName.IsMatch(d.Var), knob = (Knob.IsMatch(d.Var) || OmsiStep.IsLightKey(d.Var)) && !d.Var.StartsWith("lights_", StringComparison.OrdinalIgnoreCase);
                    if (byKey.TryGetValue(d.Var, out var by) && by != null)
                    {
                        foreach (string t in by)
                            if (FogName.IsMatch(t))   // (other keys that also touch the switch: the battery, the low beam, a setup menu)
                                steps.Add(new OmsiStep { Var = d.Var, Trigger = t, On = d.Value ?? 1 });
                    }
                    bool moving = frame.ContainsKey(d.Var);
                    if ((fog || knob) && (!moving || (knob && by != null)) && (d.Value ?? 1) > 0 && !d.Var.StartsWith("vis_", StringComparison.OrdinalIgnoreCase) && (fog || Pulled.IsMatch(d.Var) || (d.Value ?? 0) >= (OmsiStep.IsLightKey(d.Var) ? 2 : 3))) steps.Add(new OmsiStep { Var = d.Var, On = d.Value ?? 1 });
                    if ((fog || knob) && moving && been.Add(d.Var)) Follow(d.Var, frame, byKey, rear, steps, been, depth + 1);
                }
            }
        }

        // ---------------------------------------------------------------- finding the bus being driven
        /// <summary>
        /// The bus the game runs: by name (openOMSI tells it), else by its variables: "has" are the ones the game reports out of
        /// "asked". Buses with the same scripts count as one; null when it is not certain.
        /// </summary>
        public OmsiBus? Find(string maker, string model, ICollection<string> has, IReadOnlyCollection<string> asked, out (string Maker, string Model) name)
        {
            var named = new List<OmsiBus>();
            name = (maker, model);
            if (maker.Length + model.Length > 0)
                foreach (var b in List)
                    if (string.Equals(Plain(b.Maker), Plain(maker), StringComparison.OrdinalIgnoreCase) && string.Equals(Plain(b.Model), Plain(model), StringComparison.OrdinalIgnoreCase)) named.Add(b);
            if (named.Count > 0) name = (named[0].Maker, named[0].Model);      // with its accents
            if (named.Count > 0 && Same(named)) return named[0];
            var from = named.Count > 0 ? named : List;
            var h = new HashSet<string>(has, StringComparer.OrdinalIgnoreCase);
            var best = new List<OmsiBus>(); int bestMiss = int.MaxValue;
            foreach (var b in from)
            {
                int miss = 0;
                foreach (string n in asked)
                {
                    bool own = b.Vars.Contains(n), got = h.Contains(n);
                    if (own != got && !(got && Builtin(n))) miss++;
                }
                if (miss < bestMiss) { bestMiss = miss; best.Clear(); }
                if (miss == bestMiss) best.Add(b);
            }
            if (best.Count == 0 || (named.Count == 0 && bestMiss > 0)) return named.Count > 0 ? named[0] : null;
            if (maker.Length + model.Length == 0) name = NameOf(best);
            return Same(best) || named.Count > 0 ? best[0] : Common(best);
        }
        /// <summary>The plugin sends letters outside plain ASCII as "?".</summary>
        private static string Plain(string s)
        {
            var o = new StringBuilder();
            foreach (char c in s) { if (o.Length >= 120) break; o.Append(c > 126 || c < 32 || c == ';' || c == '=' ? '?' : c); }
            return o.ToString().Trim();
        }
        /// <summary>What the names of these buses have in common, word by word: never more than is certain.</summary>
        private static (string, string) NameOf(List<OmsiBus> l)
        {
            if (!l.TrueForAll(b => b.Maker.Equals(l[0].Maker, StringComparison.OrdinalIgnoreCase))) return ("", "");
            var words = l[0].Model.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
            foreach (var b in l)
            {
                var w = b.Model.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                int n = 0;
                while (n < words.Count && n < w.Length && words[n].Equals(w[n], StringComparison.OrdinalIgnoreCase)) n++;
                words.RemoveRange(n, words.Count - n);
            }
            return (l[0].Maker, string.Join(" ", words));
        }
        /// <summary>Variables every bus has without listing them.</summary>
        private static bool Builtin(string n) => n.Equals("Velocity", StringComparison.OrdinalIgnoreCase) || n.StartsWith("PAX_", StringComparison.OrdinalIgnoreCase);
        private static bool Same(List<OmsiBus> l)
        {
            foreach (var b in l) if (!ReferenceEquals(b.FrontFog, l[0].FrontFog)) return false;
            return true;
        }
        /// <summary>Several buses fit: what holds for all of them.</summary>
        private static OmsiBus? Common(List<OmsiBus> l)
        {
            var o = new OmsiBus { File = l[0].File, Maker = l[0].Maker, Model = l[0].Model };
            if (l.TrueForAll(b => Alike(b.FrontFog, l[0].FrontFog) && Alike(b.RearFog, l[0].RearFog))) { o.FrontFog = l[0].FrontFog; o.RearFog = l[0].RearFog; }
            // the same switches and keys: they work alike (every press is checked in the game anyway)
            var like = l.Find(a => l.TrueForAll(b => (Same(b.LightSwitches, a.LightSwitches) || Alike(b.FrontFog, a.FrontFog)) && !a.LightKeys.Exists(k => !b.Triggers.Contains(k)) && !a.LightSwitches.Exists(v => !b.Vars.Contains(v))));
            if (like != null)
            {
                o.TakeLights(like); o.ModelFile = like.ModelFile; o.Scripts = like.Scripts; o.VarLists = like.VarLists; o.StrLists = like.StrLists; o.Consts = like.Consts;
                if (!l.TrueForAll(b => Same(new List<string>(b.StopVars.Keys), new List<string>(like.StopVars.Keys)))) o.StopVars.Clear();
                o.StopSwitch = l.TrueForAll(b => b.StopSwitch);
            }
            o.Exits = l.TrueForAll(b => b.Exits == l[0].Exits) ? l[0].Exits : -1;
            o.Leaf1 = l.TrueForAll(b => b.Leaf1 == l[0].Leaf1) ? l[0].Leaf1 : '\0';
            foreach (var kv in l[0].ExitLeaf) if (l.TrueForAll(b => b.ExitLeaf.TryGetValue(kv.Key, out int x) && x == kv.Value)) o.ExitLeaf[kv.Key] = kv.Value;
            o.Vars.UnionWith(l[0].Vars); o.Triggers.UnionWith(l[0].Triggers); o.KneelKeys.AddRange(l[0].KneelKeys);
            foreach (var b in l) { o.Triggers.IntersectWith(b.Triggers); o.KneelKeys.RemoveAll(k => !b.KneelKeys.Contains(k)); }
            return o;
        }
        private static bool Same(List<string> a, List<string> b) => a.Count == b.Count && !a.Exists(x => !b.Contains(x, StringComparer.OrdinalIgnoreCase));
        private static bool Alike(OmsiLamp a, OmsiLamp b)
        {
            if (a.Vars.Count != b.Vars.Count || a.Steps.Count != b.Steps.Count) return false;
            for (int i = 0; i < a.Steps.Count; i++) if (a.Steps[i].ToString() != b.Steps[i].ToString()) return false;
            return true;
        }

        // ---------------------------------------------------------------- what the plugin has to be able to press and read
        /// <summary>Keys these buses have beyond the built-in list.</summary>
        /// <summary>The passengers' stop buttons at door 2, 3 and 4.</summary>
        public static readonly string[] DoorAsk = { "door_haltewunsch", "door_haltewunsch_2", "door_haltewunsch_3" };
        public List<string> ExtraTriggers()
        {
            var o = new List<string>(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Add(string? t) { if (!string.IsNullOrEmpty(t) && seen.Add(t)) o.Add(t); }
            foreach (var b in List)
            {
                foreach (var s in b.FrontFog.Steps) Add(s.Trigger);
                foreach (var s in b.RearFog.Steps) Add(s.Trigger);
                foreach (string k in b.KneelKeys) Add(k);
                foreach (string k in b.LightKeys) Add(k);
                foreach (string k in b.WiperKeys) Add(k);
                foreach (string k in b.CockpitKeys) Add(k);
                foreach (string k in b.Triggers) if (OmsiTwin.IsDoorKey(k)) Add(k);
                foreach (string k in DoorAsk) if (b.Triggers.Contains(k)) Add(k);
                foreach (string k in OmsiStop.KeyNames) if (b.Triggers.Contains(k)) Add(k);
            }
            o.Sort(StringComparer.OrdinalIgnoreCase);
            return o;
        }

        /// <summary>The fog lamps and switches of these buses, the ones most buses share first.</summary>
        public List<string> ExtraVars()
        {
            var count = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            void Add(string v, int w) { count.TryGetValue(v, out int n); count[v] = n + w; }
            Add("Throttle", 100000);      // the stop brake lets go with it (see BrakeWatch)
            foreach (var b in List)
            {
                foreach (string v in b.StopVars.Keys) Add(v, 4);
                foreach (string v in b.DoorNeeds) Add(v, 3);
                foreach (string v in b.LeafNames) if (v.EndsWith("L", StringComparison.OrdinalIgnoreCase) || v.EndsWith("R", StringComparison.OrdinalIgnoreCase)) Add(v, 4);
                if (b.Vars.Contains("kneel_uplock") && b.Vars.Contains("kneel_setpoint")) Add("kneel_setpoint", 4);
                foreach (string v in b.LightSwitches) Add(v, 3);
                foreach (string v in b.WiperVars) Add(v, 1);
                foreach (string v in b.CockpitVars) Add(v, 1);
                foreach (string v in new[] { "bremse_halte", "door_20h_sw", "C2_Bremse_Haltestellenbremse", "vis_Tuersteuerung" }) if (b.Vars.Contains(v)) Add(v, 200);
                if (b.Vars.Contains("door_freigabe") && b.Triggers.Contains("cp_stopbrake_toggle")) Add("door_freigabe", 200);      // the stop brake comes first
                foreach (string v in b.LightNeeds.Keys) Add(v, 1);
                if (b.Vars.Contains("door0") && b.Vars.Contains("door2")) foreach (string v in new[] { "door4", "door6" }) if (b.Vars.Contains(v)) Add(v, 100);
                foreach (var l in new[] { b.FrontFog, b.RearFog })
                {
                    if (l.Vars.Count > 0) Add(l.Vars[0], l.Steps.Count > 0 ? 3 : 1);
                    if (l.Vars.Count > 1) Add(l.Vars[1], 1);
                    foreach (var s in l.Steps) Add(s.Var, 2);
                }
            }
            // what stands behind doors and brake: takes the room that is left
            var behind = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var b in List) for (int i = 0; i < b.Guards.Count; i++) if (!count.ContainsKey(b.Guards[i])) { behind.TryGetValue(b.Guards[i], out int n); behind[b.Guards[i]] = n + (b.Guards[i].EndsWith("sperre", StringComparison.OrdinalIgnoreCase) && b.Guards[i].IndexOf("fahr", StringComparison.OrdinalIgnoreCase) >= 0 ? 60 : i < 8 ? 3 : 1); }
            var o = new List<string>(count.Keys);
            o.Sort((x, y) => count[y] != count[x] ? count[y].CompareTo(count[x]) : string.Compare(x, y, StringComparison.OrdinalIgnoreCase));
            var rest = new List<string>(behind.Keys);
            rest.Sort((x, y) => behind[y] != behind[x] ? behind[y].CompareTo(behind[x]) : string.Compare(x, y, StringComparison.OrdinalIgnoreCase));
            o.AddRange(rest);
            return o;
        }

        public int HowMany(string var) { int n = 0; foreach (var b in List) if (b.Vars.Contains(var)) n++; return n; }
        /// <summary>Whether any installed bus lists this variable.</summary>
        public bool AnyBusHas(string var)
        {
            if (Builtin(var)) return true;
            foreach (var b in List) if (b.Vars.Contains(var)) return true;
            return false;
        }
    }
}
