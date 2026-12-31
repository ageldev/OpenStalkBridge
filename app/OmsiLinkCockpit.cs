using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;

namespace OpenStalkBridge
{
    // The other functions of a bus on the stalk: cabin lights, cruise control, retarder and so on. Which key does what is known
    // from the bus's own scripts (OmsiCockpit); here the keys are pressed and, where the game reports the switch, checked.
    public sealed partial class OmsiLink
    {
        public const string CockpitPrefix = "omsi:cp:";
        private OmsiCockpit? _cp;
        private Task<OmsiCockpit?>? _cpTask;
        private OmsiBus? _cpBus;                    // the bus it is (being) worked out for
        private string _cpFor = "";
        private int _cpAt = -1, _cpGoal = -1, _cpTries;
        private long _cpCheckAt;
        private readonly HashSet<string> _cpOn = new HashSet<string>(StringComparer.Ordinal);       // switched on, as far as the app knows
        private readonly Queue<Action> _cpHeld = new Queue<Action>();
        private long _cpHeldUntil;
        /// <summary>What was worked out once is kept while the app runs: the same bus is known at once the next time.</summary>
        private readonly Dictionary<string, OmsiCockpit?> _cpKnown = new Dictionary<string, OmsiCockpit?>(StringComparer.OrdinalIgnoreCase);

        /// <summary>A function the bus being driven does not have was asked for.</summary>
        public volatile string? Missing;
        /// <summary>The scripts of the bus being driven have been read and worked out.</summary>
        public bool BusRead => _file != null && _file.Scripts.Length > 0 && ReferenceEquals(_cpBus, _file) && _cpTask == null && _planTask == null;

        // the usual names, for a bus whose files are not known
        private static readonly Dictionary<string, string[]> Usual = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["cabin"] = new[] { "cp_licht_unterdeck_toggle", "cp_licht_oberdeck_toggle", "cp_licht_untenrechts_toggle" }, ["driverlight"] = new[] { "cp_fahrerlicht_toggle" },
            ["mirror"] = new[] { "cp_spiegelheizung_toggle" }, ["fan"] = new[] { "cp_heizluefter_toggle" }, ["aircon"] = new[] { "cp_klimator_toggle" }, ["asr"] = new[] { "cp_schalter_ASR_off_toggle" },
            ["blindup"] = new[] { "cp_rollo_retract" }, ["articulation"] = new[] { "cp_schalter_knick_ovrd_toggle" }, ["engine"] = new[] { "kw_m_enginestart" }, ["power"] = new[] { "cp_batterietrennschalter_toggle" }, ["nextstop"] = new[] { "IBIS_vor" },
        };

        private void CockpitPoll(long now)
        {
            if (!_connected) return;
            if (_cpTask != null && _cpTask.IsCompleted)
            {
                var got = _cpTask.Status == TaskStatus.RanToCompletion ? _cpTask.Result : null;
                if (_cpTask.Exception != null) Log.Write("OMSI: the cockpit could not be worked out: " + _cpTask.Exception.GetBaseException().Message);
                _cpTask = null;
                if (ReferenceEquals(_cpBus, _file) && _file != null) { _cpKnown[_cpFor] = got; TakeCockpit(got); }
            }
            // after the lights, doors and wipers: those are needed first
            if (_file != null && _cpTask == null && _planTask == null && ReferenceEquals(_planBus, _file) && _file.Scripts.Length > 0 && !ReferenceEquals(_cpBus, _file))
            {
                var bus = _file; _cpBus = bus;
                var keys = new HashSet<string>(AskedKeys(), StringComparer.OrdinalIgnoreCase);
                _cpFor = bus.File + "|" + string.Join(";", bus.Scripts).GetHashCode().ToString(CultureInfo.InvariantCulture) + "|" + keys.Count + "|" + Equipment(bus);
                if (_cpKnown.TryGetValue(_cpFor, out var known)) TakeCockpit(known);
                else
                {
                    var live = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                    foreach (string n in bus.DoorNeeds) if (Has(n)) live[n] = Raw(n);
                    _cpTask = Task.Run<OmsiCockpit?>(() => new OmsiCockpit(bus.Program(OmsiCockpit.InMachinery), bus, live, k => keys.Count == 0 || keys.Contains(k)));
                }
            }
            if (_cpHeld.Count > 0 && (_cp != null || now > _cpHeldUntil)) while (_cpHeld.Count > 0) _cpHeld.Dequeue()();
            if (_cpCheckAt != 0 && now >= _cpCheckAt) CabinCheck(now);
            CruiseCheck(now);
        }
        private void TakeCockpit(OmsiCockpit? c)
        {
            _cp = c; _cpAt = -1; _cpCheckAt = 0;
            if (c != null) Log.Write("OMSI: cockpit worked out from the bus's script: " + c.Told());
        }
        private void ResetCockpit()
        {
            foreach (var kv in _cpDown) SendNow("H:" + kv.Value + ":0");
            _cpDown.Clear(); _cp = null; _cpBus = null; _cpFor = ""; _cpAt = _cpGoal = -1; _cpCheckAt = 0; _cpOn.Clear(); _cpHeld.Clear(); _cruiseBelief = false; _cruiseSetAt = 0;
        }

        /// <summary>The functions this bus has; null while that is not known.</summary>
        public List<string>? CockpitHas
        {
            get
            {
                var c = _cp;
                if (c == null || _file == null) return null;
                var o = new List<string>(c.Acts.Keys);
                if (c.Cabin.Count > 0 || _file.Triggers.Contains("cp_licht_unterdeck_toggle")) o.Add("cabin");
                if (c.Tempomat != null) o.Add("cruise");
                if (c.Retarder != null || HasRetarderKey) o.Add("retarder");
                if ((HasKey("bus_dooraft") || HasKey("280_bremse_halte_toggle")) && !o.Contains("stopbrake")) o.Add("stopbrake");
                return o;
            }
        }
        private bool HasRetarderKey => _file == null || Array.Exists(new[] { "cp_retarder_toggle", "cp_retarder_direkt_toggle", "cp_retarder_plus", "retarder_wiecej", "retarder_aufschalten", "280_cp_retarder_toggle" }, _file.Triggers.Contains);

        // ---------------------------------------------------------------- pressing
        private void PressCp(string key, long at)
        {
            if (key[0] == '~') { _later.Add((at, "T:" + key.Substring(1) + "_drag")); _later.Add((at + 90, "T:" + key.Substring(1) + "_off")); }
            else _later.Add((at, "T:" + key));
        }
        private readonly Dictionary<string, string> _cpDown = new Dictionary<string, string>(StringComparer.Ordinal);      // function -> key held down

        /// <summary>One of the functions: name after the prefix; down = pressed or let go.</summary>
        private void Cockpit(string name, bool down)
        {
            long now = Environment.TickCount64;
            if (!down)
            {
                if (_cpDown.Remove(name, out var key)) { if (_later.RemoveAll(x => x.Cmd == "H:" + key + ":1") == 0) Send("H:" + key + ":0"); }
                return;
            }
            if (!_connected) return;
            // still being worked out: a moment later
            if (_cp == null && _file != null && _file.Scripts.Length > 0 && (_cpTask != null || !ReferenceEquals(_cpBus, _file)) && _cpHeld.Count < 6)
            {
                _cpHeldUntil = now + 8000; _cpHeld.Enqueue(() => { Cockpit(name, true); if (_cpDown.ContainsKey(name)) _later.Add((Environment.TickCount64 + 400, "H:" + _cpDown[name] + ":0")); _cpDown.Remove(name); });
                return;
            }
            switch (name)
            {
                case "cabin": Cabin(now, false); return;
                case "cabinstep": Cabin(now, true); return;
                case "cruise": CruiseDo(now, 0); return;
                case "cruiseup": CruiseDo(now, 1); return;
                case "cruisedown": CruiseDo(now, -1); return;
                case "cruiseoff": CruiseDo(now, 9); return;
                case "retarderup": RetarderStep(1); return;
                case "retarderdown": RetarderStep(-1); return;
                case "retarder": RetarderStep(0); return;
                case "stopbrake": if (HandBrake(now)) return; break;
            }
            OmsiCockpit.Act? a = null;
            if (_cp != null) _cp.Acts.TryGetValue(name, out a);
            if (a == null) { if (!Fallback(name, now)) Lacks(name); return; }
            if (a.First != null && !(a.FirstVar != null && Has(a.FirstVar) ? Raw(a.FirstVar) > 0.5 : _cpOn.Contains(name + "!")))
            {
                PressCp(a.First, now); now += 250; _cpOn.Add(name + "!");      // its master switch first
            }
            bool hold = a.Hold && a.On[0] != '~';
            if (hold)
            {
                _cpDown[name] = a.On;
                if (now > Environment.TickCount64) _later.Add((now, "H:" + a.On + ":1")); else Send("H:" + a.On + ":1");
                return;
            }
            bool on = a.Var != null && Has(a.Var) ? Math.Abs(Raw(a.Var) - a.Rest) > 0.3 : _cpOn.Contains(name);
            PressCp(on && a.Off != null ? a.Off : a.On, now);
            if (on) _cpOn.Remove(name); else _cpOn.Add(name);
        }
        private void Lacks(string name) { Missing = name; Log.Write("OMSI: this bus has no \"" + name + "\" the app can switch"); }
        private bool Fallback(string name, long now)
        {
            if (!Usual.TryGetValue(name, out var keys)) return false;
            bool any = false; int i = 0;
            foreach (string k in keys) if (_file == null || _file.Triggers.Contains(k)) { PressCp(k, now + 120 * i++); any = true; }
            return any;
        }

        // ---------------------------------------------------------------- cabin lights
        /// <summary>The combination the switches stand in, as far as the game reports them.</summary>
        private int CabinWhere()
        {
            int best = -1;
            for (int i = 0; i < _cp!.Cabin.Count; i++)
            {
                bool fits = true;
                for (int k = 0; k < _cp.CabinVars.Count && fits; k++) if (Has(_cp.CabinVars[k]) && Math.Abs(Raw(_cp.CabinVars[k]) - _cp.Cabin[i].Sw[k]) > 0.3) fits = false;
                if (!fits) continue;
                if (i == _cpAt) return i;
                if (best < 0) best = i;
            }
            return best;
        }
        private void Cabin(long now, bool step)
        {
            if (_cp == null || _cp.Cabin.Count == 0) { if (!Fallback("cabin", now)) Lacks("cabin"); return; }
            int at = _cpCheckAt != 0 && _cpGoal >= 0 ? _cpGoal : CabinWhere();         // pressed again while still on the way
            if (at < 0) at = Math.Max(0, _cpAt);
            var c = _cp.Cabin;
            var levels = new SortedSet<int>(); foreach (var s in c) levels.Add(s.Lit);
            int lit = c[at].Lit, want;
            if (step) { want = levels.Min; foreach (int l in levels) if (l > lit) { want = l; break; } }
            else want = lit > levels.Min ? levels.Min : levels.Max;
            CabinTo(at, want, now, true);
        }
        private void CabinTo(int at, int want, long now, bool first)
        {
            bool drv = _cp!.Cabin[at].Driver;
            // the driver's lamp stays as it is, if that can be had
            var way = _cp.CabinRoute(at, s => s.Lit == want && s.Driver == drv) ?? _cp.CabinRoute(at, s => s.Lit == want);
            if (way == null) { Fallback("cabin", now); _cpAt = -1; return; }
            for (int i = 0; i < way.Count; i++) PressCp(way[i].Key, now + 160 * i);
            _cpAt = _cpGoal = way.Count > 0 ? way[way.Count - 1].To : at;
            _cpCheckAt = now + 160 * way.Count + 900;
            if (first) _cpTries = 0;
        }
        private void CabinCheck(long now)
        {
            _cpCheckAt = 0;
            if (_cp == null || _cpGoal < 0 || _cpGoal >= _cp.Cabin.Count || !_cp.CabinVars.Exists(Has)) { _cpGoal = -1; return; }
            int at = CabinWhere(), goal = _cpGoal; _cpGoal = -1;
            if (at < 0 || at == goal || _cp.Cabin[at].Lit == _cp.Cabin[goal].Lit) { if (at >= 0) _cpAt = at; return; }
            if (++_cpTries > 2) { Log.Write("OMSI: the cabin lights did not get there"); _cpAt = at; return; }
            CabinTo(at, _cp.Cabin[goal].Lit, now, false);
        }

        // ---------------------------------------------------------------- cruise control
        private bool _cruiseBelief;
        private long _cruiseSetAt, _cruiseLookAt; private int _cruiseSet;
        private bool CruiseIsOn => _cp?.Tempomat is OmsiCockpit.Cruise c && (Has(c.Active) ? Raw(c.Active) > 0.5 : _cruiseBelief);
        private void CruiseDo(long now, int what)
        {
            var c = _cp?.Tempomat;
            if (c == null) { Lacks("cruise"); return; }
            bool on = CruiseIsOn;
            if (what == 9 || (what == 0 && on))
            {
                if (!on && Has(c.Active)) return;
                for (int i = 0; i < c.Off.Count && i < 1; i++) PressCp(c.Off[i], now);
                _cruiseBelief = false; _cruiseSetAt = 0;
                return;
            }
            if (!on)
            {
                for (int i = 0; i < c.On.Count; i++) PressCp(c.On[i], now + 250 * i);
                _cruiseBelief = true; _cruiseLookAt = Has(c.Active) ? now + 250 * c.On.Count + 1200 : 0;
                // a bus that takes over a fixed speed instead of its own: write the right one
                if (!c.Current && c.Speed.Length > 0 && Has(c.Speed)) { _cruiseSet = (int)Math.Round(Math.Abs(Raw("Velocity"))); _cruiseSetAt = now + 250 * c.On.Count + 250; }
                return;
            }
            string? key = what > 0 ? c.Up : c.Down;
            if (key != null) { PressCp(key, now); return; }
            if (c.Speed.Length == 0 || !Has(c.Speed)) return;
            int v = Math.Max(10, Math.Min(100, (int)Math.Round(_cruiseSetAt != 0 ? _cruiseSet : Raw(c.Speed)) + what));
            _cruiseSet = v; _cruiseSetAt = now;
        }
        private void CruiseCheck(long now)
        {
            if (_cruiseLookAt != 0 && now >= _cruiseLookAt) { _cruiseLookAt = 0; if (!CruiseIsOn) Log.Write("OMSI: the cruise control did not come on (too slow, not in D, or this bus was built without it)"); }
            if (_cruiseBelief && Math.Abs(Raw("Velocity")) < 5) _cruiseBelief = false;
            if (_cruiseSetAt == 0 || now < _cruiseSetAt) return;
            _cruiseSetAt = 0;
            if (!(_cp?.Tempomat is OmsiCockpit.Cruise c) || !CruiseIsOn || _cruiseSet < 5) return;
            string v = _cruiseSet.ToString(CultureInfo.InvariantCulture);
            Send("V:" + c.Speed + "=" + v);
            foreach (string t in c.SpeedTwins) if (Has(t)) Send("V:" + t + "=" + v);
        }

        // ---------------------------------------------------------------- retarder
        /// <summary>One step up or down, or on / off (0).</summary>
        private void RetarderStep(int dir)
        {
            if (_cp?.Retarder is OmsiCockpit.Steps s)
            {
                int cur = RetarderAt(s);
                RetarderLevel(dir == 0 ? (cur > 0 ? 0 : s.Max) : Math.Max(0, Math.Min(s.Max, cur + dir)));
                return;
            }
            if (!HasRetarderKey) { Lacks("retarder"); return; }
            // a switch, no steps
            bool on = V("cp_retarder_sw_direkt") > 0.5 || (_rtLevel > 0 && _rtKind != "man");
            if (dir == 0 ? false : (dir > 0) == on) return;
            if (HasKey("cp_retarder_direkt_toggle") && _file != null) { Send("T:cp_retarder_direkt_toggle"); Believe("cp_retarder_sw_direkt", on ? 0 : 1); return; }
            RetarderLevel(on ? 0 : 1);
        }
        private int RetarderAt(OmsiCockpit.Steps s) => s.Var != null && Has(s.Var) && _rtBusy < Environment.TickCount64 ? (int)Math.Round(Raw(s.Var)) : _rtLevel;
        private long _rtBusy;       // presses still on their way: count on from what was asked for
        private bool RetarderSteps(int lvl)
        {
            if (!(_cp?.Retarder is OmsiCockpit.Steps s)) return false;
            int cur = RetarderAt(s); lvl = Math.Min(lvl, s.Max);
            Steps(s.Up, s.Down, lvl, cur);
            _rtLevel = lvl; _rtKind = "steps"; _rtBusy = Environment.TickCount64 + 130 * (Math.Abs(lvl - cur) + 1) + 400;
            return true;
        }

        // ---------------------------------------------------------------- the stop brake alone
        private bool HandBrake(long now)
        {
            if (Conecto) { ConectoBrake(); return true; }
            if (SepKey is string key)
            {
                bool was = SepOn;
                if (!was || _stop!.KeyOff) Press(key);
                else if (AllShut()) foreach (string? x in new[] { _stop.Switch, BrakeVar }) if (x != null && Has(x) && Raw(x) > 0.5) Send("V:" + x + "=0");      // its key only puts it on
                _sepOurs = false; _sepAt = 0; _brakeOurs = was;        // on by hand: only the driver takes it off; off: the throttle may help
                return true;
            }
            if (!(HasKey("bus_dooraft") || HasKey("280_bremse_halte_toggle")) || DoorAftIsDoor) return false;
            bool on = StopSwitchOn;
            _brakeByUs = false; _stopReleaseUntil = 0;
            if (on) { BrakeOff(now); return true; }
            DoorKey("bus_dooraft", now);
            _brakeOurs = false; _brakeOffAt = 0;       // put on by hand: it stays until the driver takes it off
            return true;
        }
    }
}
