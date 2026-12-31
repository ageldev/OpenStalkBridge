using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace OpenStalkBridge
{
    /// <summary>
    /// The bus stop brake of one bus, found by using it in its own scripts beforehand (OmsiVm): which variable tells that it is
    /// on, whether its key takes it off again or only the throttle does, and whether that works while a door is open.
    /// </summary>
    internal sealed class OmsiStop
    {
        public bool Known;               // the key put a brake on
        public string Key = "";
        public string? Switch;           // on as long as the switch is on (null: only the brake itself tells)
        public string? Brake;            // the brake itself
        public bool KeyOff;              // the same key takes it off
        public bool GasOff;              // the throttle takes it off once the switch is off (or on a bus without a switch)
        public bool ShutFirst;           // the key takes it off only with all doors shut
        public bool Rolls;               // it goes on while the bus still rolls a little

        private static readonly string[] Switches = { "bremse_halte_sw", "cp_tuerfreigabe_sw_anim", "cp_tuerfreigabe_sw", "C2_Bremse_Haltestellenbremse_sw", "cp_brakevalve_licht", "cockpit_tuerfreigabe", "door_freigabe_sw", "cp_stopbrake_targeton", "bremse_halte_req", "haltestellenbremse", "door_20h_sw" };
        private static readonly string[] Brakes = { "bremse_halte", "C2_Bremse_Haltestellenbremse", "bremse_haltestelle", "haltestellenbremse_aktiv", "bremse_halte_2" };
        private static readonly Regex Frees = new Regex("freigabe", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        public static readonly string[] KeyNames = { "bus_dooraft", "280_bremse_halte_toggle", "cp_stopbrake_toggle", "bus_20h-switch" };
        private static readonly Regex Gas = new Regex(@"^(throttle|engine_throttle(_injection)?|engine_internal_throttle|c2_motor_gas|gaspedal|cp_gaspedal)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public OmsiStop(OmsiProgram p, OmsiBus bus, IDictionary<string, double>? live)
        {
            var tries = new List<string>();
            foreach (string k in KeyNames) if (p.Keys.ContainsKey(k)) tries.Add(k);
            if (tries.Count == 0) return;
            Key = tries[0];
            var m = OmsiVm.Ready(p);
            if (live != null) foreach (string n in bus.DoorNeeds) if (live.TryGetValue(n, out double v)) { int i = p.Var(n); if (i >= 0) m.Pin(i, (float)v); }
            void Pin(string n, float v) { int i = p.Var(n); if (i >= 0) m.Pin(i, v); }
            foreach (string n in new[] { "Velocity", "Velocity_Ground", "Throttle" }) Pin(n, 0);
            var gas = new List<int>();
            for (int i = 0; i < p.VarNames.Count; i++) if (Gas.IsMatch(p.VarNames[i])) gas.Add(i);
            m.Frames(40);
            var plain = m.Save();
            void Press() { m.Key(Key); m.Frames(14); m.Key(Key + "_off"); m.Frames(26); }
            int Find(string[] names, float[] was) { foreach (string n in names) { int i = p.Var(n); if (i >= 0 && Math.Abs(was[i]) < 0.3f && Math.Abs(m.V[i]) > 0.5f) return i; } return -1; }

            // Num - is the stop brake on most buses; on others it only sets the doors free, and the brake has a key of its own
            int sw = -1, br = -1; bool found = false;
            foreach (string k in tries)
            {
                Key = k; m.Load(plain); Press();
                sw = Find(Switches, plain.Item1); br = Find(Brakes, plain.Item1);
                if (sw < 0 && br < 0) continue;
                m.Frames(60);
                if ((sw < 0 || Math.Abs(m.V[sw]) < 0.5f) && (br < 0 || Math.Abs(m.V[br]) < 0.5f)) continue;       // it did not stay
                bool frees = br < 0 && sw >= 0 && Frees.IsMatch(p.VarNames[sw]);        // "doors free" alone brakes nothing
                if (frees && tries.Count > 1 && k != tries[tries.Count - 1]) continue;
                found = true; break;
            }
            if (!found) { Key = tries[0]; return; }
            if (sw >= 0 && Math.Abs(m.V[sw]) < 0.5f) sw = -1;
            Known = true; Switch = sw >= 0 ? p.VarNames[sw] : null; Brake = br >= 0 ? p.VarNames[br] : null;
            var on = m.Save();
            bool Off() => (sw < 0 || Math.Abs(m.V[sw]) < 0.3f) && (br < 0 || Math.Abs(m.V[br]) < 0.3f);

            Press(); m.Frames(30);
            KeyOff = sw >= 0 ? Math.Abs(m.V[sw]) < 0.3f : Off();
            if (!Off())
            {
                // the switch is off, the brake waits for the throttle
                foreach (int i in gas) { m.Pin(i, 0.6f); }
                m.Frames(60);
                GasOff = Off();
                foreach (int i in gas) m.Unpin(i);
                Pin("Throttle", 0);
            }
            if (!KeyOff && !GasOff)
            {
                m.Load(on);
                foreach (int i in gas) m.Pin(i, 0.6f);
                m.Frames(60); GasOff = Off();
                foreach (int i in gas) m.Unpin(i);
                Pin("Throttle", 0);
            }
            // rolling
            m.Load(plain); Pin("Velocity", 2); Pin("Velocity_Ground", 0.6f); m.Frames(3);
            Press();
            Rolls = (br >= 0 && Math.Abs(m.V[br]) > 0.5f) || (br < 0 && sw >= 0 && Math.Abs(m.V[sw]) > 0.5f);
        }

        public override string ToString() => !Known ? "no stop brake" : Key + " (" + (Switch ?? "-") + ", " + (Brake ?? "-") + ")" + (KeyOff ? ", key off" : "") + (GasOff ? ", goes off with the throttle" : "") + (Rolls ? "" : ", only at a standstill");
    }
}
