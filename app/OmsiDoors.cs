using System;
using System.Collections.Generic;

namespace OpenStalkBridge
{
    /// <summary>
    /// Which door key moves which door of one bus, and which doors open by themselves once somebody asked and the stop brake is
    /// on - found by pressing the keys in its own scripts beforehand (OmsiVm), not in the game.
    /// </summary>
    internal sealed class OmsiDoors
    {
        public readonly Dictionary<string, HashSet<int>> Keys = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);   // key -> door leaves (door_0 ...)
        public readonly HashSet<int> Auto = new HashSet<int>();        // leaves that open without a key
        public readonly Dictionary<string, HashSet<int>> Asks = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);   // the passengers' buttons
        public bool? FrontNeedsBrake;                                  // the front door opens only with the stop brake on (null = not known)
        public bool Known;                                             // the doors moved at all
        public OmsiStop? Stop;                                         // its stop brake

        private static readonly string[] DoorKeys = { "bus_doorfront0", "bus_doorfront1", "bus_doorfront2", "bus_doorfront3", "bus_doorfront4", "bus_doorfront5" };

        public OmsiDoors(OmsiProgram p, OmsiBus bus, IDictionary<string, double>? live)
        {
            var leaf = new int[8];
            int have = 0;
            try { Stop = new OmsiStop(p, bus, live); } catch (Exception ex) { Log.Write("OMSI: stop brake script: " + ex.Message); }
            for (int i = 0; i < 8; i++) { leaf[i] = p.Var(bus.LeafNames[i]); if (leaf[i] < 0) leaf[i] = p.Var("door" + i); if (leaf[i] >= 0) have++; }
            if (have < 2) return;
            var m = OmsiVm.Ready(p);
            if (live != null) foreach (string n in bus.DoorNeeds) if (live.TryGetValue(n, out double v)) { int i = p.Var(n); if (i >= 0) m.Pin(i, (float)v); }
            foreach (string n in new[] { "Velocity", "Throttle" }) { int i = p.Var(n); if (i >= 0) m.Pin(i, 0); }
            m.Frames(30);

            bool Moved(int i, float[] before) => leaf[i] >= 0 && Math.Abs(m.V[leaf[i]] - before[leaf[i]]) > 0.05f;
            HashSet<int> After(Action act, (float[], string[], float) from, int frames)
            {
                m.Load(from); var before = (float[])m.V.Clone();
                act();
                var got = new HashSet<int>();
                for (int k = 0; k < frames; k += 10) { m.Frames(10); for (int i = 0; i < 8; i++) if (Moved(i, before)) got.Add(i); }
                return got;
            }
            void Hold(string key) { m.Key(key); m.Frames(14); m.Key(key + "_off"); }

            var plain = m.Save();
            // the stop brake
            var free = new List<int>();                                // Lion's City: a switch "doors free", it brakes too
            foreach (string n in new[] { "cp_tuerfreigabe_sw", "cp_tuerfreigabe_sw_anim" }) { int i = p.Var(n); if (i >= 0 && m.V[i] < 0.5f) free.Add(i); }
            int sw = p.Var("bremse_halte_sw");
            bool brake = p.Keys.ContainsKey("bus_dooraft") && (bus.StopSwitch || free.Count > 0);
            if (brake) { Hold("bus_dooraft"); m.Frames(20); }
            var braked = m.Save();
            if (brake && (sw < 0 || m.V[sw] < 0.5f) && !free.Exists(i => m.V[i] > 0.5f)) { braked = plain; brake = false; }
            foreach (string k in DoorKeys)
            {
                if (!p.Keys.ContainsKey(k)) continue;
                var got = After(() => Hold(k), braked, 150);
                bool front = k == "bus_doorfront0";
                if (brake && (got.Count == 0 || front))
                {
                    var without = After(() => Hold(k), plain, 150);
                    if (front && (got.Count > 0 || without.Count > 0)) FrontNeedsBrake = without.Count == 0;
                    if (got.Count == 0) got = without;
                }
                Keys[k] = got;
                if (got.Count > 0) Known = true;
            }
            if (!brake) return;
            // somebody asks at one exit after the other
            var ask = new List<string>(bus.StopVars.Keys);
            for (int n = 0; n < 8; n++) ask.Add("PAX_Exit" + n + "_Req");
            foreach (string a in ask)
            {
                int i = p.Var(a);
                if (i < 0) continue;
                m.Load(braked); m.Pin(i, 1);
                var got = After(() => { m.V[i] = 1; }, braked, 90);
                m.Unpin(i);
                foreach (int l in got) { Auto.Add(l); Known = true; }
            }
            foreach (string k in OmsiBuses.DoorAsk)
                if (p.Keys.ContainsKey(k))
                {
                    var got = After(() => { m.Key(k); m.Frames(1); m.Key(k + "_off"); }, braked, 90);
                    if (got.Count > 0) Asks[k] = got;
                    foreach (int l in got) { Auto.Add(l); Known = true; }
                }
        }
    }
}
