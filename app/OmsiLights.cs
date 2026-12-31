using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace OpenStalkBridge
{
    /// <summary>What is lit outside.</summary>
    internal struct OmsiLit : IEquatable<OmsiLit>
    {
        public byte Level;               // 0 dark, 1 parking lamps, 2 low beam
        public bool High, Front, Rear;   // high beam, front and rear fog light
        public bool Equals(OmsiLit o) => Level == o.Level && High == o.High && Front == o.Front && Rear == o.Rear;
        public override bool Equals(object? o) => o is OmsiLit x && Equals(x);
        public override int GetHashCode() => Level | (High ? 4 : 0) | (Front ? 8 : 0) | (Rear ? 16 : 0);
        public override string ToString() => (Level == 0 ? "off" : Level == 1 ? "parking" : "low") + (High ? "+high" : "") + (Front ? "+front fog" : "") + (Rear ? "+rear fog" : "");
    }

    /// <summary>
    /// The light switches of one bus, worked out by running its own scripts beforehand: every position they can be in, what is lit
    /// there, and which key leads from one to the next. The app looks up where the switches stand, takes the shortest way and
    /// presses exactly those keys, instead of trying keys in the game.
    /// </summary>
    internal sealed class OmsiLights
    {
        internal sealed class Way
        {
            public string Cmd = "";          // T:key or V:variable=value
            public int To;                   // the state it leads to
            public OmsiLit Held;             // what is lit while the key is down
            public int Cost;
            public string? Also; public bool Guess;             // a second variable the bus's own switch sets together with it
        }
        internal sealed class State
        {
            public float[] Sw = Array.Empty<float>();    // the switches (Vars)
            public OmsiLit Lit;              // what the driver switched on
            public OmsiLit Lamps;            // what is lit (differs only on buses without parking lamps of their own)
            public bool Auto;                // a sensor decides here (dark / daylight), not the driver
            public readonly List<Way> Ways = new List<Way>();
        }
        public readonly List<string> Vars = new List<string>();   // the switches that tell the states apart
        public readonly List<State> States = new List<State>();
        public readonly string[] Low, Stand, HighLamp, Front, Rear;

        private static readonly string[] LowNames = { "lights_abbl", "lights_lowbeam", "lights_abblend", "lights_man_abbl", "C2_Abblendlicht", "lights_abbl1", "C2_CP_AZ_Abblendlicht" };
        private static readonly string[] HighNames = { "lights_fern", "lights_highbeam", "lights_mainbeam", "lights_man_fern", "C2_Fernlicht", "lights_fern1", "C2_CP_AZ_Fernlicht" };
        private static readonly string[] StandNames = { "lights_stand", "lights_sidelights", "lights_man_stand", "C2_Standlicht", "lights_stand2" };
        public static readonly string[] LampNames;
        static OmsiLights() { var l = new List<string>(LowNames); l.AddRange(HighNames); l.AddRange(StandNames); LampNames = l.ToArray(); }

        private readonly OmsiVm _m;
        private readonly int[] _low, _stand, _high, _front, _rear;

        private int[] Pick(IEnumerable<string> names, out string[] got)
        {
            var i = new List<int>(); var g = new List<string>();
            foreach (string n in names) { int v = _m.P.Var(n); if (v >= 0 && !i.Contains(v)) { i.Add(v); g.Add(n); } }
            got = g.ToArray(); return i.ToArray();
        }
        private bool Any(int[] v) { foreach (int i in v) if (Math.Abs(_m.V[i]) > 0.05f) return true; return false; }
        private OmsiLit Lit() => new OmsiLit { Level = (byte)(Any(_low) ? 2 : Any(_stand) ? 1 : 0), High = Any(_high), Front = Any(_front), Rear = Any(_rear) };

        private const int Held = 1, Settle = 14, Rest = 90;      // the plugin presses a key for one frame

        /// <summary>live: the values the game reports now (switches, and what the lamps depend on besides them).</summary>
        public OmsiLights(OmsiProgram p, OmsiBus bus, IDictionary<string, double>? live, Func<string, double, int>? levels = null, Func<string, double?>? stands = null)
        {
            _m = OmsiVm.Ready(p);
            var low = new List<string>(LowNames); var high = new List<string>(HighNames);
            if (p.Var("lights_highbeam") >= 0) { high.Remove("lights_mainbeam"); low.Add("lights_mainbeam"); }    // there it is the low beam
            _low = Pick(low, out Low); _high = Pick(high, out HighLamp); _stand = Pick(StandNames, out Stand);
            _front = Pick(NoFront(bus, live) ? new List<string>() : bus.FrontFog.Vars, out Front); _rear = Pick(bus.RearFog.Vars, out Rear);
            if (_low.Length + _stand.Length == 0) return;

            foreach (string s in bus.LightSwitches) { int i = p.Var(s); if (i >= 0) _m.Unpin(i); }
            // where the lamps need something that is not a light switch (the ignition key, an option of the bus): as the game has it
            foreach (var c in bus.LightNeeds)
                if (live != null && live.TryGetValue(c.Key, out double v)) Hold(c.Key, OmsiBuses.IsIgnition(c.Key) ? Math.Max(v, c.Value) : v);
                else if (OmsiBuses.FogOrIgnition(c.Key)) Hold(c.Key, c.Value);      // not known: take it as fitted / switched on
            // from the state the bus is really in, not from a bus at rest (see OmsiTwin)
            if (stands != null) for (int i = 0; i < p.VarNames.Count; i++) if (!_m.IsPinned(i) && stands(p.VarNames[i]) is double x) _m.V[i] = (float)x;
            if (live != null) foreach (string s in bus.LightSwitches) if (live.TryGetValue(s, out double v)) Set(s, v);
            _m.Frames(20);

            foreach (var kv in bus.KnobTwins) _twins[kv.Key] = kv.Value;
            var sw = new List<int>();
            foreach (string s in bus.LightSwitches) { int i = p.Var(s); if (i >= 0 && !_m.IsPinned(i)) sw.Add(i); }
            var keys = bus.LightKeys.FindAll(p.Keys.ContainsKey);
            foreach (string k in LightKeyNames) if (p.Keys.ContainsKey(k) && !keys.Exists(x => x.Equals(k, StringComparison.OrdinalIgnoreCase))) keys.Add(k);
            var lampVars = new HashSet<int>(_low); lampVars.UnionWith(_high); lampVars.UnionWith(_stand); lampVars.UnionWith(_front); lampVars.UnionWith(_rear);
            Hidden(sw, keys, lampVars);
            Explore(sw, keys, bus.LightKnobs, lampVars);
            if (States.Count >= MaxStates)
            {
                // a lamp written directly is no switch where the lamp has a real one
                bool Lamp(string v) => v.StartsWith("lights_", StringComparison.OrdinalIgnoreCase) && !v.StartsWith("lights_sw", StringComparison.OrdinalIgnoreCase);
                var knobs = bus.LightKnobs.FindAll(k => !Lamp(k.Var));
                if (knobs.Exists(k => OmsiBuses.IsFog(k.Var)) || keys.Exists(OmsiBuses.IsFog))
                {
                    _knobs = knobs; sw.RemoveAll(i => Lamp(p.VarNames[i]));
                    Explore(sw, keys, _knobs, lampVars);
                }
            }
            // switches that count up for ever (a press counter) are no switches: once more without them
            for (int round = 0; round < 3 && States.Count >= MaxStates; round++)
            {
                var worst = -1; int most = 6;
                for (int k = 0; k < sw.Count; k++) { var seen = new HashSet<float>(); foreach (var s in States) seen.Add(s.Sw[k]); if (seen.Count > most) { most = seen.Count; worst = k; } }
                if (worst < 0) break;
                sw.RemoveAt(worst);
                Explore(sw, keys, _knobs ?? bus.LightKnobs, lampVars);
            }
            Sensor();
            foreach (int i in sw) Vars.Add(p.VarNames[i]);
            Trim();
            if (levels != null) Name(levels);
            foreach (var s in States) { if (s.Lit.Level != States[0].Lit.Level) Levels = true; if (s.Lit.High != States[0].Lit.High) Highs = true; if (s.Lit.Front) Fronts = true; if (s.Lit.Rear) Rears = true; }
            void Hold(string n, double v) { int i = p.Var(n); if (i >= 0) _m.Pin(i, (float)v); }
            void Set(string n, double v) { int i = p.Var(n); if (i < 0 || (_m.IsPinned(i) && v > 0.5)) return; _m.Unpin(i); _m.V[i] = (float)v; }
        }

        private static readonly System.Text.RegularExpressions.Regex FrontOption = new System.Text.RegularExpressions.Regex("^vis_.*(nebelschein|nebelsw|nebelschw|front_?fog|fog_?front)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        /// <summary>The bus says itself that it has no front fog lamps (an option of its paint job, for example).</summary>
        private static bool NoFront(OmsiBus bus, IDictionary<string, double>? live)
        {
            if (live != null) foreach (var kv in live) if (kv.Value < 0.5 && FrontOption.IsMatch(kv.Key) && bus.LightNeeds.ContainsKey(kv.Key)) return true;
            return false;
        }

        private readonly Dictionary<string, string> _twins = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>The lamps the scripts light again by themselves after they were put out: they really are switched on, not only left over.</summary>
        private HashSet<int> Driven(HashSet<int> lamps, int except)
        {
            var at = _m.Save();
            foreach (int l in lamps) if (l != except) _m.V[l] = 0;
            _m.Frames(4);
            var r = new HashSet<int>();
            foreach (int l in lamps) if (Math.Abs(_m.V[l]) > 0.05f) r.Add(l);
            _m.Load(at);
            return r;
        }

        private readonly HashSet<string> _used = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>The lamps this bus really lights: the others only stand in its list.</summary>
        public bool Uses(string lamp) => _used.Contains(lamp);

        /// <summary>What the stalk can do on this bus.</summary>
        public readonly bool Levels, Highs, Fronts, Rears;

        /// <summary>A bus whose lamps do not tell off, parking and low beam apart (London buses): the position of its switch does.</summary>
        private void Name(Func<string, double, int> levels)
        {
            var lit = new HashSet<int>();
            foreach (var s in States) if (!s.Lit.High) lit.Add(s.Lit.Level);
            if (lit.Contains(1) && lit.Count > 1) return;
            for (int k = 0; k < Vars.Count; k++)
            {
                if (levels(Vars[k], States[0].Sw[k]) < 0) continue;
                foreach (var s in States)
                {
                    int l = levels(Vars[k], s.Sw[k]);
                    if (lit.Count == 1 || l == 1) s.Lit.Level = (byte)l;
                }
                return;
            }
        }

        private List<OmsiStep>? _knobs;
        private const int MaxStates = 120;
        /// <summary>OMSI's own light keys.</summary>
        public static readonly string[] LightKeyNames = { "kw_scheinwerfer_toggle", "kw_standlicht_toggle", "kw_scheinwerfer_up", "kw_scheinwerfer_down", "kw_fernlicht_toggle" };
        private static readonly System.Text.RegularExpressions.Regex Noise = new System.Text.RegularExpressions.Regex(@"bulb|birne|_life|livetime|anim|timer|time$|spot|sound|snd|bright|_ang|_v$|last|busbar|debug|glow|refl", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        /// <summary>A light key that changes the lamps but none of the known switches: what it moves is seen by comparing with a run without it.</summary>
        private void Hidden(List<int> sw, List<string> keys, HashSet<int> lamps)
        {
            _start = _m.Save(); _started = true;
            foreach (string k in keys)
            {
                _m.Load(_start); _m.Frames(Held + Settle); var without = Lit(); var v0 = (float[])_m.V.Clone();
                _m.Load(_start); _m.Key(k); _m.Frames(Held); _m.Key(k + "_off"); _m.Frames(Settle);
                if (Lit().Equals(without) || sw.Exists(i => Math.Abs(_m.V[i] - v0[i]) > 0.01f)) continue;
                int added = 0;
                for (int i = 0; i < v0.Length && added < 3; i++)
                    if (_m.V[i] != v0[i] && !lamps.Contains(i) && !_m.IsPinned(i) && _m.V[i] == (float)Math.Round(_m.V[i]) && Math.Abs(_m.V[i]) < 10 && !Noise.IsMatch(_m.P.VarNames[i])) { sw.Add(i); added++; }
            }
        }

        private List<(float[], string[], float)> _saved = new List<(float[], string[], float)>();
        /// <summary>
        /// An automatic position lights the low beam in the dark only: it is not what "low beam" on the stalk means. Found by
        /// running every position once at night (in the rain) and once on a bright day, whatever the bus calls it.
        /// </summary>
        private void Sensor()
        {
            if (!OmsiVm.HasSky(_m.P)) return;
            // first the plain positions (no high beam, no fog light): on most buses none is automatic, and that is all
            bool plain(int i) { var l = States[i].Lit; return l.Level > 0 && !l.High && !l.Front && !l.Rear; }
            bool any = false;
            for (int round = 0; round < 2; round++)
            for (int i = 0; i < States.Count; i++)
            {
                if (plain(i) != (round == 0) || (round == 1 && !any)) continue;
                _m.Load(_saved[i]);
                _m.Sky(true); _m.Slow(8); var dark = Lit();
                _m.Sky(false); _m.Slow(8);
                States[i].Auto = Lit().Level != dark.Level; any |= States[i].Auto;
            }
        }

        private (float[], string[], float) _start;
        private bool _started;

        private void Explore(List<int> sw, List<string> keys, List<OmsiStep> knobs, HashSet<int> lamps)
        {
            if (!_started) { _start = _m.Save(); _started = true; }
            States.Clear();
            var saved = new List<(float[], string[], float)>();
            _saved = saved; var waited = new Dictionary<string, int>(StringComparer.Ordinal);
            var index = new Dictionary<string, int>(StringComparer.Ordinal);
            int Find((float[], string[], float) at, OmsiLit lit)
            {
                var v = new float[sw.Count];
                for (int k = 0; k < v.Length; k++) v[k] = (float)Math.Round(_m.V[sw[k]], 2);
                string id = lit.GetHashCode() + ":" + string.Join(",", v);
                if (index.TryGetValue(id, out int i)) return i;
                if (States.Count >= MaxStates) return -1;
                index[id] = i = States.Count;
                foreach (int l in lamps) if (Math.Abs(_m.V[l]) > 0.05f) _used.Add(_m.P.VarNames[l]);
                States.Add(new State { Sw = v, Lit = lit, Lamps = lit }); saved.Add(at);
                return i;
            }
            _m.Load(_start);
            Find(_start, Lit());
            // First only what the keys lead to: a switch set by hand can leave the lever behind it where it was, and a position
            // found that way first would answer the keys wrongly ever after.
            for (int at = 0; at < States.Count; at++) Press(at);
            int pressed = States.Count;
            for (int at = 0; at < States.Count; at++)
            {
                if (at >= pressed) Press(at);
                var from = States[at];
                HashSet<int>? before = null;
                foreach (var kn in knobs)
                {
                    int i = _m.P.Var(kn.Var);
                    if (i < 0 || _m.IsPinned(i)) continue;
                    foreach (double val in kn.On == 0 ? new[] { 0.0 } : new[] { kn.On, 0.0 })
                    {
                        _m.Load(saved[at]);
                        if (Math.Abs(_m.V[i] - val) < 0.01) continue;
                        if (before == null) { before = Driven(lamps, -1); _m.Load(saved[at]); }
                        int tw = _twins.TryGetValue(kn.Var, out var twin) ? _m.P.Var(twin) : -1;
                        _m.V[i] = (float)val; if (tw >= 0 && !_m.IsPinned(tw)) _m.V[tw] = (float)val; else twin = null;
                        _m.Frames(Settle);
                        if (Math.Abs(_m.V[i] - val) > 0.01) continue;     // the bus puts it back
                        // a position the bus does not know: its lamps only stay as they were
                        if (!lamps.Contains(i))
                        {
                            var now = Driven(lamps, i); bool stale = false;
                            foreach (int l in before) if (Math.Abs(_m.V[l]) > 0.05f && !now.Contains(l)) stale = true;
                            if (stale) continue;
                        }
                        string num = val.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        AddTo(at, "V:" + kn.Var + "=" + num, Lit(), 25, twin != null ? "V:" + twin + "=" + num : null);
                    }
                }
                // a lamp the bus forgets to put out (it never writes a 0 to it): put it out directly
                foreach (int i in lamps)
                {
                    _m.Load(saved[at]);
                    if (Math.Abs(_m.V[i]) < 0.05f) continue;
                    _m.V[i] = 0; _m.Frames(Settle);
                    if (Math.Abs(_m.V[i]) > 0.05f) continue;
                    AddTo(at, "V:" + _m.P.VarNames[i] + "=0", Lit(), 40);
                }
            }
            Fill(keys);

            void Press(int at)
            {
                foreach (string k in keys)
                {
                    _m.Load(saved[at]);
                    if (Once(at, k)) continue;
                    if (waited.TryGetValue(k, out int vain) && vain >= 8) continue;     // waiting never helps this key
                    // nothing happened: perhaps only because the last press was a moment ago (a lever on its way back)
                    _m.Load(saved[at]); _m.Frames(Rest);
                    waited[k] = Once(at, k) ? -1000 : vain + 1;
                }
            }
            bool Once(int at, string k)
            {
                _m.Key(k); _m.Frames(Held);
                var held = Lit();
                _m.Key(k + "_off"); _m.Frames(Settle);
                return AddTo(at, "T:" + k, held, 10);
            }
            bool AddTo(int at, string cmd, OmsiLit held, int cost, string? also = null)
            {
                var from = States[at];
                var lit = Lit();
                int to = Find(_m.Save(), lit);
                if (to < 0 || (to == at && held.Equals(from.Lit))) return false;
                from.Ways.Add(new Way { Cmd = cmd, To = to, Held = held, Cost = cost, Also = also });
                return to != at;
            }
        }

        /// <summary>
        /// A key that does nothing in one position, though everywhere else it does the same thing to the same switch: most likely
        /// it does so here too, and only the run beforehand stood in the way. Offered a little dearer; whether it is true shows
        /// in the game.
        /// </summary>
        private void Fill(List<string> keys)
        {
            foreach (string k in keys)
            {
                string cmd = "T:" + k;
                // the switches this key moves, and how often it turns which value into which
                var does = new Dictionary<(int Sw, float From), Dictionary<float, int>>(); int moves = 0;
                var none = new List<int>();
                for (int i = 0; i < States.Count; i++)
                {
                    var w = States[i].Ways.Find(x => x.Cmd == cmd && x.To != i);
                    if (w == null) { if (!States[i].Ways.Exists(x => x.Cmd == cmd)) none.Add(i); continue; }
                    moves++;
                    for (int s = 0; s < States[i].Sw.Length; s++)
                    {
                        float a = States[i].Sw[s], b = States[w.To].Sw[s];
                        if (!does.TryGetValue((s, a), out var d)) does[(s, a)] = d = new Dictionary<float, int>();
                        d.TryGetValue(b, out int n); d[b] = n + 1;
                    }
                }
                if (none.Count == 0 || moves < 3 || none.Count > moves / 2) continue;
                foreach (int i in none)
                {
                    var to = (float[])States[i].Sw.Clone(); int changed = 0; bool sure = true;
                    for (int s = 0; s < to.Length && sure; s++)
                    {
                        if (!does.TryGetValue((s, to[s]), out var d)) { sure = false; break; }
                        int all = 0, most = 0; float v = to[s];
                        foreach (var kv in d) { all += kv.Value; if (kv.Value > most) { most = kv.Value; v = kv.Key; } }
                        if (most * 10 < all * 8) sure = false;      // depends on something else
                        else if (Math.Abs(v - to[s]) > 0.01f) { to[s] = v; changed++; }
                    }
                    if (!sure || changed != 1) continue;
                    int t = States.FindIndex(x => Same(x.Sw, to));
                    if (t >= 0) States[i].Ways.Add(new Way { Cmd = cmd, To = t, Held = States[t].Lit, Cost = 16 });
                }
            }
            static bool Same(float[] a, float[] b) { for (int i = 0; i < a.Length; i++) if (Math.Abs(a[i] - b[i]) > 0.01f) return false; return true; }
        }

        /// <summary>Only the switches needed to tell the states apart, those the plugin reads first.</summary>
        private void Trim()
        {
            for (int k = Vars.Count - 1; k >= 0; k--)
            {
                bool varies = false;
                foreach (var s in States) if (Math.Abs(s.Sw[k] - States[0].Sw[k]) > 0.01f) varies = true;
                if (varies) continue;
                Vars.RemoveAt(k);
                foreach (var s in States) { var l = new List<float>(s.Sw); l.RemoveAt(k); s.Sw = l.ToArray(); }
            }
        }

        /// <summary>
        /// The state the game is in: every switch it reports has to stand there; when several fit, the lamps decide, then the
        /// state expected. fit: how well the lamps agree (0 .. 4). -1 = none.
        /// </summary>
        public int Where(Func<string, double?> value, Func<OmsiLit, int> fit, int expected)
        {
            int best = -1, score = -1;
            for (int i = 0; i < States.Count; i++)
            {
                if (!Fits(i, value)) continue;
                int sc = 4 * fit(States[i].Lamps) + (i == expected ? 3 : 0);
                if (sc > score) { score = sc; best = i; }
            }
            return best;
        }
        /// <summary>All switches the game reports stand as in this state.</summary>
        public bool Fits(int state, Func<string, double?> value)
        {
            for (int k = 0; k < Vars.Count; k++) { double? v = value(Vars[k]); if (v != null && Math.Abs(v.Value - States[state].Sw[k]) > 0.06) return false; }
            return true;
        }
        /// <summary>The names of the lamps of one kind that this bus really lights.</summary>
        public string[] Used(string[] lamps) => Array.FindAll(lamps, Uses);

        /// <summary>The shortest way to a state that suits; null = there is none, empty = already there.</summary>
        public List<Way>? Route(int from, Func<OmsiLit, int> penalty, Func<int, string, bool>? usable = null, bool autoToo = false, bool fogFront = false, bool fogRear = false)
        {
            int n = States.Count;
            var dist = new int[n]; var by = new (int From, Way? W)[n]; var done = new bool[n];
            Array.Fill(dist, int.MaxValue); dist[from] = 0;
            int goal = -1, best = int.MaxValue;
            while (true)
            {
                int u = -1;
                for (int i = 0; i < n; i++) if (!done[i] && dist[i] < int.MaxValue && (u < 0 || dist[i] < dist[u])) u = i;
                if (u < 0 || dist[u] >= best) break;
                done[u] = true;
                int p = penalty(States[u].Lit);
                if (p >= 0 && States[u].Auto && !autoToo) p += 900;   // only when nothing else will do
                if (p >= 0 && dist[u] + p < best) { best = dist[u] + p; goal = u; }
                foreach (var w in States[u].Ways)
                {
                    if (w.To == u || (usable != null && !usable(u, w.Cmd))) continue;
                    // what flashes on the way counts a little: rather a way without a flicker
                    var a = States[u].Lit; var b = States[w.To].Lit;
                    int c = dist[u] + w.Cost + (w.Held.High && !b.High && !a.High ? 6 : 0) + (b.Front && !a.Front ? fogFront ? 12 : 700 : 0) + (b.Rear && !a.Rear ? fogRear ? 12 : 700 : 0);
                    if (c < dist[w.To]) { dist[w.To] = c; by[w.To] = (u, w); }
                }
            }
            if (goal < 0) return null;
            var r = new List<Way>();
            for (int i = goal; i != from; i = by[i].From) r.Insert(0, by[i].W!);
            return r;
        }

        /// <summary>
        /// Keys that lead to this level elsewhere, offered here too: a bus can do more than the scripts seemed to say. What comes of
        /// it shows in the game; a key that does nothing is not tried again here.
        /// </summary>
        public bool Guess(int at, int level)
        {
            var here = States[at]; if (here.Lit.Level == level) return false;
            int to = -1; int least = int.MaxValue;
            for (int i = 0; i < States.Count; i++)
            {
                var l = States[i].Lit; if (l.Level != level || l.High != here.Lit.High || l.Front != here.Lit.Front || l.Rear != here.Lit.Rear || States[i].Auto) continue;
                int d = 0; for (int s = 0; s < Vars.Count; s++) if (Math.Abs(States[i].Sw[s] - here.Sw[s]) > 0.01f) d++;
                if (d < least) { least = d; to = i; }
            }
            if (to < 0) return false;
            var keys = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var a in States)
                foreach (var w in a.Ways)
                {
                    var b = States[w.To];
                    if (w.Cmd[0] != 'T' || a.Lit.Level == level || b.Lit.Level != level || a.Lit.Front != b.Lit.Front || a.Lit.Rear != b.Lit.Rear || a.Lit.High != b.Lit.High) continue;
                    keys.TryGetValue(w.Cmd, out int n); keys[w.Cmd] = n + (a.Lit.Level == here.Lit.Level ? 5 : 1);
                }
            var o = new List<string>(keys.Keys); o.RemoveAll(k => here.Ways.Exists(w => w.Cmd == k)); o.Sort((x, y) => keys[y] != keys[x] ? keys[y].CompareTo(keys[x]) : string.CompareOrdinal(x, y));
            for (int i = 0; i < o.Count && i < 3; i++) here.Ways.Add(new Way { Cmd = o[i], To = to, Held = States[to].Lit, Cost = 60 + 10 * i, Guess = true });
            return o.Count > 0;
        }

        /// <summary>Whether a fog light nobody asked for would come on along the way.</summary>
        public bool Flickers(int from, List<Way> way, bool fogFront, bool fogRear)
        {
            var a = States[from].Lit;
            foreach (var w in way) { var b = States[w.To].Lit; if ((b.Front && !a.Front && !fogFront) || (b.Rear && !a.Rear && !fogRear)) return true; a = b; }
            return false;
        }

        public bool Can(Predicate<OmsiLit> lit) => States.Exists(s => lit(s.Lit));
    }
}
