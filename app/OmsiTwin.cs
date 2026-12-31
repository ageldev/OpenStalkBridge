using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace OpenStalkBridge
{
    /// <summary>
    /// The scripts of the bus being driven, running here along with the game. What the game tells is put in at every step, the
    /// rest follows by itself, so the state of the bus is known beyond what the game tells. When something in the bus does not
    /// do what it should, every way out is tried here first, from exactly this state, and only the one that works is used.
    /// </summary>
    internal sealed class OmsiTwin
    {
        private static readonly Regex DoorWord = new Regex(@"door|tuer|tür|haltestellenbr|haltebr|halte_toggle|stopbrake|bus_20h|kiwa|kinderw|stadion|drzwi|przyst|deur|porte|freigabe",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex NoKey = new Regex(@"_off$|_drag$|_ext|_auss|outside|not(hahn|haus|oeff|öff|entr|aus|ruf|loes|lös)|entrieg|emerg|awar|luke|dach|hatch|fahrertu|fahrertü|driver|klappe|licht|light|sound|snd|volume|speed|reset|ramp|clapper|glas|wind|fenster|error|heiz|sperre|lock",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Mode = new Regex("kiwa|kinderw|stadion|_all|alle", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Asks = new Regex("haltewunsch", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        /// <summary>Never written to: passengers in the doorway, ramps, air and the like are the bus's own business.</summary>
        private static readonly Regex Hands_Off = new Regex(@"_p_|druck|press|velocity|PAX|schranke|sensor|ramp|kneel|klemm|revers|hindern|elec|engine|throttle|^brake$|entrieg|emerg|feststell|^vis_|^var_|_type|typ$|option|config|setvar|^not|notha|tuer\w*sperre|tür\w*sperre|loese",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Gas = new Regex(@"^(throttle|engine_throttle(_injection)?|engine_internal_throttle|c2_motor_gas|gaspedal|cp_gaspedal)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>A key that has to do with doors or the bus stop brake.</summary>
        public static bool IsDoorKey(string k) => k.StartsWith("bus_doorfront", StringComparison.OrdinalIgnoreCase) && k.Length == 14 || k.Equals("bus_dooraft", StringComparison.OrdinalIgnoreCase)
            || (DoorWord.IsMatch(k) && !NoKey.IsMatch(k) && k.Length < 48);
        public static bool MayWrite(string v) => !Hands_Off.IsMatch(v);
        public static readonly Regex KeyWords = DoorWord;

        public enum Aim { Shut, Open, BrakeOff, BrakeOn }
        public sealed class Goal
        {
            public Aim What;
            public List<int> Leaves = new List<int>();        // the leaves it is about (0 .. 7)
            public List<string> Brakes = new List<string>();  // the variables of the stop brake
            public float Gas;                                 // how far the throttle is pressed
        }
        /// <summary>A way out: keys to press, a variable to put right, or simply to wait.</summary>
        public sealed class Answer
        {
            public string[] Keys = Array.Empty<string>();
            public string? Write;
            public double Seconds;
            public string Id => Write != null ? "=" + Write : Keys.Length == 0 ? "wait" : string.Join("+", Keys);
        }
        public sealed class State { public bool Still; public float[] V = Array.Empty<float>(); public string[] S = Array.Empty<string>(); public float T; public List<(int, float)> World = new List<(int, float)>(); }

        private readonly OmsiProgram _p;
        private readonly OmsiVm _m;
        private readonly OmsiBus _bus;
        private readonly int[] _leaf = new int[8];
        private readonly List<int> _guards = new List<int>();
        private readonly List<(string Name, int Var)> _live = new List<(string, int)>();
        private readonly HashSet<int> _isLive = new HashSet<int>();
        private readonly List<(int Var, float Val)> _world;
        private readonly List<int> _gas = new List<int>();
        private int _liveCount = -1;
        private long _at;

        public OmsiTwin(OmsiProgram p, OmsiBus bus)
        {
            _p = p; _bus = bus; _m = OmsiVm.Ready(p);
            _world = new List<(int, float)>(_m.Pins);
            for (int i = 0; i < 8; i++) { _leaf[i] = p.Var(bus.LeafNames[i]); if (_leaf[i] < 0) _leaf[i] = p.Var("door" + i); }
            foreach (string g in bus.Guards) { int i = p.Var(g); if (i >= 0) _guards.Add(i); }
            for (int i = 0; i < p.VarNames.Count; i++) if (Gas.IsMatch(p.VarNames[i])) _gas.Add(i);
        }

        /// <summary>Takes in what the game told and lives on for the time that has passed.</summary>
        public void Feel(IReadOnlyDictionary<string, double> told, HashSet<string> has, long now)
        {
            if (now - _at < 45) return;
            float dt = _at == 0 ? OmsiVm.Dt : Math.Min(0.2f, (now - _at) / 1000f); _at = now;
            if (has.Count != _liveCount)
            {
                _liveCount = has.Count; _live.Clear(); _isLive.Clear();
                foreach (string n in has) { int i = _p.Var(n); if (i < 0) continue; _live.Add((n, i)); _isLive.Add(i); if (_m.IsPinned(i)) _m.Unpin(i); }
            }
            var put = _put; if (put != null) { _put = null; foreach (var (v, x) in put) _m.V[v] = x; }
            foreach (var (n, i) in _live) if (told.TryGetValue(n, out double x)) _m.V[i] = (float)x;
            _m.Step(dt);
            foreach (var (n, i) in _live) if (told.TryGetValue(n, out double x)) _m.V[i] = (float)x;
        }

        /// <summary>What the app does to the bus happens to its twin too.</summary>
        public void Heard(string cmd)
        {
            if (cmd.Length < 3 || cmd[1] != ':') return;
            string a = cmd.Substring(2);
            if (cmd[0] == 'T') _m.Key(a);
            else if (cmd[0] == 'H') { int c = a.LastIndexOf(':'); if (c > 0) _m.Key(a.EndsWith(":0", StringComparison.Ordinal) ? a.Substring(0, c) + "_off" : a.Substring(0, c)); }
            else if (cmd[0] == 'V') { int c = a.IndexOf('='); if (c > 0 && float.TryParse(a.Substring(c + 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float x)) { int i = _p.Var(a.Substring(0, c)); if (i >= 0) _m.V[i] = x; } }
        }

        /// <summary>still: the doors have not moved in the game for a while.</summary>
        public State Now(bool still = false)
        {
            var s = _m.Save(); var st = new State { Still = still, V = s.Item1, S = (string[])s.Item2.Clone(), T = s.Item3 };
            // the surroundings stay as they are: power, engine and air as told, or taken as fine
            foreach (var w in _world) st.World.Add((w.Var, _isLive.Contains(w.Var) ? _m.V[w.Var] : w.Val));
            foreach (string n in new[] { "Velocity", "Velocity_Ground" }) { int i = _p.Var(n); if (i >= 0) st.World.Add((i, 0)); }
            return st;
        }

        public double? Value(State s, string name) { int i = _p.Var(name); return i < 0 ? (double?)null : s.V[i]; }

        /// <summary>How the things behind doors and brake stand (those that are not at rest).</summary>
        public string Told(State s)
        {
            var l = new List<string>();
            foreach (int g in _guards) if (Math.Abs(s.V[g]) > 0.01f && l.Count < 14 && !_p.VarNames[g].StartsWith("vis_", StringComparison.OrdinalIgnoreCase) && Math.Abs(s.V[g]) < 1000 && _p.VarNames[g].IndexOf("doorActive", StringComparison.OrdinalIgnoreCase) < 0) l.Add(_p.VarNames[g] + "=" + s.V[g].ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + (_isLive.Contains(g) ? "" : "?"));
            return l.Count == 0 ? "nothing unusual" : string.Join(", ", l);
        }

        // ---------------------------------------------------------------- thinking (in the background)
        private OmsiVm? _t;
        private OmsiVm From(State s, Goal g)
        {
            var t = _t ??= new OmsiVm(_p);
            t.Pins.RemoveAll(x => { t.Unlock(x.Var); return true; });
            t.Load((s.V, (string[])s.S.Clone(), s.T));
            foreach (var (v, x) in s.World) t.Pin(v, x);
            foreach (int i in _gas) t.Pin(i, g.Gas);
            return t;
        }

        /// <summary>How far from the aim: 0 = reached.</summary>
        private double Off(OmsiVm m, State s, Goal g)
        {
            double x = 0;
            float L(int i) => _leaf[i] < 0 ? 0 : m.V[_leaf[i]];
            bool Was(int i) => _leaf[i] >= 0 && s.V[_leaf[i]] >= 0.02f;
            switch (g.What)
            {
                case Aim.Shut:
                    foreach (int i in g.Leaves) if (L(i) >= 0.02f) x += 1 + L(i);
                    for (int i = 0; i < 8; i++) if (!g.Leaves.Contains(i) && !Was(i) && L(i) > 0.05f) x += 3;     // it opens another one
                    return x;
                case Aim.Open:
                    bool any = false;
                    foreach (int i in g.Leaves) if (L(i) > 0.9f) any = true;
                    return any ? 0 : 1;
                default:
                    bool on = false;
                    foreach (string b in g.Brakes) { int i = _p.Var(b); if (i >= 0 && Math.Abs(m.V[i]) > 0.5f) on = true; }
                    x = on == (g.What == Aim.BrakeOn) ? 0 : 1;
                    if (g.What == Aim.BrakeOff) for (int i = 0; i < 8; i++) if (!Was(i) && L(i) > 0.05f) x += 3;
                    return x;
            }
        }

        private double Try(State s, Goal g, IReadOnlyList<string> keys, string? write, out double seconds, out double beside)
        {
            var m = From(s, g);
            if (write != null) { int i = _p.Var(write); if (i >= 0) m.V[i] = 0; }
            foreach (string k in keys) { m.Key(k); m.Frames(13); m.Key(k + "_off"); m.Frames(11); }
            int calm = 0, most = g.What == Aim.Shut || g.What == Aim.Open ? 360 : 60; double x = 0; seconds = 0;
            for (int f = 0; f < most; f += 10)
            {
                m.Frames(10); x = Off(m, s, g);
                if (x > 0) { calm = 0; continue; }
                if (calm == 0) seconds = (f + 10) / 30.0;
                if (++calm >= (g.What == Aim.Open ? 2 : 4)) break;
            }
            // what else it moves: doors nobody spoke of
            beside = 0;
            for (int i = 0; i < 8; i++) if (_leaf[i] >= 0 && !g.Leaves.Contains(i) && Math.Abs(m.V[_leaf[i]] - s.V[_leaf[i]]) > 0.1f) beside++;
            return calm > 0 ? 0 : Math.Max(x, 0.01);
        }

        /// <summary>
        /// Looks for a way from the state of the bus to the aim. "not" = what was tried in the bus already and did not help;
        /// "first" = what helped this bus before.
        /// </summary>
        public Answer? Think(State s, Goal g, HashSet<string> not, string? first, Func<string, bool> canPress, Func<string, bool> canWrite)
        {
            int turn = System.Threading.Interlocked.Increment(ref _turn);
            lock (_oneAtATime) return turn != _turn ? null : Search(s, g, not, first, canPress, canWrite, () => turn != _turn);
        }
        private static readonly Regex Way = new Regex("target|ziel|soll|_bef$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private volatile List<(int, float)>? _put;
        /// <summary>
        /// The doors stand still in the game. When they would move here, the way one of them was last sent is known wrongly (the
        /// game does not tell it on every bus): that is put right first, here and in the twin that runs along.
        /// </summary>
        private void Settle(State s)
        {
            s.Still = false;
            var at = new Goal();
            double Drift() { var m = From(s, at); m.Frames(45); double d = 0; for (int i = 0; i < 8; i++) if (_leaf[i] >= 0) d += Math.Abs(m.V[_leaf[i]] - s.V[_leaf[i]]); return d; }
            double now = Drift(); var fix = new List<(int, float)>();
            for (int round = 0; round < 4 && now > 0.1; round++)
            {
                int best = -1; float to = 0; double least = now - 0.05;
                foreach (int h in _guards)
                {
                    if (_isLive.Contains(h) || !Way.IsMatch(_p.VarNames[h])) continue;
                    float was = s.V[h], x = Math.Abs(was) < 0.01f ? 1 : 0; s.V[h] = x; double d = Drift(); s.V[h] = was;
                    if (d < least) { least = d; best = h; to = x; }
                }
                if (best < 0) break;
                s.V[best] = to; fix.Add((best, to)); now = least;
            }
            if (fix.Count > 0) _put = fix;
        }
        private int _turn; private readonly object _oneAtATime = new object();
        private Answer? Search(State s, Goal g, HashSet<string> not, string? first, Func<string, bool> canPress, Func<string, bool> canWrite, Func<bool> dropped)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            if (s.Still) Settle(s);
            var none = Array.Empty<string>();
            var keys = new List<string>();
            foreach (string k in _p.Keys.Keys) if (IsDoorKey(k) && canPress(k) && (g.What == Aim.Open || !Asks.IsMatch(k))) keys.Add(k);
            keys.Sort((a, b) => Rank(a) != Rank(b) ? Rank(a).CompareTo(Rank(b)) : string.CompareOrdinal(a, b));
            Answer? best = null; double bestCost = double.MaxValue;
            void Take(IReadOnlyList<string> k, string? w, double sec, double beside)
            {
                double cost = sec + beside * 4 + k.Count * 0.5 + (w != null ? 6 : 0);
                foreach (string x in k) if (Mode.IsMatch(x)) cost += 5;       // pram and stadium modes only when nothing plain does it
                if (cost < bestCost) { bestCost = cost; best = new Answer { Keys = new List<string>(k).ToArray(), Write = w, Seconds = sec }; }
            }
            bool Fits(IReadOnlyList<string> k, string? w) => !not.Contains(new Answer { Keys = new List<string>(k).ToArray(), Write = w }.Id);
            Answer? known = null;
            if (first != null && !not.Contains(first))
            {
                string[] fk = first[0] == '=' || first == "wait" ? none : first.Split('+'); string? fw = first[0] == '=' ? first.Substring(1) : null;
                if (Array.TrueForAll(fk, k => _p.Keys.ContainsKey(k) && canPress(k)) && (fw == null || canWrite(fw)) && first != "wait")
                {
                    if (Try(s, g, fk, fw, out double sec, out _) <= 0) return new Answer { Keys = fk, Write = fw, Seconds = sec };
                    known = new Answer { Keys = fk, Write = fw, Seconds = 3 };
                }
            }
            bool itself = Try(s, g, none, null, out double s0, out _) <= 0;
            if (itself && Fits(none, null)) return new Answer { Seconds = s0 };
            // what helped before counts more than what should be
            if (known != null && not.Count > 0) return known;
            // (it should have come by itself and did not: then what is known here is wrong, and a key proves nothing either)
            void Culprits()
            {
                // the one thing that stands in the way, put right
                foreach (int h in _guards)
                {
                    string n = _p.VarNames[h];
                    if (Math.Abs(s.V[h]) < 0.01f || Hands_Off.IsMatch(n) || !canWrite(n) || clock.ElapsedMilliseconds > 7000) continue;
                    if (Fits(none, n) && Try(s, g, none, n, out double sec, out double be) <= 0) Take(none, n, sec, be);
                    else if (g.What != Aim.BrakeOff) foreach (string k in keys) if (Rank(k) < 3 && Fits(new[] { k }, n) && Try(s, g, new[] { k }, n, out sec, out be) <= 0) { Take(new[] { k }, n, sec, be); break; }
                }
            }
            // the driver is on the throttle already: no trying of keys then
            if (g.What == Aim.BrakeOff) { Culprits(); if (best != null) return best; }
            var opens = new HashSet<string>(StringComparer.Ordinal);      // keys that move a door nobody spoke of: never part of a way out
            if (!itself) foreach (string k in keys)
            {
                if (dropped()) return null;
                double x = Try(s, g, new[] { k }, null, out double sec, out double be);
                if (x >= 3 || (be > 0 && g.What == Aim.Shut)) { opens.Add(k); continue; }
                if (x <= 0 && Fits(new[] { k }, null)) Take(new[] { k }, null, sec, be);
            }
            if (best != null) return best;
            // the bus did not do what was foreseen: something stands differently from what is known here. Which one thing could it be?
            if (not.Count > 0)
            {
                var votes = new Dictionary<string, (int N, double Sec)>(StringComparer.Ordinal);
                foreach (int h in _guards)
                {
                    if (_isLive.Contains(h) || clock.ElapsedMilliseconds > (g.What == Aim.BrakeOff ? 500 : 2500) || dropped()) continue;
                    float was = s.V[h]; s.V[h] = Math.Abs(was) < 0.01f ? 1 : 0;
                    if (Try(s, g, none, null, out _, out _) > 0)
                        foreach (string k in keys)
                            if (Fits(new[] { k }, null) && Try(s, g, new[] { k }, null, out double sec, out double be) <= 0 && be < 1) { votes.TryGetValue(k, out var v); votes[k] = (v.N + 1, sec); }
                    s.V[h] = was;
                }
                foreach (var kv in votes)
                {
                    // (a key that would spoil it, should the bus be as known here after all, comes last)
                    double plain = Try(s, g, new[] { kv.Key }, null, out _, out double others);
                    if (others > 0 || plain >= 3) continue;                 // it would open another door
                    double cost = 100 - kv.Value.N + (itself && plain > 0 ? 200 : 0); if (cost < bestCost) { bestCost = cost; best = new Answer { Keys = new[] { kv.Key }, Seconds = kv.Value.Sec }; }
                }
                if (best != null) return best;
            }
            // two keys, one after the other
            if (!itself && g.What != Aim.BrakeOff) for (int i = 0; i < keys.Count && !dropped() && clock.ElapsedMilliseconds < 4000; i++)
                for (int j = 0; j < keys.Count && clock.ElapsedMilliseconds < 4000; j++)
                    if (i != j && !opens.Contains(keys[i]) && !opens.Contains(keys[j]) && Fits(new[] { keys[i], keys[j] }, null) && Try(s, g, new[] { keys[i], keys[j] }, null, out double sec, out double be) <= 0) { Take(new[] { keys[i], keys[j] }, null, sec, be); if (be < 1) return best; }
            if (best != null) return best;
            if (g.What != Aim.BrakeOff) Culprits();
            // nothing proves to help here, but the driver wants to go: what still stands in the way, one after the other (locks first)
            else for (int pass = 0; pass < 2 && best == null; pass++)
                foreach (int h in _guards)
                {
                    string n = _p.VarNames[h];
                    if (Math.Abs(s.V[h]) > 0.01f && _isLive.Contains(h) && !Hands_Off.IsMatch(n) && canWrite(n) && Fits(none, n) && !n.StartsWith("vis_", StringComparison.OrdinalIgnoreCase)
                        && (n.IndexOf("sperre", StringComparison.OrdinalIgnoreCase) >= 0) == (pass == 0) && (pass == 0 || n.IndexOf("halte", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("freigabe", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("20h", StringComparison.OrdinalIgnoreCase) >= 0)) { best = new Answer { Write = n, Seconds = 0.3 }; break; }
                }
            return best;
        }
        private static int Rank(string k) => k.StartsWith("bus_doorfront", StringComparison.OrdinalIgnoreCase) ? 0 : k.Equals("bus_dooraft", StringComparison.OrdinalIgnoreCase) ? 1 : k.StartsWith("bus_", StringComparison.OrdinalIgnoreCase) ? 2 : 3;

        /// <summary>The one thing that keeps the bus from it, found by putting them right one after the other (null: not known).</summary>
        public string? Cause(State s, Goal g) { lock (_oneAtATime) return Culprit(s, g); }
        private string? Culprit(State s, Goal g)
        {
            if (Try(s, g, Array.Empty<string>(), null, out _, out _) <= 0) return null;
            foreach (int h in _guards)
                if (Math.Abs(s.V[h]) > 0.01f && !_p.VarNames[h].StartsWith("doorTarget", StringComparison.OrdinalIgnoreCase) && Try(s, g, Array.Empty<string>(), _p.VarNames[h], out _, out _) <= 0) return (_isLive.Contains(h) ? "" : "?") + _p.VarNames[h] + "=" + s.V[h].ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            return null;
        }
    }
}
