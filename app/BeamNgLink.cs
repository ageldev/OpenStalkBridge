using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace OpenStalkBridge
{
    /// <summary>
    /// BeamNG.drive through the OpenStalk Bridge mod (lua/vehicle/extensions/auto/openstalkBridge.lua).
    /// The mod sends the car's state to UDP 127.0.0.1:4445; commands go back to the port the state came from. Turn signals,
    /// hazard, lights, high beam flash, fog, horn and the P/R/N/D selector are set directly by the mod, so no
    /// keys are pressed and the car cannot drift out of step with the stalk.
    /// The engine sees ETS2-style control names: hold-type blinkers (lblinkerh / rblinkerh), direct lights
    /// (lightoff / lightpark / lighton = off / low / high beam) and direct gears (drive / reverse / gear0 / park).
    /// </summary>
    public sealed class BeamNgLink : IGameLink, IDisposable
    {
        public const int StatePort = 4445, CommandPort = 4446;
        public const string FogInput = "beamng.fog";
        public const string ParkInput = "park";
        /// <summary>Light bar siren on / off (light bar 1 &lt;-&gt; 2).</summary>
        public const string SirenInput = "beamng.siren";

        private readonly Func<AppConfig> _cfg;
        private UdpClient? _rx;
        private UdpClient? _tx;
        // Commands go back to the socket the player's car sends its state from. A fixed command port broke when a
        // second car (e.g. the walking-mode unicycle, which BeamNG keeps hidden) still held that port: the commands
        // went to the hidden car and the stalk seemed dead while the state still came in.
        private IPEndPoint _cmdEp = new IPEndPoint(IPAddress.Loopback, CommandPort);
        private long _cmdEpLogAt;
        private long _lastRx = -100000;
        private bool _connected;
        private TeleSnapshot _tele;
        private string _car = "";
        private string _gearLetter = "N";
        private bool _manual;
        private string _gearText = "N";
        private int _lightbar;   // 0 off, 1 lights, 2 lights + siren
        private long _lastCcStep;
        private long _openRetry;

        public event Action<bool>? ConnectionChanged;

        public BeamNgLink(Func<AppConfig> cfg) { _cfg = cfg; }

        public bool Connected => _connected;
        public TeleSnapshot Telemetry => _tele;
        public string RejectedControls => "";
        /// <summary>The selector controls work like an automatic gearbox.</summary>
        public string ShifterType => "automatic";
        public string CarName => _connected ? _car : "";
        /// <summary>Gear as the car shows it: P, R, N, D (or S, 1, 2 ...).</summary>
        public string GearLetter => _gearLetter;
        /// <summary>Manual or sequential gearbox: no P / R / N / D selector.</summary>
        public bool Manual => _connected && _manual;
        /// <summary>Gear the car shows (1, 2 ... N, R) for manual cars.</summary>
        public string GearText => _gearText;
        public bool Siren => _connected && _lightbar >= 2;

        public string[] PluginInputs
        {
            get
            {
                var n = _cfg().Names;
                return new[] { n.LeftBlinkerHold, n.RightBlinkerHold, n.LightOff, n.LightPark, n.LightOn, n.HighBeam, n.Flash,
                               n.Hazard, n.Horn, n.Drive, n.Reverse, n.Neutral, n.Beacon, ParkInput, FogInput, SirenInput,
                               n.Cruise, n.CruiseResume, n.CruiseInc, n.CruiseDec };
            }
        }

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
            catch (Exception ex) { Log.Write("BeamNG: send failed: " + ex.Message); }
        }

        public void Pulse(string input, int count = 1)
        {
            var n = _cfg().Names;
            if (input == n.LightOff) Send("LS=0");
            else if (input == n.LightPark) Send("LS=1");      // BeamNG has no parking light stage: low beam
            else if (input == n.LightOn) Send("LS=2");        // ... and the third ring position is high beam
            else if (input == n.HighBeam) Send("HBT");
            else if (input == n.Hazard) Send("HZT");
            else if (input == FogInput) Send("FOGT");
            else if (input == n.Beacon) Send(_lightbar > 0 ? "LB=0" : "LB=1");     // beacon = light bar
            else if (input == SirenInput) Send(_lightbar >= 2 ? "LB=1" : "LB=2");  // siren on top of the lights
            else if (input == n.Horn) { Send("HORN=1"); Send("HORN=0"); }
            // BeamNG's own cruise control: on / off (on = hold the current speed), resume, +/- 5 km/h
            else if (input == n.Cruise) Send("CCT");
            else if (input == n.CruiseResume) Send("CCR");
            else if (input == n.CruiseInc || input == n.CruiseDec)
            {
                // 5 km/h a step: while the button is held, one step every 400 ms (the engine repeats faster)
                long now = Environment.TickCount64;
                if (now - _lastCcStep < 380) return;
                _lastCcStep = now;
                Send(input == n.CruiseInc ? "CCI" : "CCD");
            }
        }

        public void Set(string input, bool on)
        {
            var n = _cfg().Names;
            if (input == n.LeftBlinkerHold) Send(on ? "L=1" : "L=0");
            else if (input == n.RightBlinkerHold) Send(on ? "R=1" : "R=0");
            else if (input == n.Flash) Send(on ? "FL=1" : "FL=0");
            else if (input == n.Horn) Send(on ? "HORN=1" : "HORN=0");
            else if (on && input == n.Drive) Send("G=D");
            else if (on && input == n.Reverse) Send("G=R");
            else if (on && input == n.Neutral) Send("G=N");
            else if (on && input == ParkInput) Send("G=P");
        }

        public void ReleaseAll()
        {
            if (!_connected) return;
            Send("FL=0");
            Send("HORN=0");
        }

        // ------------------------------------------------------------------ state
        public void Poll()
        {
            long now = Environment.TickCount64;
            if (!_cfg().BeamNgEnabled) { Close(); SetConnected(false); return; }
            if (_rx == null && now >= _openRetry)
            {
                try { _rx = new UdpClient(new IPEndPoint(IPAddress.Loopback, StatePort)); }
                catch (Exception ex)
                {
                    _rx = null;
                    _openRetry = now + 10000;
                    Log.Write($"BeamNG: cannot listen on UDP {StatePort}: {ex.Message}");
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
                        byte[] data = _rx.Receive(ref ep);
                        string msg = Encoding.UTF8.GetString(data);
                        if (msg.StartsWith("OSB1", StringComparison.Ordinal) && !ep.Equals(_cmdEp))
                        {
                            _cmdEp = new IPEndPoint(IPAddress.Loopback, ep.Port);
                            if (now - _cmdEpLogAt > 3000) { _cmdEpLogAt = now; Log.Write($"BeamNG: commands go to the car on UDP {ep.Port}"); }
                        }
                        Parse(msg, now);
                    }
                }
                catch (Exception ex) { Log.Write("BeamNG: receive failed: " + ex.Message); Close(); }
            }
            // generous: BeamNG stops the car's Lua while loading, resetting or paused for a moment
            bool c = now - _lastRx < 4000;
            if (!c && _connected) _tele = default;
            SetConnected(c);
        }

        private void Parse(string msg, long now)
        {
            if (!msg.StartsWith("OSB1", StringComparison.Ordinal)) return;
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var part in msg.Split(';'))
            {
                int i = part.IndexOf('=');
                if (i > 0) d[part.Substring(0, i)] = part.Substring(i + 1);
            }
            bool B(string k) => d.TryGetValue(k, out var v) && v == "1";
            int I(string k) => d.TryGetValue(k, out var v) && int.TryParse(v, out int x) ? x : 0;
            double F(string k) => d.TryGetValue(k, out var v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double x) ? x : 0;

            int ls = Math.Max(0, Math.Min(2, I("ls")));
            _gearLetter = d.TryGetValue("g", out var g) && g.Length > 0 ? g : "N";
            _manual = B("man");
            _gearText = d.TryGetValue("gx", out var gx) && gx.Length > 0 ? gx : _gearLetter;
            if (d.TryGetValue("name", out var nm)) _car = Pretty(nm);
            bool hz = B("hz");
            _lightbar = Math.Max(0, Math.Min(2, I("lb")));
            _tele = new TeleSnapshot
            {
                Valid = true,
                GameId = "beamng",
                CarYear = I("yr"),
                CarSession = I("vs"),
                Speed = F("spd"),
                Cruise = F("cc"),
                ParkingBrake = B("pb"),
                // the stalk inputs (not the blinking lamps) tell which signal is on
                LBlinker = B("L") && !hz,
                RBlinker = B("R") && !hz,
                LBlinkerLight = B("Ll"),
                RBlinkerLight = B("Rl"),
                Hazard = hz,
                // engine view: 1 = "parking" = low beam, 2 = "low" = high beam (see Pulse)
                LightParking = ls >= 1,
                LightLow = ls >= 2,
                LightHigh = ls >= 2,
                LightStage = ls,
                RainLight = B("fog"),
                Beacon = _lightbar > 0,
                Engine = B("eng"),
                Gear = _gearLetter == "R" ? -1 : (_gearLetter == "N" || _gearLetter == "P") ? 0 : 1,
            };
            _lastRx = now;
        }

        private void SetConnected(bool c)
        {
            if (c == _connected) return;
            _connected = c;
            Log.Write(c ? $"BeamNG connected ({_car})" : "BeamNG disconnected");
            ConnectionChanged?.Invoke(c);
        }

        private void Close()
        {
            try { _rx?.Dispose(); } catch { }
            _rx = null;
        }

        /// <summary>"roamer" -> "Roamer", "Gavril Roamer" stays.</summary>
        public static string Pretty(string s)
        {
            s = (s ?? "").Replace('_', ' ').Trim();
            if (s.Length == 0) return s;
            return char.ToUpperInvariant(s[0]) + s.Substring(1);
        }

        public void Dispose()
        {
            Close();
            try { _tx?.Dispose(); } catch { }
        }
    }
}
