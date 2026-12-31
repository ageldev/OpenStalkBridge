using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenStalkBridge
{
    /// <summary>
    /// The other switches of a bus - cabin lights, cruise control, retarder, mirror heating ... - worked out by pressing its keys in
    /// its own scripts beforehand (OmsiVm). The names only say which keys are worth a try; what a key is good for is decided by
    /// what it does. (On some buses the key called "upper deck light" switches the driver's lamp.)
    /// </summary>
    internal sealed class OmsiCockpit
    {
        /// <summary>One function of the stalk on this bus.</summary>
        internal sealed class Act
        {
            public string On = "";           // the key; "~x" = what the mouse does with button x (x_drag, then x_off)
            public string? Off;              // a key of its own to switch it off
            public bool Hold;                // works only as long as the button is pressed
            public string? Var;              // the switch behind it
            public float Rest;               // its value when switched off
            public string? First;            // a master switch that has to be on
            public string? FirstVar;
            public override string ToString() => On + (Off != null ? " / " + Off : "") + (Hold ? " (held)" : "") + (First != null ? " after " + First : "");
        }
        public readonly Dictionary<string, Act> Acts = new Dictionary<string, Act>(StringComparer.Ordinal);

        // ---- cabin lights: every combination of its switches
        internal sealed class Light
        {
            public float[] Sw = Array.Empty<float>();
            public int Lit;                  // lamps burning
            public bool Driver;              // the driver's lamp is among them
            public readonly List<(string Key, int To)> Ways = new List<(string, int)>();
        }
        public readonly List<Light> Cabin = new List<Light>();
        public readonly List<string> CabinVars = new List<string>();
        public string CabinLamps = "";

        // ---- cruise control
        internal sealed class Cruise
        {
            public readonly List<string> On = new List<string>();      // keys one after the other
            public readonly List<string> Off = new List<string>();
            public string? Up, Down;
            public string Active = "", Speed = "";
            public float ActiveFrom = 0.5f;
            public readonly List<string> SpeedTwins = new List<string>();
            public bool Current;             // takes the speed the bus is doing (else the speed is written)
        }
        public Cruise? Tempomat;

        // ---- a retarder lever with steps
        internal sealed class Steps { public string Up = "", Down = ""; public string? Var; public int Max; public bool Lever; }
        public Steps? Retarder;

        // ---------------------------------------------------------------- which keys are worth a try
        private static Regex Rx(string s) => new Regex(s, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Helper = Rx("_off$|_drag$|_external$|_mouse$|^ev_|sound|^snd|_visible$|_open$");
        private sealed class Family
        {
            public string Name = ""; public Regex Keys = null!; public Regex? Not; public Regex[] First = Array.Empty<Regex>(); public int Max = 3; public bool Drag;
        }
        private static Family F(string name, string keys, string? not = null, int max = 3, bool drag = false, params string[] first)
            => new Family { Name = name, Keys = Rx(keys), Not = not == null ? null : Rx(not), Max = max, Drag = drag, First = Array.ConvertAll(first, Rx) };

        private static readonly Family Driver = F("driverlight", @"fahrerlicht|driver_?s?_?light|cab_?light|licht_kasse_1|cp_licht_fahrer|swiatlo_kier|oswietlenie_kier", @"visual|_oben|_unten|toggle_dn|toggle_up|test", 3, false, "^cp_fahrerlicht_toggle$");
        private static readonly Family CabinKeys = F("cabin", @"licht|light|innen|beleuchtung|swiat|oswiet|salon|saloon|lamp|^cp_intl", @"kw_|nebel|fog|blink|warn|brems|brake|stand|abbl|fern|schein|tagfahr|drl|head|park|beacon|rundum|kasse|lese|tuer|door|test|fahrer|driver|cab_?light|dash|zwierz|horn|fms|luft|heiz|elec|entrieg|lautspr|decke|taster_haltew|screen|hatch|clock|high|low_?beam|indicator|reverse|sign|matrix|display|gelenk|cluster|hide|visible|show|spiegel|motor|brand|toilet", 8, false,
            "^cp_licht_(unterdeck|oberdeck|untenrechts)_toggle$", @"^cp_innenlicht", @"^cp_licht_group", @"interior|innenlicht|saloon|salon");
        private static readonly Family[] Simple =
        {
            F("mirror", @"spiegelheiz|mirror.{0,4}heat|heat.{0,4}mirror|mirror_obogrev|mirrors?_defrost", null, 3, false, "toggle$"),
            F("fan", @"heizluefter.*toggle$|driverluft_toggle|^fanswitch|^cp_fan$|fahrerluefter|cp_luefter_toggle|rear_fan_toggle|fahrergeblaese|driver.?fan", "temp|drv_fl|speed", 4, false, "^cp_heizluefter_toggle$", "driverluft_toggle", "^fanswitch$"),
            F("aircon", @"klimator(_\d)?_toggle|klimator_sw$|taster_klima$|cp_klima_?sw|auto_klimat_toggle|klima_kier_toggle|aircon|fahrerklima|klimaanlage|cp_klima$|cp_ac_", "gross|klein|variante|temp", 4, false, @"klimator_toggle", "taster_klima$", "klimator_sw$"),
            F("asr", @"asr|traction", "abs_|start|sensor", 4, false, "^cp_schalter_asr_off_toggle$", @"asr.*toggle$", @"asr_aus_1$"),
        };
        private static readonly Family Limiter = F("limiter", @"limiter_toggle|speed_?limiter|lenkrad_lim$", "km", 2);
        private static readonly Family Blinds = F("blind", @"rollo|sonnenblende|sonnenrollo|sunblind|cp_blind|sunshade", @"fenster|paxside|seiten|_s_|spiegel|stop|arm|manuell|wunsch|\d_toggle|[23]_retract", 6, false, @"front|_v_|vorn", @"^cp_rollo_");
        private static readonly Family Raise = F("raise", @"wagenkasten_anheben|hub_(up|dn|mstr)|niveau_sw|ferry(lift)?(up|down)?switch|fahrniveau|fahrzeug_?heben", null, 6);
        private static readonly Family CruiseKeys = F("cruise", @"tempomat|cruise|lenkrad_(tempo|plus|minus|aus|set|res|ok)|speedtronic|bremsomat", "test|visible|kontroll", 10, true);
        private static readonly Family RetarderKeys = F("retarder", @"retard|intarder|telma", "disable|uncoupled|gral|test|sound", 8);
        private static readonly Family Knick = F("articulation", @"knick_?(ovrd|freigabe|override)|articulation_?(override|release)|gelenk_?freigabe", null, 1);
        private static readonly Family Engine = F("engine", @"^kw_m_enginestart$|^kw_m_engine_startbutton$|^kw_m_enginestart_panel$|^enginestartswitch$|^cp_sw_enginestart$", null, 1, false, "^kw_m_enginestart$");
        private static readonly Family Power = F("power", @"^cp_batterietrennschalter_toggle$|^kw_batterietrennschalter$|^cp_batterie_toggle$", null, 1, false, "^cp_batterietrennschalter_toggle$");
        private static readonly Family NextStop = F("nextstop", @"^ibis_vor$|^cp_ibis_vor$|^c2_display_swnext$", null, 1, false, "^ibis_vor$");
        private static readonly Family StopBrake = F("stopbrake", @"^cp_stopbrake_toggle$|^c2_cp_bt_haltestellenbremse$|haltestellenbremse_toggle", null, 1);

        private static readonly Family[] All = MakeAll();
        private static Family[] MakeAll() { var l = new List<Family> { Driver, CabinKeys, Blinds, Raise, CruiseKeys, RetarderKeys, Knick, Engine, Power, NextStop, StopBrake, Limiter }; l.AddRange(Simple); return l.ToArray(); }

        /// <summary>The keys of a bus that belong to a family, the likeliest first.</summary>
        private static List<string> Keys(IEnumerable<string> triggers, Family f)
        {
            var have = triggers as ICollection<string> ?? new List<string>(triggers);
            var o = new List<string>();
            foreach (string t in have)
            {
                string k = t;
                if (f.Drag && t.EndsWith("_drag", StringComparison.OrdinalIgnoreCase))
                {
                    string b = t.Substring(0, t.Length - 5);
                    if (Has(have, b)) continue;
                    k = b;
                }
                if (Helper.IsMatch(k) || !f.Keys.IsMatch(k) || (f.Not != null && f.Not.IsMatch(k))) continue;
                k = k.Length == t.Length ? t : "~" + k;
                if (!o.Contains(k)) o.Add(k);
            }
            int Rank(string k) { for (int i = 0; i < f.First.Length; i++) if (f.First[i].IsMatch(k)) return i; return f.First.Length; }
            o.Sort((a, b) => Rank(a) != Rank(b) ? Rank(a) - Rank(b) : string.CompareOrdinal(a.ToLowerInvariant(), b.ToLowerInvariant()));
            if (o.Count > f.Max) o.RemoveRange(f.Max, o.Count - f.Max);
            return o;
            static bool Has(ICollection<string> c, string n) { if (c.Contains(n)) return true; foreach (string x in c) if (x.Equals(n, StringComparison.OrdinalIgnoreCase)) return true; return false; }
        }

        /// <summary>Everything the plugin must be able to press for these functions.</summary>
        public static List<string> Wanted(ICollection<string> triggers)
        {
            var o = new List<string>();
            foreach (var f in All)
                foreach (string k in Keys(triggers, f))
                    if (k[0] == '~') { o.Add(k.Substring(1) + "_drag"); o.Add(k.Substring(1) + "_off"); }
                    else o.Add(k);
            return o;
        }
        private static readonly Regex StateVar = Rx(@"^(cp_licht_(unterdeck|oberdeck|untenrechts|group3|passenger)_sw|cp_intlights_targeton|cp_fahrgastraumlicht_sw|vdv_licht_(links|rechts)|c2_cp_bt_licht)$|(tempomat|cruise(control)?)_?(aktiv|active|on|vel|target)(_ex)?$|^(handretarderstufe|cockpit_retarderhebel_stufe|hebel_ratardera)$|^lights_beleuchtung_(oberdeck|unterdeck|vorn)$|^(antrieb_getr_gangwahl|cockpit_gang_sw|cockpit_gang[D12]|cp_gangwahlschalter|currentgear|gear_selector|c2_getriebe_gangwahl)$");
        /// <summary>Switches that tell how things stand; without them the app remembers what it pressed.</summary>
        public static List<string> WantedVars(ICollection<string> vars) { var o = new List<string>(); foreach (string v in vars) if (StateVar.IsMatch(v)) o.Add(v); return o; }

        /// <summary>Scripts of engine or display that hold such keys as well.</summary>
        public static readonly Regex InMachinery = Rx(@"\{trigger:[^}]*(tempomat|cruise|limiter|lenkrad_|retard|klima|heizluefter|luft|innenl|licht_|kw_m_engine)");

        // ---------------------------------------------------------------- the analysis
        private readonly OmsiProgram _p;
        private readonly OmsiVm _m;
        private (float[] V, string[] S, float T) _base;
        private readonly HashSet<int> _noisy = new HashSet<int>();
        private readonly Func<string, bool> _can;
        private static readonly Regex Noise = Rx(@"anim|timer|time$|_t$|random|zufall|_pos$|rpm|temp|speed|sound|snd|pult_|display|debug|count|last|prev|cockpit_light|actia|drag|repeat|_ang|refl|glow|bulb|birne|screen|indicator|ecas|additional|visual|_led$|_lm$|spot|textcoord|function|bright|_v$|_rot$");

        /// <summary>can: whether the plugin can press a key (an older list in the running game may lack it).</summary>
        public OmsiCockpit(OmsiProgram p, OmsiBus bus, IDictionary<string, double>? live, Func<string, bool> can)
        {
            _p = p; _can = can;
            _m = OmsiVm.Ready(p);
            if (live != null) foreach (var kv in live) { int i = p.Var(kv.Key); if (i >= 0 && bus.DoorNeeds.Contains(kv.Key)) _m.Pin(i, (float)kv.Value); }
            Pin("Velocity", 0); Pin("Velocity_Ground", 0); Pin("Throttle", 0); Pin("engine_on", 1); Pin("bremse_feststell", 0);
            _m.Frames(60);
            Noisy();

            Gear();
            Light_(bus);
            foreach (var f in Simple) { var a = Switch(Keys(p.Keys.Keys, f)); if (a != null) Acts[f.Name] = a; }
            Blind();
            Lift();
            foreach (var f in new[] { Knick, Engine }) { var k = Usable(f); if (k.Count > 0) Acts[f.Name] = new Act { On = k[0], Hold = true }; }
            foreach (var f in new[] { Power, NextStop, StopBrake }) { var k = Usable(f); if (k.Count > 0) Acts[f.Name] = new Act { On = k[0] }; }

            Pin("Velocity", 50); Pin("Velocity_Ground", 50 / 3.6f);
            _m.Load(_base); _m.Frames(40); Noisy();
            FindCruise();
            { var a = Switch(Keys(p.Keys.Keys, Limiter)); if (a != null) Acts[Limiter.Name] = a; }
            FindRetarder();
        }

        private void Pin(string n, float v) { int i = _p.Var(n); if (i >= 0) _m.Pin(i, v); }
        private void Noisy()
        {
            _base = _m.Save(); _noisy.Clear();
            for (int f = 0; f < 40; f++) { _m.Frames(1); for (int i = 0; i < _m.V.Length; i++) if (_m.V[i] != _base.V[i]) _noisy.Add(i); }
            _m.Load(_base);
        }
        private bool Can(string key) => key[0] == '~' ? _can(key.Substring(1) + "_drag") && _can(key.Substring(1) + "_off") : _can(key);
        private List<string> Usable(Family f) => Keys(_p.Keys.Keys, f).FindAll(Can);

        private void Down(string key) { if (key[0] == '~') _m.Key(key.Substring(1) + "_drag"); else _m.Key(key); }
        private void Up(string key) => _m.Key((key[0] == '~' ? key.Substring(1) : key) + "_off");
        private void Press(string key, int rest = 20) { Down(key); _m.Frames(1); Up(key); _m.Frames(rest); }

        /// <summary>The switches that stand otherwise than before.</summary>
        private List<int> Changed(float[] was)
        {
            var o = new List<int>();
            for (int i = 0; i < was.Length; i++)
                if (Math.Abs(_m.V[i] - was[i]) > 0.4f && !_noisy.Contains(i) && !_m.IsPinned(i) && !Noise.IsMatch(_p.VarNames[i]) && Math.Abs(_m.V[i] * 2 - MathF.Round(_m.V[i] * 2)) < 0.001f) o.Add(i);
            return o;
        }
        private static readonly Regex GoodVar = Rx(@"_sw$|targeton|_on$|aktiv|active|_off$|state$");
        private int Best(List<int> l) { foreach (int i in l) if (GoodVar.IsMatch(_p.VarNames[i])) return i; return l.Count > 0 ? l[0] : -1; }

        /// <summary>A switch: one key for on and off, or one for each.</summary>
        private Act? Switch(List<string> keys)
        {
            keys = keys.FindAll(Can);
            Act? held = null;
            foreach (string k in keys)
            {
                _m.Load(_base);
                Down(k); _m.Frames(3);
                bool while_ = Changed(_base.V).Count > 0;
                Up(k); _m.Frames(20);
                var c = Changed(_base.V);
                if (c.Count == 0) { if (while_ && held == null) held = new Act { On = k, Hold = true }; continue; }
                int v = Best(c);
                var on = _m.Save();
                var a = new Act { On = k, Var = _p.VarNames[v], Rest = _base.V[v] };
                bool Back() => Math.Abs(_m.V[v] - _base.V[v]) < 0.01f;
                for (int n = 0; n < 4; n++) { Press(k); if (Back()) return a; }       // the same key again (some go round over several positions)
                foreach (string o in keys)
                {
                    if (o == k) continue;
                    _m.Load(on); Press(o);
                    if (Back()) { a.Off = o; return a; }
                }
            }
            return held;
        }

        // ---------------------------------------------------------------- the gear selector
        /// <summary>The variable that tells what is selected, and its value for each of R (-1), N (0) and D (1).</summary>
        public string? GearVar;
        public readonly Dictionary<float, int> GearValue = new Dictionary<float, int>();
        private static readonly string[] GearVars = { "antrieb_getr_gangwahl", "cockpit_gang_sw", "cp_gangwahlschalter", "c2_getriebe_gangwahl", "gear_selector", "currentgear" };
        private void Gear()
        {
            foreach (string k in new[] { "automatic_D", "automatic_N", "automatic_R" }) if (!_p.Keys.ContainsKey(k)) return;
            Pin("Brake", 1);
            float[] After(params string[] keys) { _m.Load(_base); foreach (string k in keys) { _m.Key(k); _m.Frames(8); _m.Key(k + "_off"); _m.Frames(100); } return (float[])_m.V.Clone(); }
            var d = After("automatic_D"); var r = After("automatic_R"); var n = After("automatic_D", "automatic_N"); var n2 = After("automatic_R", "automatic_N");
            foreach (string name in GearVars)
            {
                int i = _p.Var(name);
                if (i < 0 || Math.Abs(d[i] - n[i]) < 0.4f || Math.Abs(r[i] - n[i]) < 0.4f || Math.Abs(d[i] - r[i]) < 0.4f || Math.Abs(n[i] - n2[i]) > 0.1f) continue;
                GearVar = _p.VarNames[i];
                GearValue[MathF.Round(r[i], 1)] = -1; GearValue[MathF.Round(n[i], 1)] = 0; GearValue[MathF.Round(d[i], 1)] = 1;
                foreach (string k in new[] { "automatic_1", "automatic_2", "automatic_3" })
                    if (_p.Keys.ContainsKey(k)) { float v = MathF.Round(After(k)[i], 1); if (!GearValue.ContainsKey(v)) GearValue[v] = 1; }
                break;
            }
            int b = _p.Var("Brake"); if (b >= 0) _m.Unpin(b);
            _m.Load(_base);
        }

        // ---------------------------------------------------------------- lights inside
        private static readonly Regex CabinLamp = Rx(@"^lights?_(beleuchtung|fahrgast|innen|saloon|salon|interior|cabin)|^deckenleuchten|^licht_(links|rechts)_visual$|^c2_cp_licht_(voll|mittel|dimmen|vl|vr)$|^cp_intlights_\d$|^interior_?light|^innenlicht");
        private static readonly Regex NotCabin = Rx("tuer|door|gelenk|driver|fahrer(?!g)|modi|_sw|sound|timer");

        /// <summary>The variables behind the lamps inside, from the bus's model.</summary>
        internal static List<string> ModelLamps(string file)
        {
            var o = new List<string>();
            try
            {
                if (file.Length == 0 || !File.Exists(file) || new FileInfo(file).Length > 12_000_000) return o;
                string? was = null;
                foreach (string l in File.ReadLines(file, Encoding.Latin1))
                {
                    string t = l.Trim();
                    if (was != null && t.Length > 0 && !float.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out _) && !o.Contains(t)) o.Add(t);
                    was = t.Equals("[interiorlight]", StringComparison.OrdinalIgnoreCase) ? t : null;
                }
            }
            catch { }
            return o;
        }

        private const int MaxLights = 40;
        private void Light_(OmsiBus bus)
        {
            var model = new HashSet<int>();
            foreach (string n in ModelLamps(bus.ModelFile)) { int i = _p.Var(n); if (i >= 0) model.Add(i); }
            // the driver's lamp first: it is not one of the others
            var d = Switch(Keys(_p.Keys.Keys, Driver));
            var driver = new HashSet<int>();
            if (d != null)
            {
                Acts["driverlight"] = d;
                _m.Load(_base); Press(d.On);
                for (int i = 0; i < _m.V.Length; i++) if (_m.V[i] >= 0.5f && _base.V[i] < 0.5f && !_noisy.Contains(i)) driver.Add(i);
            }
            var keys = Usable(CabinKeys);
            if (d != null) keys.RemoveAll(k => k == d.On || k == d.Off);
            if (keys.Count == 0) return;
            var lamps = new HashSet<int>(); var sw = new List<int>();
            foreach (string k in keys)
            {
                _m.Load(_base); Press(k);
                for (int i = 0; i < _m.V.Length; i++)
                    if (Math.Abs(_m.V[i] - _base.V[i]) > 0.4f && !_noisy.Contains(i) && !driver.Contains(i) && (model.Contains(i) || (CabinLamp.IsMatch(_p.VarNames[i]) && !NotCabin.IsMatch(_p.VarNames[i])))) lamps.Add(i);
                foreach (int i in Changed(_base.V)) if (!sw.Contains(i) && sw.Count < 24) sw.Add(i);
            }
            if (lamps.Count == 0)
                foreach (int i in sw) if (Regex.IsMatch(_p.VarNames[i], "licht|light", RegexOptions.IgnoreCase) && !driver.Contains(i) && !Regex.IsMatch(_p.VarNames[i], "fahrer(?!g)|driver|visible", RegexOptions.IgnoreCase)) lamps.Add(i);       // no lamp known: the switches themselves
            if (lamps.Count == 0) return;
            foreach (int i in lamps) if (!sw.Contains(i)) sw.Add(i);
            CabinLamps = (model.Overlaps(lamps) ? "model: " : "") + string.Join(", ", new List<int>(lamps).ConvertAll(i => _p.VarNames[i]));

            var saved = new List<(float[], string[], float)>(); var index = new Dictionary<string, int>(StringComparer.Ordinal);
            int Find()
            {
                var v = new float[sw.Count]; int lit = 0; bool drv = false;
                for (int k = 0; k < v.Length; k++) v[k] = MathF.Round(_m.V[sw[k]] * 2) / 2;
                foreach (int i in lamps) if (Math.Abs(_m.V[i]) >= 0.5f) lit++;
                foreach (int i in driver) if (_m.V[i] >= 0.5f) drv = true;
                string id = string.Join(",", v);
                if (index.TryGetValue(id, out int at)) return at;
                if (Cabin.Count >= MaxLights) return -1;
                index[id] = at = Cabin.Count; Cabin.Add(new Light { Sw = v, Lit = lit, Driver = drv }); saved.Add(_m.Save());
                return at;
            }
            _m.Load(_base); Find();
            for (int at = 0; at < Cabin.Count; at++)
                foreach (string k in keys)
                {
                    _m.Load(saved[at]); Press(k);
                    int to = Find();
                    if (to >= 0 && to != at) Cabin[at].Ways.Add((k, to));
                }
            foreach (int i in sw) CabinVars.Add(_p.VarNames[i]);
            bool any = false; foreach (var s in Cabin) if (s.Lit != Cabin[0].Lit) any = true;
            if (!any) { Cabin.Clear(); CabinVars.Clear(); }
        }

        /// <summary>The keys from one combination to another; null = there is no way.</summary>
        public List<(string Key, int To)>? CabinRoute(int from, Predicate<Light> goal)
        {
            var by = new Dictionary<int, (int From, string Key)>(); var q = new Queue<int>(); q.Enqueue(from); by[from] = (-1, "");
            while (q.Count > 0)
            {
                int at = q.Dequeue();
                if (goal(Cabin[at]))
                {
                    var r = new List<(string, int)>();
                    for (int i = at; by[i].From >= 0; i = by[i].From) r.Insert(0, (by[i].Key, i));
                    return r;
                }
                foreach (var (k, to) in Cabin[at].Ways) if (!by.ContainsKey(to)) { by[to] = (at, k); q.Enqueue(to); }
            }
            return null;
        }

        // ---------------------------------------------------------------- sun blind, raising the bus
        private static readonly Regex BlindVar = Rx(@"(rollo|sonnenblende|sonnenrollo|blind).*pos$|^rollo_[vs]$|rollo.*_y$|sonnenblende_front_pos");
        private static readonly Regex DownName = Rx("down|runter|_dn|wippl|_0$|ab$"), UpName = Rx("up|hoch|retract|wippu|_1$|auf$");
        private static readonly Regex SaysDown = Rx("down|runter"), SaysUp = Rx("_up|hoch");
        private void Blind()
        {
            var keys = Usable(Blinds);
            if (keys.Count == 0) return;
            var pos = new List<int>();
            for (int i = 0; i < _p.VarNames.Count; i++) if (BlindVar.IsMatch(_p.VarNames[i]) && !_m.IsPinned(i)) pos.Add(i);
            string? down = null, up = null; int v = -1;
            // where the names say it plainly they count (some scripts count the blind from below)
            string? nd = keys.Find(k => SaysDown.IsMatch(k)), nu = keys.Find(k => SaysUp.IsMatch(k));
            if (nd != null && nu != null) { Acts["blinddown"] = new Act { On = nd, Hold = true }; Acts["blindup"] = new Act { On = nu, Hold = true }; return; }
            foreach (string k in keys)
            {
                _m.Load(_base); Down(k); _m.Frames(25);
                foreach (int i in pos) if (_m.V[i] > _base.V[i] + 0.01f && down == null) { down = k; v = i; }
                Up(k);
            }
            var half = _base;
            if (pos.Count > 0)
            {
                _m.Load(_base); foreach (int i in pos) _m.V[i] = 0.6f; _m.Frames(5); half = _m.Save();
                foreach (string k in keys)
                {
                    if (k == down || up != null) continue;
                    _m.Load(half); Down(k); _m.Frames(25); Up(k); _m.Frames(20);
                    foreach (int i in pos) if ((v < 0 || i == v) && _m.V[i] < half.V[i] - 0.01f) up = k;
                }
            }
            down ??= keys.Find(k => DownName.IsMatch(k)); up ??= keys.Find(k => k != down && UpName.IsMatch(k));
            if (down != null) Acts["blinddown"] = new Act { On = down, Hold = true };
            if (up != null) Acts["blindup"] = new Act { On = up, Hold = true };
        }

        private void Lift()
        {
            var keys = Usable(Raise);
            string? mstr = keys.Find(k => k.IndexOf("mstr", StringComparison.OrdinalIgnoreCase) >= 0);
            keys.RemoveAll(k => k == mstr);
            var dn = Rx(@"_dn|down|runter|swl$|_sw_l$"); var up = Rx(@"_up|up|hoch|swu$|_sw_u$|anheben$|heben$");
            string? d = keys.Find(k => dn.IsMatch(k)), u = keys.Find(k => k != d && !dn.IsMatch(k) && up.IsMatch(k));
            if (u != null) Acts["raise"] = new Act { On = u, Hold = true, First = mstr, FirstVar = mstr == null ? null : "cp_hub_mstr_sw" };
            if (d != null) Acts["lower"] = new Act { On = d, Hold = true, First = mstr, FirstVar = mstr == null ? null : "cp_hub_mstr_sw" };
        }

        // ---------------------------------------------------------------- cruise control
        private static readonly Regex CruiseOn = Rx(@"(tempomat|cruise(control)?)_?(aktiv|active|on|ein|set)$");
        private static readonly Regex CruiseSpeed = Rx(@"(tempomat|cruise(control)?)_?(vel|speed|target|soll|v)$");
        private void FindCruise()
        {
            var keys = Usable(CruiseKeys);
            if (keys.Count == 0) return;
            var act = new List<int>(); var spd = new List<int>();
            for (int i = 0; i < _p.VarNames.Count; i++) { if (CruiseOn.IsMatch(_p.VarNames[i])) act.Add(i); else if (CruiseSpeed.IsMatch(_p.VarNames[i])) spd.Add(i); }
            if (act.Count == 0) return;
            var start = _base;
            // an option of the bus: with -1 here it has none, but another one of the same kind may
            foreach (int i in act) if (start.V[i] < -0.5f) { _m.Load(start); _m.V[i] = 0; foreach (string o in new[] { "vis_Tempomat", "vis_sv_Tempomat", "vis_cti_Tempomat" }) Pin(o, 1); _m.Frames(5); _m.V[i] = 0; start = _m.Save(); }

            // on: the shortest row of keys that sets it
            var q = new Queue<((float[], string[], float) At, List<string> Way)>(); q.Enqueue((start, new List<string>()));
            Cruise? c = null; (float[] V, string[] S, float T) on = default; int tries = 0; int a = -1;
            while (q.Count > 0 && c == null && tries < 90)
            {
                var (at, way) = q.Dequeue();
                foreach (string k in keys)
                {
                    tries++;
                    _m.Load(at); Press(k, 30);
                    foreach (int i in act) if (Math.Abs(_m.V[i] - 1) < 0.1f && Math.Abs(start.V[i] - 1) > 0.5f) { a = i; break; }
                    var w = new List<string>(way) { k };
                    if (a >= 0) { c = new Cruise { Active = _p.VarNames[a] }; c.On.AddRange(w); on = _m.Save(); break; }
                    if (w.Count < 2) q.Enqueue((_m.Save(), w));
                }
            }
            if (c == null) return;
            // off
            foreach (string k in keys)
            {
                _m.Load(on); Press(k, 30);
                if (_m.V[a] < 0.5f) { c.Off.Add(k); if (k == c.On[0] && c.On.Count == 1) { c.Off.Clear(); c.Off.Add(k); break; } if (Rx("aus|off|abbr|cancel|memo|toggle").IsMatch(k)) { c.Off.Clear(); c.Off.Add(k); break; } if (c.Off.Count > 1) c.Off.RemoveAt(1); }
            }
            // speed
            int s = -1;
            foreach (int i in spd) if (on.V[i] > 10 && (s < 0 || Math.Abs(on.V[i] - 50) < Math.Abs(on.V[s] - 50))) s = i;
            if (s < 0) { Tempomat = c; return; }
            c.Speed = _p.VarNames[s]; c.Current = Math.Abs(on.V[s] - 50) < 3;
            for (int i = 0; i < _p.VarNames.Count; i++) if (_p.VarNames[i].Equals(c.Speed + "_ex", StringComparison.OrdinalIgnoreCase)) c.SpeedTwins.Add(_p.VarNames[i]);
            foreach (string k in keys)
            {
                _m.Load(on); Press(k, 10);
                if (_m.V[a] < 0.5f) continue;
                float x = _m.V[s] - on.V[s];
                if (x > 0.5f && x < 11 && c.Up == null) c.Up = k; else if (x < -0.5f && x > -11 && c.Down == null) c.Down = k;
            }
            Tempomat = c;
        }

        // ---------------------------------------------------------------- retarder
        private static readonly Regex StepVar = Rx(@"^(handretarderstufe|cockpit_retarderhebel_stufe|hebel_ratardera|cp_retarder_sw|antrieb_retarderstufe|retarder_?(stage|step|stufe|sw))$");
        private void FindRetarder()
        {
            var keys = Usable(RetarderKeys);
            var up = keys.FindAll(k => Regex.IsMatch(k, "plus|aufschalten|wiecej|_up$|hoch", RegexOptions.IgnoreCase));
            var dn = keys.FindAll(k => Regex.IsMatch(k, "minus|abschalten|mniej|_down$|_dn$|runter", RegexOptions.IgnoreCase));
            foreach (string u in up)
            {
                // the step that a press raises by one
                _m.Load(_base); Press(u, 25);
                int v = -1;
                for (int i = 0; i < _p.VarNames.Count && v < 0; i++) if (StepVar.IsMatch(_p.VarNames[i]) && !_noisy.Contains(i) && Math.Abs(_m.V[i] - _base.V[i] - 1) < 0.01f) v = i;
                if (v < 0) continue;
                int n = 1; float x = _m.V[v];
                while (n < 8) { Press(u, 25); if (_m.V[v] < x + 0.5f) break; x = _m.V[v]; n++; }
                var top = _m.Save();
                foreach (string d in dn)
                {
                    _m.Load(top); Press(d, 25);
                    if (_m.V[v] > x - 0.5f) continue;
                    Retarder = new Steps { Up = u, Down = d, Var = _p.VarNames[v], Max = n };
                    return;
                }
            }
        }

        /// <summary>For the log: what was found.</summary>
        public string Told()
        {
            var o = new List<string>();
            if (Cabin.Count > 0) o.Add("cabin lights (" + Cabin.Count + " positions)");
            foreach (var kv in Acts) o.Add(kv.Key + " = " + kv.Value);
            if (Tempomat != null) o.Add("cruise = " + string.Join(">", Tempomat.On) + (Tempomat.Off.Count > 0 ? " / " + Tempomat.Off[0] : "") + (Tempomat.Up != null ? " +" + Tempomat.Up : "") + (Tempomat.Down != null ? " -" + Tempomat.Down : ""));
            if (Retarder != null) o.Add("retarder = " + Retarder.Up + " / " + Retarder.Down + " (" + Retarder.Max + ")");
            if (GearVar != null) o.Add("selector = " + GearVar);
            return o.Count == 0 ? "nothing" : string.Join("; ", o);
        }
    }
}
