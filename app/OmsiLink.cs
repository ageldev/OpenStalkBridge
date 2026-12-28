using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace OpenStalkBridge
{
    /// <summary>
    /// OMSI 2 (and openOMSI): talks to the OpenStalk plugin in OMSI 2\plugins over UDP on 127.0.0.1.
    ///   state   from the plugin, port 4447:  OSBO1;frames=n;name=value;...   (bus variables, every 50 ms)
    ///   command to the plugin,   port 4448:  T:trigger   H:trigger:1|0   V:variable=value
    /// Commands use the standard triggers of OMSI's keyboard settings wherever there is one (so they work on nearly every
    /// bus); kneeling, fog lights, retarder and the door 3-5 keys use the names most add-on buses share. The engine treats
    /// OMSI like ETS2/ATS (game inputs from the stalk layout); this class turns them into bus triggers and variables.
    /// </summary>
    public sealed class OmsiLink : IGameLink, IDisposable
    {
        public const int StatePort = 4447, CommandPort = 4448;

        // bus functions without an ETS2-style game control (Fn.FogFront ... in the engine)
        public const string FogFrontInput = "omsi:fogfront", FogRearOnInput = "omsi:fogrear1", FogRearOffInput = "omsi:fogrear0",
                            Door1Input = "omsi:door1", Door2Input = "omsi:door2", Door3Input = "omsi:door3", Door4Input = "omsi:door4",
                            KneelingInput = "omsi:kneeling", WasherInput = "omsi:washer",
                            FogCycleInput = "omsi:fogcycle", StopDoorsInput = "omsi:stopdoors",
                            Retarder0Input = "omsi:retarder0", Retarder1Input = "omsi:retarder1", Retarder2Input = "omsi:retarder2",
                            RetarderLevelPrefix = "omsi:retlevel:",
                            CruiseOnInput = "omsi:cruiseon", CruiseOffInput = "omsi:cruiseoff",
                            CruisePlusInput = "omsi:cruiseplus", CruiseMinusInput = "omsi:cruiseminus",
                            LimiterInput = "omsi:limiter";

        private readonly Func<AppConfig> _cfg;
        private UdpClient? _rx;
        private UdpClient? _tx;
        private readonly IPEndPoint _cmdEp = new IPEndPoint(IPAddress.Loopback, CommandPort);
        private long _openRetry;
        private long _lastRx = -100000, _lastFrameAt = -100000;
        private long _frames = -1;
        private bool _connected;
        private TeleSnapshot _tele;
        private readonly Dictionary<string, double> _v = new Dictionary<string, double>(StringComparer.Ordinal);
        // commands sent a little later (the *_off of a button, a second step)
        private readonly List<(long At, string Cmd)> _later = new List<(long, string)>();
        private int _wiperWant = -1;
        private long _wiperCheckAt;
        private int _wiperTries;
        private bool _flashOn;
        private long _flashOffAt;
        private long _blinkOffAt;
        private int _blinkOffSide;
        private int _blinkHeld;         // signal side the stalk holds on (0 = none)
        private long _blinkResendAt;
        private double _flashRestore;

        public event Action<bool>? ConnectionChanged;

        public OmsiLink(Func<AppConfig> cfg) { _cfg = cfg; }

        public bool Connected => _connected;
        public TeleSnapshot Telemetry => _tele;
        public string RejectedControls => "";
        public string ShifterType => "automatic";

        public string[] PluginInputs
        {
            get
            {
                var n = _cfg().Names;
                return new[] { n.LeftBlinkerHold, n.RightBlinkerHold, n.LightOff, n.LightPark, n.LightOn, n.HighBeam, n.Flash,
                               n.Hazard, n.Horn, n.AirHorn, n.Drive, n.Reverse, n.Neutral, n.ParkingBrake,
                               n.WipersLevelPrefix + "0", n.WipersLevelPrefix + "1", n.WipersLevelPrefix + "2", n.WipersLevelPrefix + "3" };
            }
        }

        // Other buses (DLCs, mods) answer the standard triggers - the ones in OMSI's keyboard settings - but often use other
        // variable names. The plugin reports 0 for a variable the bus does not have, so a variable counts as "live" once it
        // has been seen non-zero. Until then the app goes by what it last sent (_belief), like ETS2 without telemetry.
        private readonly HashSet<string> _live = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, double> _belief = new Dictionary<string, double>(StringComparer.Ordinal);
        private int _gearBelief;

        private double Raw(string name) => _v.TryGetValue(name, out double x) ? x : 0;
        private double V(string name) => _live.Contains(name) ? Raw(name) : _belief.TryGetValue(name, out double b) ? b : 0;
        private bool Live(string name) => _live.Contains(name);
        private void Believe(string name, double value) => _belief[name] = value;
        private void Flip(string name) => _belief[name] = V(name) > 0.5 ? 0 : 1;

        // ------------------------------------------------------------------ commands
        private void Send(string cmd)
        {
            if (!_connected) return;
            try
            {
                _tx ??= new UdpClient();
                byte[] b = Encoding.ASCII.GetBytes(cmd);
                _tx.Send(b, b.Length, _cmdEp);
            }
            catch (Exception ex) { Log.Write("OMSI: send failed: " + ex.Message); }
        }

        /// <summary>A bus button: the trigger now, its *_off a moment later (like pressing a key).</summary>
        private void Press(string trigger)
        {
            Send("T:" + trigger);
            _later.Add((Environment.TickCount64 + 120, "T:" + trigger + "_off"));
        }

        public void Pulse(string input, int count = 1)
        {
            switch (input)
            {
                case FogFrontInput: FrontFogToggle(); return;
                case FogCycleInput: FogCycle(); return;
                case StopDoorsInput: StopDoors(); return;
                // retarder: 0 off, 1 with the brake pedal (cp_retarder_sw), 2 on its own (cp_retarder_sw_direkt)
                case Retarder0Input: Retarder(false, false); return;
                case Retarder1Input: Retarder(true, false); return;
                case Retarder2Input: Retarder(true, true); return;
                case FogRearOnInput: RearFog(true); return;
                case FogRearOffInput: RearFog(false); return;
                // the door keys as in OMSI's keyboard settings; what each one does depends on the bus
                case Door1Input: DoorKey("bus_doorfront0", Environment.TickCount64); return;   // Num /  front door
                case Door2Input: DoorKey("bus_doorfront1", Environment.TickCount64); return;   // Num *  rear door(s)
                case Door3Input: DoorKey("bus_dooraft", Environment.TickCount64); return;      // Num -  stop brake, or door 3
                case Door4Input: DoorKey("bus_doorfront5", Environment.TickCount64); return;   // Num +
                case KneelingInput: Kneel(); return;
                case CruiseOnInput: CruiseOn(); return;
                case CruiseOffInput: CruiseOff(); return;
                case LimiterInput: LimiterToggle(); return;
                case CruisePlusInput: CruiseStep(true, true); _later.Add((Environment.TickCount64 + 150, "H:cruise_plus:0")); _later.Add((Environment.TickCount64 + 150, "H:tempomat_aufschalten:0")); return;
                case CruiseMinusInput: CruiseStep(false, true); _later.Add((Environment.TickCount64 + 150, "H:cruise_minus:0")); _later.Add((Environment.TickCount64 + 150, "H:tempomat_abschalten:0")); return;
                case WasherInput: Send("H:cp_wischer_wascher_button:1"); _later.Add((Environment.TickCount64 + 600, "H:cp_wischer_wascher_button:0")); return;
            }
            if (input.StartsWith(RetarderLevelPrefix, StringComparison.Ordinal))
            {
                if (int.TryParse(input.Substring(RetarderLevelPrefix.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out int rl))
                    RetarderLevel(Math.Max(0, Math.Min(5, rl)));
                return;
            }
            var n = _cfg().Names;
            if (input == n.LightOff) LightKey(0);
            else if (input == n.LightPark) LightKey(1);
            else if (input == n.LightOn) LightKey(2);
            else if (input == n.HighBeam) { Press("kw_fernlicht_toggle"); Flip("lights_sw_fern"); }
            else if (input == n.Hazard) { Press("blinker_warn_toggle"); Flip("lights_sw_warnblinker"); }
            else if (input == n.ParkingBrake) { Send("T:parking_brake_toggle"); Flip("bremse_feststell"); }
            else if (input == n.Horn || input == n.AirHorn) { Send("H:horn:1"); _later.Add((Environment.TickCount64 + 250, "H:horn:0")); }
            else if (input == n.Flash) { Flash(true); _flashOffAt = Environment.TickCount64 + 300; }
            else if (input == n.Drive) { Press("automatic_D"); _gearBelief = 1; }
            else if (input == n.Reverse) { Press("automatic_R"); _gearBelief = -1; }
            else if (input == n.Neutral) { Press("automatic_N"); _gearBelief = 0; }
            else if (input.StartsWith(n.WipersLevelPrefix, StringComparison.Ordinal)
                     && int.TryParse(input.Substring(n.WipersLevelPrefix.Length), out int lvl))
                SetWipers(Math.Max(0, Math.Min(3, lvl)));
            else if (IsTriggerName(input)) Press(input);   // "Game control" in the OMSI layout: a trigger name of the user's bus
        }

        /// <summary>A name the user typed for "Game control": letters, digits, _ - . (no command characters).</summary>
        private static bool IsTriggerName(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length > 64) return false;
            foreach (char c in s) if (!(char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == '.')) return false;
            return true;
        }

        /// <summary>
        /// Light key 0 off, 1 parking light, 2 low beam, with the standard triggers (OMSI's L and Shift+L):
        /// kw_scheinwerfer_toggle = off / parking -> low beam, low beam -> off;
        /// kw_standlicht_toggle = off / low beam -> parking, parking -> off.
        /// </summary>
        private void LightKey(int want)
        {
            double k = V("cp_schluessel_rot");
            int cur = k > 0.75 ? 2 : k > 0.25 ? 1 : 0;
            if (cur != want)
            {
                if (want == 2 || (want == 0 && cur == 2)) Send("T:kw_scheinwerfer_toggle");
                else Send("T:kw_standlicht_toggle");
            }
            Believe("cp_schluessel_rot", want == 2 ? 1 : want == 1 ? 0.5 : 0);
        }

        // Front fog lights: no standard control; the add-ons use cp_licht_nebelschw_sw (MAN and many others) or
        // taster_frontfoglight. Whether a bus has them is found out on the first press of the fog switch.
        private int _frontFog;            // 0 not known, 1 has front fog, -1 has none
        private long _frontFogCheckAt;
        private bool FrontFogOn => V("cp_licht_nebelschw_sw") > 0.5 || V("FrontFogLight") > 0.5;

        private void FrontFogToggle()
        {
            bool on = !FrontFogOn;
            Send("T:cp_licht_nebelschw_sw");
            Send("T:taster_frontfoglight");
            Believe("cp_licht_nebelschw_sw", on ? 1 : 0);
        }

        /// <summary>
        /// The fog switch: front -> front + rear -> off on buses with front fog lights, rear on / off on the others
        /// (most OMSI buses). The first press tries the front fog lights and looks whether the bus answers.
        /// </summary>
        private void FogCycle()
        {
            bool front = FrontFogOn, rear = V("cp_taster_nebelschluss_target") > 0.5;
            if (_frontFog == -1) { RearFog(!rear); return; }
            if (_frontFog == 0)
            {
                if (rear) { RearFog(false); return; }
                FrontFogToggle();                       // try; FogCheck decides
                _frontFogCheckAt = Environment.TickCount64 + 700;
                return;
            }
            if (rear) { RearFog(false); if (front) FrontFogToggle(); }
            else if (front) RearFog(true);
            else FrontFogToggle();
        }

        private void FogCheck(long now)
        {
            if (_frontFogCheckAt == 0 || now < _frontFogCheckAt) return;
            _frontFogCheckAt = 0;
            if (Raw("cp_licht_nebelschw_sw") > 0.5 || Raw("FrontFogLight") > 0.5) { _frontFog = 1; Log.Write("OMSI: this bus has front fog lights"); return; }
            _frontFog = -1;
            Believe("cp_licht_nebelschw_sw", 0);
            Log.Write("OMSI: no front fog lights on this bus - the fog switch works the rear fog light");
            RearFog(true);
        }

        /// <summary>The bus reports the gear the gearbox is in (antrieb_getr_gang).</summary>
        public bool GearKnown => Live("antrieb_getr_gang");

        public bool HasFrontFog => _frontFog == 1 || Live("cp_licht_nebelschw_sw") || Live("FrontFogLight");

        // ---------------------------------------------------------------- the bus stop, with one button
        // OMSI tells every bus which exit a passenger wants to get off at (PAX_Exit<n>_Req); the bus script reports which
        // exits are open (PAX_Exit<n>_Open). The stop button opens exactly the doors of the requested exits (see
        // RearKeysFor), and closes them again. Door keys: the four of OMSI's keyboard settings plus the door 3-5 keys many
        // add-on buses have (bus_doorfront2..4).
        private static readonly string[] DoorKeys = { "bus_doorfront0", "bus_doorfront1", "bus_doorfront2", "bus_doorfront3", "bus_doorfront4", "bus_dooraft", "bus_doorfront5" };
        private readonly Dictionary<string, HashSet<int>> _keyLeaves = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);
        private readonly List<(string Key, long Until, double[] Before, bool[] Busy, bool[] ExitsBefore, bool BrakeBefore)> _keyWatch
            = new List<(string, long, double[], bool[], bool[], bool)>();
        // which exits (PAX_Exit<n>_Open) each door key opens or closes - works on every bus, whatever its door leaves are called
        private readonly Dictionary<string, HashSet<int>> _keyExits = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);
        private bool _doorAftIsBrake;    // Num - toggled the bus stop brake and moved no door
        private readonly double[] _doorPrev = new double[8];
        private bool _stopOpen;          // what the button did last (for buses that report no doors)
        private List<string> _stopKeys = new List<string>();
        private long _stopReleaseUntil;  // waiting for the doors to shut, then release the stop brake

        private bool DoorOpen(int from, int to) { for (int i = from; i <= to; i++) if (Raw("door_" + i) > 0.1) return true; return false; }
        private bool LeafOpen(int i) => Raw("door_" + i) > 0.1;
        private bool HasDoorVars { get { for (int i = 0; i < 8; i++) if (Live("door_" + i)) return true; return false; } }
        private bool HasPaxInfo { get { for (int i = 0; i < 8; i++) if (Live("PAX_Exit" + i + "_Req") || Live("PAX_Exit" + i + "_Open")) return true; return false; } }
        private List<int> RequestedExits()
        {
            var l = new List<int>();
            for (int i = 0; i < 8; i++) if (Raw("PAX_Exit" + i + "_Req") > 0.5) l.Add(i);
            return l;
        }
        public bool StopRequested => RequestedExits().Count > 0 || Raw("haltewunsch") > 0.5 || Raw("haltewunschlampe") > 0.5;
        /// <summary>The stop brake key (Num -) is a door key on this bus (it moved door leaves).</summary>
        private bool DoorAftIsDoor => (_keyLeaves.TryGetValue("bus_dooraft", out var l) && l.Count > 0)
                                      || (_keyExits.TryGetValue("bus_dooraft", out var e) && e.Count > 0);

        /// <summary>Presses a door key; watch = learn which exits it opens (only when it is the one key pressed).</summary>
        private void DoorKey(string key, long at, bool watch = true)
        {
            if (at - _lastDoorPress < 3500) watch = false;   // doors of an earlier press may still be moving
            _lastDoorPress = Math.Max(_lastDoorPress, at);
            if (key != "bus_dooraft" && key != "bus_doorfront5") { _later.Add((at, "T:" + key)); _later.Add((at + 120, "T:" + key + "_off")); }
            else _later.Add((at, "T:" + key));
            if (watch) _later.Add((at, "W:" + key));   // start watching when it is sent (handled in Poll)
        }

        private bool ExitOpen(int n) => Raw("PAX_Exit" + n + "_Open") > 0.5;
        private long _lastDoorPress;   // any door key: a watch that overlaps another press learns nothing

        private void WatchKey(string key)
        {
            var now = new double[8];
            var busy = new bool[8];
            var exits = new bool[8];
            for (int i = 0; i < 8; i++) { now[i] = Raw("door_" + i); busy[i] = Math.Abs(now[i] - _doorPrev[i]) > 0.001; exits[i] = ExitOpen(i); }
            // doors take a few seconds before the bus counts an exit as open
            _keyWatch.Add((key, Environment.TickCount64 + 3500, now, busy, exits, StopBrakeOn));
        }

        private void LearnDoors(long now)
        {
            for (int k = _keyWatch.Count - 1; k >= 0; k--)
            {
                var w = _keyWatch[k];
                if (now < w.Until) continue;
                if (_lastDoorPress > w.Until - 3500 + 50) { _keyWatch.RemoveAt(k); continue; }   // another door key came in between
                var moved = new HashSet<int>();
                for (int i = 0; i < 8; i++) if (!w.Busy[i] && Math.Abs(Raw("door_" + i) - w.Before[i]) > 0.05) moved.Add(i);
                if (moved.Count > 0)
                {
                    if (!_keyLeaves.TryGetValue(w.Key, out var set)) _keyLeaves[w.Key] = set = new HashSet<int>();
                    if (!set.SetEquals(moved) && !set.IsSupersetOf(moved)) { set.UnionWith(moved); Log.Write($"OMSI: {w.Key} moves door leaves [{string.Join(",", set)}]"); }
                }
                var exitsChanged = new HashSet<int>();
                for (int n = 0; n < 8; n++) if (ExitOpen(n) != w.ExitsBefore[n]) exitsChanged.Add(n);
                if (exitsChanged.Count > 0)
                {
                    if (!_keyExits.TryGetValue(w.Key, out var ex)) _keyExits[w.Key] = ex = new HashSet<int>();
                    if (!ex.IsSupersetOf(exitsChanged)) { ex.UnionWith(exitsChanged); Log.Write($"OMSI: {w.Key} opens exits [{string.Join(",", ex)}]"); }
                    if (w.Key == "bus_dooraft") _doorAftIsBrake = false;
                }
                else if (w.Key == "bus_dooraft" && moved.Count == 0 && StopBrakeOn != w.BrakeBefore)
                {
                    // Num - is the bus stop brake here, not a door
                    _doorAftIsBrake = true;
                    Log.Write("OMSI: Num - is the bus stop brake on this bus");
                }
                _keyWatch.RemoveAt(k);
            }
        }

        /// <summary>
        /// The door key for each exit a passenger asked for. A key the app has seen open that exit wins (learnt from the
        /// door buttons you press yourself); otherwise OMSI's usual numbering: exits 0-1 = door 2 (Num *), 2-3 = door 3,
        /// 4-5 = door 4, 6-7 = door 5. Door 3+ go to the door keys of add-on buses (bus_doorfront2, 3, 4), and on buses
        /// where Num - is not the stop brake also to Num -.
        /// </summary>
        private List<string> RearKeysFor(List<int> exits)
        {
            var keys = new List<string>();
            void Add(string k) { if (!keys.Contains(k)) keys.Add(k); }
            foreach (int n in exits)
            {
                string? learnt = null;
                foreach (string key in DoorKeys)
                    if (key != "bus_doorfront0" && _keyExits.TryGetValue(key, out var ke) && ke.Contains(n)) { learnt = key; break; }
                if (learnt != null) { Add(learnt); continue; }
                int door = n / 2 + 2;   // 2 = second door
                if (door == 2) Add("bus_doorfront1");
                else
                {
                    Add("bus_doorfront" + (door - 1));                         // door 3 -> bus_doorfront2 ...
                    if (door == 3 && !_doorAftIsBrake && !StopBrakeLive) Add("bus_dooraft");
                }
            }
            return keys;
        }

        private bool StopBrakeLive => Live("bremse_halte_sw") || Live("bremse_halte");
        private bool StopBrakeOn => Raw("bremse_halte_sw") > 0.5 || Raw("bremse_halte") > 0.5;
        private List<int> _stopExits = new List<int>();
        private bool _brakeByUs;

        /// <summary>
        /// The doors passengers asked for (the front door has its own button). Pressed again: closes them. On buses that
        /// open doors only with the bus stop brake, it is put on first and taken off again once the doors are shut.
        /// </summary>
        private void StopDoors()
        {
            long now = Environment.TickCount64;
            bool doorVars = HasDoorVars;
            bool open = doorVars ? DoorOpen(2, 7) : _stopOpen;
            bool hasStopBrake = StopBrakeLive;
            if (!open)
            {
                var exits = RequestedExits();
                List<string> rear = exits.Count > 0 ? RearKeysFor(exits) : new List<string> { "bus_doorfront1" };   // nobody asked: all rear doors
                long at = now;
                bool brakeFirst = !DoorAftIsDoor && hasStopBrake && !StopBrakeOn;
                if (_doorAftIsBrake && hasStopBrake && !StopBrakeOn) brakeFirst = true;
                if (brakeFirst) { DoorKey("bus_dooraft", now, watch: false); at += 350; _brakeByUs = true; }
                int step = 0;
                foreach (string k in rear) DoorKey(k, at + 60 * step++, watch: rear.Count == 1 && !brakeFirst);
                _stopExits = exits;
                _stopKeys = new List<string>(rear);
                _stopOpen = true;
                _stopReleaseUntil = 0;
                Log.Write("OMSI: bus stop - opening " + string.Join(", ", _stopKeys)
                          + (exits.Count > 0 ? " (stop requested at exit " + string.Join(", ", exits) + ")" : " (no stop request: all rear doors)"));
            }
            else
            {
                // close the doors this button opened: each key only if its exit is still open (so a door already shut by
                // hand is not opened again); buses that report no exits: the same keys again
                var keys = new List<string>();
                bool exitInfo = false;
                for (int n = 0; n < 8; n++) if (Live("PAX_Exit" + n + "_Open")) exitInfo = true;
                foreach (string key in _stopKeys)
                {
                    if (!exitInfo) { keys.Add(key); continue; }
                    var mine = new List<int>();
                    foreach (int n in _stopExits) if (RearKeysFor(new List<int> { n }).Contains(key)) mine.Add(n);
                    if (mine.Count == 0 || mine.Exists(n => ExitOpen(n))) keys.Add(key);
                }
                int step = 0;
                foreach (string k in keys) DoorKey(k, now + 60 * step++, watch: false);
                _stopOpen = false;
                if (_brakeByUs && StopBrakeOn) _stopReleaseUntil = now + 10000;
                _brakeByUs = false;
                Log.Write("OMSI: bus stop - closing " + string.Join(", ", keys));
            }
        }

        private void StopBrakeRelease(long now)
        {
            if (_stopReleaseUntil == 0) return;
            if (now > _stopReleaseUntil || (StopBrakeLive && !StopBrakeOn)) { _stopReleaseUntil = 0; return; }
            if (!DoorOpen(0, 7)) { _stopReleaseUntil = 0; Send("T:bus_dooraft"); }   // doors shut: stop brake off
        }

        /// <summary>What the dashboard shows for a bus: doors, kneeling, bus stop brake, fog lights.</summary>
        public object BusState
        {
            get
            {
                bool Open(int from, int to) { for (int i = from; i <= to; i++) if (Raw("door_" + i) > 0.1) return true; return false; }
                bool doors = false;
                for (int i = 0; i < 8; i++) if (Live("door_" + i)) doors = true;
                return new
                {
                    doors,                                   // the bus reports its doors
                    fd = Open(0, 1), rd = Open(2, 7),        // front door / rear doors open
                    kn = Kneeled, hkn = Live("bremse_kneeling") || Live("cp_kneeling_sw") || Live("cp_kneel_down_mode") || _kneelBelief,
                    sb = StopBrakeOn, hsb = StopBrakeLive,
                    fr = V("cp_taster_nebelschluss_target") > 0.5,
                    hw = StopRequested,
                    rt = V("cp_retarder_sw_direkt") > 0.5 ? 2 : V("cp_retarder_sw") > 0.5 ? 1 : 0, rton = Raw("antrieb_retarder") > 0.5,
                    rtl = _rtKind == "none" ? -2 : _rtKind == null ? -1 : _rtLevel,   // -2: no retarder on this bus, -1: not known yet
                    ff = FrontFogOn, hff = HasFrontFog,
                    gn = GearKnown,                          // the gear number is real (else only D / N / R)
                    cc = CruiseActive, hcc = CruiseKnown,    // cruise control on / the bus has shown one
                    lim = LimiterActive, limv = LimiterSpeed, // speed limiter on / its speed (km/h, 0 = not known)
                };
            }
        }

        // ---------------------------------------------------------------- cruise control
        // Only a few buses have one, each with its own controls (found in the scripts):
        //   Iveco Crossway (Kescrole): cruise_toggle on / off (above 30 km/h), cruise_plus / cruise_minus held = faster /
        //       slower, limiter_toggle = speed limiter (above 25 km/h); cruisecontrol_active, cruisecontrol_target (km/h),
        //       speedlimiter_active
        //   Mercedes Citaro C2: Lenkrad_Tempomat / Lenkrad_Limiter pick cruise or limiter, a short push of the lever
        //       (tempomat_aufschalten) switches it on at the current speed (above 15 km/h) or adds 1 km/h, held = faster,
        //       tempomat_abschalten = slower, Lenkrad_Off = off; after "off" the first push only wakes it up
        //       (cockpit_limittempo_standby); cockpit_tempomat_ein / _set, cockpit_limiter_ein / _set
        // Both sets are sent; a bus ignores the triggers it doesn't have.
        private bool CruiseKnown => Live("cruisecontrol_active") || Live("cockpit_tempomat_ein") || Live("cruisecontrol_target")
                                    || Live("cockpit_tempomat_set") || Live("speedlimiter_active") || Live("cockpit_limiter_ein");
        private bool CruiseActive => Raw("cruisecontrol_active") > 0.5 || Raw("cockpit_tempomat_ein") > 0.5;
        private bool LimiterActive => Raw("speedlimiter_active") > 0.5 || Raw("cockpit_limiter_ein") > 0.5;
        /// <summary>Cruise speed in km/h (0 = off or not known).</summary>
        private double CruiseSpeed => Raw("cockpit_tempomat_ein") > 0.5 ? Raw("cockpit_tempomat_set")
                                    : Raw("cruisecontrol_active") > 0.5 ? Raw("cruisecontrol_target") : 0;
        private double LimiterSpeed => Raw("cockpit_limiter_ein") > 0.5 ? Raw("cockpit_limiter_set") : 0;

        /// <summary>Citaro C2: a short push of the cruise / limiter lever (twice if it is in standby after "off").</summary>
        private void CitaroLeverTap(long at)
        {
            if (Raw("cockpit_limittempo_standby") > 0.5)
            {
                _later.Add((at, "H:tempomat_aufschalten:1"));
                _later.Add((at + 150, "H:tempomat_aufschalten:0"));
                at += 350;
            }
            _later.Add((at, "H:tempomat_aufschalten:1"));
            _later.Add((at + 150, "H:tempomat_aufschalten:0"));
        }

        private void CruiseOn()
        {
            long now = Environment.TickCount64;
            if (V("cruisecontrol_active") < 0.5) { Press("cruise_toggle"); Believe("cruisecontrol_active", 1); }
            if (V("cockpit_tempomat_ein") < 0.5)
            {
                Send("T:Lenkrad_Tempomat");
                CitaroLeverTap(now + 200);
                Believe("cockpit_tempomat_ein", 1);
            }
        }

        // pull = everything off, pull twice = speed limiter: the engine runs the double pull before the second pull's
        // "off", so that one is skipped, and the limiter is switched on even if the bus has not shown the first "off" yet
        private long _cruiseOffAt, _limiterAt = -100000;

        private void CruiseOff()
        {
            long now = Environment.TickCount64;
            if (now - _limiterAt < 800) return;
            _cruiseOffAt = now;
            if (V("cruisecontrol_active") > 0.5) Press("cruise_toggle");
            if (V("speedlimiter_active") > 0.5) Press("limiter_toggle");
            Believe("speedlimiter_active", 0);
            Believe("cruisecontrol_active", 0);
            Send("T:Lenkrad_Off");
            Believe("cockpit_tempomat_ein", 0);
            Believe("cockpit_limiter_ein", 0);
        }

        /// <summary>Speed limiter on / off (the bus switches cruise control off for it).</summary>
        private void LimiterToggle()
        {
            long now = Environment.TickCount64;
            _limiterAt = now;
            bool on = now - _cruiseOffAt >= 800 && (V("speedlimiter_active") > 0.5 || V("cockpit_limiter_ein") > 0.5);
            if (!on && now - _cruiseOffAt < 800) now += 300;   // let the bus finish the "off" first
            if (on)
            {
                if (V("speedlimiter_active") > 0.5) Press("limiter_toggle");
                if (V("cockpit_limiter_ein") > 0.5) Send("T:Lenkrad_Off");
                Believe("speedlimiter_active", 0); Believe("cockpit_limiter_ein", 0);
                return;
            }
            // Crossway: only with cruise control off
            if (V("cruisecontrol_active") > 0.5) { Press("cruise_toggle"); Believe("cruisecontrol_active", 0); now += 250; }
            _later.Add((now, "T:limiter_toggle")); _later.Add((now + 120, "T:limiter_toggle_off"));
            Believe("speedlimiter_active", 1);
            // Citaro C2: pick the limiter, then a short push sets it to the current speed
            _later.Add((now, "T:Lenkrad_Limiter"));
            _later.Add((now + 200, "H:tempomat_aufschalten:1")); _later.Add((now + 350, "H:tempomat_aufschalten:0"));
            Believe("cockpit_limiter_ein", 1); Believe("cockpit_tempomat_ein", 0);
        }

        /// <summary>SET- / RES+ held: slower / faster for as long as the stalk is held (both buses step by holding).</summary>
        private void CruiseStep(bool faster, bool on)
        {
            string v = on ? ":1" : ":0";
            Send("H:" + (faster ? "cruise_plus" : "cruise_minus") + v);
            Send("H:" + (faster ? "tempomat_aufschalten" : "tempomat_abschalten") + v);
            if (on && faster && V("cockpit_limiter_ein") < 0.5) Believe("cockpit_tempomat_ein", 1);   // the Citaro lever also switches cruise on
        }

        // ---------------------------------------------------------------- retarder
        // There is no standard retarder control, but the add-on buses use a handful of names. The first time the lever
        // is moved on a bus, the app tries each kind until a retarder variable answers, then keeps that kind; if none
        // answers, the bus has no retarder the app can reach (the dashboard says so) and the lever does nothing there.
        // man = MAN switches (brake-pedal switch + direct switch); mand = only the direct switch answers (MANs without the
        // brake-pedal retarder switch, e.g. the stock NL / NG: then every step means the direct retarder)
        private static readonly string[] RetarderKinds = { "step", "man", "mand", "280", "pl", "auf" };
        private static readonly string[] RetarderVars = { "cp_retarder_sw", "cp_retarder_sw_direkt", "cockpit_retarderhebel", "hebel_ratardera", "antrieb_retarder" };
        private string? _rtKind;          // null = not known yet, "none" = this bus has none
        private int _rtProbe = -1, _rtWant;
        private long _rtProbeAt;
        private double[] _rtBefore = new double[5];
        private int _rtLevel;             // lever step the app last set (stepped levers)

        private void RetarderLevel(int lvl)
        {
            _rtWant = lvl;
            if (_rtKind == "none") return;
            if (_rtKind != null) { ApplyRetarder(_rtKind, lvl); return; }
            if (lvl == 0 || _rtProbe >= 0) return;   // nothing to find out with the lever at off
            _rtProbe = 0;
            // a freshly loaded bus still sets its switches (the MAN script turns cp_retarder_sw on at start): wait for that
            long settle = _connectedAt + 6000 - Environment.TickCount64;
            if (settle > 0) { _rtProbeAt = Environment.TickCount64 + settle; _rtProbeStartPending = true; return; }
            ProbeRetarder();
        }

        private void ProbeRetarder()
        {
            for (int i = 0; i < RetarderVars.Length; i++) _rtBefore[i] = Raw(RetarderVars[i]);
            string kind = RetarderKinds[_rtProbe];
            // each try sends one kind of control only, so the answer shows which one this bus has
            if (kind == "man") { Send("T:cp_retarder_toggle"); Believe("cp_retarder_sw", 1); }
            else if (kind == "mand") { Send("T:cp_retarder_direkt_toggle"); Believe("cp_retarder_sw_direkt", 1); }
            else ApplyRetarder(kind, _rtWant);
            _rtProbeAt = Environment.TickCount64 + 900;
        }

        private bool _rtProbeStartPending;
        private long _connectedAt;

        private void RetarderProbeStep(long now)
        {
            if (_rtProbe < 0 || now < _rtProbeAt) return;
            if (_rtProbeStartPending) { _rtProbeStartPending = false; ProbeRetarder(); return; }
            // the answer has to come from the control just tried, not from any retarder variable
            string kind = RetarderKinds[_rtProbe];
            bool Changed(int i) => Math.Abs(Raw(RetarderVars[i]) - _rtBefore[i]) > 0.01;
            bool answered = kind switch
            {
                "step" => (Raw("cp_retarder_sw") - _rtBefore[0] > 0.5 && _rtWant > 0) || Changed(2) || Changed(3),
                "man" => Changed(0),
                "mand" => Changed(1),
                _ => Changed(0) || Changed(1) || Changed(2) || Changed(3),
            };
            if (answered)
            {
                _rtKind = RetarderKinds[_rtProbe];
                _rtProbe = -1;
                Log.Write("OMSI: retarder found (" + _rtKind + ")");
                if (_rtKind == "man" || _rtKind == "mand") ApplyRetarder(_rtKind, _rtWant);   // now the right step
                return;
            }
            // no answer: the try changed nothing, forget what the app assumed it did
            _belief.Remove("cp_retarder_sw"); _belief.Remove("cp_retarder_sw_direkt"); _belief.Remove("280sw"); _belief.Remove("280dk");
            _rtProbe++;
            if (_rtProbe >= RetarderKinds.Length) { _rtProbe = -1; _rtKind = "none"; Log.Write("OMSI: this bus has no retarder the app can control"); return; }
            ProbeRetarder();
        }

        private void ApplyRetarder(string kind, int lvl)
        {
            switch (kind)
            {
                case "step": Steps("cp_retarder_plus", "cp_retarder_minus", lvl, Live("cp_retarder_sw") ? (int)Math.Round(Raw("cp_retarder_sw")) : _rtLevel); break;
                case "pl": Steps("retarder_wiecej", "retarder_mniej", lvl, _rtLevel); break;
                // switch retarders (no steps): the first position already turns it fully on
                case "man": Retarder(lvl >= 1, lvl >= 1); break;
                case "mand": Retarder(false, lvl >= 1); break;
                case "280":
                    if ((V("280sw") > 0.5) != (lvl >= 1)) { Send("T:280_cp_retarder_toggle"); Believe("280sw", lvl >= 1 ? 1 : 0); }
                    if ((V("280dk") > 0.5) != (lvl >= 1)) { Send("T:280_cp_retarder_direkt_toggle"); Believe("280dk", lvl >= 1 ? 1 : 0); }
                    break;
                case "auf": Send(lvl > 0 ? "T:retarder_aufschalten" : "T:retarder_abschalten"); break;
            }
            _rtLevel = lvl;
        }

        /// <summary>A stepped lever: one key press per step (to off: one extra press down, the lever stops at 0).</summary>
        private void Steps(string up, string down, int lvl, int cur)
        {
            int diff = lvl == 0 ? -(Math.Max(cur, 0) + 1) : lvl - cur;
            long at = Environment.TickCount64;
            for (int i = 0; i < Math.Abs(diff); i++)
            {
                string t = diff > 0 ? up : down;
                _later.Add((at, "T:" + t)); _later.Add((at + 60, "T:" + t + "_off"));
                at += 130;
            }
        }

        private bool _kneelBelief;

        /// <summary>The bus is lowered (from whichever variable this bus reports, else what the app last did).</summary>
        private bool Kneeled
        {
            get
            {
                if (Live("bremse_kneeling") || Live("cp_kneeling_sw")) return Raw("bremse_kneeling") > 0.5 || Raw("cp_kneeling_sw") > 0.5;
                if (Live("cp_kneel_down_mode")) return Raw("cp_kneel_down_mode") > 0.5;
                return _kneelBelief;
            }
        }

        /// <summary>
        /// Kneeling, one button: MAN has a toggle switch (cp_kneeling_toggle); Irisbus, Citaro and others have separate
        /// down / up buttons (cp_kneel_down_toggle / cp_kneel_up_toggle, or cp_kneeldn / cp_kneelup), some of them
        /// hold-to-lower - so the button is held for a few seconds. On buses with down / up buttons the MAN toggle is left
        /// alone (some use that name for another switch).
        /// </summary>
        private void Kneel()
        {
            bool down = !Kneeled;
            bool upDownBus = Live("cp_kneel_down_mode") || Live("cp_kneel_up_mode");
            if (!upDownBus) Send("T:cp_kneeling_toggle");
            foreach (string t in down ? new[] { "cp_kneel_down_toggle", "cp_kneeldn" } : new[] { "cp_kneel_up_toggle", "cp_kneelup" })
            {
                Send("H:" + t + ":1");
                _later.Add((Environment.TickCount64 + 3000, "H:" + t + ":0"));
            }
            _kneelBelief = down;
        }

        /// <summary>Retarder switches of the MAN scripts (a toggle each, so the app keeps track of them).</summary>
        private void Retarder(bool withBrake, bool direct)
        {
            if ((V("cp_retarder_sw") > 0.5) != withBrake) { Send("T:cp_retarder_toggle"); Believe("cp_retarder_sw", withBrake ? 1 : 0); }
            if ((V("cp_retarder_sw_direkt") > 0.5) != direct) { Send("T:cp_retarder_direkt_toggle"); Believe("cp_retarder_sw_direkt", direct ? 1 : 0); }
        }

        /// <summary>Rear fog light with the standard toggle (OMSI's Ctrl+F).</summary>
        private void RearFog(bool on)
        {
            if ((V("cp_taster_nebelschluss_target") > 0.5) != on) Press("taster_nebelschluss");
            Believe("cp_taster_nebelschluss_target", on ? 1 : 0);
        }

        public void Set(string input, bool on)
        {
            if (input == WasherInput) { Send(on ? "H:cp_wischer_wascher_button:1" : "H:cp_wischer_wascher_button:0"); return; }
            if (input == CruisePlusInput) { CruiseStep(true, on); return; }
            if (input == CruiseMinusInput) { CruiseStep(false, on); return; }
            var n = _cfg().Names;
            if (input == n.LeftBlinkerHold) Blinker(1, on);
            else if (input == n.RightBlinkerHold) Blinker(2, on);
            else if (input == n.Horn || input == n.AirHorn) Send(on ? "H:horn:1" : "H:horn:0");
            else if (input == n.Flash) Flash(on);
            else if (on && (input == n.Drive || input == n.Reverse || input == n.Neutral)) Pulse(input);
            else if (input != n.Drive && input != n.Reverse && input != n.Neutral && IsTriggerName(input))
                Send("H:" + input + (on ? ":1" : ":0"));
        }

        /// <summary>Signal stalk: 1 left, 2 right. Off only switches off the side that is on.</summary>
        private void Blinker(int side, bool on)
        {
            if (on) { _blinkHeld = side; _blinkResendAt = Environment.TickCount64 + 400; _blinkOffAt = 0; Send(side == 1 ? "T:blinker_left_set" : "T:blinker_right_set"); Believe("lights_sw_blinker", side); }
            else
            {
                if (_blinkHeld == side) _blinkHeld = 0;
                // a moment later: when the stalk goes straight from left to right, the other side's *_set comes first
                if ((int)Math.Round(V("lights_sw_blinker")) == side) { _blinkOffAt = Environment.TickCount64 + 60; _blinkOffSide = side; }
            }
        }

        /// <summary>Headlight flash: high beam while held (or off while held if it is on), then back.</summary>
        private void Flash(bool on)
        {
            if (on == _flashOn) return;
            _flashOn = on;
            if (!Live("lights_sw_fern"))
            {
                // bus with other names: the high beam key twice (on buses where it is a flasher with low beam off, a blink)
                Press("kw_fernlicht_toggle");
                Flip("lights_sw_fern");
                return;
            }
            if (on)
            {
                _flashRestore = V("lights_sw_fern") > 0.5 ? 1 : 0;
                Send("V:lights_sw_fern=" + (_flashRestore > 0.5 ? "0" : "1"));
            }
            else Send("V:lights_sw_fern=" + (_flashRestore > 0.5 ? "1" : "0"));
        }

        /// <summary>
        /// Wiper position 0 off, 1 interval, 2 slow, 3 fast. The bus has three switches (on, interval, fast) that only
        /// toggle: flip the ones that differ, check again a moment later.
        /// </summary>
        private void SetWipers(int lvl)
        {
            _wiperWant = lvl;
            _wiperTries = 0;
            WiperStep();
        }

        private void WiperStep()
        {
            bool on = V("cp_wischer_einaus_sw") > 0.5, iv = V("cp_wischer_intervall_sw") > 0.5, fast = V("cp_wischer_schnell_sw") > 0.5;
            bool wantOn = _wiperWant >= 2, wantIv = _wiperWant == 1, wantFast = _wiperWant == 3;
            if (on == wantOn && iv == wantIv && fast == wantFast) { _wiperWant = -1; return; }
            if (++_wiperTries > 4) { Log.Write($"OMSI: wipers did not reach position {_wiperWant}"); _wiperWant = -1; return; }
            if (fast != wantFast) { Send("T:cp_wischer_schnell_toggle"); Flip("cp_wischer_schnell_sw"); }
            if (on != wantOn) { Send("T:kw_wipermode_up"); Flip("cp_wischer_einaus_sw"); }
            else if (iv != wantIv) { Send("T:cp_wischer_intervall_toggle"); Flip("cp_wischer_intervall_sw"); }   // the interval switch works with the wipers off
            _wiperCheckAt = Environment.TickCount64 + 300;
        }

        public void ReleaseAll()
        {
            if (!_connected) return;
            Send("H:horn:0");
            if (_flashOn) Flash(false);
        }

        // ------------------------------------------------------------------ state
        public void Poll()
        {
            long now = Environment.TickCount64;
            if (!_cfg().OmsiEnabled) { Close(); SetConnected(false); return; }
            if (_rx == null && now >= _openRetry)
            {
                try { _rx = new UdpClient(new IPEndPoint(IPAddress.Loopback, StatePort)); }
                catch (Exception ex)
                {
                    _rx = null;
                    _openRetry = now + 10000;
                    Log.Write($"OMSI: cannot listen on UDP {StatePort}: {ex.Message}");
                }
            }
            if (_rx != null)
            {
                try
                {
                    int guard = 0;
                    while (_rx.Available > 0 && guard++ < 50)
                    {
                        var ep = new IPEndPoint(IPAddress.Any, 0);
                        Parse(Encoding.ASCII.GetString(_rx.Receive(ref ep)), now);
                    }
                }
                catch (Exception ex) { Log.Write("OMSI: receive failed: " + ex.Message); Close(); }
            }
            // driving = the plugin talks AND a bus is loaded (OMSI only calls the plugin's variables for a bus)
            bool c = now - _lastRx < 2000 && now - _lastFrameAt < 2000;
            if (!c && _connected) _tele = default;
            SetConnected(c);

            for (int i = _later.Count - 1; i >= 0; i--)
                if (now >= _later[i].At)
                {
                    string cmd = _later[i].Cmd;
                    _later.RemoveAt(i);
                    if (cmd.StartsWith("W:", StringComparison.Ordinal)) WatchKey(cmd.Substring(2));
                    else Send(cmd);
                }
            LearnDoors(now);
            if (_wiperWant >= 0 && now >= _wiperCheckAt) WiperStep();
            RetarderProbeStep(now);
            FogCheck(now);
            StopBrakeRelease(now);
            if (_blinkOffAt != 0 && now >= _blinkOffAt)
            {
                _blinkOffAt = 0;
                if ((int)Math.Round(V("lights_sw_blinker")) == _blinkOffSide) { Send("T:blinker_off"); Believe("lights_sw_blinker", 0); }
            }
            // The bus cancels the signal by itself once the steering wheel comes back (like a real bus). The stalk is
            // still latched, so put it back on - the signal goes off only with the stalk.
            if (_blinkHeld != 0 && _connected && now >= _blinkResendAt && Live("lights_sw_blinker") && V("lights_sw_warnblinker") < 0.5
                && (int)Math.Round(V("lights_sw_blinker")) != _blinkHeld)
            {
                _blinkResendAt = now + 400;
                Send(_blinkHeld == 1 ? "T:blinker_left_set" : "T:blinker_right_set");
            }
            if (_flashOffAt != 0 && now >= _flashOffAt) { _flashOffAt = 0; Flash(false); }
        }

        private void Parse(string msg, long now)
        {
            if (!msg.StartsWith("OSBO1", StringComparison.Ordinal)) return;
            for (int d = 0; d < 8; d++) _doorPrev[d] = Raw("door_" + d);
            foreach (var part in msg.Split(';'))
            {
                int i = part.IndexOf('=');
                if (i > 0 && double.TryParse(part.Substring(i + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out double x))
                {
                    string name = part.Substring(0, i);
                    _v[name] = x;
                    if (x != 0 && _live.Add(name)) Log.Write("OMSI: the bus has " + name);
                }
            }
            _lastRx = now;
            long frames = (long)Raw("frames");
            if (frames != _frames) { _frames = frames; _lastFrameAt = now; }

            int blinker = (int)Math.Round(V("lights_sw_blinker"));
            bool hz = V("lights_sw_warnblinker") > 0.5;
            double key = V("cp_schluessel_rot");
            bool wOn = V("cp_wischer_einaus_sw") > 0.5, wIv = V("cp_wischer_intervall_sw") > 0.5, wFast = V("cp_wischer_schnell_sw") > 0.5;
            // selector: the gear button lamps (0.7 = lit, 1 = being pressed), else what the app last pressed;
            // the gear number from antrieb_getr_gang (most buses, manual ones too) when the bus reports it
            bool lamps = Live("cockpit_gangR") || Live("cockpit_gang3") || Live("cockpit_gangN");
            int sel = !lamps ? _gearBelief
                    : Raw("cockpit_gangR") > 0.5 ? -1 : (Raw("cockpit_gang2") > 0.5 || Raw("cockpit_gang3") > 0.5) ? 1 : 0;
            int actual = (int)Math.Round(Raw("antrieb_getr_gang"));
            int gear = !GearKnown ? sel
                     : lamps || _gearBelief != 0 ? (sel > 0 ? Math.Max(1, actual) : sel)   // automatic: D + the gear it is in
                     : actual;                                                            // manual: the gear itself
            _tele = new TeleSnapshot
            {
                Valid = true,
                GameId = "omsi",
                Speed = Math.Abs(Raw("Velocity")) / 3.6,
                ParkingBrake = V("bremse_feststell") > 0.5,
                LBlinker = blinker == 1 && !hz,
                RBlinker = blinker == 2 && !hz,
                LBlinkerLight = Live("lights_blinker_l") ? Raw("lights_blinker_l") > 0.5 : blinker == 1 || hz,
                RBlinkerLight = Live("lights_blinker_r") ? Raw("lights_blinker_r") > 0.5 : blinker == 2 || hz,
                Hazard = hz,
                LightParking = key > 0.25,
                LightLow = key > 0.75,
                LightHigh = V("lights_sw_fern") > 0.5,
                Wipers = wOn || wIv,
                WiperLevel = wFast ? 3 : wOn ? 2 : wIv ? 1 : 0,
                Engine = true,
                Gear = gear,
                Cruise = CruiseSpeed / 3.6,   // buses with cruise control (m/s)
            };
        }

        private void SetConnected(bool c)
        {
            if (c == _connected) return;
            _connected = c;
            if (c) _connectedAt = Environment.TickCount64;
            if (!c)
            {
                _later.Clear(); _wiperWant = -1; _flashOn = false; _flashOffAt = 0; _blinkOffAt = 0; _blinkHeld = 0;
                _live.Clear(); _belief.Clear(); _gearBelief = 0; _rtLevel = 0; _kneelBelief = false; _rtKind = null; _rtProbe = -1; _rtProbeStartPending = false; _frontFog = 0; _frontFogCheckAt = 0; _stopOpen = false; _stopReleaseUntil = 0;
                _keyLeaves.Clear(); _keyWatch.Clear(); _keyExits.Clear(); _doorAftIsBrake = false; _stopKeys.Clear();   // the next bus may use other variables
            }
            Log.Write(c ? "OMSI 2: driving - the stalk now controls the bus" : "OMSI 2: not driving");
            ConnectionChanged?.Invoke(c);
        }

        private void Close()
        {
            try { _rx?.Dispose(); } catch { }
            _rx = null;
        }

        public void Dispose()
        {
            Close();
            try { _tx?.Dispose(); } catch { }
        }
    }
}
