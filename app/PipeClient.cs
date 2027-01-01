using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;

namespace OpenStalkBridge
{
    public struct TeleSnapshot
    {
        public bool Valid;
        public string GameId;
        public string TruckId;      // ETS2 / ATS: id of the truck being driven
        public bool MotorBrake;     // ETS2 / ATS: engine brake on (its strength is not reported)
        /// <summary>Model year of the car (BeamNG only, 0 = unknown).</summary>
        public int CarYear;
        /// <summary>BeamNG: changes when a car is spawned or reset (the car then starts in N again).</summary>
        public int CarSession;
        public double Speed, Cruise, NavLimit;   // m/s
        public bool ParkingBrake, LBlinker, RBlinker, LBlinkerLight, RBlinkerLight, Hazard;
        public bool LightParking, LightLow, LightHigh, Beacon, Wipers, Engine, Paused;
        public int Gear, Retarder;
        /// <summary>ETS2 / ATS: frames the game has reported (0 = an older plugin, which does not tell) and when that last changed.</summary>
        public long Frames, FramesAt;
        public int WiperLevel;              // AC EVO: wiper stage (ETS2/ATS: 0)
        public bool RainLight, Flash;       // AC EVO only
        public int LightStage;              // AC EVO: 0 = parking light (always on), 1 = low beam, 2 = high beam

        public bool IsAts => GameId == "ats";
        public double UnitFactor => IsAts ? 2.2369363 : 3.6; // m/s -> mph / km/h
        public string Unit => IsAts ? "mph" : "km/h";
    }

    /// <summary>Named-pipe client to the game plugin. Reconnects automatically.</summary>
    public sealed class PipeClient : IDisposable, IGameLink
    {
        public const string PipeName = "OpenStalkBridge";

        private readonly object _lock = new object();
        private readonly BlockingCollection<string> _sendQueue = new BlockingCollection<string>(new ConcurrentQueue<string>(), 1000);
        private Thread? _readThread, _writeThread;
        private volatile bool _running;
        private NamedPipeClientStream? _pipe;
        private TeleSnapshot _tele;
        private long _lastRx;
        private long _aliveAt, _lastHb;

        /// <summary>
        /// Called by the app's main loop. The sign of life to the plugin is sent from here as long as that loop was seen in the last
        /// seconds, so a short hold-up of the window (a file dialog, a slow disk) does not make the plugin drop everything.
        /// </summary>
        public void Alive() => Interlocked.Exchange(ref _aliveAt, Environment.TickCount64);

        private volatile bool _connected;
        public bool Connected { get => _connected; private set => _connected = value; }
        public string GameId { get; private set; } = "";
        public string PluginVersion { get; private set; } = "";
        public string[] PluginInputs { get; private set; } = Array.Empty<string>();
        /// <summary>Control names the game refused to register (reported by the plugin), "" if none.</summary>
        private volatile string _rejected = "";
        public string RejectedControls { get => _rejected; private set => _rejected = value; }
        /// <summary>Game transmission mode: "automatic", "arcade", "manual" (sequential), "hshifter", or "" if unknown.</summary>
        private volatile string _shifter = "";
        public string ShifterType { get => _shifter; private set => _shifter = value; }
        public string VehicleId { get; private set; } = "";
        public string VehicleBrand { get; private set; } = "";
        public string VehicleName { get; private set; } = "";

        /// <summary>truck, bus, coach or car - guessed from the vehicle id / brand / model the game reports.</summary>
        public string VehicleKind
        {
            get
            {
                string s = (VehicleId + " " + VehicleBrand + " " + VehicleName).ToLowerInvariant();
                string[] coach = { "coach", "tourismo", "travego", "setra", "irizar", "neoplan", "van hool", "vanhool", "temsa", "tourliner", "intouro", "skyliner",
                                   "touring", "interlink", "9700", "9800", "9900", "higer", "marcopolo", "paradiso", "jonckheere", "plaxton", "beulas", "sunsundegui", "b11r", "b13r" };
                string[] bus = { "bus", "citaro", "urbino", "solaris", "lion's city", "lions city", "citea", "crealis", "ebusco", "intercity", "capacity" };
                // ATS cars / pickups (Ford, Dodge / Ram DLCs). The Ford F-MAX in ETS2 is a truck.
                string brand = (VehicleBrand + " " + VehicleId).ToLowerInvariant();
                string[] carBrands = { "ford", "dodge", "ram", "chevrolet", "chevy", "gmc", "jeep" };
                if (!s.Contains("max"))
                    foreach (var k in carBrands)
                        if (System.Text.RegularExpressions.Regex.IsMatch(brand, @"\b" + k + @"\b")) return "car";
                foreach (var k in coach) if (s.Contains(k)) return "coach";
                foreach (var k in bus) if (s.Contains(k)) return "bus";
                return "truck";
            }
        }

        /// <summary>Raised on the reader thread.</summary>
        public event Action<bool>? ConnectionChanged;

        public void Start()
        {
            _running = true;
            _readThread = new Thread(ReadLoop) { IsBackground = true, Name = "PipeRead" };
            _writeThread = new Thread(WriteLoop) { IsBackground = true, Name = "PipeWrite" };
            _readThread.Start();
            _writeThread.Start();
        }

        public TeleSnapshot Telemetry
        {
            get { lock (_lock) return _tele; }
        }

        public long MsSinceLastRx => Environment.TickCount64 - Interlocked.Read(ref _lastRx);

        public void Send(string line)
        {
            if (!Connected) return;
            _sendQueue.TryAdd(line);
        }

        public void Pulse(string input, int count = 1)
        {
            if (string.IsNullOrWhiteSpace(input) || count <= 0) return;
            Send("PULSE " + input.Trim() + " " + count.ToString(CultureInfo.InvariantCulture));
        }

        public void Set(string input, bool on)
        {
            if (string.IsNullOrWhiteSpace(input)) return;
            Send("SET " + input.Trim() + (on ? " 1" : " 0"));
        }

        public void ReleaseAll() => Send("RELEASEALL");

        /// <summary>Drop the connection (watchdog); the reader reconnects.</summary>
        public void Reset()
        {
            lock (_lock)
            {
                try { _pipe?.Dispose(); } catch { }
            }
        }

        private void ReadLoop()
        {
            while (_running)
            {
                NamedPipeClientStream? p = null;
                bool wasConnected = false;
                try
                {
                    p = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
                    p.Connect(1000);
                    lock (_lock) _pipe = p;
                    while (_sendQueue.TryTake(out _)) { }
                    Interlocked.Exchange(ref _lastRx, Environment.TickCount64);
                    Connected = true;
                    wasConnected = true;
                    _sendQueue.TryAdd("HELLO 1");
                    Log.Write("Plugin connected");
                    ConnectionChanged?.Invoke(true);

                    using var reader = new StreamReader(p, new UTF8Encoding(false));
                    string? line;
                    while (_running && (line = reader.ReadLine()) != null)
                    {
                        Interlocked.Exchange(ref _lastRx, Environment.TickCount64);
                        HandleLine(line);
                    }
                }
                catch (TimeoutException) { }
                catch (IOException) { }
                catch (ObjectDisposedException) { }
                catch (InvalidOperationException) { }
                catch (Exception ex) { Log.Write("Pipe error: " + ex.Message); }
                finally
                {
                    lock (_lock)
                    {
                        try { p?.Dispose(); } catch { }
                        _pipe = null;
                        _tele.Valid = false;
                        VehicleId = VehicleBrand = VehicleName = "";
                        ShifterType = "";
                    }
                    if (wasConnected)
                    {
                        Connected = false;
                        Log.Write("Plugin disconnected");
                        ConnectionChanged?.Invoke(false);
                    }
                }
                if (_running) Thread.Sleep(wasConnected ? 200 : 800);
            }
        }

        private void WriteLoop()
        {
            while (_running)
            {
                if (!_sendQueue.TryTake(out string? line, 100) || line == null)
                {
                    long now = Environment.TickCount64;
                    if (!Connected || now - _lastHb < 250 || now - Interlocked.Read(ref _aliveAt) > 5000) continue;
                    _lastHb = now;
                    line = "HB";
                }
                NamedPipeClientStream? p;
                lock (_lock) p = _pipe;
                if (p == null || !Connected) continue;
                try
                {
                    byte[] data = Encoding.UTF8.GetBytes(line + "\n");
                    p.Write(data, 0, data.Length);
                    p.Flush();
                }
                catch (Exception)
                {
                    Reset();
                }
            }
        }

        private void HandleLine(string line)
        {
            if (line.StartsWith("T ", StringComparison.Ordinal))
            {
                var t = new TeleSnapshot { Valid = true, GameId = GameId, TruckId = VehicleId };
                foreach (string part in line.Substring(2).Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    int eq = part.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = part.Substring(0, eq);
                    string v = part.Substring(eq + 1);
                    double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double d);
                    bool b = v == "1";
                    switch (k)
                    {
                        case "sp": t.Speed = d; break;
                        case "cc": t.Cruise = d; break;
                        case "lim": t.NavLimit = d; break;
                        case "pb": t.ParkingBrake = b; break;
                        case "lb": t.LBlinker = b; break;
                        case "rb": t.RBlinker = b; break;
                        case "llb": t.LBlinkerLight = b; break;
                        case "lrb": t.RBlinkerLight = b; break;
                        case "hz": t.Hazard = b; break;
                        case "lp": t.LightParking = b; break;
                        case "lo": t.LightLow = b; break;
                        case "hi": t.LightHigh = b; break;
                        case "bc": t.Beacon = b; break;
                        case "wp": t.Wipers = b; break;
                        case "en": t.Engine = b; break;
                        case "g": t.Gear = (int)d; break;
                        case "rt": t.Retarder = (int)d; break;
                        case "mb": t.MotorBrake = b; break;
                        case "pa": t.Paused = b; break;
                        case "fr": t.Frames = (long)d; break;
                    }
                }
                lock (_lock)
                {
                    t.FramesAt = _tele.Valid && t.Frames == _tele.Frames ? _tele.FramesAt : Environment.TickCount64;
                    _tele = t;
                }
            }
            else if (line.StartsWith("C shifter=", StringComparison.Ordinal))
            {
                string st = line.Substring(10).Trim();
                if (st != ShifterType) Log.Write("Game transmission: " + st);
                ShifterType = st;
            }
            else if (line.StartsWith("V ", StringComparison.Ordinal))
            {
                string[] parts = line.Substring(2).Split('\t');
                VehicleId = parts.Length > 0 ? parts[0].Trim() : "";
                VehicleBrand = parts.Length > 1 ? parts[1].Trim() : "";
                VehicleName = parts.Length > 2 ? parts[2].Trim() : "";
                Log.Write($"Vehicle: {VehicleBrand} {VehicleName} ({VehicleId}) -> {VehicleKind}");
            }
            else if (line.StartsWith("LOG ", StringComparison.Ordinal))
            {
                Log.Write("[plugin] " + line.Substring(4));
                const string tag = "Unknown game control name(s): ";
                int at = line.IndexOf(tag, StringComparison.Ordinal);
                if (at >= 0)
                {
                    string rest = line.Substring(at + tag.Length);
                    int dash = rest.IndexOf(" - ", StringComparison.Ordinal);
                    RejectedControls = (dash >= 0 ? rest.Substring(0, dash) : rest).Trim();
                }
            }
            else if (line.StartsWith("HELLO", StringComparison.Ordinal))
            {
                foreach (string part in line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (part.StartsWith("game=", StringComparison.Ordinal)) GameId = part.Substring(5);
                    else if (part.StartsWith("plugin=", StringComparison.Ordinal)) PluginVersion = part.Substring(7);
                    else if (part.StartsWith("inputs=", StringComparison.Ordinal))
                        PluginInputs = part.Substring(7).Split(',', StringSplitOptions.RemoveEmptyEntries);
                }
                Log.Write($"Plugin {PluginVersion}, game '{GameId}', {PluginInputs.Length} inputs");
            }
        }

        public void Dispose()
        {
            _running = false;
            Reset();
        }
    }
}
