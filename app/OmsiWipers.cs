using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace OpenStalkBridge
{
    /// <summary>
    /// The wipers of one bus, worked out by pressing its wiper keys in its own scripts beforehand (OmsiVm) and watching the
    /// wiper blade: every position the switches can be in, how fast it wipes there, and which key leads from one to the next.
    /// It does not matter what the bus calls its switches.
    /// </summary>
    internal sealed class OmsiWipers
    {
        internal sealed class State
        {
            public float[] Sw = Array.Empty<float>();
            public double Rate, Idle;                // wipes in the time watched; how much of it the blade stood still
            public int Level;                        // 0 off, 1 interval, 2 slow, 3 fast
            public readonly List<(string Key, int To)> Ways = new List<(string, int)>();
        }
        public readonly List<string> Vars = new List<string>();
        public readonly List<State> States = new List<State>();
        /// <summary>The blade moved: the positions are known.</summary>
        public readonly bool Known;
        public readonly bool HasInterval, HasFast;

        // ---- the simple way, for buses whose blade is not moved by a script: one variable that steps 0, 1, 2, 3
        public readonly string? Var, Up, Down;

        public static readonly Regex Name = new Regex("wisch|wiper|wycier", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        /// <summary>Wiper keys that are no switch: the washer, what only the mouse does, sounds.</summary>
        public static readonly Regex NotKey = new Regex("wasch|wash|spry|_off$|drag|mov$|mouse|start|sound|snd|^ev_|service|reset", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        public static readonly Regex NotSwitch = new Regex("last|prev|anim|sound|snd|wash|wasch|timer|error|count_|_ang$|_v$|drag|speed|change|_dir$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly string[] Blade = { "Rain_Wiper_Pos", "wiperpos", "wiper_pos", "wiperrun" };
        private const int MaxStates = 24, Watch = 450, Settle = 12;
        private readonly OmsiVm _m;

        public OmsiWipers(OmsiProgram p, OmsiBus bus)
        {
            _m = OmsiVm.Ready(p);
            _m.Frames(20);
            var keys = bus.WiperKeys.FindAll(p.Keys.ContainsKey);
            var sw = new List<int>();
            foreach (string v in bus.WiperVars) { int i = p.Var(v); if (i >= 0 && !_m.IsPinned(i)) sw.Add(i); }
            if (keys.Count == 0) return;
            if (sw.Count > 0)
            {
                Explore(keys, sw);
                foreach (int i in sw) Vars.Add(p.VarNames[i]);
                Known = Rates(p) && Levels(out HasInterval, out HasFast);
                if (!Known) { States.Clear(); Vars.Clear(); } else { CheckOff(); Trim(); }
            }
            if (!Known) (Var, Up, Down) = Steps(p);
        }

        private List<(float[], string[], float)> _saved = new List<(float[], string[], float)>();
        private void Explore(List<string> keys, List<int> sw)
        {
            var index = new Dictionary<string, int>(StringComparer.Ordinal);
            int Find()
            {
                var v = new float[sw.Count];
                for (int k = 0; k < v.Length; k++) v[k] = (float)Math.Round(_m.V[sw[k]], 2);
                string id = string.Join(",", v);
                if (index.TryGetValue(id, out int i)) return i;
                if (States.Count >= MaxStates) return -1;
                index[id] = i = States.Count;
                States.Add(new State { Sw = v }); _saved.Add(_m.Save());
                return i;
            }
            Find();
            for (int at = 0; at < States.Count; at++)
                foreach (string k in keys)
                {
                    _m.Load(_saved[at]);
                    _m.Key(k); _m.Frames(1); _m.Key(k + "_off"); _m.Frames(Settle);
                    int to = Find();
                    if (to >= 0 && to != at) States[at].Ways.Add((k, to));
                }
        }

        /// <summary>How much the blade moves in every position.</summary>
        private bool Rates(OmsiProgram p)
        {
            foreach (string n in Blade)
            {
                int b = p.Var(n);
                if (b < 0) continue;
                bool moved = false;
                float low = float.MaxValue, high = float.MinValue;
                var sum = new double[States.Count]; var idle = new int[States.Count];
                for (int s = 0; s < States.Count; s++)
                {
                    _m.Load(_saved[s]); _m.Frames(90);           // let a wipe that is under way finish
                    float was = _m.V[b];
                    for (int f = 0; f < Watch; f++)
                    {
                        _m.Frames(1);
                        float x = _m.V[b];
                        if (float.IsNaN(x)) break;
                        sum[s] += Math.Abs(x - was); if (x == was) idle[s]++; was = x;
                        if (x < low) low = x; if (x > high) high = x;
                    }
                    if (sum[s] > 0.2) moved = true;
                }
                if (!moved || high - low < 0.05f) continue;
                for (int s = 0; s < States.Count; s++) { States[s].Rate = sum[s] / (2 * (high - low)); States[s].Idle = (double)idle[s] / Watch; }
                _blade = b; _span = high - low;
                return true;
            }
            return false;
        }
        private int _blade = -1;
        private float _span;

        /// <summary>Some buses keep wiping when a key takes the lever straight from an upper stage to off (a switch behind it stays on).
        /// Those ways are left out, as long as another one leads to off.</summary>
        private void CheckOff()
        {
            var bad = new List<(State From, (string Key, int To) Way)>();
            for (int s = 0; s < States.Count; s++)
            {
                if (States[s].Level == 0) continue;
                foreach (var w in States[s].Ways)
                {
                    if (States[w.To].Level != 0) continue;
                    _m.Load(_saved[s]);
                    _m.Key(w.Key); _m.Frames(1); _m.Key(w.Key + "_off"); _m.Frames(200);      // the wipe under way may finish
                    double sum = 0; float was = _m.V[_blade];
                    for (int f = 0; f < 250; f++) { _m.Frames(1); sum += Math.Abs(_m.V[_blade] - was); was = _m.V[_blade]; }
                    if (sum > 0.2 * _span) bad.Add((States[s], w));
                }
            }
            foreach (var b in bad) b.From.Ways.Remove(b.Way);
            foreach (var b in bad) if (Route(States.IndexOf(b.From), 0, _ => true) == null) b.From.Ways.Add(b.Way);
            Detours = bad.Count;
        }
        public int Detours;

        private bool Levels(out bool interval, out bool fast)
        {
            interval = fast = false;
            var speeds = new List<double>();
            foreach (var s in States) if (s.Rate > 0.4 && s.Idle < 0.2 && !speeds.Exists(x => Math.Abs(x - s.Rate) < 0.12 * Math.Max(x, s.Rate))) speeds.Add(s.Rate);
            speeds.Sort();
            if (speeds.Count == 0) return false;
            double top = speeds[speeds.Count - 1];
            foreach (var s in States)
            {
                if (s.Rate <= 0.4) { s.Level = 0; continue; }
                bool isTop = Math.Abs(s.Rate - top) < 0.12 * top;
                // an interval pauses between two wipes
                if (s.Idle >= 0.2) s.Level = 1;
                else s.Level = isTop && speeds.Count > 1 ? 3 : 2;
                if (s.Level == 1) interval = true;
                if (s.Level == 3) fast = true;
            }
            return States.Exists(s => s.Level == 0) && States.Exists(s => s.Level >= 2);
        }

        /// <summary>The nearest position for a stalk level; a level the bus does not have becomes the next one (interval -> slow, fast -> slow).</summary>
        public List<(string Key, int To)>? Route(int from, int level, Func<string, bool> usable)
        {
            if (level == 1 && !HasInterval) level = 2;
            if (level == 3 && !HasFast) level = 2;
            // several positions do not wipe (off, a rain sensor in the dry): off is where the bus starts
            bool Goal(int s) => States[s].Level == level && (level != 0 || States[0].Level != 0 || s == 0 || !Reachable0);
            if (Goal(from)) return new List<(string, int)>();
            var by = new (int From, string Key)[States.Count]; var seen = new bool[States.Count]; seen[from] = true;
            var q = new Queue<int>(); q.Enqueue(from);
            while (q.Count > 0)
            {
                int u = q.Dequeue();
                foreach (var w in States[u].Ways)
                {
                    if (seen[w.To] || !usable(w.Key)) continue;
                    seen[w.To] = true; by[w.To] = (u, w.Key);
                    if (Goal(w.To))
                    {
                        var r = new List<(string, int)>();
                        for (int i = w.To; i != from; i = by[i].From) r.Insert(0, (by[i].Key, i));
                        return r;
                    }
                    q.Enqueue(w.To);
                }
            }
            return null;
        }
        private bool Reachable0 => States.Exists(s => s.Ways.Exists(w => w.To == 0));

        private (string?, string?, string?) Steps(OmsiProgram p)
        {
            const string up = "kw_wipermode_up";
            if (!p.Keys.ContainsKey(up)) return (null, null, null);
            var m = OmsiVm.Ready(p);
            m.Frames(20);
            var vars = new List<int>();
            for (int i = 0; i < p.VarNames.Count; i++) if (Name.IsMatch(p.VarNames[i]) && !NotSwitch.IsMatch(p.VarNames[i]) && Math.Abs(m.V[i]) < 0.01f) vars.Add(i);
            vars.Sort((a, b) => Rank(p.VarNames[a]) - Rank(p.VarNames[b]));       // the ones named after the lever's position first
            var seen = new List<float[]>();
            for (int n = 0; n < 4; n++) { Press(up); seen.Add((float[])m.V.Clone()); }
            foreach (int v in vars)
            {
                int top = 0;
                while (top < 3 && Math.Abs(seen[top][v] - (top + 1)) < 0.01f) top++;
                if (top < 3 || Math.Abs(seen[3][v] - 3) > 0.01f) continue;          // (one that goes round to 0 has only one key)
                var high = m.Save();
                foreach (string down in new[] { "cp_wischer_intervall_toggle", "kw_wipermode_down" })
                {
                    if (!p.Keys.ContainsKey(down)) continue;
                    m.Load(high);
                    bool ok = true;
                    for (int x = 2; x >= 0 && ok; x--) { Press(down); ok = Math.Abs(m.V[v] - x) < 0.01f; }
                    if (ok) return (p.VarNames[v], up, down);
                }
                m.Load(high);
            }
            return (null, null, null);
            void Press(string k) { m.Key(k); m.Frames(1); m.Key(k + "_off"); m.Frames(10); }
        }
        public static int VarRank(string v) => v.EndsWith("_sw", StringComparison.OrdinalIgnoreCase) ? 0 : v.EndsWith("mode", StringComparison.OrdinalIgnoreCase) ? 1 : 2;
        /// <summary>Only as many switches as it takes to tell the positions apart.</summary>
        private void Trim()
        {
            for (int k = Vars.Count - 1; k >= 0 && Vars.Count > 1; k--)
            {
                var ids = new HashSet<string>(StringComparer.Ordinal);
                foreach (var s in States) { var l = new List<float>(s.Sw); l.RemoveAt(k); ids.Add(string.Join(",", l)); }
                if (ids.Count < States.Count) continue;
                Vars.RemoveAt(k);
                foreach (var s in States) { var l = new List<float>(s.Sw); l.RemoveAt(k); s.Sw = l.ToArray(); }
            }
        }
        private static int Rank(string v) => v.EndsWith("mode", StringComparison.OrdinalIgnoreCase) ? 0 : 1;
    }
}
