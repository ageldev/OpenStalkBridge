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
    /// Names come from the stock MAN NL202 / NG272 scripts; other buses that use the same names work too.
    /// The stalk uses the truck layout (P/R/N/D on the right stalk, wipers on the slide switch), so the engine
    /// treats OMSI like ETS2/ATS: this class turns those game inputs into bus triggers and variables.
    /// </summary>
    public sealed class OmsiLink : IGameLink, IDisposable
    {
        public const int StatePort = 4447, CommandPort = 4448;

        // bus functions without an ETS2-style game control (Fn.FogFront ... in the engine)
        public const string FogFrontInput = "omsi:fogfront", FogRearOnInput = "omsi:fogrear1", FogRearOffInput = "omsi:fogrear0",
                            Door1Input = "omsi:door1", Door2Input = "omsi:door2", Door3Input = "omsi:door3",
                            KneelingInput = "omsi:kneeling", WasherInput = "omsi:washer";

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
                case FogFrontInput:   // no standard trigger for this: the MAN switch variable
                    Send("V:cp_licht_nebelschw_sw=" + (V("cp_licht_nebelschw_sw") > 0.5 ? "0" : "1"));
                    Flip("cp_licht_nebelschw_sw");
                    return;
                case FogRearOnInput: RearFog(true); return;
                case FogRearOffInput: RearFog(false); return;
                case Door1Input: Press("bus_doorfront0"); return;
                case Door2Input: Press("bus_doorfront1"); return;
                case Door3Input: RearDoors(); return;
                case KneelingInput: Send("T:cp_kneeling_toggle"); return;
                case WasherInput: Send("H:cp_wischer_wascher_button:1"); _later.Add((Environment.TickCount64 + 600, "H:cp_wischer_wascher_button:0")); return;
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

        // ---------------------------------------------------------------- rear doors
        // Buses wire their doors differently: on a two-door bus the rear door may be bus_doorfront1 (OMSI's Num *) or
        // bus_dooraft (Num -), on a three-door bus it is both, and bus_doorfront1 can also be the second leaf of the front
        // door. So the app watches which door leaves (door_0 .. door_7) move after each key, and from then on the rear
        // door command uses only the keys that move rear leaves (door_2 and up) - and only those that are not already
        // where they should be, so all rear doors open together and close together.
        private static readonly string[] RearTriggers = { "bus_dooraft", "bus_doorfront1" };
        private readonly Dictionary<string, List<int>> _doorMap = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        private readonly List<(string Trigger, long Until, double[] Before, bool[] Busy)> _doorWatch = new List<(string, long, double[], bool[])>();
        private readonly double[] _doorPrev = new double[8];   // door leaves in the packet before the last one

        private double[] DoorSnapshot()
        {
            var d = new double[8];
            for (int i = 0; i < 8; i++) d[i] = Raw("door_" + i);
            return d;
        }

        private void PressDoor(string trigger)
        {
            if (trigger == "bus_dooraft") Send("T:bus_dooraft"); else Press(trigger);
            if (_doorMap.ContainsKey(trigger)) return;
            // leaves already moving (another key) do not count for this one
            var now = DoorSnapshot();
            var busy = new bool[8];
            for (int i = 0; i < 8; i++) busy[i] = Math.Abs(now[i] - _doorPrev[i]) > 0.001;
            _doorWatch.Add((trigger, Environment.TickCount64 + 1500, now, busy));
        }

        private void WatchDoors(long now)
        {
            for (int k = _doorWatch.Count - 1; k >= 0; k--)
            {
                var w = _doorWatch[k];
                var moved = new List<int>();
                for (int i = 0; i < 8; i++) if (!w.Busy[i] && Math.Abs(Raw("door_" + i) - w.Before[i]) > 0.05) moved.Add(i);
                if (moved.Count > 0 || now >= w.Until)
                {
                    bool doorVars = false;
                    for (int i = 0; i < 8; i++) if (Live("door_" + i)) doorVars = true;
                    // nothing moved and the bus reports no door leaves at all: cannot tell, keep trying this key
                    if (moved.Count > 0 || doorVars)
                    {
                        _doorMap[w.Trigger] = moved;
                        Log.Write($"OMSI: {w.Trigger} moves door leaves [{string.Join(",", moved)}]");
                    }
                    _doorWatch.RemoveAt(k);
                }
            }
        }

        private void RearDoors()
        {
            bool anyDoorVar = false;
            for (int i = 0; i < 8; i++) if (Live("door_" + i)) anyDoorVar = true;
            // the rear leaves known so far: open if any is open -> close them, else open them
            bool anyOpen = false;
            foreach (var kv in _doorMap) foreach (int i in kv.Value) if (i >= 2 && Raw("door_" + i) > 0.1) anyOpen = true;
            if (!anyOpen) for (int i = 2; i < 8; i++) if (Raw("door_" + i) > 0.1) anyOpen = true;
            foreach (string t in RearTriggers)
            {
                if (_doorMap.TryGetValue(t, out var leaves))
                {
                    if (leaves.Count == 0 || leaves.Exists(i => i < 2)) continue;   // does nothing here, or a front leaf
                    bool open = leaves.Exists(i => Raw("door_" + i) > 0.1);
                    if (open == anyOpen) PressDoor(t);                            // only those not yet where they should be
                }
                else if (t == "bus_dooraft" || !anyDoorVar || anyOpen == false)
                {
                    // not learnt yet: try it (bus_doorfront1 only when opening, so a front leaf would at worst open)
                    PressDoor(t);
                }
            }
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

        /// <summary>Rear fog light with the standard toggle (OMSI's Ctrl+F).</summary>
        private void RearFog(bool on)
        {
            if ((V("cp_taster_nebelschluss_target") > 0.5) != on) Press("taster_nebelschluss");
            Believe("cp_taster_nebelschluss_target", on ? 1 : 0);
        }

        public void Set(string input, bool on)
        {
            if (input == WasherInput) { Send(on ? "H:cp_wischer_wascher_button:1" : "H:cp_wischer_wascher_button:0"); return; }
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
                if (now >= _later[i].At) { Send(_later[i].Cmd); _later.RemoveAt(i); }
            if (_wiperWant >= 0 && now >= _wiperCheckAt) WiperStep();
            if (_doorWatch.Count > 0) WatchDoors(now);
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
            // gear button lamps: 0.7 = lit (selected), 1 = being pressed
            int gear = !(Live("cockpit_gangR") || Live("cockpit_gang3") || Live("cockpit_gangN")) ? _gearBelief
                     : Raw("cockpit_gangR") > 0.5 ? -1 : (Raw("cockpit_gang2") > 0.5 || Raw("cockpit_gang3") > 0.5) ? 1 : 0;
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
            };
        }

        private void SetConnected(bool c)
        {
            if (c == _connected) return;
            _connected = c;
            if (!c)
            {
                _later.Clear(); _wiperWant = -1; _flashOn = false; _flashOffAt = 0; _blinkOffAt = 0; _blinkHeld = 0;
                _live.Clear(); _belief.Clear(); _gearBelief = 0; _doorMap.Clear(); _doorWatch.Clear();   // the next bus may use other variables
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
