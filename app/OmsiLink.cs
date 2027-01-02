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
    public sealed partial class OmsiLink : IGameLink, IDisposable
    {
        public const int StatePort = 4447, CommandPort = 4448;

        // bus functions without an ETS2-style game control (Fn.FogFront ... in the engine)
        public const string FogFrontInput = "omsi:fogfront", FogRearOnInput = "omsi:fogrear1", FogRearOffInput = "omsi:fogrear0",
                            Door1Input = "omsi:door1", Door2Input = "omsi:door2", Door3Input = "omsi:door3", Door4Input = "omsi:door4",
                            KneelingInput = "omsi:kneeling", WasherInput = "omsi:washer",
                            FogCycleInput = "omsi:fogcycle", StopDoorsInput = "omsi:stopdoors",
                            Retarder0Input = "omsi:retarder0", Retarder1Input = "omsi:retarder1", Retarder2Input = "omsi:retarder2",
                            RetarderLevelPrefix = "omsi:retlevel:";

        private readonly Func<AppConfig> _cfg;
        private UdpClient? _rx;
        private UdpClient? _tx;
        private readonly IPEndPoint _cmdEp = new IPEndPoint(IPAddress.Loopback, CommandPort);
        private long _openRetry, _listenAt;
        private long _lastRx = -100000, _lastFrameAt = -100000;
        private long _frames = -1;
        /// <summary>The game started anew, with whatever list the plugin has now.</summary>
        public event Action? PluginStarted;
        private bool _connected;
        private TeleSnapshot _tele;
        private readonly Dictionary<string, double> _v = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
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
        private readonly HashSet<string> _live = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, double> _belief = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        private int _gearBelief;

        private double Raw(string name) => _v.TryGetValue(name, out double x) ? x
                                          : name == Lamps ? (Raw("lights_abbl") > 0.5 ? 2 : Raw("lights_stand") > 0.5 ? 1 : 0) : 0;
        private double V(string name) => _live.Contains(name) ? Raw(name) : _belief.TryGetValue(name, out double b) ? b : 0;
        private bool Live(string name) => _live.Contains(name);
        /// <summary>The bus has this variable (the plugin sends only the ones OMSI asks it for, i.e. the bus's own).</summary>
        private bool Has(string name) => _has.Contains(name) || (name == Lamps && _has.Contains("lights_abbl") && _has.Contains("lights_stand"));
        private readonly HashSet<string> _has = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private void Believe(string name, double value) => _belief[name] = value;
        private void Flip(string name) => _belief[name] = V(name) > 0.5 ? 0 : 1;

        // ------------------------------------------------------------------ commands
        private void Send(string cmd) { if (_connected) SendNow(cmd); }
        private void SendNow(string cmd)
        {
            _twin?.Heard(cmd);
            try
            {
                _tx ??= new UdpClient();
                byte[] b = Encoding.ASCII.GetBytes(cmd);
                _tx.Send(b, b.Length, _cmdEp);
            }
            catch (Exception ex) { Log.Write("OMSI: send failed: " + ex.Message); }
        }

        /// <summary>
        /// A bus button, pressed for a moment. The game runs the trigger's *_off itself when the plugin lets it go; a second
        /// *_off from here made some buses drop the gear just selected (London buses).
        /// </summary>
        private void Press(string trigger) => Send("T:" + trigger);

        /// <summary>A button held for a while.</summary>
        private void Hold(string trigger, long at, int ms)
        {
            _later.Add((at, "H:" + trigger + ":1"));
            _later.Add((at + ms, "H:" + trigger + ":0"));
        }

        // the bus's own power: with it off no door, lamp or kneeling answers, whatever the stalk sends
        private int _powerSeen = -1;     // -1 not known, 0 off, 1 on
        private bool _powerWas, _powerTold;
        private long _powerOffAt;
        /// <summary>A door or kneeling was asked for while the bus's electrics are off (they were on before).</summary>
        public volatile bool NoPower;
        private void PowerPoll(long now)
        {
            if (!Has("elec_busbar_main")) return;
            int on = Raw("elec_busbar_main") > 0.3 ? 1 : 0;
            if (on == _powerSeen) return;
            if (on == 0 && _powerWas && _powerOffAt == 0) { _powerOffAt = now; return; }
            if (on == 0 && _powerWas && now - _powerOffAt < 1000) return;
            _powerSeen = on; _powerOffAt = 0; _powerTold = false;
            if (on == 1) _powerWas = true;
            Log.Write(on == 1 ? "OMSI: the bus's electrics are on" : "OMSI: the bus's electrics are off (doors, lights and kneeling do not answer)");
        }

        public void Pulse(string input, int count = 1)
        {
            if (_connected && _powerSeen == 0 && _powerWas && !_powerTold && (input == StopDoorsInput || input == Door1Input || input == KneelingInput)) { _powerTold = true; NoPower = true; }
            switch (input)
            {
                case FogFrontInput: if (Held(() => Pulse(FogFrontInput))) return; _fogCycle = false; FrontFog(!FrontFogOn); return;
                case FogCycleInput: FogCycle(); return;
                case StopDoorsInput: if (!Held(StopDoors)) StopDoors(); return;
                // retarder: 0 off, 1 with the brake pedal (cp_retarder_sw), 2 on its own (cp_retarder_sw_direkt)
                case Retarder0Input: Retarder(false, false); return;
                case Retarder1Input: Retarder(true, false); return;
                case Retarder2Input: Retarder(true, true); return;
                case FogRearOnInput: RearFog(true); return;
                case FogRearOffInput: RearFog(false); return;
                // the door keys as in OMSI's keyboard settings; what each one does depends on the bus
                case Door1Input: if (!Held(() => FrontDoor(Environment.TickCount64))) FrontDoor(Environment.TickCount64); return;   // Num /  front door
                case Door2Input: DoorKey(RearKey(1), Environment.TickCount64); return;   // Num *  rear door(s)
                case Door3Input: if (Conecto) ConectoBrake(); else DoorKey("bus_dooraft", Environment.TickCount64); return;      // Num -  stop brake, or door 3
                case Door4Input: DoorKey("bus_doorfront5", Environment.TickCount64); return;   // Num +
                case KneelingInput: if (!Held(Kneel)) Kneel(); return;
                case WasherInput: Send("H:cp_wischer_wascher_button:1"); _later.Add((Environment.TickCount64 + 600, "H:cp_wischer_wascher_button:0")); return;
            }
            if (input.StartsWith(CockpitPrefix, StringComparison.Ordinal))
            {
                // a press without a "let go" of its own: held for a moment
                string f = input.Substring(CockpitPrefix.Length);
                Cockpit(f, true);
                if (_cpDown.Remove(f, out var key)) _later.Add((Environment.TickCount64 + 700, "H:" + key + ":0"));
                return;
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
            else if (input == n.HighBeam) HighBeam();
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

        // ---------------------------------------------------------------- light switch
        // OMSI's light keys (L and Shift+L) have the same names on every bus, but each family of scripts keeps the switch
        // position in its own variable, counts it differently and lets the keys do different things. The app reads the
        // position, presses, and reads again until the switch is where the stalk is.
        private sealed class Sw
        {
            public string Var = "";
            public double[] Pos = Array.Empty<double>();   // the variable's value for each stalk position
            public bool UpDown;                            // the two keys step up / down (else: low beam on / off, parking on / off)
            public bool Fixed;                             // known for certain to step up / down: never to be learnt otherwise
            public string Up = "", Down = "";
            public int Level(double x)
            {
                int best = 0;
                for (int i = 1; i < Pos.Length; i++) if (Math.Abs(x - Pos[i]) < Math.Abs(x - Pos[best])) best = i;
                return best;
            }
        }
        // the MAN variable last: many add-ons still list it but use their own (on Irisbus it is the ignition key)
        private const string Lamps = "#lamps";   // not a variable of the bus: 0 dark, 1 parking lamps, 2 low beam
        private static readonly Sw[] LightSwitches =
        {
            new Sw { Var = "cp_drehschalter_mode", Pos = new[] { 0.0, 2, 3 }, UpDown = true, Fixed = true },   // Lion's City (1 = automatic, 4 and 5 = pulled for the fog lights)
            new Sw { Var = "C2_CP_Lichtdrehschalter_pos", Pos = new[] { 0.0, 1, 2 }, UpDown = true },     // C2 Family
            new Sw { Var = "MMC_DashLightSwitch_rot_mode", Pos = new[] { 0.0, 1, 2 }, UpDown = true },    // Scania / Enviro 400 MMC
            new Sw { Var = "exteriorLightSwitchState", Pos = new[] { -1.0, 0, 1 }, UpDown = true },       // Enviro hybrids
            new Sw { Var = "vdv_lichtschalter_rot_mode", Pos = new[] { 0.0, 0.5, 1 } },                   // buses with the VDV dashboard
            new Sw { Var = "swiatla_sw", Pos = new[] { 0.0, 0.5, 1 } },                                   // Urbino IV
            new Sw { Var = "lightswitch_mode", Pos = new[] { 0.0, 1, 2 } },                               // Urbino
            new Sw { Var = "light_mode", Pos = new[] { 0.0, 1, 2 } },                                     // Citaro C2 (free add-on)
            new Sw { Var = "cp_lightswitch_rot", Pos = new[] { 0.0, 0.5, 1 } },                           // Irisbus / Iveco, London buses
            new Sw { Var = "cp_schluessel_rot", Pos = new[] { 0.0, 0.5, 1 } },                            // MAN and most others
            new Sw { Var = Lamps, Pos = new[] { 0.0, 1, 2 } },                                            // any other bus: the lamps that are really lit
        };
        private readonly HashSet<string> _lightDead = new HashSet<string>(StringComparer.Ordinal);   // listed by the bus, but its keys do not move it
        private Sw? _light;                  // the switch this bus answered with
        private bool _lightUpDown;           // how its keys work: some buses step up / down with the same variable name
        private bool _lightLowKey;           // the key last pressed was the low beam key
        private bool _lightFromLow, _lightLampWait;
        private bool _lightBlind;            // none of the variables answers: go by the keys pressed
        private int _lightWant = -1, _lightTries, _lightSilent, _lightBelief;
        private long _lightCheckAt;
        private Dictionary<string, double>? _lightBefore;

        private List<Sw> LightCandidates()
        {
            var l = new List<Sw>();
            foreach (var x in LightSwitches) if (Has(x.Var) && !_lightDead.Contains(x.Var)) l.Add(x);
            return l;
        }
        /// <summary>0 off, 1 parking light, 2 low beam.</summary>
        private int LightLevel
        {
            get
            {
                if (_plan != null && _plan.Levels && _planAt >= 0) return Now.Level;
                if (_lightBlind) return _lightBelief;
                if (_knobAuto && Raw("vdv_lichtschalter_rot_mode") < -0.25) return Has(Lamps) ? (int)Raw(Lamps) : 0;   // automatic: whatever is lit
                if (_light != null && Has(_light.Var)) return _light.Level(Raw(_light.Var));
                var c = LightCandidates();
                return c.Count > 0 ? c[0].Level(Raw(c[0].Var)) : _lightBelief;
            }
        }

        private void LightKey(int want)
        {
            if (Held(() => LightKey(want)) || PlanLevel(want)) return;
            _lightWant = want;
            _lightTries = _lightSilent = 0;
            _lightFromLow = _lightLampWait = false;
            if (_lightBefore == null) LightStep();   // else a press is still being answered: LightStep follows in Poll
        }

        private const int AnswerMs = 700;       // how long a slow PC (10 fps) may take to answer a press
        private const int SettleMs = 150;       // after the answer: let the switch reach its place
        private long _lightAnswerAt;
        private double _lightBatchTo = -100;   // several steps were pressed at once: the value they should lead to
        private bool _lightSawLow;             // (unknown switch) the low beam lamps were seen lit
        private int _lightNoMove;               // presses in a row that did not move it
        private bool _lightStepsSure;          // this bus was seen to step up / down
        private bool _lightLampStuck;          // low beam lamps stay on when this bus goes from low beam straight to parking
        /// <summary>Has the bus answered the last press of a light key (or had its time)?</summary>
        private bool LightAnswered(long now)
        {
            if (_lightBefore == null) return now >= _lightCheckAt;
            if (_lightBatchTo > -99) return now >= _lightCheckAt || (_light != null && Math.Abs(Raw(_light.Var) - _lightBatchTo) < 0.01);
            if (_lightAnswerAt == 0)
                foreach (var kv in _lightBefore) if (Math.Abs(Raw(kv.Key) - kv.Value) > 0.01) { _lightAnswerAt = now; break; }
            // a switch that stands exactly on one of its positions has arrived; one that is still turning gets a moment
            bool there = _light != null && Array.Exists(_light.Pos, x => Math.Abs(Raw(_light.Var) - x) < 0.001);
            return now >= _lightCheckAt || (_lightAnswerAt != 0 && now - _lightAnswerAt >= (there ? 30 : SettleMs));
        }

        private long _blindCheckAt;
        /// <summary>Going by belief: at least dark / lit has to agree with the lamps. If not, one more press.</summary>
        private void BlindCheck(long now)
        {
            if (_blindCheckAt == 0 || now < _blindCheckAt) return;
            _blindCheckAt = 0;
            bool power = !Has("elec_busbar_main") || Raw("elec_busbar_main") > 0.3;
            if (_lightBlind && _lightWant < 0 && power && (_lightBelief > 0) != (Raw(Lamps) > 0.5)) Send(LightTrigger(_lightBelief == 2));
        }

        private bool _knobAuto;          // the VDV knob was seen below 0: it has a fourth position "automatic" (its lamps follow seconds later)
        private bool _knobDead;          // setting the knob had no effect: use the keys
        /// <summary>Knobs that can simply be put where they belong: the bus works out its lamps from the position in every frame.</summary>
        private Sw? DirectKnob
        {
            get
            {
                if (_knobDead) return null;
                foreach (var x in LightSwitches)
                    if (Has(x.Var) && (x.Var == "C2_CP_Lichtdrehschalter_pos" || (x.Var == "vdv_lichtschalter_rot_mode" && _knobAuto))) return x;
                return null;
            }
        }

        private void LightStep()
        {
            var knob = DirectKnob;
            if (knob != null)
            {
                double to = knob.Pos[_lightWant];
                _light = knob; _lightBefore = null; _lightBatchTo = -100; _lightFromLow = _lightLampWait = false;
                if (Math.Abs(Raw(knob.Var) - to) < 0.01) { _lightWant = -1; return; }
                if (++_lightTries <= 3)
                {
                    _lightBefore = new Dictionary<string, double>(StringComparer.Ordinal) { [knob.Var] = Raw(knob.Var) };
                    _lightBatchTo = to;
                    Send("V:" + knob.Var + "=" + to.ToString(CultureInfo.InvariantCulture));
                    if (_lightWant == 0 && Raw("lights_sw_fern") > 0.5) Send("V:lights_sw_fern=0");   // as the bus's own key does
                    _lightCheckAt = Environment.TickCount64 + AnswerMs; _lightAnswerAt = 0;
                    return;
                }
                _knobDead = true; _lightTries = 0;
                Log.Write("OMSI: the light knob cannot be set, using the keys");
            }
            var c = LightCandidates();
            if (c.Count == 0 || _lightBlind)
            {
                // a bus that keeps the switch somewhere else: go by what was last sent
                if (_lightBelief != _lightWant) Send(LightTrigger(LightLowKey(false, _lightBelief, _lightWant)));
                for (int i = _lightBelief; i < _lightWant; i++) Send("T:kw_scheinwerfer_up");      // buses with step keys only (Procity)
                for (int i = _lightBelief; i > _lightWant; i--) Send("T:kw_scheinwerfer_down");
                _lightBelief = _lightWant;
                _lightWant = -1;
                _blindCheckAt = Has(Lamps) && Live("lights_stand") ? Environment.TickCount64 + 600 : 0;
                return;
            }
            if (_light != null && !Has(_light.Var)) _light = null;   // another bus
            if (_light == null && c[0].Fixed) { _light = c[0]; _lightUpDown = _lightStepsSure = true; Log.Write("OMSI: the light switch of this bus is " + c[0].Var); }
            if (_lightBatchTo > -99)
            {
                if (_light != null && Math.Abs(Raw(_light.Var) - _lightBatchTo) > 0.01)
                {
                    bool moved = _lightBefore == null || !_lightBefore.TryGetValue(_light.Var, out double b0) || Math.Abs(Raw(_light.Var) - b0) > 0.01;
                    _lightNoMove = moved ? 0 : _lightNoMove + 1;
                    if (_light.Fixed && _lightNoMove >= 2)
                    {
                        Log.Write("OMSI: " + _light.Var + " does nothing on this bus");
                        _lightDead.Add(_light.Var);
                        _light = null; _lightTries = 0; _lightUpDown = _lightStepsSure = false;
                        c = LightCandidates();
                        if (c.Count == 0) { _lightBlind = true; _lightBatchTo = -100; _lightBefore = null; LightStep(); return; }
                    }
                    else _lightStepsSure = _light.Fixed && _lightTries < 4;
                }
                else _lightNoMove = 0;
                _lightBatchTo = -100; _lightBefore = null; _lightSilent = 0;
            }
            if (_lightBefore != null)
            {
                Sw used = _light ?? c[0];
                int was = _lightBefore.TryGetValue(used.Var, out double wb) ? used.Level(wb) : 0;
                bool answered = false;
                foreach (var x in c)
                    if (_lightBefore.TryGetValue(x.Var, out double b) && Math.Abs(Raw(x.Var) - b) > 0.01)
                    {
                        answered = true;
                        if (_light != x) { _light = x; _lightUpDown = x.UpDown; was = x.Level(b); Log.Write("OMSI: the light switch of this bus is " + x.Var); }
                        break;
                    }
                _lightBefore = null;
                _lightSilent = answered ? 0 : _lightSilent + 1;
                Sw now = _light ?? c[0];
                if (now.Var == Lamps)
                {
                    int lit = now.Level(Raw(now.Var));
                    if (lit == 2) _lightSawLow = true;
                    if (!_lightSawLow && _lightWant == 2 && _lightLowKey && was == 1 && lit == 0)
                    {
                        // the low beam key went parking lamps - dark: this bus does not report its low beam lamps, so they cannot be followed
                        _lightBlind = true; _lightBelief = 0;
                        Log.Write("OMSI: this bus reports neither its light switch nor its low beam lamps");
                        LightStep();
                        return;
                    }
                }
                int got = now.Level(Raw(now.Var)), toggles = LightResult(false, _lightLowKey, was), steps = LightResult(true, _lightLowKey, was);
                if (toggles != steps && got == steps) _lightStepsSure = true;
                if (toggles != steps && (got == toggles || got == steps) && _lightUpDown != (got == steps))
                {
                    if (got != steps) _lightStepsSure = false;
                    _lightUpDown = got == steps;
                    Log.Write("OMSI: the light keys of this bus " + (_lightUpDown ? "step up / down" : "switch on / off"));
                }
            }
            else if (_light == null) _lightUpDown = c[0].UpDown;
            Sw sw = _light ?? c[0];
            int cur = sw.Level(Raw(sw.Var));
            if (_light != null && _lightUpDown && _lightStepsSure && ++_lightTries <= 7)
            {
                // steps: press as often as needed at once instead of waiting for every single step
                double x = Raw(sw.Var), to = sw.Pos[_lightWant];
                int n = sw.Fixed ? (int)Math.Round(to - x) : _lightWant - cur;
                if (n == 0 || (_lightWant == 2 && x > to)) { _lightWant = -1; _lightFromLow = _lightLampWait = false; return; }
                _lightBefore = new Dictionary<string, double>(StringComparer.Ordinal) { [sw.Var] = x };
                for (int i = 0; i < Math.Abs(n); i++) Send(LightTrigger(n > 0));
                _lightBelief = _lightWant;
                _lightBatchTo = to;
                _lightCheckAt = Environment.TickCount64 + AnswerMs + 100 * Math.Abs(n); _lightAnswerAt = 0;
                return;
            }
            // a bus that lists several of the variables: press once in any case, to see which one is in use
            if (_light == null && _lightSilent >= 2)
            {
                _lightBlind = true;
                Log.Write("OMSI: this bus does not report its light switch");
                LightStep();
                return;
            }
            bool sure = _light != null || c.FindAll(x => x.Var != Lamps).Count <= 1;
            if (cur == _lightWant && sure)
            {
                // some buses leave the low beam lamps on when the switch goes from low beam straight to parking: once through off
                if (_lightWant == 1 && _lightFromLow && Raw("lights_abbl") > 0.5 && Raw("lights_sw_fern") < 0.5)
                {
                    if (!_lightLampWait) { _lightLampWait = true; _lightCheckAt = Environment.TickCount64 + 200; return; }
                    _lightFromLow = _lightLampWait = false;
                    _lightLampStuck = true;   // from now on through off at once
                    _lightBefore = new Dictionary<string, double>(StringComparer.Ordinal);
                    foreach (var x in c) _lightBefore[x.Var] = Raw(x.Var);
                    _lightLowKey = false;
                    Send(LightTrigger(false));
                    _lightCheckAt = Environment.TickCount64 + AnswerMs; _lightAnswerAt = 0;
                    return;
                }
                _lightWant = -1; _lightFromLow = _lightLampWait = false;
                return;
            }
            if (cur == 2) _lightFromLow = true;
            if (_lightSilent >= 3 || ++_lightTries > (sw.Var == Lamps ? 5 : 7))
            {
                Log.Write($"OMSI: the light switch did not reach position {_lightWant} ({sw.Var} = {Raw(sw.Var)})");
                _lightWant = -1;
                return;
            }
            _lightBefore = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var x in c) _lightBefore[x.Var] = Raw(x.Var);
            bool lowKey = LightLowKey(_lightUpDown, cur, _lightWant);
            if (_lightLampStuck && !_lightUpDown && cur == 2 && _lightWant == 1) { lowKey = true; _lightFromLow = false; }   // off first, then parking
            if (_lightSilent > 0 && lowKey == _lightLowKey && _light != null) lowKey = !lowKey;   // that key did nothing: try the other one
            _lightLowKey = lowKey;
            _lightBelief = LightResult(false, lowKey, _lightBelief);
            Send(LightTrigger(_lightLowKey));
            _lightCheckAt = Environment.TickCount64 + AnswerMs; _lightAnswerAt = 0;
        }

        private static string LightTrigger(bool lowKey) => lowKey ? "T:kw_scheinwerfer_toggle" : "T:kw_standlicht_toggle";
        /// <summary>Which key brings the switch from cur nearer to want: true = low beam key, false = parking light key.</summary>
        private static bool LightLowKey(bool upDown, int cur, int want)
            => upDown ? want > cur || (want == cur && cur == 0) : want == 2 || (want == 0 && cur == 2);
        /// <summary>Where a key should take the switch. On / off: the key's own light, or off if it is on. Steps: one up / one down.</summary>
        private static int LightResult(bool upDown, bool lowKey, int cur)
            => upDown ? (lowKey ? Math.Min(cur + 1, 2) : Math.Max(cur - 1, 0))
                      : lowKey ? (cur == 2 ? 0 : 2) : (cur == 1 ? 0 : 1);

        // ---------------------------------------------------------------- fog lights
        // Every family has its own switches (found in the scripts). The first one that answers is used: some buses still list
        // a switch they do not have, which is noticed when it does not move (_fogDead).
        private static readonly (string Var, string On, string Off)[] FrontFogs =
        {
            ("przeciwmglowe_przod", "T:cp_przeciwprzod", "T:cp_przeciwprzod"),                               // Urbino IV
            ("Nebelscheinwerfer_req", "V:cp_drehschalter_Nebelschein=1", "V:cp_drehschalter_Nebelschein=0"),  // Lion's City (only if it has the lamps)
            ("cp_licht_front_fogs_active", "T:cp_licht_front_fogs_toggle", "T:cp_licht_front_fogs_toggle"),   // Irisbus / Iveco
            ("cp_nebel_targeton", "T:cp_nebel_toggleon", "T:cp_nebel_toggleoff"),                             // VDV dashboard
            ("C2_CP_Lichtdrehschalter_y_pos", "V:C2_CP_Lichtdrehschalter_y_pos=1", "V:C2_CP_Lichtdrehschalter_y_pos=0"),   // C2 Family (no key, only the knob)
            ("lightswitch_pull_mode", "V:lightswitch_pull_mode=1", "V:lightswitch_pull_mode=0"),              // Urbino II (2 = with the rear one)
            ("cp_frontfogs_switch", "T:frontfogs_pressed", "T:frontfogs_pressed"),
            ("FrontFogLight", "T:taster_frontfoglight", "T:taster_frontfoglight"),
            ("cp_licht_nebelschw_sw", "T:cp_licht_nebelschw_sw", "T:cp_licht_nebelschw_sw"),                  // MAN and many others
        };
        private static readonly (string Var, string On, string Off)[] RearFogs =
        {
            ("lights_nebelschluss", "T:cp_przeciwtyl", "T:cp_przeciwtyl"),                                   // Urbino IV (elsewhere this is only the lamp)
            ("cp_drehschalter_Nebelschl", "V:cp_drehschalter_Nebelschl=1", "V:cp_drehschalter_Nebelschl=0"),  // Lion's City
            ("cp_licht_rear_fogs_active", "T:cp_licht_rear_fogs_toggle", "T:cp_licht_rear_fogs_toggle"),
            ("lightswitch_pull_mode", "V:lightswitch_pull_mode=2", "V:lightswitch_pull_mode=0"),
            ("lights_sw_nebel", "T:taster_nebelschluss", "T:taster_nebelschluss"),
            ("cp_licht_nebelschluss_sw", "T:cp_licht_nebelschluss_toggle", "T:cp_licht_nebelschluss_toggle"), // Ikarus
            ("cp_taster_nebelschluss_target", "T:taster_nebelschluss", "T:taster_nebelschluss"),              // OMSI's standard key
            ("cp_taster_nebelschluss_target", "V:cp_taster_nebelschluss_target=1", "V:cp_taster_nebelschluss_target=0"),   // VDV dashboard: no key, only the knob
        };
        private (string Var, string On, string Off)? Pick((string Var, string On, string Off)[] list)
        {
            bool front = ReferenceEquals(list, FrontFogs);
            var lamp = _file == null ? null : front ? _file.FrontFog : _file.RearFog;
            // its files know its other fog lamp but not this one: the bus does not have it (some list a switch without a lamp)
            if (lamp != null && front && !lamp.Seen && _file!.RearFog.Steps.Count > 0) return null;
            // best first: a well-known switch that this bus's own lamp hangs on, then whatever else the lamp hangs on, then the rest
            bool solved = lamp != null && lamp.Steps.Count > 0;
            for (int pass = solved ? 0 : 1; pass < 2; pass++)
            {
                foreach (var x in list)
                {
                    if (x.Var == "lights_nebelschluss" && !Has("przeciwmglowe_przod")) continue;
                    if (x.On.StartsWith("T:", StringComparison.Ordinal) && !HasKey(x.On.Substring(2))) continue;
                    if (pass == 0 && !lamp!.Steps.Exists(st => st.Var.Equals(x.Var, StringComparison.OrdinalIgnoreCase))) continue;
                    if (Has(x.Var) && !_fogDead.Contains(x.On)) return x;
                }
                if (pass == 0)
                    foreach (var st in lamp!.Steps)
                    {
                        if (!Has(st.Var)) continue;
                        var x = st.Trigger != null ? (st.Var, "T:" + st.Trigger, "T:" + st.Trigger)
                                                   : (st.Var, "V:" + st.Var + "=" + st.On.ToString(CultureInfo.InvariantCulture), "V:" + st.Var + "=" + st.Off.ToString(CultureInfo.InvariantCulture));
                        if (!_fogDead.Contains(x.Item2)) return x;
                    }
            }
            return null;
        }
        /// <summary>
        /// Does the lamp really burn? Checked a moment after its switch went on (with the low beam on, many fog lights need it):
        /// if not, that was not the right switch, and the next one the bus knows is tried. Each switch is checked once.
        /// </summary>
        private void FogLampCheck(long now)
        {
            if (_fogRetryAt != 0 && now > _fogRetryAt && _frontWant < 0 && _rearWant < 0) { _fogRetryAt = 0; _fogChecked.Clear(); _fogDark.Clear(); _fogDead.Clear(); }   // (perhaps the engine was off)
            if (_fogLampAt == 0 || now < _fogLampAt) return;
            _fogLampAt = 0;
            var lamp = _file == null ? null : _fogLampFront ? _file.FrontFog : _file.RearFog;
            string? v = lamp?.Vars.Find(Has);
            var f = Pick(_fogLampFront ? FrontFogs : RearFogs);
            if (v == null || f == null || !FogOn(f.Value) || LightLevel != 2 || Raw("elec_busbar_main") < 0.3 && Has("elec_busbar_main")) return;
            if (!_fogChecked.Add(f.Value.On)) return;
            if (lamp!.Vars.Exists(x => Math.Abs(Raw(x)) > 0.02)) return;   // it burns
            _fogDead.Add(f.Value.On); _fogDark.Add(f.Value.On);
            foreach (var st in lamp.Steps)      // the same switch in the same position by another way: no need to try that
                if (st.Var.Equals(f.Value.Var, StringComparison.OrdinalIgnoreCase) && Math.Abs(st.On - Raw(st.Var)) < 0.5)
                {
                    string same = st.Trigger != null ? "T:" + st.Trigger : "V:" + st.Var + "=" + st.On.ToString(CultureInfo.InvariantCulture);
                    _fogDead.Add(same); _fogDark.Add(same);
                }
            _fogRetryAt = now + 60000;
            if (Pick(_fogLampFront ? FrontFogs : RearFogs) == null)
            {
                if (!_fogLampFront || !_fogCycle || Pick(RearFogs) == null) 
                {
                    // none of them: back to the first one, the lamp may just not tell (an engine that is off, a missing bulb)
                    foreach (string d in _fogDark) _fogDead.Remove(d);
                    _fogDark.Clear();
                    var first = Pick(_fogLampFront ? FrontFogs : RearFogs);
                    if (first != null && first.Value.On != f.Value.On)
                    {
                        Send(f.Value.Off);
                        if (_fogLampFront) { _frontWant = 1; _frontSent = ""; } else { _rearWant = 1; _rearSent = ""; }
                        _fogCheckAt = now + 150;
                    }
                    return;
                }
                // a switch without a lamp: this bus has only the rear fog light
                Log.Write("OMSI: " + f.Value.Var + " lights nothing on this bus, taking the rear fog light");
                Send(f.Value.Off);
                _rearWant = 1; _rearSent = ""; _fogCheckAt = now + 150;
                return;
            }
            Log.Write("OMSI: " + f.Value.Var + " did not light " + v + ", trying the next switch");
            Send(f.Value.Off);
            if (_fogLampFront) { _frontWant = 1; _frontSent = ""; } else { _rearWant = 1; _rearSent = ""; }
            _fogCheckAt = now + 150;
        }
        private long _fogLampAt, _fogRetryAt;
        private bool _fogLampFront;
        private readonly HashSet<string> _fogDark = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _fogChecked = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _fogDead = new HashSet<string>(StringComparer.Ordinal);
        private bool _rearFogBelief;
        private int _frontWant = -1, _rearWant = -1;     // 0 / 1 = still being switched
        private string _frontSent = "", _rearSent = "";
        private long _fogCheckAt;
        private bool _fogCycle;
        // Citaro C2 (free add-on and its relatives): no fog switch, the light knob is pulled out: 3 = low beam + front fog,
        // 4 = low beam + front + rear fog. (Another bus with a light_mode has the usual fog switches.)
        private bool PullKnob => Has("light_mode") && !Has("cp_licht_nebelschw_sw");
        private void Pull(bool front, bool rear)
        {
            if (Raw("light_mode") < 1.5) { Log.Write("OMSI: the fog lights of this bus need the low beam"); return; }   // as on the real knob
            Send("V:light_mode=" + (rear ? "4" : front ? "3" : "2"));
        }
        private bool FrontFogOn { get { if (_plan != null && _plan.Fronts) { Follow(); return _wantFront; } if (PlanKnowsFog) return false; if (PullKnob) return Raw("light_mode") > 2.5; var f = Pick(FrontFogs); return f != null && FogOn(f.Value); } }
        private bool RearFogOn { get { if (_plan != null && _plan.Rears) { Follow(); return _wantRear; } if (PullKnob) return Raw("light_mode") > 3.5; var f = Pick(RearFogs); return f != null ? FogOn(f.Value) : _rearFogBelief; } }
        private bool FogOn((string Var, string On, string Off) f)
        {
            int e = f.On[0] == 'V' ? f.On.IndexOf('=') : -1;
            double on = e > 0 && double.TryParse(f.On.Substring(e + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out double x) ? x : 1;
            return Raw(f.Var) > on - 0.5;
        }
        public bool HasFrontFog => PlanKnowsFog ? _plan!.Fronts : PullKnob || Pick(FrontFogs) != null;
        /// <summary>The bus's script was worked out and has fog lights: it also tells which of them are fitted.</summary>
        private bool PlanKnowsFog => _plan != null && (_plan.Fronts || _plan.Rears);

        private void FrontFog(bool on) { if (PlanFog(on, null)) return; if (PullKnob) { Pull(on, false); return; } _frontWant = on ? 1 : 0; _frontSent = ""; FogStep(); }
        /// <summary>Rear fog light: OMSI's standard key (Ctrl+F) or the bus's own.</summary>
        private void RearFog(bool on) { if (Held(() => RearFog(on)) || PlanFog(null, on)) return; if (PullKnob) { Pull(FrontFogOn, on); return; } _rearWant = on ? 1 : 0; _rearSent = ""; FogStep(); }

        private void FogStep()
        {
            bool power = !Has("elec_busbar_main") || Raw("elec_busbar_main") > 0.3;   // without power no switch may answer
            if (_frontWant >= 0)
            {
                var f = Pick(FrontFogs);
                if (f != null && FogOn(f.Value) != (_frontWant == 1) && _frontSent == f.Value.On)
                {
                    if (power) { _fogDead.Add(f.Value.On); Log.Write("OMSI: " + f.Value.Var + " does nothing on this bus"); f = Pick(FrontFogs); }
                    else f = null;
                }
                if (f == null)
                {
                    // no front fog lights after all: the fog switch means the rear one
                    if (_fogCycle && _frontWant == 1 && power) _rearWant = RearFogOn ? 0 : 1;
                    _frontWant = -1;
                }
                else if (FogOn(f.Value) == (_frontWant == 1)) { if (_frontWant == 1) { _fogLampFront = true; _fogLampAt = Environment.TickCount64 + 700; } _frontWant = -1; }
                else { Send(_frontWant == 1 ? f.Value.On : f.Value.Off); _frontSent = f.Value.On; }
            }
            if (_rearWant >= 0)
            {
                var f = Pick(RearFogs);
                if (f != null && FogOn(f.Value) != (_rearWant == 1) && _rearSent == f.Value.On)
                {
                    if (power) { _fogDead.Add(f.Value.On); f = Pick(RearFogs); }
                    else { _rearWant = -1; return; }
                }
                bool on = _rearWant == 1;
                if (f == null)
                {
                    if (_rearFogBelief != on && _rearSent == "") Press("taster_nebelschluss");
                    _rearFogBelief = on;
                    _rearWant = -1;
                }
                else if (FogOn(f.Value) == on) { if (on) { _fogLampFront = false; _fogLampAt = Environment.TickCount64 + 700; } _rearWant = -1; }
                else
                {
                    string cmd = on ? f.Value.On : f.Value.Off;
                    if (cmd == "T:taster_nebelschluss") Press("taster_nebelschluss"); else Send(cmd);
                    _rearSent = f.Value.On;
                }
            }
            _fogCheckAt = Environment.TickCount64 + AnswerMs;
        }
        private bool FogAnswered(long now)
        {
            if (now >= _fogCheckAt) return true;
            var f = Pick(FrontFogs); var r = Pick(RearFogs);
            return (_frontWant < 0 || (f != null && FogOn(f.Value) == (_frontWant == 1))) && (_rearWant < 0 || (r != null && FogOn(r.Value) == (_rearWant == 1)));
        }

        /// <summary>The fog switch: front -> front + rear -> off; on buses without front fog lights rear on / off.</summary>
        private void FogCycle()
        {
            if (Held(FogCycle) || PlanFogCycle()) return;
            if (_frontWant >= 0 || _rearWant >= 0) return;   // the last press is still being carried out
            bool front = FrontFogOn, rear = RearFogOn;
            if (PullKnob) { Pull(!rear, front && !rear); return; }
            _fogCycle = true;
            if (!HasFrontFog) RearFog(!rear);
            else if (rear) { _frontWant = 0; _frontSent = ""; RearFog(false); }
            else if (!front) FrontFog(true);
            else if (Pick(RearFogs) != null) RearFog(true);
            else FrontFog(false);
        }

        /// <summary>The bus reports the gear the gearbox is in (antrieb_getr_gang).</summary>
        public bool GearKnown => Live("antrieb_getr_gang");
        /// <summary>A manual gearbox: the bus reports its gear, and no selector button ever lit up.</summary>
        private bool _selKnown;          // the selector itself is read: no manual gearbox
        private bool ManualGears => GearKnown && !_selKnown && !Live("cockpit_gangR") && !Live("cockpit_gang3") && !Live("cockpit_gangN") && !Live("cockpit_gangD");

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

        private bool DoorOpen(int from, int to) { for (int i = from; i <= to; i++) if (Leaf(i) > 0.1) return true; return false; }
        private List<int> OpenLeaves() { var l = new List<int>(); for (int i = 0; i < 8; i++) if (LeafOpen(i)) l.Add(i); return l; }
        // The door leaves are door_0 .. door_7 on nearly every bus; Lion's City and Urbino II have door0 .. door7 (the halves move in pairs, and
        // the third and fourth door are known from their exits).
        private bool ShortDoors => Has("door0") && Has("door2");
        // The whole set of controls of that bus; the Urbino II shares only the door names
        private bool Lion => ShortDoors && Has("cp_drehschalter_mode") && Has("cp_tuerfreigabe_sw_anim") && !Has("Wipermode") && !Has("lightswitch_mode");
        private static readonly string[] PlainLeaves = new OmsiBus().LeafNames;
        private string LeafName(int i) => _file != null && Has(_file.LeafNames[i]) ? _file.LeafNames[i] : PlainLeaves[i];
        private double Leaf(int i) => !ShortDoors ? Raw(LeafName(i)) : i == 0 || i == 2 ? Raw("door" + i) : i == 4 ? (Has("door4") ? Raw("door4") : ExitOpen(2) ? 1 : 0) : i == 6 ? (Has("door6") ? Raw("door6") : ExitOpen(4) ? 1 : 0) : 0;
        private bool LeafLive(int i) => !ShortDoors ? Live(LeafName(i)) : i == 0 || i == 2 ? Live("door" + i) : false;
        private bool LeafHas(int i) => !ShortDoors ? Has(LeafName(i)) : i == 0 || i == 2;
        // Leaf 1 is the second half of the front door on MAN, C2 and most buses, but the rear door on Irisbus / Iveco and a few
        // others. Known by the bus's own switches, else learnt: leaf 1 alone is open and lets passengers out, not in.
        private bool _leaf1Rear, _rearSeen;
        private long _leaf1Since;
        private bool _leaf1Front;       // seen: leaf 1 alone lets passengers in and nobody out
        private bool Leaf1Rear => _leaf1Rear || (_file != null && _file.Leaf1 != 0 ? _file.Leaf1 == 'X' : Has("cp_brakevalve_licht") && !_leaf1Front);
        /// <summary>Leaf 1 is the second half of the front door, for certain: the bus's files say so, or it was seen to let passengers in only.</summary>
        private bool Leaf1Front => !ShortDoors && (_file != null && _file.Leaf1 != 0 ? _file.Leaf1 == 'E' : _leaf1Front);
        private bool RearLeaf(int i) => i >= 2 || (i == 1 && Leaf1Rear);
        private bool FrontOpen { get { for (int i = 0; i < 2; i++) if (!RearLeaf(i) && LeafOpen(i)) return true; return false; } }
        private bool AnyRearLeafOpen { get { for (int i = 1; i < 8; i++) if (RearLeaf(i) && LeafOpen(i)) return true; return false; } }
        private void LearnLeaf1(long now)
        {
            if (Raw("PAX_Entry1_Open") > 0.5 && Leaf(1) > 0.95 && !LeafOpen(0) && !ExitOpen(0) && !ExitOpen(1)) _leaf1Front = true;
            for (int i = 2; i < 8; i++) if (LeafOpen(i)) _rearSeen = true;
            if (Leaf1Rear) return;
            bool exit = false;
            for (int i = 0; i < 8; i++) if (ExitOpen(i)) exit = true;
            for (int i = 2; i < 8; i++) if (LeafOpen(i)) exit = false;   // that exit may belong to another door
            if (!exit || LeafOpen(0) || Leaf(1) < 0.95 || Raw("PAX_Entry1_Open") > 0.5) { _leaf1Since = 0; return; }
            if (_leaf1Since == 0) _leaf1Since = now;
            else if (now - _leaf1Since > 300) { _leaf1Rear = true; Log.Write("OMSI: door 1 is the rear door on this bus"); }
        }
        private bool LeafOpen(int i) => Leaf(i) > 0.1;
        private bool HasDoorVars { get { for (int i = 0; i < 8; i++) if (LeafLive(i)) return true; return false; } }
        private bool HasPaxInfo { get { for (int i = 0; i < 8; i++) if (Live("PAX_Exit" + i + "_Req") || Live("PAX_Exit" + i + "_Open")) return true; return false; } }
        private List<int> RequestedExits()
        {
            var l = new List<int>();
            for (int i = 0; i < 8; i++) if (Raw("PAX_Exit" + i + "_Req") > 0.5) l.Add(i);
            // buses that count the people waiting at their rear doors themselves
            if (_file != null)
                foreach (var kv in _file.StopVars)
                    if ((Raw(kv.Key) > 0.5 || _askedBefore.Contains(kv.Value)) && !l.Exists(n => DoorOfExit(n) == kv.Value))
                        foreach (var e in _file.ExitLeaf) if (DoorOfExit(e.Key) == kv.Value) { l.Add(e.Key); break; }
            return l;
        }
        public bool StopRequested => RequestedExits().Count > 0 || Raw("haltewunsch") > 0.5 || Raw("haltewunsch_4") > 0.5;
        /// <summary>The stop brake key (Num -) is a door key on this bus (it moved door leaves).</summary>
        private bool DoorAftIsDoor => (_keyLeaves.TryGetValue("bus_dooraft", out var l) && l.Count > 0)
                                      || (_keyExits.TryGetValue("bus_dooraft", out var e) && e.Count > 0);

        /// <summary>Presses a door key; watch = learn which exits it opens (only when it is the one key pressed).</summary>
        private void DoorKey(string key, long at, bool watch = true, int hold = 450)
        {
            if (key.Length == 0) return;
            if (at - _lastDoorPress < 3500) watch = false;   // doors of an earlier press may still be moving
            _lastDoorPress = Math.Max(_lastDoorPress, at);
            _brakeOurs = true;
            if (key == "bus_dooraft") { _brakePressAt = at; _brakeWas = Raw("bremse_halte") > 0.5; }
            if (key == "bus_dooraft" && (_file != null ? !HasKey("bus_dooraft") && HasKey("280_bremse_halte_toggle") : Has("cp_licht_nebelschluss_sw"))) _later.Add((at, "T:280_bremse_halte_toggle"));   // Ikarus: own stop brake key
            else Hold(key, at, hold);   // some buses (Renown) open the door only if the button is held for 0.3 s
            if (watch) _later.Add((at, "W:" + key));   // start watching when it is sent (handled in Poll)
        }

        // Older MANs (SD / ND 202, EN 92 ...), the O 405 and the Conecto have one button for each half of the front door: Num / the first one,
        // Num * the second one, and the doors behind it come after that. Learnt: the first half opens alone, and the second one
        // is a way in too (on buses with a rear door as leaf 1 it is only a way out).
        private bool _frontSplit, _frontTogether;
        private long _splitCheckUntil, _splitSeenAt, _splitStopAt;
        private bool _splitClosing;
        private bool Split => Conecto ? Raw("in_front_door_lock_button") < 0.5 : _frontSplit;
        /// <summary>The front door's key: Num /, except on a few buses where that is the second door (Ikarus 280.33).</summary>
        private string FrontKey => _mapFront ?? "bus_doorfront0";
        /// <summary>The key of a door (1 = the door behind the front one); empty when its script says there is none.</summary>
        private string RearKey(int door)
        {
            if (_mapRear.TryGetValue(door, out var known)) return known;
            string k = "bus_doorfront" + (door + (Split ? 1 : 0));
            if (Conecto || !_mapKeys.Contains(k) || !_keyLeaves.TryGetValue(k, out var l)) return k;
            foreach (int i in l) if (i / 2 == door || (door == 1 && i == 1 && Leaf1Rear)) return k;
            return "";       // that key is another door's
        }
        private void SplitCheck(long now)
        {
            if (_splitSeenAt != 0 && now >= _splitSeenAt)
            {
                // did Num * really move the second half? (A driver can also lock that half; then Num * is the rear door.)
                _splitSeenAt = 0;
                if (!LeafOpen(1) && (LeafOpen(2) || LeafOpen(3)))
                {
                    _frontSplit = false; _frontTogether = true;
                    DoorKey("bus_doorfront1", now, watch: false);
                }
            }
            if (Conecto || _frontSplit) { _splitCheckUntil = _splitStopAt = 0; return; }
            if (_splitStopAt != 0)
            {
                // the stop button came first, and Num * opened the second front half instead of the rear door
                if (now > _splitStopAt || LeafOpen(0) || (!_splitClosing && (LeafOpen(2) || LeafOpen(3)))) _splitStopAt = 0;
                else if (Leaf(1) > 0.4 && Leaf1Front && (_stopOpen || _splitClosing))
                {
                    _splitStopAt = 0; _frontSplit = true;
                    Log.Write("OMSI: each half of the front door has its own button on this bus (seen at the stop button)");
                    DoorKey("bus_doorfront1", now, watch: false);
                    if (_splitClosing) { _autoCloseKey = false; return; }
                    _stopKeys = _stopExits.Count > 0 ? RearKeysFor(_stopExits) : AllRearKeys();
                    int step = 1;
                    foreach (string k in _stopKeys) if (k != "bus_doorfront1") DoorKey(k, now + 60 * step++, watch: false);
                    return;
                }
            }
            if (_splitCheckUntil != 0 && Leaf(1) > 0.01) { _frontTogether = true; _splitCheckUntil = 0; }
            if (_splitCheckUntil == 0) return;
            if (now > _splitCheckUntil) { _splitCheckUntil = 0; return; }
            if (Leaf(0) > 0.4 && Leaf(1) < 0.01)
            {
                _splitCheckUntil = 0; _frontSplit = true;
                Log.Write("OMSI: each half of the front door has its own button on this bus");
                if (AnyRearLeafOpen) return;
                DoorKey("bus_doorfront1", now, watch: false);
                _splitSeenAt = now + 2500;
            }
        }

        // Some London buses have two front door buttons: Num / only opens, Num * closes.
        private bool London => !_rearDoorKnown && !_rearSeen && (Has("BusKneeling") || Has("cockpit_indicatorStalk_Wiper_rot") || Has("kneel_mode"));
        private bool _frontCloseKey, _noRearDoor;
        private long _frontCheckAt, _rearCheckAt;
        private const int CloseHoldMs = 1400;   // the Renown wants its close button held for a second
        private void FrontDoor(long at, bool braked = false)
        {
            bool open = FrontOpen;
            if (_frontGoal >= 0 && at - _frontGoalAt < 3000 && !Split && !Conecto && !braked)
            {
                // Pressed again right after the last time: he has changed his mind. The door itself still tells the old state.
                if (!open && _frontGoal == 1)
                {
                    if (Leaf(0) < 0.005 && Leaf(1) < 0.005) { Log.Write("OMSI: the front door is on its way"); return; }      // (its key once more would stop it)
                    open = true;
                }
                else if (open && _frontGoal == 0) open = false;
            }
            _frontPressAt = at; _frontGoal = open ? 0 : 1; _frontGoalAt = at; if (_gaveUp == "front") _gaveUp = "";
            if (!open && !braked && _frontNeeds == true && StopBrakeLive && !StopSwitchOn)
            {
                // this door opens only with the stop brake on: put it on, and off again once the doors are shut
                DoorKey("bus_dooraft", at, watch: false); at += 450; _frontBrake = true;
            }
            else if (open && !braked && _frontNeeds == true && StopBrakeLive && !StopSwitchOn)
            {
                // it was released with the rear doors: this door does not shut without it either
                DoorKey("bus_dooraft", at, watch: false); at += 450; _releaseFrom = at + 1000; _stopReleaseUntil = at + 11000; _frontBrake = false;
            }
            else if (open && _frontBrake)
            {
                if (!AnyRearLeafOpen) { _frontBrake = false; if (StopSwitchOn) _stopReleaseUntil = at + 10000; }
            }
            if (Split)
            {
                // each half has its own button: bring both to the same side
                for (int i = 0; i < 2; i++) if (LeafOpen(i) == open) DoorKey("bus_doorfront" + i, at, watch: false);
                return;
            }
            if (!open && !_frontTogether && Leaf1Front && !Conecto) _splitCheckUntil = at + 6000;
            if (open && _frontCloseKey) DoorKey("bus_doorfront1", at, watch: false, hold: CloseHoldMs);
            else DoorKey(FrontKey, at);
            _frontCheckAt = open && London && !_frontCloseKey ? at + 1500 : 0;
        }
        private long _frontPressAt, _autoMissAt;
        private const int FrontWaitMs = 900000;
        private long _releaseFrom;
        private bool _rearAutoSeen;      // only seen in the game, not known from the bus's script
        private bool? _rearAuto;         // the bus opens requested rear doors by itself when the stop brake is on (null = not known yet)
        private bool _autoCloseKey;
        private long _autoCheckAt, _closeCheckAt;
        private List<string>? _autoKeys;
        private bool KeyKnownForOpenDoor()
        {
            foreach (var kv in _keyLeaves) if (kv.Key != FrontKey && kv.Key != "bus_dooraft" && kv.Value.Overlaps(OpenLeaves())) return true;
            return false;
        }
        private readonly bool[] _stopBefore = new bool[8];   // door leaves that were open before the stop button opened its doors
        /// <summary>Closing: the front door too when the stop button opened it along with the others. Returns when the brake may go off.</summary>
        private long FrontToo(long now)
        {
            bool close = _stopFront && FrontOpen;
            _stopFront = false;
            if (!close) return now;
            FrontDoor(now);
            return now + 300;
        }

        /// <summary>
        /// A door the stop button opened (or any door other than the front one) is open. Leaf numbers differ: the rear
        /// door is leaf 2 and 3 on most buses, leaf 1 on others (Irisbus), so leaf 1 also counts once a rear key moved it.
        /// </summary>
        private bool RearOpen()
        {
            _keyLeaves.TryGetValue(FrontKey, out var front);
            for (int i = 0; i < 8; i++)
            {
                if (!LeafOpen(i) || (front != null && front.Contains(i)) || (Split && i < 2)) continue;
                if (RearLeaf(i)) return true;
                if (_rearAuto == true) continue;
                if ( (_stopOpen && !_stopBefore[i] && i != 0)) return true;
                foreach (var kv in _keyLeaves) if (kv.Key != FrontKey && kv.Value.Contains(i)) return true;
            }
            return false;
        }
        private void DoorCheck(long now)
        {
            if (_frontCheckAt != 0 && now >= _frontCheckAt)
            {
                _frontCheckAt = 0;
                if (Leaf(0) > 0.95 || Leaf(1) > 0.95)
                {
                    _frontCloseKey = true;
                    Log.Write("OMSI: the front door of this bus has its own close button (bus_doorfront1)");
                    DoorKey("bus_doorfront1", now, watch: false, hold: CloseHoldMs);
                }
            }
            if (_autoCheckAt != 0)
            {
                bool self = false;
                // (a front door opened in the same moment says nothing about the rear ones)
                bool front = now - _frontPressAt < 9000; _keyLeaves.TryGetValue(FrontKey, out var fl);
                for (int i = 1; i < 8; i++) if (LeafOpen(i) && !_stopBefore[i] && !(front && ((i == 1 && !Leaf1Rear) || (fl != null && fl.Contains(i))))) self = true;
                if (self && StopSwitchOn)
                {
                    _autoCheckAt = _rearCheckAt = 0; _rearAuto = true; _rearAutoSeen = true; _stopKeys.Clear();
                    Log.Write("OMSI: this bus opens the requested rear doors by itself with the stop brake");
                }
                else if (now >= _autoCheckAt)
                {
                    _autoCheckAt = 0; _rearAuto = false;
                    int step = 0;
                    foreach (string k in _autoKeys ?? new List<string>()) { DoorKey(k, now + 60 * step++, watch: false); _doorPressed.Add(DoorOfKey(k)); }
                }
            }
            if (_kneelReleaseAt != 0 && now >= _kneelReleaseAt)
            {
                // the bus is up again: the stop brake was only on for kneeling
                _kneelReleaseAt = 0;
                bool wasKneel = _kneelBrake; _kneelBrake = false;
                if (wasKneel && StopSwitchOn) { if (DoorOpen(0, 7)) _brakeByUs = true; else BrakeOff(now); }
            }
            if (_kneelBrake && _kneelReleaseAt == 0 && StopSwitchOn && !Kneeled && (_kneelState != null || KneelLevel) && !_stopOpen && !DoorOpen(0, 7))
            {
                // it came up by itself, with the doors: nothing else would take the stop brake off again
                if (_kneelUpSince == 0) _kneelUpSince = now;
                else if (now - _kneelUpSince > 3000) { _kneelUpSince = 0; _kneelBrake = false; BrakeOff(now); Log.Write("OMSI: the bus is up again, releasing the stop brake"); }
            }
            else _kneelUpSince = 0;
            if (_autoMissAt != 0 && now >= _autoMissAt)
            {
                _autoMissAt = 0;
                if (_rearAuto == true && _rearAutoSeen && _stopOpen && StopSwitchOn && !AnyRearLeafOpen && RequestedExits().Count > 0)
                {
                    // not by themselves after all: press the keys
                    _rearAuto = false; _rearAutoSeen = false;
                    _stopKeys = RearKeysFor(RequestedExits());
                    int step = 0;
                    foreach (string k in _stopKeys) { DoorKey(k, now + 60 * step++, watch: false); _doorPressed.Add(DoorOfKey(k)); }
                    Log.Write("OMSI: the rear doors did not open by themselves, pressing " + string.Join(", ", _stopKeys));
                }
            }
            if (_closeCheckAt != 0 && now >= _closeCheckAt)
            {
                _closeCheckAt = 0;
                bool still = false, moving = _twin != null;       // (then Mind looks after it)
                for (int i = 2; i < 8; i++) if (Leaf(i) > 0.97) still = true; else if (Leaf(i) > 0.01) moving = true;
                for (int i = 2; i < 8; i++) if (_closeOpen[i] && Leaf(i) < 0.9) moving = true;   // a slow door: one half is already on its way
                if (moving) still = false;
                if (still && !_stopOpen && RequestedExits().Count == 0)
                {
                    _autoCloseKey = true;
                    if (!Split && !_frontTogether && Leaf1Front && !LeafOpen(0) && !LeafOpen(1)) { _splitStopAt = now + 4000; _splitClosing = true; }   // Num * may be the second front half
                    DoorKey(RearKey(1), now, watch: false);
                    if (_brakeByUs) _stopReleaseUntil = now + 10000;
                    Log.Write("OMSI: the rear doors stayed open, closing them with bus_doorfront1");
                }
                _brakeByUs = false;
            }
            if (_brakeCheckAt != 0 && now >= _brakeCheckAt)
            {
                _brakeCheckAt = 0;
                if (StopKnown)
                {
                    // it has one, for certain: the press was too early or got lost
                    if (!StopSwitchOn && !StopBrakeOn && _stopOpen && Math.Abs(Raw("Velocity")) < 3 && ++_brakeOnTries < 4)
                    {
                        Log.Write("OMSI: the stop brake did not take, pressing its key again");
                        DoorKey(_stop!.Key == "280_bremse_halte_toggle" ? "bus_dooraft" : _stop.Key, now, watch: false);
                        _brakeCheckAt = now + 1200;
                    }
                    else _brakeOnTries = 0;
                }
                else if (StopBrakeOn || SepKey != null) _aftMiss = 0;
                else if (PlainStopBrake && Math.Abs(Raw("Velocity")) < 1 && Raw("elec_busbar_main") > 0.3 && ++_aftMiss > 1) { _aftNoBrake = true; _brakeByUs = false; Log.Write("OMSI: Num - is no stop brake on this bus"); }
            }
            if (_rearCheckAt != 0 && now >= _rearCheckAt)
            {
                _rearCheckAt = 0;
                // nothing opened and no rear key ever moved a door: a bus with a front door only - passengers get off there
                bool rearKnown = _rearSeen || Split;
                foreach (string k in DoorKeys)
                    if (k != FrontKey && k != "bus_dooraft" && ((_keyLeaves.TryGetValue(k, out var l) && l.Count > 0) || (_keyExits.TryGetValue(k, out var e) && e.Count > 0))) rearKnown = true;
                bool frontExit = _keyExits.TryGetValue(FrontKey, out var fe) && fe.Count > 0;
                if (_stopOpen && !rearKnown && (London || frontExit) && HasDoorVars1 && !DoorOpen(0, 7) && Math.Abs(Raw("Velocity")) < 1)
                {
                    _noRearDoor = true;
                    Log.Write("OMSI: no rear door answered, opening the front door");
                    FrontDoor(now);
                }
            }
        }
        /// <summary>The bus has door variables at all (they need not have moved yet).</summary>
        private bool HasDoorVars1 { get { for (int i = 0; i < 8; i++) if (LeafHas(i)) return true; return false; } }

        private bool ExitOpen(int n) => Raw("PAX_Exit" + n + "_Open") > 0.5;
        private long _lastDoorPress;   // any door key: a watch that overlaps another press learns nothing

        private void WatchKey(string key)
        {
            var now = new double[8];
            var busy = new bool[8];
            var exits = new bool[8];
            for (int i = 0; i < 8; i++) { now[i] = Leaf(i); busy[i] = Math.Abs(now[i] - _doorPrev[i]) > 0.001; exits[i] = ExitOpen(i); }
            if (_mapKeys.Contains(key)) return;      // known from the bus's script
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
                for (int i = 0; i < 8; i++) if (!w.Busy[i] && Math.Abs(Leaf(i) - w.Before[i]) > 0.05) moved.Add(i);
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

        private bool FrontLeaf(int leaf) => leaf == 0 || (leaf == 1 && !Leaf1Rear);
        private List<string> AllRearKeys()
        {
            var keys = new List<string> { RearKey(1), RearKey(2), RearKey(3) };   // (empty: no such door) buses without a third / fourth door do not know these keys
            if (Has("C2_CP_Kneeling")) keys.Add(RearKey(4));   // Capacity L: five doors
            if (_file != null)
            {
                // do not open doors only the script has: a 12 m bus often runs the script of the 18 m one
                for (int d = keys.Count; d >= 2; d--)
                {
                    bool there = HasKey(keys[d - 1]);
                    if (there && _file.Exits > 0 && _file.ExitLeaf.Count > 0)
                    {
                        there = false;
                        foreach (var kv in _file.ExitLeaf) if (kv.Key < _file.Exits && kv.Value / 2 == d) there = true;
                    }
                    if (!there) keys.RemoveAt(d - 1);
                }
            }
            keys.RemoveAll(k => k.Length == 0);
            return keys;
        }
        /// <summary>The door of bus_doorfront2 .. 4 (leaves 4-5, 6-7) reports that it is shut.</summary>
        private bool BackDoorShut(string key)
        {
            int k = DoorOfKey(key);
            if (!key.StartsWith("bus_doorfront", StringComparison.Ordinal) || k < 2 || k > 3) return false;
            return HasDoorVars && !LeafOpen(2 * k) && !LeafOpen(2 * k + 1) && !ExitOpen(2 * k - 2) && !ExitOpen(2 * k - 1);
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
            void Add(string k) { if (k.Length > 0 && !keys.Contains(k)) keys.Add(k); }
            foreach (int n in exits)
            {
                string? learnt = null;
                foreach (string key in DoorKeys)
                    if (key != FrontKey && _keyExits.TryGetValue(key, out var ke) && ke.Contains(n)) { learnt = key; break; }
                if (learnt != null) { Add(learnt); continue; }
                if (_file != null && _file.ExitLeaf.TryGetValue(n, out int leaf))
                {
                    if (FrontLeaf(leaf)) continue;       // that exit is the front door (see StopDoors)
                    int d = Math.Max(1, leaf / 2);
                    if (_doorAuto.Contains(d) && FollowOn && !HasKey(RearKey(d))) continue;   // opens by itself, no key (see FollowStop)
                    while (d > 1 && !HasKey(RearKey(d))) d--;   // fewer keys than doors: the last one works the rest
                    Add(RearKey(d));
                    continue;
                }
                int door = n / 2 + 2;   // 2 = second door
                if (n == 1 && Has("cp_nebel_targeton") && !Has("PAX_Exit2_Req") && Has("door_4")) door = 3;   // VDV Citaro, three doors: one exit for each door
                if (door == 2) Add(RearKey(1));
                else
                {
                    Add(RearKey(door - 1));                         // door 3 -> bus_doorfront2 ...
                    if (door == 3 && !_doorAftIsBrake && !StopBrakeLive) Add("bus_dooraft");
                }
            }
            return keys;
        }

        // ---- Conecto (Citybus 628) ---- up to four doors; the door halves are door_0 .. door_7 and the exits have the same numbers
        // (0-1 front door, 2-3 second door ...). The buttons depend on how the bus was set up: with a lock switch for the front
        // door one button opens both front halves; without it each half has its own, so all other doors move up by one button.
        private bool Conecto => Has("in_front_door_lock_button") && Has("cp_kneeling");
        private bool ConectoDoorOpen(int door) => LeafOpen(door * 2) || LeafOpen(door * 2 + 1);
        private bool _stopFront;         // the stop button opened the front door (somebody asked for it)
        private void ConectoStop(long now)
        {
            var doors = new List<int>();
            for (int d = 1; d < 4; d++) if (ConectoDoorOpen(d)) doors.Add(d);
            bool front = _stopFront && FrontOpen, close = doors.Count > 0 || front;
            if (!close)
            {
                var exits = RequestedExits();
                foreach (int n in exits) if (n >= 2 && !doors.Contains(n / 2)) doors.Add(n / 2);
                if (Raw("haltewunsch_4") > 0.5 && !doors.Contains(3)) doors.Add(3);
                front = !FrontOpen && exits.Exists(n => n < 2);
                if (doors.Count == 0 && !exits.Exists(n => n < 2)) doors.AddRange(new[] { 1, 2, 3 });   // nobody asked: all rear doors (doors this bus does not have are locked)
            }
            foreach (int d in doors) DoorKey(RearKey(d), now, watch: false);
            if (front) FrontDoor(now);
            _stopFront = front && !close;
            _stopOpen = !close;
            Log.Write("OMSI: bus stop - " + (close ? "closing" : "opening") + " doors " + (front ? "front " : "") + string.Join(" ", doors.ConvertAll(RearKey)));
        }
        // Its bus stop brake is the 20 h switch; Num - is there only if the bus has the button that opens the requested doors
        // (it holds the bus too).
        private bool _by20h;
        private long _conectoBrakeAt;
        private void ConectoBrake()
        {
            if (_by20h) { Press("bus_20h-switch"); _by20h = false; return; }
            _conectoBrakeAt = Raw("bremse_halte") < 0.5 ? Environment.TickCount64 + 800 : 0;
            DoorKey("bus_dooraft", Environment.TickCount64, watch: false);
        }
        private void ConectoCheck(long now)
        {
            if (_conectoBrakeAt != 0 && now >= _conectoBrakeAt)
            {
                _conectoBrakeAt = 0;
                if (Raw("bremse_halte") < 0.5) { Press("bus_20h-switch"); _by20h = true; }
            }
            if (_conectoKneelAt != 0 && now >= _conectoKneelAt)
            {
                _conectoKneelAt = 0;
                if (Raw("cp_kneeling") < 0.5)
                {
                    LetGo("cp_kneeling_toggle");
                    // it kneels only with all doors shut: the doors may be on their last bit
                    if (++_conectoKneelTry < 6 && !DoorOpen(0, 7)) { Hold("cp_kneeling_toggle", now + 150, 20000); _conectoKneelAt = now + 950; }
                    else Log.Write("OMSI: the bus did not kneel (all doors must be shut)");
                }
            }
        }
        private long _conectoKneelAt;
        private int _conectoKneelTry;
        private bool LetGo(string trigger)
        {
            if (_later.RemoveAll(x => x.Cmd == "H:" + trigger + ":0") == 0) return false;
            Send("H:" + trigger + ":0"); return true;
        }
        /// <summary>One button lowers, another one raises. The bus comes up again if the first is let go before it is all the way down.</summary>
        private void ConectoKneel(bool down)
        {
            long at = Environment.TickCount64 + (LetGo("cp_kneeling_toggle") ? 150 : 0);
            if (down) { Hold("cp_kneeling_toggle", at, 20000); _conectoKneelAt = at + 800; _conectoKneelTry = 0; }
            else { Hold("cp_kneeling2_toggle", at, 450); _conectoKneelAt = 0; }
        }

        // The switch itself: Irisbus / Iveco and the C2 Family have their own. Buses with only bremse_halte (London) have no
        // stop brake key: Num - opens all doors there.
        private OmsiStop? _stop;         // worked out from the bus's script
        /// <summary>Num - only sets the doors free, the stop brake is a key of its own.</summary>
        private bool FreesOnly => _stop != null && _stop.Known && _stop.Key == "cp_stopbrake_toggle" && Has("door_freigabe") && !Has("cp_tuerfreigabe_sw_anim") && !Has("cp_brakevalve_licht") && !Has("C2_Bremse_Haltestellenbremse_sw");
        private bool StopKnown => _stop != null && _stop.Known && _stop.Key != "cp_stopbrake_toggle" && _stop.Key != "bus_20h-switch";      // Num - is the brake
        private string StopBrakeVar => StopKnown && _stop!.Switch is string sv && Has(sv) ? sv : StopKnown && _stop!.Switch == null && _stop.Brake is string bv && Has(bv) ? bv : FreesOnly ? "door_freigabe" : Has("cp_brakevalve_licht") ? "cp_brakevalve_licht"
                                     : Has("C2_Bremse_Haltestellenbremse_sw") ? "C2_Bremse_Haltestellenbremse_sw"
                                     : Has("cp_tuerfreigabe_sw_anim") && Lion ? "cp_tuerfreigabe_sw_anim" : "bremse_halte_sw";   // Lion's City: door release switch, puts the brake on
        private bool PlainStopBrake => StopBrakeVar == "bremse_halte_sw" || StopBrakeVar == "bremse_halte" || StopBrakeVar == "door_20h_sw" || StopBrakeVar == "cp_tuerfreigabe_sw_anim";
        /// <summary>Regional buses may have no bus stop brake at all.</summary>
        private bool NoStopBrake => _file != null && !HasKey("bus_dooraft") && !HasKey("280_bremse_halte_toggle");
        private bool StopBrakeLive => !_aftNoBrake && !NoStopBrake && (StopBrakeVar != "bremse_halte_sw" || Has("bremse_halte_sw"));
        private bool _rearKeyWorks;      // this bus's rear doors were seen to open with their key
        private int _aftMiss;
        private bool _aftNoBrake;        // Num - was pressed for the stop brake and the brake switch did not move
        private long _brakeCheckAt;
        private bool StopBrakeOn => StopBrakeVar != "bremse_halte_sw" ? Raw(StopBrakeVar) > 0.5 : Raw("bremse_halte_sw") > 0.5 || Raw("bremse_halte") > 0.5;
        /// <summary>
        /// The switch itself. An open door brakes many buses too (bremse_halte), but doors that open by themselves wait for the switch.
        /// </summary>
        private bool StopSwitchOn => !_swDead && StopBrakeVar == "bremse_halte_sw" && (Live("bremse_halte_sw") || (_file != null && _file.StopSwitch && Has("bremse_halte_sw"))) ? Raw("bremse_halte_sw") > 0.5 : StopBrakeOn;
        private List<int> _stopExits = new List<int>();
        private bool _brakeByUs;
        private bool _frontBrake;        // put on for the front door

        /// <summary>The stop button works the front door: the stop brake comes first here too, and goes off again with the door.</summary>
        private void FrontStop(long now, bool close)
        {
            bool ours = close && _brakeByUs && StopSwitchOn, brake = !close && StopBrakeLive && !DoorAftIsDoor && !StopSwitchOn;
            if (brake) { DoorKey("bus_dooraft", now, watch: false); _brakeByUs = true; _brakeCheckAt = now + 1500; }
            FrontDoor(brake ? now + 350 : now, braked: brake);
            if (ours) { _brakeByUs = false; _stopReleaseUntil = now + 10000; } else if (!close) _stopReleaseUntil = 0;
        }

        /// <summary>
        /// The doors passengers asked for (the front door has its own button). Pressed again: closes them. On buses that
        /// open doors only with the bus stop brake, it is put on first and taken off again once the doors are shut.
        /// </summary>
        private void StopDoors()
        {
            long now = Environment.TickCount64;
            if (Conecto) { ConectoStop(now); return; }
            bool doorVars = HasDoorVars;
            if (_noRearDoor)
            {
                _stopOpen = !FrontOpen;
                Log.Write("OMSI: bus stop - front door (this bus has no other)");
                FrontStop(now, !_stopOpen);
                return;
            }
            bool open = doorVars ? RearOpen() : _stopOpen;
            if (!open && _file != null)
            {
                // everybody who pressed wants to get off at the front door (or a bus that has no other)
                var asked = RequestedExits();
                bool close = _stopFront && FrontOpen;
                if (close || (asked.Count > 0 && !FrontOpen && asked.TrueForAll(n => _file.ExitLeaf.TryGetValue(n, out int l) && FrontLeaf(l))))
                {
                    _stopFront = !close; _stopOpen = false; _rearCheckAt = 0;
                    Log.Write("OMSI: bus stop - " + (close ? "closing" : "opening") + " the front door" + (close ? "" : " (stop requested there)"));
                    FrontStop(now, close);
                    return;
                }
            }
            if (!open && FollowServed(now)) return;
            bool due = _need != null && _need.Name == "open" && _need.Doing?.Id == "wait";      // the bus's script says it opens by itself in a moment
            if (!open && doorVars && _stopOpen && _autoCheckAt == 0 && now - _stopAt < (due ? 9000 : 3000) && AllShut() && !DoorsMoving)
            {
                // Pressed again because nothing has moved yet. Some doors start only seconds later, and their key once more would stop them.
                Log.Write("OMSI: bus stop - the doors are on their way");
                return;
            }
            bool hasStopBrake = StopBrakeLive;
            if (!open && doorVars && _stopOpen && _brakeOurs && (StopSwitchOn || (SepKey != null && SepOn)) && AllShut() && !DoorsMoving && RequestedExits().Count == 0
                && now - _stopAt > 3000)
            {
                // the doors have shut by themselves, or none opened: only the brake is left
                ReleaseShut(now);
                return;
            }
            if (!open)
            {
                double v = Math.Abs(Raw("Velocity"));
                if (v > 0.6)
                {
                    // still rolling: most buses refuse brake and doors now, so do it as soon as the bus stands
                    if (v > 20) { Log.Write("OMSI: bus stop - the bus is still driving"); return; }
                    _stopWhenAt = now + 6000; return;
                }
                _stopWhenAt = 0; _stopAt = now; AskedToOpen();
                SeparateBrake(true, now);
                var exits = RequestedExits();
                List<string> rear = exits.Count > 0 ? RearKeysFor(exits) : AllRearKeys();   // nobody asked: all rear doors
                long at = now;
                bool brakeFirst = !DoorAftIsDoor && hasStopBrake && !StopSwitchOn;
                if (_doorAftIsBrake && hasStopBrake && !StopSwitchOn) brakeFirst = true;
                // asked for at the front door as well as at others: that one too
                bool frontToo = _file != null && !FrontOpen && exits.Exists(n => _file.ExitLeaf.TryGetValue(n, out int l) && FrontLeaf(l));
                if (brakeFirst) { DoorKey("bus_dooraft", now, watch: false); at += 350; _brakeByUs = true; _brakeCheckAt = now + 1500; }
                else if (_kneelBrake && StopSwitchOn) _brakeByUs = true;      // put on for kneeling: off again with the doors
                _kneelBrake = false; _kneelReleaseAt = 0;
                // Buses like OMSI's Berlin MANs open the requested rear doors by themselves once the stop brake is on; Num * is
                // the second half of the front door there. So with a request: first look whether that happens.
                bool wait = brakeFirst && exits.Count > 0 && _rearAuto == null && PlainStopBrake;
                FollowStart();
                bool mayOpen = brakeFirst && exits.Count > 0 && PlainStopBrake;
                if (FollowOn && (_rearAuto != null || _doorHand.Count + _doorAuto.Count > 0)) { rear = FollowKeys(rear, mayOpen || _rearAuto == true); wait = false; }
                else if (_rearAuto == true) rear.Clear();
                if (!wait) foreach (string k in rear) _doorPressed.Add(DoorOfKey(k));
                _autoKeys = wait ? new List<string>(rear) : null;
                _autoCheckAt = wait ? now + 1800 : 0;
                int step = 0;
                if (!wait) foreach (string k in rear) DoorKey(k, at + 60 * step++, watch: rear.Count == 1 && !brakeFirst);
                for (int i = 0; i < 8; i++) _stopBefore[i] = LeafOpen(i);
                _stopExits = exits;
                if (!Split && !_frontTogether && !Leaf1Rear && Has("door_1") && _rearAuto != true && !LeafOpen(0) && !LeafOpen(1)) { _splitStopAt = at + (wait ? 1800 : 0) + 4000; _splitClosing = false; }
                _stopKeys = new List<string>(rear);
                _stopFront = frontToo;
                if (frontToo) FrontDoor(at + 60 * step, braked: true);
                _stopOpen = true;
                _stopReleaseUntil = 0; _closeCheckAt = 0;
                _autoMissAt = _rearAuto == true && _rearAutoSeen && exits.Count > 0 ? at + 3500 : 0;
                _rearCheckAt = _rearAuto == true ? 0 : at + (wait ? 1800 : 0) + (London ? 3500 : 6500);   // some doors start only after a long warning tone
                Log.Write("OMSI: bus stop - opening " + (_rearAuto == true ? "(the bus opens the doors by itself)" : string.Join(", ", _stopKeys))
                          + (exits.Count > 0 ? " (stop requested at exit " + string.Join(", ", exits) + ")" : " (no stop request: all rear doors)"));
            }
            else
            {
                // close the doors this button opened: each key only if its exit is still open (so a door already shut by
                // hand is not opened again); buses that report no exits: the same keys again
                SeparateBrake(false, now); AskedToShut(now);
                if (FollowClose(now)) return;
                var keys = new List<string>();
                bool exitInfo = false;
                _autoCheckAt = 0;
                if (StopSwitchOn && (_rearAuto == true || (!_stopOpen && !_rearKeyWorks && !KeyKnownForOpenDoor())))
                {
                    // automatic rear doors: they shut when the stop brake is released - or, on some buses, only with the door key
                    _stopOpen = false; _rearCheckAt = 0;
                    long after = FrontToo(now);
                    if (_autoCloseKey)
                    {
                        DoorKey(RearKey(1), now, watch: false);
                        if (_brakeByUs) _stopReleaseUntil = now + 10000;
                        _brakeByUs = false;
                        Log.Write("OMSI: bus stop - closing bus_doorfront1");
                        return;
                    }
                    _closeCheckAt = now + 6500;
                    for (int i = 0; i < 8; i++) _closeOpen[i] = LeafOpen(i);
                    BrakeOff(after);
                    Log.Write("OMSI: bus stop - releasing the stop brake, the doors close by themselves");
                    return;
                }
                if (_stopOpen && _rearAuto != true && AnyRearLeafOpen) _rearKeyWorks = true;   // the key opened it, so the key closes it, also at the second try
                if (_stopKeys.Count == 0 || !_stopOpen)
                {
                    // the driver opened them with the door keys: the keys known to move the open doors, else Num *
                    _stopKeys.Clear(); _stopExits = new List<int>();
                    foreach (var kv in _keyLeaves)
                        if (kv.Key != FrontKey && kv.Key != "bus_dooraft") foreach (int i in kv.Value) if (LeafOpen(i) && !(Split && i == 1) && !_stopKeys.Contains(kv.Key)) _stopKeys.Add(kv.Key);
                    // doors whose key was not seen at work yet: the one their number says
                    for (int d = 1; d < 4; d++)
                    {
                        if (!DoorHasLeaf(d) || DoorShut(d) || (d == 1 && Split && !LeafOpen(2) && !LeafOpen(3))) continue;
                        string k = RearKey(d);
                        if (k.Length > 0 && HasKey(k) && !_stopKeys.Contains(k) && !_stopKeys.Exists(x => _keyLeaves.TryGetValue(x, out var m) && (m.Contains(2 * d) || m.Contains(2 * d + 1)))) _stopKeys.Add(k);
                    }
                    if (_stopKeys.Count == 0 && RearKey(1).Length > 0) _stopKeys.Add(RearKey(1));
                }
                for (int n = 0; n < 8; n++) if (Live("PAX_Exit" + n + "_Open")) exitInfo = true;
                foreach (string key in _stopKeys)
                {
                    if (key != RearKey(1) && !_keyLeaves.ContainsKey(key) && BackDoorShut(key)) continue;   // this bus has no such door, or it is shut already
                    if (OthersOpen(key)) continue;       // its door is shut and another one is open: the key would open it
                    if (!exitInfo) { keys.Add(key); continue; }
                    var mine = new List<int>();
                    foreach (int n in _stopExits) if (RearKeysFor(new List<int> { n }).Contains(key)) mine.Add(n);
                    // (exit numbers differ from bus to bus: a door leaf this key moved and that is still open counts too)
                    bool leaf = _keyLeaves.TryGetValue(key, out var kl) ? kl.Overlaps(OpenLeaves()) : true;
                    if (mine.Count == 0 || leaf || mine.Exists(n => ExitOpen(n))) keys.Add(key);
                }
                int step = 0;
                foreach (string k in keys) DoorKey(k, now + 60 * step++, watch: false);
                CloseWatch(now);
                if (_stopFront && FrontOpen) FrontDoor(now + 60 * step);
                _stopFront = false;
                _stopOpen = false; _rearCheckAt = 0;
                if (_frontBrake && !FrontOpen) { _brakeByUs = true; _frontBrake = false; }
                if (_brakeByUs && StopSwitchOn) _stopReleaseUntil = now + (FrontOpen ? FrontWaitMs : 10000);     // the front door may stay open for a while
                _brakeByUs = false;
                Log.Write("OMSI: bus stop - closing " + string.Join(", ", keys));
            }
        }

        private readonly bool[] _closeOpen = new bool[8];

        // The stop brake is looked after until it is where it should be: a press can come too early (many buses ignore it until
        // the last door has reported "shut") or get lost.
        private long _brakeOffAt, _shutSince;
        private int _brakeOffTries;
        /// <summary>Takes the stop brake off and makes sure of it.</summary>
        private void BrakeOff(long now)
        {
            // on some buses the key only puts it on, and the throttle takes it off (see GasWatch)
            if (StopKnown && !_stop!.KeyOff) { _brakeOffAt = 0; return; }
            DoorKey("bus_dooraft", now, watch: false);
            _brakeOffAt = now + 1300; _brakeOffTries = 0;
        }
        private string? BrakeVar => _stop?.Brake is string b && Has(b) ? b : Has("bremse_halte") ? "bremse_halte" : null;
        private long _stopAt;
        private bool _brakeOurs;             // the stalk had to do with it since it was last off
        private long _gasSince, _gasAt, _foreignSince, _heldAt; private int _gasTries;
        // Conecto: the open doors brake the bus and the throttle lets it go, all by its own script - except with the stop brake
        // switch left on. On the throttle with the doors shut that one goes off.
        private long _cgAt;
        private void ConectoGas(long now)
        {
            if (!Has("door_20h_sw") || Raw("door_20h_sw") < 0.5 || Raw("bremse_halte") < 0.5 || Raw("Throttle") < 0.25 || Math.Abs(Raw("Velocity")) > 1 || Kneeled || !HasDoorVars1 || !AllShut() || DoorsMoving) { _cgAt = 0; return; }
            if (_cgAt == 0) { _cgAt = now + 700; return; }
            if (now < _cgAt) return;
            _cgAt = now + 1500;
            Log.Write("OMSI: driving off with the stop brake switch on, switching it off");
            Send("V:door_20h_sw=0");
        }

        /// <summary>
        /// On most buses the brake itself lets go only when the driver steps on the throttle, with all doors reported shut. When he
        /// does and it still holds, it is stuck: let it go.
        /// </summary>
        private void GasWatch(long now)
        {
            if (Conecto) { ConectoGas(now); return; }
            if (BrakeVar == null && !StopBrakeLive) return;
            bool sep = SepKey != null && SepOn;
            if ((BrakeVar == null || Raw(BrakeVar) < 0.5) && !StopSwitchOn && !sep)
            {
                if (now - _heldAt < 500) return;       // off for a moment only: something puts it on again
                if (_sepAt == 0) _sepOurs = false; if (now - _lastDoorPress > 2000 && _sepAt == 0) _brakeOurs = false; _gasSince = 0; _gasTries = 0; return;
            }
            _heldAt = now;
            if (!Has("Throttle") || Raw("Throttle") < 0.1 || !HasDoorVars1 || Kneeled || !NearlyShut) { _gasSince = _foreignSince = 0; return; }
            if (!_brakeOurs)
            {
                // put on some other way: on the throttle for a while, and the bus does not move - he wants to drive
                if (Math.Abs(Raw("Velocity")) > 1 || Raw("Throttle") < 0.25) { _foreignSince = 0; return; }
                if (_foreignSince == 0) _foreignSince = now;
                if (now - _foreignSince < 1500) return;
                _brakeOurs = true;
            }
            if (_gasSince == 0) { _gasSince = now; _gasAt = 0; return; }
            bool sure = AllShut() && !DoorsMoving;                    // (on some buses a shut door does not rest at exactly 0)
            if (!sure && now - _gasSince < 1200) return;
            if (_gasAt == 0) { _gasAt = now + (sure ? 150 : 0); return; }
            if (now < _gasAt || _gasTries >= 6) return;
            if (_need?.Name == "brake") return;                       // being worked on
            _gasTries++; _gasAt = now + 400;
            if (Mine.Fix.TryGetValue("brake", out string? cure) && cure.Length > 1 && cure[0] == '=' && Has(cure.Substring(1)) && Math.Abs(Raw(cure.Substring(1))) > 0.5) Send("V:" + cure.Substring(1) + "=0");      // what helped this bus before
            if (_gasTries == 1 && sep && _stop!.KeyOff) { Log.Write("OMSI: driving off with the stop brake on, releasing it"); _stopOpen = false; _stopReleaseUntil = 0; _sepAt = 0; Press(SepKey!); if (FreesOnly && StopSwitchOn) BrakeOff(now); }
            else if (_gasTries > 1 || (StopKnown && !_stop!.KeyOff && StopSwitchOn))
            {
                // its key did not help: the switch itself
                LetGo(_gasTries > 2);
            }
            else if (StopSwitchOn) { Log.Write("OMSI: driving off with the stop brake on, releasing it"); _stopOpen = false; _stopReleaseUntil = 0; BrakeOff(now); }
            else if (BrakeVar != null) LetGo(false);
        }

        private void ReleaseShut(long now)
        {
            Log.Write("OMSI: bus stop - the doors are shut, releasing the stop brake");
            _stopOpen = _stopFront = _brakeByUs = false; _rearCheckAt = _autoCheckAt = 0; _selfShutAt = 0;
            if (StopSwitchOn && StopBrakeLive) BrakeOff(now);
            SeparateBrake(false, now);
        }

        private long _selfShutAt;
        /// <summary>
        /// Rear doors that shut by themselves: nobody has to press anything then. The switch goes off a moment later where the brake
        /// itself holds on until the driver steps on the throttle; on other buses the throttle lets it go (see GasWatch).
        /// </summary>
        private void SelfShut(long now)
        {
            if (!_stopOpen || !_brakeOurs || _stop == null || !_stop.Known || !_stop.GasOff || Conecto || _frontBrake || _kneelBrake || Kneeled || _stopReleaseUntil != 0 || !(StopSwitchOn || (SepKey != null && SepOn))
                || now - _stopAt < 4000 || !Array.Exists(_leafMovedAt, t => t > _stopAt + 200) || !HasDoorVars1 || !AllShut() || DoorsMoving || RequestedExits().Count > 0 || Math.Abs(Raw("Velocity")) > 1) { _selfShutAt = 0; return; }
            if (_selfShutAt == 0) { _selfShutAt = now + 1500; return; }
            if (now >= _selfShutAt) ReleaseShut(now);
        }

        private void LetGo(bool all)
        {
            Log.Write("OMSI: the stop brake is stuck, letting it go");
            foreach (string? x in new[] { _stop?.Switch, "bremse_halte_sw", "door_20h_sw", all ? "door_freigabe" : null, BrakeVar }) if (x != null && Has(x) && Math.Abs(Raw(x)) > 0.5) Send("V:" + x + "=0");
        }

        // Many buses have a second switch for the stop brake, which every door key switches on and only the throttle (or, after
        // kneeling, nothing at all) switches off. With the first one off and all doors shut, it goes off too.
        private long _secondAt; private int _secondTries;
        private void SecondSwitch(long now)
        {
            if (!Has("door_20h_sw") || Raw("door_20h_sw") < 0.5) { _secondTries = 0; _secondAt = 0; return; }
            if (!_brakeOurs || _stopOpen || SepKey != null || StopSwitchOn && StopBrakeVar != "door_20h_sw" || Raw("bremse_halte_sw") > 0.5 || _frontBrake || _kneelBrake || _stopReleaseUntil != 0 || _brakeOffAt != 0
                || !HasDoorVars1 || !AllShut() || DoorsMoving || Kneeled || Conecto) { _secondAt = 0; return; }
            if (_secondAt == 0) { _secondAt = now + 300; return; }
            if (now < _secondAt || _secondTries >= 3) return;
            _secondTries++; _secondAt = now + 1000;
            Log.Write("OMSI: doors shut, second stop brake switch off");
            Send("V:door_20h_sw=0");
        }

        private void BrakeWatch(long now)
        {
            GasWatch(now);
            SelfShut(now);
            SecondSwitch(now);
            if (_brakeOffAt == 0 || now < _brakeOffAt) return;
            // somebody wants it on again, or it is off: done
            if (_stopOpen || _frontBrake || _kneelBrake || Conecto || !StopBrakeLive || !StopSwitchOn || Raw("elec_busbar_main") < 0.3 && Has("elec_busbar_main")
                || (SepKey != null && !FreesOnly && Raw("bremse_halte_sw") < 0.5)) { _brakeOffAt = 0; return; }
            if (DoorsMoving) { _brakeOffAt = now + 300; return; }                     // it may let go only once they stand still
            if (++_brakeOffTries > 4) { _brakeOffAt = 0; Log.Write("OMSI: the stop brake did not go off"); return; }
            Log.Write("OMSI: the stop brake is still on, pressing its key again");
            DoorKey("bus_dooraft", now, watch: false);
            _brakeOffAt = now + 1300 + 400 * _brakeOffTries;
        }
        // ---- a stop brake with a key of its own, where Num - only sets the doors free (Lion's City, many Citaros)
        private bool _sepOurs, _sepWant; private int _sepTries; private long _sepAt;
        private string? SepKey => _stop != null && _stop.Known && (_stop.Key == "cp_stopbrake_toggle" || _stop.Key == "bus_20h-switch") && !Conecto && !London && !Has("cp_brakevalve_licht") && !Has("C2_Bremse_Haltestellenbremse_sw") ? _stop.Key : null;
        private bool SepOn => _stop!.Switch is string s && Has(s) ? Raw(s) > 0.5 : _stop.Brake is string b && Has(b) ? Raw(b) > 0.5 : _sepOurs;
        private void SeparateBrake(bool on, long now)
        {
            if (SepKey == null) return;
            // doors that brake by themselves need no key: look a moment later
            _sepWant = on; _sepTries = 0; _sepAt = on ? now + (_stop!.Brake != null ? 700 : 0) : now + 300;
        }
        private void SepWatch(long now)
        {
            if (_sepAt == 0 || now < _sepAt) return;
            if (!(SepKey is string key)) { _sepAt = 0; return; }
            bool braked = SepOn || (_stop!.Brake is string b && Has(b) && Raw(b) > 0.5);
            if (_sepWant)
            {
                if (braked || Math.Abs(Raw("Velocity")) > 3 || _sepTries >= 3) { _sepAt = 0; return; }
                _sepTries++; _sepOurs = _brakeOurs = true; _sepAt = now + 1200;
                Press(key);
                if (_sepTries == 1) Log.Write("OMSI: bus stop - stop brake on (" + key + ")");
                return;
            }
            if (!_sepOurs) { _sepAt = 0; return; }
            if (!AllShut() || DoorsMoving) { _shutSince2 = 0; _sepAt = now + 100; return; }
            if (_shutSince2 == 0) { _shutSince2 = now; _sepAt = now + 250; return; }
            if (!SepOn || !_stop!.KeyOff || _sepTries >= 3) { _sepAt = 0; if (!SepOn) _sepOurs = false; return; }     // off, or the throttle does it
            _sepTries++; _sepAt = now + 1200;
            Press(key);
            Log.Write("OMSI: bus stop - doors shut, stop brake off");
        }
        private long _shutSince2, _stopWhenAt; private int _brakeOnTries;
        /// <summary>The stop button came while the bus was still rolling.</summary>
        private void StopWhen(long now)
        {
            if (_stopWhenAt == 0) return;
            if (now > _stopWhenAt) { _stopWhenAt = 0; return; }
            if (Math.Abs(Raw("Velocity")) > 0.5) return;
            _stopWhenAt = 0; StopDoors();
        }
        private void TakeStop(OmsiStop s)
        {
            _stop = s;
            if (s.Key.Length > 0) Log.Write("OMSI: stop brake worked out from the bus's script: " + s);
        }

        private readonly long[] _leafMovedAt = new long[8];
        private readonly double[] _leafWas = new double[8];
        private bool _swDead;            // this bus lists bremse_halte_sw, but never moves it: the brake itself tells
        private long _brakePressAt; private bool _brakeWas;
        private void LeafWatch(long now)
        {
            if (!_swDead && _brakePressAt != 0 && now >= _brakePressAt)
            {
                if (now - _brakePressAt > 600) _brakePressAt = 0;
                else if (!_brakeWas && StopBrakeVar == "bremse_halte_sw" && Has("bremse_halte_sw") && Raw("bremse_halte") > 0.5 && Raw("bremse_halte_sw") < 0.5 && !DoorOpen(0, 7) && now - _brakePressAt > 150) { _swDead = true; _brakePressAt = 0; }
            }
            for (int i = 0; i < 8; i++) { double x = Leaf(i); if (Math.Abs(x - _leafWas[i]) > 0.002) { _leafWas[i] = x; _leafMovedAt[i] = now; } }
        }
        private bool DoorsMoving { get { long now = Environment.TickCount64; for (int i = 0; i < 8; i++) if (now - _leafMovedAt[i] < 400) return true; return false; } }
        /// <summary>Every door is really shut (not only nearly), and the bus says so too.</summary>
        private bool AllShut()
        {
            for (int i = 0; i < 8; i++) if (Leaf(i) > 0.015 || (HasDoorVars && Raw("PAX_Exit" + i + "_Open") > 0.5 && RearLeafShort(i))) return false;
            return true;
        }
        private bool NearlyShut { get { for (int i = 0; i < 8; i++) if (Leaf(i) > 0.08 || (HasDoorVars && Raw("PAX_Exit" + i + "_Open") > 0.5 && RearLeafShort(i))) return false; return true; } }
        private long _nearSince;
        private bool RearLeafShort(int exit) => _file == null || !_file.ExitLeaf.TryGetValue(exit, out int l) || LeafHas(l);

        // After closing: a door that stays open gets its key again (one that opens and shuts by itself is left alone).
        private readonly Dictionary<int, (long At, int Tries)> _closeWatch = new Dictionary<int, (long, int)>();
        private void CloseWatch(long now) { _closeWatch.Clear(); for (int d = 1; d < 4; d++) if (DoorHasLeaf(d) && !DoorShut(d) && !_doorSelf.Contains(d) && _rearAuto != true) _closeWatch[d] = (now + 4000, 0); }
        private void CloseCheck(long now)
        {
            if (_twin != null) { _closeWatch.Clear(); return; }      // looked after by Mind
            if (_closeWatch.Count == 0) return;
            if (_stopOpen || Conecto || London) { _closeWatch.Clear(); return; }
            foreach (int d in new List<int>(_closeWatch.Keys))
            {
                var (at, tries) = _closeWatch[d];
                if (DoorShut(d)) { _closeWatch.Remove(d); continue; }
                if (now < at) continue;
                bool moving = false;
                for (int i = d == 1 && Leaf1Rear ? 1 : 2 * d; i <= 2 * d + 1; i++) if (now - _leafMovedAt[i] < 1200) moving = true;
                if (moving) { _closeWatch[d] = (now + 500, tries); continue; }
                string k = RearKey(d);
                if (tries >= 2 || k.Length == 0 || !HasKey(k)) { _closeWatch.Remove(d); continue; }
                Log.Write("OMSI: door " + (d + 1) + " is still open, pressing " + k + " again");
                DoorKey(k, now, watch: false);
                _closeWatch[d] = (now + 4000, tries + 1);
            }
        }
        /// <summary>The door this key works is shut, while another one stands open.</summary>
        private bool OthersOpen(string key)
        {
            if (!HasDoorVars || Conecto || London) return false;
            var mine = new List<int>();
            if (_keyLeaves.TryGetValue(key, out var l) && l.Count > 0) mine.AddRange(l);
            else { int d = DoorOfKey(key); if (d < 1 || d > 3 || !DoorHasLeaf(d)) return false; mine.Add(2 * d); mine.Add(2 * d + 1); if (d == 1 && Leaf1Rear) mine.Add(1); }
            if (mine.Exists(i => Leaf(i) >= 0.02)) return false;
            for (int i = 1; i < 8; i++) if (RearLeaf(i) && Leaf(i) >= 0.02 && !mine.Contains(i)) return true;
            return false;
        }

        private void StopBrakeRelease(long now)
        {
            if (_stopReleaseUntil == 0 || now < _releaseFrom) return;
            // the switch is off already (the brake itself lets go a moment later): another press would put it on again
            if (!_swDead && StopBrakeVar == "bremse_halte_sw" && Has("bremse_halte_sw") && Raw("bremse_halte_sw") < 0.5) { _stopReleaseUntil = 0; return; }
            if (now > _stopReleaseUntil || (StopBrakeLive && !StopBrakeOn)) { _stopReleaseUntil = 0; return; }
            if (_twin != null && _closeAt != 0 && now > _stopReleaseUntil - 1500) _stopReleaseUntil = now + 1500;      // a door that needs help first
            // a door that waits for exactly this: nothing moves any more, and it is still wide open
            bool wide = false, moving = false;
            for (int i = 0; i < 8; i++) { if (RearLeaf(i) && Leaf(i) > 0.97) wide = true; else if (Leaf(i) > 0.02 && Leaf(i) <= 0.97) moving = true; }
            if (now > _stopReleaseUntil - 1500 && DoorsMoving) _stopReleaseUntil = now + 1500;      // a slow door: as long as it takes
            // doors shut, and shut for a moment: stop brake off (on some buses a shut door does not rest at exactly 0)
            if (!NearlyShut) _nearSince = 0; else if (_nearSince == 0) _nearSince = now;
            else if (now - _nearSince > 1500) { _stopReleaseUntil = 0; _shutSince = _nearSince = 0; BrakeOff(now); return; }
            if (!AllShut()) _shutSince = 0; else if (_shutSince == 0) _shutSince = now;
            if ((_shutSince != 0 && now - _shutSince >= 250) || (FollowOn && wide && !moving && _stopReleaseUntil - now < 6000)) { _stopReleaseUntil = 0; _shutSince = 0; BrakeOff(now); }
        }

        /// <summary>What the dashboard shows for a bus: doors, kneeling, bus stop brake, fog lights.</summary>
        public object BusState
        {
            get
            {
                bool doors = false, has = false, anyExit = false;
                for (int i = 0; i < 8; i++) { if (LeafLive(i)) doors = true; if (LeafHas(i) || Has("PAX_Exit" + i + "_Open")) has = true; if (ExitOpen(i)) anyExit = true; }
                return new
                {
                    doors = doors || has,                    // shown from the start, not only once a door has moved
                    fd = doors ? FrontOpen : Raw("PAX_Entry0_Open") > 0.5 || Raw("PAX_Entry1_Open") > 0.5,
                    rd = doors ? AnyRearLeafOpen : anyExit,        // front door / rear doors open
                    kn = Kneeled, hkn = !NoKneeling && (Conecto || Array.Exists(KneelVars, Has) || Has("cp_kneeling_targeton") || Live("bremse_kneeling") || Live("cp_kneeling_sw") || Live("cp_kneel_down_mode") || _kneelBelief),
                    sb = StopBrakeOn || (Lion && Raw("bremse_halte") > 0.5), hsb = StopBrakeLive || Lion,
                    fr = RearFogOn,
                    hw = StopRequested,
                    rt = V("cp_retarder_sw_direkt") > 0.5 ? 2 : V("cp_retarder_sw") > 0.5 ? 1 : 0, rton = Raw("antrieb_retarder") > 0.5,
                    en = MindState, cp = CockpitHas, cr = CruiseIsOn ? (_cp!.Tempomat!.Speed.Length > 0 && Has(_cp.Tempomat.Speed) ? (int)Math.Round(Raw(_cp.Tempomat.Speed)) : 0) : -1,      // cruise control: -1 off, else its speed (0 = not told)
                    rtl = _rtKind == "none" ? -2 : _rtKind == null ? -1 : _rtLevel,   // -2: no retarder on this bus, -1: not known yet
                    ff = FrontFogOn, hff = HasFrontFog,
                    man = ManualGears,                       // the dashboard shows the gear itself instead of P R N D
                    gn = GearKnown,                          // the gear number is real (else only D / N / R)
                };
            }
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
            if (RetarderSteps(lvl)) return;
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
                _later.Add((at, "T:" + t));
                at += 130;
            }
        }

        private bool _kneelBelief;
        private long _kneelCheckAt;
        private double _kneelModeBefore;
        /// <summary>A second after the button: buses whose switch did not answer have it under another name.</summary>
        private void KneelCheck(long now)
        {
            if (_kneelCheckAt == 0 || now < _kneelCheckAt) return;
            _kneelCheckAt = 0;
            if (Has("kneel_mode") && Math.Abs(Raw("kneel_mode") - _kneelModeBefore) < 0.1) Send("T:cp_kneeling_toggle");   // Renown
            else if (Has("kneel_allowed") && Raw("kneel_allowed") > 0.5 != _kneelBelief) Send("T:cp_kneeling_switch");     // O530 with VDO dashboard
        }
        // C2 Family, VDV dashboard, London buses: 1 = lowered
        private static readonly string[] KneelVars = { "C2_CP_Kneeling", "BusKneeling" };

        /// <summary>The bus is lowered (from whichever variable this bus reports, else what the app last did).</summary>
        private bool Kneeled
        {
            get
            {
                if (Conecto) return Raw("cp_kneeling") > 0.5;
                if (KneelPair) return Raw("kneel_allowed") > 0.5;
                if (KneelLevel) return Raw("kneel_setpoint") < -0.05;
                if (_kneelState != null) return Raw(_kneelState) > 0.5;
                foreach (string x in KneelVars) if (Has(x)) return Math.Abs(Raw(x)) > 0.5;   // BusKneeling: 2 lowering, -1 lowered
                if (Has("cp_kneeling_targeton") && Has("kneeling")) return Math.Abs(Raw("kneeling") - 1) < 0.1;   // 2 = rising
                if (Live("bremse_kneeling") || Live("cp_kneeling_sw")) return Raw("bremse_kneeling") > 0.5 || Raw("cp_kneeling_sw") > 0.5;
                if (Raw("cp_kneel_down_mode") > 0.5) return true;   // on many buses only while the button is held
                return _kneelBelief;
            }
        }

        /// <summary>
        /// Kneeling, one button: MAN has a toggle switch (cp_kneeling_toggle); Irisbus, Citaro and others have separate
        /// down / up buttons (cp_kneel_down_toggle / cp_kneel_up_toggle, or cp_kneeldn / cp_kneelup), some of them
        /// hold-to-lower - so the button is held for a few seconds. On buses with down / up buttons the MAN toggle is left
        /// alone (some use that name for another switch).
        /// </summary>
        private static readonly string[] KneelKeys = { "cp_kneeling_toggle", "cp_kneeling", "C2_CP_BT_Kneeling", "cp_kneeling_toggleon", "kneelSwitch", "cp_kneeling_switch",
                                                       "cp_kneel_down_toggle", "cp_kneel_down", "cp_kneelDn", "cluster_kneeling_down", "vdv_kneel_down" };
        private static readonly System.Text.RegularExpressions.Regex KneelUpName = new System.Text.RegularExpressions.Regex("up|hoch|heb|lift|raise|anheb|toggleoff|2_", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        /// <summary>MAN NL 263 / NG 313 and relatives: one key down, one up, and kneel_allowed tells which one counts.</summary>
        private bool KneelPair => _file != null && Has("kneel_allowed") && _file.Triggers.Contains("cp_kneeling_down") && _file.Triggers.Contains("cp_kneeling_up");
        /// <summary>MAN DL 05: the script lowers to one of three levels.</summary>
        private bool KneelLevel => _file != null && Has("kneel_setpoint") && _file.Vars.Contains("kneel_uplock") && _file.Triggers.Contains("cp_kneel_down") && _file.Triggers.Contains("cp_kneel_up");
        private string? _kneelKey;
        // found out from the bus's script (OmsiKneel)
        private bool _kneelNeedsBrake, _kneelBrake;
        private string? _kneelState;
        private long _kneelReleaseAt, _kneelUpSince;
        private bool _kneelDown;
        private long _kneelUntil;
        private void KneelPairCheck(long now)
        {
            if (_kneelKey == null) return;
            if (now < _kneelUntil && Kneeled != _kneelDown && Math.Abs(Raw("Velocity")) < 3) return;
            _later.Add((now + 250, "H:" + _kneelKey + ":0"));
            _later.RemoveAll(x => x.Cmd == "H:" + _kneelKey + ":0" && x.At > now + 250);
            _kneelKey = null;
        }
        /// <summary>A bus that has none of the known kneeling keys: the ones its own files name.</summary>
        private bool KneelByFile(bool down)
        {
            if (_file == null || _file.KneelKeys.Count == 0 || Array.Exists(KneelKeys, _file.Triggers.Contains)) return false;
            string? up = _file.KneelKeys.Find(k => KneelUpName.IsMatch(k)), dn = _file.KneelKeys.Find(k => !KneelUpName.IsMatch(k));
            string? key = down || up == null ? dn ?? up : up;
            if (key == null) return false;
            if (KneelPair)
            {
                // this bus kneels and rises only with all doors shut: the key stays down until it has answered
                string other = (down ? up : dn)!;
                LetGo(other); LetGo(key);
                long at = Environment.TickCount64;
                Hold(key, at, 30000);
                _kneelKey = key; _kneelDown = down; _kneelUntil = at + 30000;
                Log.Write("OMSI: kneeling with " + key + (DoorOpen(0, 7) ? " (once the doors are shut)" : ""));
                return true;
            }
            // two keys: held until the bus is down; one key: a press
            if (up != null && dn != null) Hold(key, Environment.TickCount64, down ? 5500 : 1500); else Press(key);
            _kneelBelief = down;
            Log.Write("OMSI: kneeling with " + key);
            return true;
        }

        /// <summary>Its files name no key for it.</summary>
        private bool NoKneeling => _file != null && _file.KneelKeys.Count == 0 && !Array.Exists(KneelKeys, _file.Triggers.Contains) && !_file.Triggers.Contains("cp_kneeling2_toggle");
        private void Kneel()
        {
            if (NoKneeling) { Log.Write("OMSI: this bus cannot kneel"); return; }
            bool down = !Kneeled;
            if (KneelByFile(down)) return;
            if (Conecto) { ConectoKneel(down); return; }
            if (KneelLevel)
            {
                // it goes all the way down only at the stop, with the stop brake on
                long from = Environment.TickCount64;
                if (down && StopBrakeLive && !StopSwitchOn) { DoorKey("bus_dooraft", from, watch: false); from += 700; _kneelBrake = true; }
                _kneelReleaseAt = !down && _kneelBrake ? from + 2500 : 0;
                Hold(down ? "cp_kneel_down" : "cp_kneel_up", from, down ? 5500 : 1500);
                return;
            }
            if (Has("C2_CP_Kneeling")) { Press("C2_CP_BT_Kneeling"); return; }
            if (Has("cp_kneeling_targeton")) { Press(down ? "cp_kneeling_toggleon" : "cp_kneeling_toggleoff"); _kneelBelief = down; return; }
            if (Has("kneel_mode")) Send("T:kneelSwitch");   // Enviro
            bool upDownBus = Has("cp_kneel_down_mode") || Has("BusKneeling") || Has("kneel_mode");
            if (!upDownBus) { Send("T:cp_kneeling_toggle"); Send("T:cp_kneeling"); }   // no bus has both (the second one: Urbino II)
            // held: some buses come up again when the button is let go before their five seconds are over
            long now = Environment.TickCount64;
            var dnKeys = new[] { "cp_kneel_down_toggle", "cp_kneel_down", "cp_kneelDn", "cluster_kneeling_down", "vdv_kneel_down" };
            var upKeys = new[] { "cp_kneel_up_toggle", "cp_kneel_up", "cp_kneelUp", "cluster_kneeling_up", "vdv_kneel_up" };
            bool held = false;
            if (down && _kneelNeedsBrake && StopBrakeLive && !StopSwitchOn)
            {
                // it lowers only with the stop brake on
                DoorKey("bus_dooraft", now, watch: false); now += 700; _kneelBrake = true;
            }
            _kneelReleaseAt = !down && _kneelBrake ? now + 2500 : 0;
            foreach (string t in down ? upKeys : dnKeys) held |= LetGo(t);      // never both at once
            foreach (string t in down ? dnKeys : upKeys) held |= LetGo(t);
            if (held) now += 150;
            foreach (string t in down ? dnKeys : upKeys) Hold(t, now, 5500);
            _kneelBelief = down;
            _kneelModeBefore = Raw("kneel_mode");
            _kneelCheckAt = now + 1000;
        }

        /// <summary>Retarder switches of the MAN scripts (a toggle each, so the app keeps track of them).</summary>
        private void Retarder(bool withBrake, bool direct)
        {
            if ((V("cp_retarder_sw") > 0.5) != withBrake) { Send("T:cp_retarder_toggle"); Believe("cp_retarder_sw", withBrake ? 1 : 0); }
            if ((V("cp_retarder_sw_direkt") > 0.5) != direct) { Send("T:cp_retarder_direkt_toggle"); Believe("cp_retarder_sw_direkt", direct ? 1 : 0); }
        }

        public void Set(string input, bool on)
        {
            if (input.StartsWith(CockpitPrefix, StringComparison.Ordinal)) { Cockpit(input.Substring(CockpitPrefix.Length), on); return; }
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

        /// <summary>Presses a signal key for a moment, like a finger: some buses (Lion's City) blink only three times after a short tap.</summary>
        private void BlinkKey(int side)
        {
            foreach (string t in new[] { "blinker_left_set", "blinker_right_set" })
            {
                if (_later.RemoveAll(x => x.Cmd == "H:" + t + ":0") > 0) Send("H:" + t + ":0");
            }
            string key = side == 1 ? "blinker_left_set" : "blinker_right_set";
            Send("H:" + key + ":1");
            _later.Add((Environment.TickCount64 + 350, "H:" + key + ":0"));
        }

        /// <summary>Signal stalk: 1 left, 2 right. Off only switches off the side that is on.</summary>
        private void Blinker(int side, bool on)
        {
            if (on) { _blinkHeld = side; _blinkResendAt = Environment.TickCount64 + 700; _blinkOffAt = 0; BlinkKey(side); Believe("lights_sw_blinker", side); }
            else
            {
                if (_blinkHeld == side) _blinkHeld = 0;
                // a moment later: when the stalk goes straight from left to right, the other side's *_set comes first
                if ((int)Math.Round(V("lights_sw_blinker")) == side) { _blinkOffAt = Environment.TickCount64 + 60; _blinkOffSide = side; }
            }
        }

        private void HighBeam()
        {
            if (Held(HighBeam)) return;
            if (PlanHigh()) { _highWant = -1; return; }
            _highWant = -1;
            if (Live("lights_sw_fern") || Has("lights_sw_fern")) { _highWant = V("lights_sw_fern") > 0.5 ? 0 : 1; _highCheckAt = Environment.TickCount64 + 450; }
            // buses that take a short press for a headlight flash: set the switch itself, else the lamp goes on, off and on again
            if (_highWant >= 0 && LightLevel == 2 && (_highByVar || Lion || Has("swiatla_sw"))) { Send("V:lights_sw_fern=" + _highWant); Flip("lights_sw_fern"); return; }
            Press("kw_fernlicht_toggle"); Flip("lights_sw_fern");
        }
        private bool _highByVar;         // seen: this bus puts the high beam out again after a short press
        private int _highWant = -1;
        private long _wiperStopAt;
        private bool _washed;
        private int _wiperStalk = -1;    // the stage last set with the stalk
        /// <summary>
        /// Masterbus: "off" stops the wipers only if they once stood on interval for a second (that sets this flag, and it is
        /// never cleared); without it they go on wiping with the stalk at off. So set the flag once.
        /// </summary>
        private void WiperStopFix(long now)
        {
            // the same buses wash with Wipermode 5 and then go to off (Streetdeck), wherever the stalk is: put the stage back
            if (Has("Wipermode") && Raw("Wipermode") > 4.5) _washed = true;
            else if (_washed) { _washed = false; if (_wiperStalk > 0 && _wiperWant < 0) SetWipers(_wiperStalk); }
            if (!Has("wiperstopping") || !Has("Wipermode") || Raw("wiperstopping") > 0.5 || now < _wiperStopAt) return;
            _wiperStopAt = now + 5000;
            Send("V:wiperstopping=1");
        }
        private long _highCheckAt;
        /// <summary>Some buses take a short press for a flash and put the high beam out again: then set the switch itself.</summary>
        private void HighCheck(long now)
        {
            if (_highWant < 0 || now < _highCheckAt) return;
            if (!_flashOn && LightLevel == 2 && Raw("lights_sw_fern") > 0.5 != (_highWant == 1)) { _highByVar = true; Send("V:lights_sw_fern=" + _highWant); }
            _highWant = -1;
        }

        /// <summary>Headlight flash: high beam while held (or off while held if it is on), then back.</summary>
        private void Flash(bool on)
        {
            if (on == _flashOn) return;
            _flashOn = on;
            if (Has("lights_sw_fern_blink"))
            {
                // Irisbus / Iveco put the high beam out at once while the low beam is off, unless the stalk counts as pulled
                Send("V:lights_sw_fern_blink=" + (on ? "1" : "0"));
            }
            if (Has("C2_CP_Blinkerhebel_licht_pos"))
            {
                // C2 Family: the stalk itself (1 = pulled, -1 = high beam)
                if (on) _flashRestore = Raw("C2_CP_Blinkerhebel_licht_pos") < -0.5 ? -1 : 0;
                Send("V:C2_CP_Blinkerhebel_licht_pos=" + (on ? "1" : _flashRestore < -0.5 ? "-1" : "0"));
                return;
            }
            if (Has("lichthupe")) { Send("V:lichthupe=" + (on ? "1" : "0")); return; }   // Urbino II
            if (on && Has("vdv_lichtschalter_rot_mode")) Send("V:cockpit_fernlichthebel=1");   // VDV dashboard: the stalk has to be pulled too
            if (PlanFlash(on)) return;
            if (!Has("lights_sw_fern"))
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
            _wiperWant = _wiperStalk = lvl;
            _wiperTries = _wiperSilent = _wipSteps = 0;
            if (_wip != null && (_wipTo >= 0 || WipStep(Environment.TickCount64))) return;
            if (WiperAnswered(Environment.TickCount64)) WiperStep();   // else a press is still being answered: Poll goes on
        }

        // Buses whose wiper switch is one variable that the wiper keys step through (the others have three on / off switches)
        private static readonly Sw[] WiperSwitches =
        {
            new Sw { Var = "C2_CP_Scheibenwischerstufe_pos", Pos = new[] { 0.0, 2, 3, 4 }, Up = "kw_wipermode_up", Down = "kw_wipermode_up" },   // C2 Family (1 = rain sensor); the key runs up and down again
            new Sw { Var = "cockpit_indicatorStalk_Wiper_rot", Pos = new[] { 0.0, 1, 2, 3 }, Up = "kw_wipermode_up", Down = "cp_wischer_intervall_toggle" },   // London buses
            new Sw { Var = "wiper_mode_count", Pos = new[] { 0.0, 1, 2, 3 }, Up = "kw_wipermode_up", Down = "cp_wischer_intervall_toggle" },   // Renown
            new Sw { Var = "Wipermode", Pos = new[] { 0.0, 1, 2, 3 }, Up = "kw_wipermode_up", Down = "cp_wischer_intervall_toggle" },   // Enviro, Urbino
            new Sw { Var = "cockpit_wischer_drehschalter_mode", Pos = new[] { 0.0, 1, 2, 3 }, Up = "kw_wipermode_up", Down = "cp_wischer_intervall_toggle" },  // VDV dashboard
        };
        // Lion's City: the "on" switch counts 0 off, 1 automatic / interval, 2 slow, 3 fast, and its key goes round: 0 1 2 3 0.
        // Any other bus whose "on" switch is seen above 1 is treated the same way.
        private static readonly Sw WiperRound = new Sw { Var = "cp_wischer_einaus_sw", Pos = new[] { 0.0, 1, 2, 3 }, Up = "kw_wipermode_up", Down = "kw_wipermode_up" };
        private bool _wiperCycle;
        // Masterbus Gen 3 (Volvo): the same variable as Enviro and Streetdeck, but -1 interval, 0 off, 1 slow, 2 fast
        private static readonly Sw WiperMinus = new Sw { Var = "Wipermode", Pos = new[] { 0.0, -1, 1, 2 }, Up = "kw_wipermode_up", Down = "cp_wischer_intervall_toggle" };
        private bool? _wiperMinus;       // seen: the variable went to -1 (true) or to 3 (false)
        private bool WiperBelowZero => _wiperMinus ?? (_light != null && _light.Var == "cp_lightswitch_rot" && Has("exteriorLightSwitchState") && !Has("kneel_mode"));   // the pack's Volvo and Streetdeck list the same names; the light switch in use tells them apart
        private bool _wiperDead;             // the bus has such a variable but does not use it
        private double _wiperBefore = double.NaN;
        private int _wiperSilent;
        private Sw? _wiperScript;            // worked out from the bus's script (OmsiWipers)
        private OmsiWipers? _wip;            // every position of its wiper switches, also from the script
        private int _wipAt = -1, _wipTo = -1, _wipMisses, _wipSteps;
        private long _wipSentAt;
        private bool WipFits(int s)
        {
            for (int k = 0; k < _wip!.Vars.Count; k++) if (Has(_wip.Vars[k]) && Math.Abs(Raw(_wip.Vars[k]) - _wip.States[s].Sw[k]) > 0.06) return false;
            return true;
        }
        private bool WipSeen => _wip!.Vars.Exists(Has);
        private int WipWhere()
        {
            if (_wipAt >= 0 && WipFits(_wipAt)) return _wipAt;
            for (int s = 0; s < _wip!.States.Count; s++) if (WipFits(s)) return s;
            return -1;
        }
        /// <summary>One key further towards the wanted position; false: this bus's wipers are not known from its script.</summary>
        private bool WipStep(long now)
        {
            if (_wip == null) return false;
            if (_wipTo >= 0)
            {
                bool there = WipSeen && WipFits(_wipTo) && !WipFits(_wipAt);
                if (now - _wipSentAt < (there ? 60 : WipSeen ? AnswerMs : 200)) return true;
                int was = _wipAt;
                _wipAt = _wipTo; _wipTo = -1;
                int at = WipSeen ? WipWhere() : _wipAt;
                if (at == was && WipSeen && Powered) _wipMisses++; else _wipMisses = 0;
                _wipAt = at;
            }
            else if (_wiperWant >= 0 && now < _wiperCheckAt) return true;      // a key sent before the script was worked out is still on its way
            else _wipAt = WipWhere();
            if (_wipMisses >= 3 || _wipAt < 0)
            {
                Log.Write("OMSI: the wipers do not behave as the bus's script says" + (_wipAt < 0 ? " (" + string.Join(", ", _wip.Vars.ConvertAll(v => v + "=" + Raw(v).ToString("0.##", CultureInfo.InvariantCulture))) + ")" : ""));
                _wip = null; return false;
            }
            if (_wiperWant < 0) return true;
            _planKeys ??= new HashSet<string>(AskedKeys(), StringComparer.OrdinalIgnoreCase);
            var way = _wip.Route(_wipAt, _wiperWant, k => _planKeys.Count == 0 || _planKeys.Contains(k));
            if (way == null) { _wip = null; return false; }
            if (way.Count == 0 || ++_wipSteps > 12) { _wiperWant = -1; return true; }
            _wipTo = way[0].To; _wipSentAt = now;
            Send("T:" + way[0].Key);
            return true;
        }
        private Sw? WiperSwitch
        {
            get
            {
                if (Lion || _wiperCycle) return WiperRound;
                if (_wiperDead) return null;
                if (_wiperScript != null) return _wiperScript;
                if (Has("Wipermode") && WiperBelowZero) return WiperMinus;
                foreach (var x in WiperSwitches)
                    if (Has(x.Var) && (x.Var != "cockpit_wischer_drehschalter_mode" || Has("cp_nebel_targeton"))) return x;
                return null;
            }
        }

        private long _wiperAnswerAt;
        private double _wiperBatchTo = -1;   // several presses were sent at once: where they should lead
        private bool WiperAnswered(long now)
        {
            if (now >= _wiperCheckAt) return true;
            if (_wiperAnswerAt == 0)
            {
                var sw = WiperSwitch;
                if (sw != null && _wiperBatchTo >= 0) return Math.Abs(Raw(sw.Var) - _wiperBatchTo) < 0.01;
                bool done = sw != null ? !double.IsNaN(_wiperBefore) && Math.Abs(Raw(sw.Var) - _wiperBefore) > 0.01
                                       : WiperTogglesDone;
                if (done) _wiperAnswerAt = now;
            }
            return _wiperAnswerAt != 0 && now - _wiperAnswerAt >= SettleMs;
        }
        /// <summary>The three wiper switches are where the last press should have put them.</summary>
        private bool WiperTogglesDone => V("cp_wischer_einaus_sw") > 0.5 == _wSentOn && V("cp_wischer_intervall_sw") > 0.5 == _wSentIv && V("cp_wischer_schnell_sw") > 0.5 == _wSentFast;
        private bool _wSentOn, _wSentIv, _wSentFast;

        private void WiperStep()
        {
            var sw = WiperSwitch;
            if (sw != null)
            {
                double x = Raw(sw.Var);
                _wiperBatchTo = -1;
                // "faster" from the second stage went to off instead of a third one: the stages are -1, 0, 1, 2
                if (sw.Var == "Wipermode" && sw != WiperMinus && Math.Abs(_wiperBefore - 2) < 0.1 && _wiperWant == 3 && Math.Abs(x) < 0.1)
                {
                    _wiperMinus = true; _wiperBefore = double.NaN;
                    Log.Write("OMSI: the wiper stages of this bus are interval -1, off 0, slow 1, fast 2");
                    WiperStep();
                    return;
                }
                if (!double.IsNaN(_wiperBefore)) _wiperSilent = Math.Abs(x - _wiperBefore) > 0.01 ? 0 : _wiperSilent + 1;
                _wiperBefore = double.NaN;
                double target = sw.Pos[_wiperWant];
                if (Math.Abs(x - target) < 0.1) { _wiperWant = -1; return; }
                if (_wiperSilent >= 2 && Has("cp_wischer_einaus_sw")) { _wiperDead = true; _wiperTries = 0; }   // use the three switches
                else
                {
                    if (_wiperSilent >= 2 || ++_wiperTries > 9) { Log.Write($"OMSI: wipers did not reach position {_wiperWant} ({sw.Var} = {x})"); _wiperWant = -1; return; }
                    _wiperBefore = x;
                    if (sw == WiperRound)
                    {
                        int n = ((int)Math.Round(target - x) + 4) % 4;
                        for (int i = 0; i < n; i++) Send("T:" + sw.Up);
                        _wiperBatchTo = target; _wiperCheckAt = Environment.TickCount64 + AnswerMs + 100 * n; _wiperAnswerAt = 0;
                        return;
                    }
                    Send("T:" + (target > x ? sw.Up : sw.Down));
                    _wiperCheckAt = Environment.TickCount64 + AnswerMs; _wiperAnswerAt = 0;
                    return;
                }
            }
            bool on = V("cp_wischer_einaus_sw") > 0.5, iv = V("cp_wischer_intervall_sw") > 0.5, fast = V("cp_wischer_schnell_sw") > 0.5;
            bool wantOn = _wiperWant >= 2, wantIv = _wiperWant == 1;
            bool wantFast = _wiperWant == 3 && (Has("cp_wischer_schnell_sw") || !Has("cp_wischer_einaus_sw"));   // some buses have one speed
            if (on == wantOn && iv == wantIv && fast == wantFast) { _wiperWant = -1; return; }
            _wSentOn = wantOn; _wSentIv = on != wantOn ? iv : wantIv; _wSentFast = wantFast;
            if (++_wiperTries > 4) { Log.Write($"OMSI: wipers did not reach position {_wiperWant}"); _wiperWant = -1; return; }
            if (fast != wantFast) { Send("T:cp_wischer_schnell_toggle"); Flip("cp_wischer_schnell_sw"); }
            if (on != wantOn) { Send("T:kw_wipermode_up"); Flip("cp_wischer_einaus_sw"); }
            else if (iv != wantIv) { Send("T:cp_wischer_intervall_toggle"); Flip("cp_wischer_intervall_sw"); }   // the interval switch works with the wipers off
            _wiperCheckAt = Environment.TickCount64 + AnswerMs; _wiperAnswerAt = 0;
        }

        public void ReleaseAll()
        {
            if (!_connected) return;
            Send("H:horn:0");
            foreach (var kv in _cpDown) Send("H:" + kv.Value + ":0");
            _cpDown.Clear();
            if (_flashOn) Flash(false);
        }

        // ------------------------------------------------------------------ state
        public void Poll()
        {
            long now = Environment.TickCount64;
            if (!_cfg().OmsiEnabled) { Close(); SetConnected(false); return; }
            if (_rx == null && now >= _openRetry)
            {
                try { _rx = new UdpClient(new IPEndPoint(IPAddress.Loopback, StatePort)); _listenAt = now; }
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
            if (!c && _connected) Pause(now);
            else if (c && !Undecided(now)) SetConnected(true);

            // in the order of their times, also when several are due at once (the PC was busy): never "let go" before "press"
            while (true)
            {
                int k = -1;
                for (int i = 0; i < _later.Count; i++)
                    if (now >= _later[i].At && (k < 0 || _later[i].At < _later[k].At)) k = i;
                if (k < 0) break;
                string cmd = _later[k].Cmd;
                _later.RemoveAt(k);
                if (cmd.StartsWith("W:", StringComparison.Ordinal)) WatchKey(cmd.Substring(2));
                else Send(cmd);
            }
            PlanPoll(now);
            CockpitPoll(now);
            TwinPoll(now);
            LearnDoors(now);
            LearnLeaf1(now);
            if (_wip != null && WipStep(now)) { }
            else if (WiperAnswered(now)) { if (_wiperWant >= 0) WiperStep(); else _wiperBefore = double.NaN; }
            RetarderProbeStep(now);
            if ((_lightWant >= 0 || _lightBefore != null) && LightAnswered(now)) { if (_lightWant >= 0) LightStep(); else _lightBefore = null; }
            if ((_frontWant >= 0 || _rearWant >= 0) && FogAnswered(now)) FogStep();
            LeafWatch(now);
            StopBrakeRelease(now);
            BrakeWatch(now);
            SepWatch(now);
            StopWhen(now);
            CloseCheck(now);
            KneelCheck(now);
            KneelPairCheck(now);
            ConectoCheck(now);
            SplitCheck(now);
            HighCheck(now);
            FogLampCheck(now);
            WiperStopFix(now);
            BlindCheck(now);
            DoorCheck(now);
            FollowStop(now);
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
                _blinkResendAt = now + 700;
                BlinkKey(_blinkHeld);
            }
            if (_flashOffAt != 0 && now >= _flashOffAt) { _flashOffAt = 0; Flash(false); }
        }

        private long _blinkFrom, _blinkSeen;
        /// <summary>About 85 flashes a minute, starting lit when a signal is switched on.</summary>
        private bool BlinkPhase(long now)
        {
            if (now - _blinkSeen > 500) _blinkFrom = now;
            _blinkSeen = now;
            return (now - _blinkFrom) % 700 < 350;
        }

        private void Parse(string msg, long now)
        {
            if (!msg.StartsWith("OSBO1", StringComparison.Ordinal)) return;
            for (int d = 0; d < 8; d++) _doorPrev[d] = Leaf(d);
            // only what the bus has: a variable that is no longer sent (another bus) reads 0 again
            _v.Clear(); _has.Clear();
            string maker = "", model = "";
            foreach (var part in msg.Split(';'))
            {
                int i = part.IndexOf('=');
                if (part.Length > 0 && part[0] == '@')
                {
                    // the bus's name (openOMSI tells it)
                    if (part.StartsWith("@maker=", StringComparison.Ordinal)) maker = part.Substring(7);
                    else if (part.StartsWith("@model=", StringComparison.Ordinal)) model = part.Substring(7);
                    continue;
                }
                if (i > 0 && double.TryParse(part.Substring(i + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out double x))
                {
                    string name = part.Substring(0, i);
                    _v[name] = x;
                    _has.Add(name);
                    if (x != 0) _nonZero.Add(name);
                }
            }
            if (_v.TryGetValue("vdv_lichtschalter_rot_mode", out double vk) && vk < -0.25) _knobAuto = true;
            // the C2 Family has its own signal lever and hazard switch: give them the usual names
            if (_v.TryGetValue("C2_CP_Blinkerhebel_pos", out double lever) && !_v.ContainsKey("lights_sw_blinker"))
            {
                _v["lights_sw_blinker"] = lever < -0.5 ? 1 : lever > 0.5 ? 2 : 0;
                _has.Add("lights_sw_blinker");
                _nonZero.Add("lights_sw_blinker");
            }
            if (_v.TryGetValue("C2_CP_Blinker_warn", out double warn) && !_v.ContainsKey("lights_sw_warnblinker"))
            {
                _v["lights_sw_warnblinker"] = warn > 0.5 ? 1 : 0;
                _has.Add("lights_sw_warnblinker");
                _nonZero.Add("lights_sw_warnblinker");
            }
            BusChanged(now);
            if (_pausedBus == null) FindBus(maker, model, now);
            foreach (string name in _nonZero) if (_live.Add(name)) Log.Write("OMSI: the bus has " + name);
            _nonZero.Clear();
            long quiet = now - Math.Max(_lastRx, _listenAt);
            _lastRx = now;
            long frames = (long)Raw("frames");
            // the game was started (again): it counts from 0, and nothing came from it for a while
            if (frames < _frames - 100 || (frames == 0 && quiet > 3000)) { _restarted = true; PluginStarted?.Invoke(); }
            if (frames != _frames) { _frames = frames; _lastFrameAt = now; }

            int blinker = (int)Math.Round(V("lights_sw_blinker"));
            bool hz = V("lights_sw_warnblinker") > 0.5;
            PowerPoll(now);
            if (_plan != null && !_flashOn && _planWay == null) Locate();
            int light = LightLevel;
            if (Raw("cp_wischer_einaus_sw") > 1.5) _wiperCycle = true;
            bool wOn = V("cp_wischer_einaus_sw") > 0.5, wIv = V("cp_wischer_intervall_sw") > 0.5, wFast = V("cp_wischer_schnell_sw") > 0.5;
            if (_wip != null)
            {
                int ws0 = _wipTo >= 0 ? _wipTo : WipWhere(), wl0 = ws0 < 0 ? 0 : _wip.States[ws0].Level;
                wIv = wl0 == 1; wOn = wl0 >= 2; wFast = wl0 == 3;
            }
            else if (WiperSwitch is Sw ws)
            {
                double wr = Raw(ws.Var);
                if (ws.Var == "Wipermode") { if (wr < -0.5) _wiperMinus = true; else if (Math.Abs(wr - 3) < 0.1) _wiperMinus = false; }
                int wl = ws == WiperMinus ? (wr > 3.5 ? 2 : ws.Level(wr)) : wr < 0.5 ? 0 : Math.Max(1, ws.Level(Raw(ws.Var)));
                wIv = wl == 1; wOn = wl >= 2; wFast = wl == 3;
            }
            // selector: the gear button lamps (0.7 = lit, 1 = being pressed), else what the app last pressed;
            // the gear number from antrieb_getr_gang (most buses, manual ones too) when the bus reports it
            bool lamps = Live("cockpit_gangR") || Live("cockpit_gang3") || Live("cockpit_gangD") || Live("cockpit_gangN");
            int actual = (int)Math.Round(Raw("antrieb_getr_gang"));
            int sel = Raw("cockpit_gangR") > 0.5 ? -1 : Raw("cockpit_gang3") > 0.5 || Raw("cockpit_gangD") > 0.5 || Raw("cockpit_gang2") > 0.5 || Raw("cockpit_gang1") > 0.5 ? 1
                    : Raw("cockpit_gangN") > 0.5 || Lion ? 0 : GearKnown && actual != 0 ? Math.Sign(actual) : _gearBelief;   // no lamp lit (or another name): what was last pressed
            // the selector itself, where the bus's script told which variable it is
            if (_cp?.GearVar is string gv && Has(gv) && _cp.GearValue.TryGetValue(MathF.Round((float)Raw(gv), 1), out int told)) { sel = told; lamps = _selKnown = true; }
            // the usual count (0 R, 1 N, from 2 on D) on buses without lamps the app knows
            else if (!lamps && _file != null && _file.Triggers.Contains("automatic_D") && Live("antrieb_getr_gangwahl")) { double w = Raw("antrieb_getr_gangwahl"); sel = w < 0.5 ? -1 : w < 1.5 ? 0 : 1; lamps = _selKnown = true; }
            int gear = !GearKnown ? sel
                     : !lamps ? actual   // manual gearbox: no selector lamp ever came on, the gear is what the driver shifted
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
                // buses that do not report their signal lamps: blink here, never a steady light
                LBlinkerLight = Live("lights_blinker_l") ? Raw("lights_blinker_l") > 0.5 : (blinker == 1 || hz) && BlinkPhase(now),
                RBlinkerLight = Live("lights_blinker_r") ? Raw("lights_blinker_r") > 0.5 : (blinker == 2 || hz) && BlinkPhase(now),
                Hazard = hz,
                LightParking = light >= 1,
                LightLow = light == 2,
                LightHigh = _plan != null && _plan.Highs && Burns(_plan.HighLamp) is bool hb ? hb : Has("C2_CP_Blinkerhebel_licht_pos") ? Math.Abs(Raw("C2_CP_Blinkerhebel_licht_pos")) > 0.5
                          : Has("lichthupe") ? Raw("lichthupe") > 0.5 || Raw("lightswitch_mode") > 2.5 : V("lights_sw_fern") > 0.5,
                Wipers = wOn || wIv,
                WiperLevel = wFast ? 3 : wOn ? 2 : wIv ? 1 : 0,
                Engine = true,
                Gear = gear,
            };
        }

        /// <summary>Forgets everything learnt about a bus: the next one may use other switches.</summary>
        private void ResetBus()
        {
            ForgetTwin();
            // never leave a key pressed: let go now what was still to be let go
            foreach (var l in _later) if (l.Cmd.StartsWith("H:", StringComparison.Ordinal) && l.Cmd.EndsWith(":0", StringComparison.Ordinal)) SendNow(l.Cmd);
            _rearAutoSeen = false; _autoMissAt = _frontPressAt = _kneelReleaseAt = 0; _kneelNeedsBrake = _kneelBrake = false; _kneelState = null; _wiperScript = null; _wip = null; _wipAt = _wipTo = -1; _wipMisses = 0; _powerSeen = -1; _powerWas = _powerTold = false; _powerOffAt = 0; ResetPlan(); ResetCockpit(); FollowStart(); _doorHand.Clear(); _doorAuto.Clear(); _mapKeys.Clear(); _mapRear.Clear(); _mapFront = null; _rearDoorKnown = false; _frontNeeds = null; _askedBefore.Clear(); _frontBrake = false;
            _later.Clear(); _kneelKey = null; _wiperWant = -1; _flashOn = false; _flashOffAt = 0; _blinkOffAt = 0; _blinkHeld = 0;
            _live.Clear(); _belief.Clear(); _gearBelief = 0; _selKnown = false; _rtLevel = 0; _kneelBelief = false; _rtKind = null; _rtProbe = -1; _rtProbeStartPending = false; _light = null; _lightBlind = false; _lightBatchTo = -100; _lightStepsSure = _lightLampStuck = false; _lightDead.Clear(); _knobAuto = _knobDead = false; _lightNoMove = 0; _lightSawLow = false; _blindCheckAt = 0; _highWant = -1; _highByVar = false; _rearKeyWorks = false; _wiperCycle = false; _wiperMinus = null; _washed = false; _wiperStalk = -1; _wiperStopAt = 0; _lightWant = -1; _lightBefore = null; _lightBelief = 0; _rearFogBelief = false; _frontWant = _rearWant = -1; _fogDead.Clear(); _fogChecked.Clear(); _fogDark.Clear(); _fogLampAt = 0; _file = null; _name = ("", ""); _fileFor = "?"; _wiperDead = false; _wiperBefore = double.NaN; _kneelCheckAt = 0; _frontCloseKey = _noRearDoor = false; _frontCheckAt = _rearCheckAt = _brakeCheckAt = 0; _aftNoBrake = false; _rearAuto = null; _autoCloseKey = false; _autoCheckAt = _closeCheckAt = 0; _autoKeys = null; _stopOpen = false; _stopReleaseUntil = 0; _brakeOffAt = _shutSince = _brakePressAt = _gasSince = 0; _brakeOurs = false; _gasTries = 0; _stop = null; _aftMiss = 0; _sepOurs = false; _sepAt = _shutSince2 = _stopWhenAt = 0; _brakeOnTries = 0; _swDead = false; _closeWatch.Clear();
            _rearSeen = _stopFront = _by20h = _frontSplit = _frontTogether = false; _splitCheckUntil = _splitSeenAt = _splitStopAt = 0; _conectoBrakeAt = _conectoKneelAt = 0;
            _leaf1Rear = _leaf1Front = false; _leaf1Since = 0;
            _keyLeaves.Clear(); _keyWatch.Clear(); _keyExits.Clear(); _doorAftIsBrake = false; _stopKeys.Clear();   // the next bus may use other variables
            for (int i = 0; i < 8; i++) _stopBefore[i] = false;
        }
        private readonly List<string> _nonZero = new List<string>();
        // ---------------------------------------------------------------- the bus's own files
        /// <summary>The buses installed in the game (null: not read yet).</summary>
        internal Func<OmsiBuses?> Buses = () => null;
        public Func<List<string>> AskedVars = () => new List<string>();
        private OmsiBus? _file;          // the files of the bus being driven; null = not known, then everything is found out by trying
        private string _fileFor = "?";
        /// <summary>A bus is being driven whose files the app has not read (a new add-on, for example).</summary>
        public bool UnknownBus => _connected && _file == null && _has.Count >= 5;
        private (string Maker, string Model) _name = ("", "");
        /// <summary>The bus being driven, as the game (openOMSI) or its files name it; empty when that is not certain.</summary>
        public (string Brand, string Name) BusName
        {
            get
            {
                if (!_connected) return ("", "");
                string b = _name.Maker.Trim(), m = _name.Model.Trim();
                return m.StartsWith(b, StringComparison.OrdinalIgnoreCase) ? ("", m) : (b, m);      // "MAN" + "MAN NL 263"
            }
        }
        private (OmsiBus?, string?, string?, bool) _restartFor;
        /// <summary>The game runs with an older plugin list that lacks a control of this bus: it has to be started once more.</summary>
        public bool RestartNeeded
        {
            get
            {
                string? had = GameLocator.OmsiLoadedOpl, next = GameLocator.OmsiNextOpl;
                var f = _file;
                if (!_connected || f == null || had == null || next == null) return false;
                if (ReferenceEquals(_restartFor.Item1, f) && ReferenceEquals(_restartFor.Item2, had) && ReferenceEquals(_restartFor.Item3, next)) return _restartFor.Item4;
                bool New(string section, IEnumerable<string> names)
                {
                    var a = GameLocator.OplNames(had, section); var b = GameLocator.OplNames(next, section);
                    foreach (string n in names) if (!a.Contains(n) && b.Contains(n)) return true;
                    return false;
                }
                var keys = new List<string>(f.KneelKeys); keys.AddRange(f.LightKeys); keys.AddRange(f.WiperKeys); keys.AddRange(f.CockpitKeys);
                foreach (var l in new[] { f.FrontFog, f.RearFog }) foreach (var s in l.Steps) if (!string.IsNullOrEmpty(s.Trigger)) keys.Add(s.Trigger!);
                var vars = new List<string>(f.StopVars.Keys); vars.AddRange(f.DoorNeeds); vars.AddRange(f.LightSwitches); vars.AddRange(f.WiperVars);
                bool r = New("[triggers]", keys) || New("[varlist]", vars);
                _restartFor = (f, had, next, r);
                return r;
            }
        }
        private long _fileAt, _resumedAt = -100000;
        private string _toldFor = "";
        private void FindBus(string maker, string model, long now)
        {
            var all = Buses();
            string key = maker + "|" + model + "|" + _has.Count + "|" + (all == null ? 0 : all.List.Count);
            if (key != _fileFor) { _fileFor = key; _name = (maker, model); _fileAt = now + 600; if (_plan == null && all != null && all.List.Count > 0 && _file == null) _planUntil = now + 5000; return; }   // wait until the list stands still
            if (_fileAt == 0 || now < _fileAt) return;
            _fileAt = 0;
            var had = _file;
            _file = null;
            if (all == null || all.List.Count == 0 || _has.Count < 5) return;
            try { _file = all.Find(maker, model, _has, AskedVars(), out _name); } catch (Exception ex) { Log.Write("OMSI: " + ex.Message); }
            string told = maker + "|" + model;
            if (had != null && _file != null && !string.Equals(had.File, _file.File, StringComparison.OrdinalIgnoreCase)
                && ((told.Length > 1 && _toldFor.Length > 1 && told != _toldFor) || now - _resumedAt < 6000))
            {
                // Two models of one family (short and long, two and three doors) have the same variables, so it looked like the same
                // bus. What was learnt about the other one does not hold here.
                _resumedAt = -100000;
                Log.Write("OMSI: another bus of the same family");
                if (_connected) SetConnected(false); else ResetBus();
                return;      // (it is connected and looked up anew)
            }
            _toldFor = told;
            if (_file != null && !ReferenceEquals(_file.FrontFog, had?.FrontFog)) { _fogDead.Clear(); _fogChecked.Clear(); _fogDark.Clear(); }
            if (_file != null)
                Log.Write("OMSI: this bus is " + (_name.Maker + " " + _name.Model).Trim() + " (" + System.IO.Path.GetFileName(_file.File) + ") - front fog: " + (_file.FrontFog.Steps.Count == 0 ? _file.FrontFog.Seen ? "?" : "none" : string.Join(", ", _file.FrontFog.Steps))
                          + "; rear fog: " + (_file.RearFog.Steps.Count == 0 ? _file.RearFog.Seen ? "?" : "none" : string.Join(", ", _file.RearFog.Steps)));
            else Log.Write("OMSI: the files of this bus (" + (maker + " " + model).Trim() + ") are not known, its controls are found by trying");
            if (_file != null) Log.Write("OMSI: kneeling keys: " + string.Join(", ", new HashSet<string>(new List<string>(_file.KneelKeys) { string.Join(", ", Array.FindAll(KneelKeys, _file.Triggers.Contains)) }, StringComparer.OrdinalIgnoreCase)));
        }
        /// <summary>The bus has this key (true as well when its files are not known).</summary>
        private bool HasKey(string trigger) => _file == null || _file.Triggers.Contains(trigger);

        // The variables of the bus being driven: another list = another bus. openOMSI can change the bus without a pause, and
        // the plugin goes on naming a variable for 2 s, so right after a change the list holds both buses' variables.
        private HashSet<string> _bus = new HashSet<string>(StringComparer.Ordinal), _busNew = new HashSet<string>(StringComparer.Ordinal);
        private long _busNewAt;
        private void BusChanged(long now)
        {
            if (_pausedBus != null || _has.SetEquals(_bus)) { _busNew.Clear(); return; }
            // while a bus is loading, the first messages may name only a part of its variables
            if (!_connected || (now - _connectedAt < 2500 && _has.IsSupersetOf(_bus)))
            {
                _bus = new HashSet<string>(_has, StringComparer.Ordinal);
                _busNew.Clear();
                return;
            }
            if (!_has.SetEquals(_busNew)) { _busNew = new HashSet<string>(_has, StringComparer.Ordinal); _busNewAt = now; }
            if (now - _busNewAt < (_bus.Count == 0 ? 0 : _has.IsSupersetOf(_bus) ? 3000 : 150)) return;
            bool another = _bus.Count > 0 && _connected;
            _bus = new HashSet<string>(_has, StringComparer.Ordinal);
            _busNew.Clear();
            if (another) { Log.Write("OMSI: another bus"); SetConnected(false); }   // Poll connects again: the stalk is synced anew
        }

        // The game stands still for a few seconds (loading, a menu, a window in front of it): the same bus goes on afterwards, so
        // everything known about it stays - which doors the stalk opened above all.
        private HashSet<string>? _pausedBus;
        private (string, string) _pausedName;
        private long _pausedAt, _backAt;
        private void Pause(long now)
        {
            var bus = new HashSet<string>(_bus, StringComparer.Ordinal); var name = _name;
            foreach (var l in _later) if (l.Cmd.StartsWith("H:", StringComparison.Ordinal) && l.Cmd.EndsWith(":0", StringComparison.Ordinal)) SendNow(l.Cmd);
            _later.Clear();
            foreach (var kv in _cpDown) SendNow("H:" + kv.Value + ":0");
            _cpDown.Clear();
            _connected = false; _pausedBus = bus; _pausedName = name; _pausedAt = now; _backAt = 0;
            Log.Write("OMSI 2: not driving");
            ConnectionChanged?.Invoke(false);
        }
        /// <summary>The game talks again: wait a moment until it is clear whether it is the same bus.</summary>
        private bool Undecided(long now)
        {
            if (_connected || _pausedBus == null) return false;
            if (_backAt == 0) _backAt = now;
            bool same = _has.SetEquals(_pausedBus) && now - _pausedAt < 600000;
            if (!same && now - _backAt < 2500) return true;
            bool forget = !same || _restarted;
            _pausedBus = null; _restarted = false;
            if (forget) { ResetBus(); return false; }
            _bus = new HashSet<string>(_has, StringComparer.Ordinal); _busNew.Clear();
            _connected = true; _connectedAt = _resumedAt = now;
            _closeWatch.Clear();
            Log.Write("OMSI 2: driving on with the same bus");
            ConnectionChanged?.Invoke(true);
            return true;
        }
        private bool _restarted;

        private void SetConnected(bool c)
        {
            if (c == _connected) return;
            _connected = c;
            if (c) _connectedAt = Environment.TickCount64;
            if (!c) { _pausedBus = null; ResetBus(); }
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
