using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace OpenStalkBridge
{
    /// <summary>
    /// How one bus kneels, found by pressing its keys in its own scripts beforehand (OmsiVm): some lower only with the bus stop
    /// brake on, and some tell in a variable whether they are lowered.
    /// </summary>
    internal sealed class OmsiKneel
    {
        public bool Known;               // a key lowered the bus
        public bool NeedsBrake;          // but only with the stop brake on
        public string? State;            // the variable that says so: 1 lowered, 0 not

        private static readonly Regex Key = new Regex("kneel|absenk", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Up = new Regex("up|hoch|heb|lift|raise|anheb|toggleoff|2_", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Level = new Regex(@"level_?setpoint|kneel_?setpoint|sollniveau|p_balg_", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static int Rank(string k) => k.IndexOf("down", StringComparison.OrdinalIgnoreCase) >= 0 || k.IndexOf("dn", StringComparison.OrdinalIgnoreCase) >= 0 ? 0 : 1;

        public OmsiKneel(OmsiProgram p, OmsiBus bus, IDictionary<string, double>? live)
        {
            var levels = new List<int>();
            foreach (string n in p.VarNames) if (Level.IsMatch(n) && !n.EndsWith("_lift", StringComparison.OrdinalIgnoreCase)) levels.Add(p.Var(n));
            var down = new List<string>(); var up = new List<string>();
            foreach (string k in p.Keys.Keys)
                if (Key.IsMatch(k) && !k.EndsWith("_off", StringComparison.OrdinalIgnoreCase) && !k.EndsWith("_drag", StringComparison.OrdinalIgnoreCase)) (Up.IsMatch(k) ? up : down).Add(k);
            if (levels.Count == 0 || down.Count == 0) return;
            // the buttons for down come before switches that do both
            down.Sort((a, b) => Rank(a) != Rank(b) ? Rank(a) - Rank(b) : string.CompareOrdinal(a, b));
            var m = OmsiVm.Ready(p);
            if (live != null) foreach (string n in bus.DoorNeeds) if (live.TryGetValue(n, out double v)) { int i = p.Var(n); if (i >= 0) m.Pin(i, (float)v); }
            foreach (string n in new[] { "Velocity", "Throttle" }) { int i = p.Var(n); if (i >= 0) m.Pin(i, 0); }
            m.Frames(60);
            var plain = m.Save();
            bool brake = p.Keys.ContainsKey("bus_dooraft") && bus.StopSwitch;
            var braked = plain;
            if (brake) { m.Key("bus_dooraft"); m.Frames(14); m.Key("bus_dooraft_off"); m.Frames(30); braked = m.Save(); }
            int sw = p.Var("bremse_halte_sw");
            if (brake && (sw < 0 || m.V[sw] < 0.5f)) { brake = false; braked = plain; }

            string? Lowers((float[], string[], float) from)
            {
                m.Load(from); m.Frames(90);
                var still = (float[])m.V.Clone();
                foreach (string k in down)
                {
                    m.Load(from);
                    m.Key(k); m.Frames(90);
                    foreach (int i in levels) if (m.V[i] < still[i] - Math.Max(0.01f, Math.Abs(still[i]) * 0.02f)) return k;
                    m.Key(k + "_off");
                }
                return null;
            }
            string? without = Lowers(plain), with = brake ? Lowers(braked) : without;
            if (with == null && without == null) return;
            Known = true;
            NeedsBrake = brake && without == null;
            int s = p.Var("kneel_allowed");
            string key = with ?? without!;
            if (s < 0 || (with != null ? braked : plain).Item1[s] > 0.5f) return;
            m.Load(with != null ? braked : plain);
            m.Key(key); m.Frames(60); m.Key(key + "_off"); m.Frames(30);
            if (m.V[s] < 0.5f) return;
            foreach (string k in up)
            {
                var now = m.Save();
                m.Key(k); m.Frames(30); m.Key(k + "_off"); m.Frames(10);
                if (m.V[s] < 0.5f) { State = "kneel_allowed"; return; }
                m.Load(now);
            }
        }
    }
}
