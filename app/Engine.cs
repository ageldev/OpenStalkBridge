using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenStalkBridge
{
    /// <summary>
    /// Turns confirmed stalk switch changes into game inputs.
    /// Stateful functions (indicators, lights, gears, retarder, beacon) are closed-loop: the engine pulses the
    /// game control and checks telemetry until the game state matches the stalk, with a retry limit.
    /// Runs entirely on the UI thread (ButtonEvent + Tick).
    /// </summary>
    public sealed class Engine
    {
        private enum Side { Off, Left, Right }

        private readonly IGameLink _game;
        private AppConfig _cfg;
        private TeleSnapshot _t;

        // debounce
        private readonly Dictionary<int, (bool State, long Since)> _raw = new Dictionary<int, (bool, long)>();
        private readonly HashSet<int> _confirmed = new HashSet<int>();

        // holds (ref-counted per input name)
        private readonly Dictionary<string, int> _holds = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly HashSet<string> _heldKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // repeat (cruise +/-)
        private readonly Dictionary<int, (string Input, long Next)> _repeats = new Dictionary<int, (string, long)>();

        // indicator
        private Side _indTarget = Side.Off;
        private bool _indEnforce;
        private int _indTries;
        private long _indCooldown;
        private readonly long[] _indPressAt = new long[3];
        private long? _comfortOffAt;
        private readonly HashSet<int> _indicatorButtonsDown = new HashSet<int>();

        // lights
        private int _lightTarget = -1;
        private bool _lightEnforce;
        private int _lightTries;
        private long _lightCooldown;

        // gear
        private int _gearTarget; // 1 D, 0 N, -1 R
        private bool _gearEnforce, _parkPending, _releasePbPending;
        private int _gearTries;
        private long _gearCooldown;

        // headlight flash (strobe; "once" is kept for old configs)
        private long? _flashOnceOffAt;
        private bool _flasherActive, _flasherOn;
        private long _flasherNext;
        private bool _flashSetByUs;

        // beacon
        private bool _beaconTarget, _beaconEnforce;
        private int _beaconTries;
        private long _beaconCooldown;

        // retarder
        private int _retTarget;
        private bool _retEnforce;
        private int _retTries;
        private long _retCooldown, _retSentAt = -10000;
        private int _retSent = -1;

        // ETS2 / ATS: where the stalk last put these, -1 = not used yet. Another truck gets the same.
        private int _posWiper = -1, _posRetarder = -1, _posEngineBrake = -1;

        /// <summary>The bus functions whose keys differ from bus to bus -> their name in OmsiCockpit.</summary>
        internal static readonly Dictionary<Fn, string> BusCockpit = new Dictionary<Fn, string>
        {
            [Fn.BusCabinLight] = "cabin", [Fn.BusCabinStep] = "cabinstep", [Fn.BusDriverLight] = "driverlight", [Fn.BusMirrorHeat] = "mirror", [Fn.BusFan] = "fan", [Fn.BusAircon] = "aircon",
            [Fn.BusBlindDown] = "blinddown", [Fn.BusBlindUp] = "blindup", [Fn.BusCruiseToggle] = "cruise", [Fn.BusCruiseUp] = "cruiseup", [Fn.BusCruiseDown] = "cruisedown", [Fn.BusCruiseOff] = "cruiseoff",
            [Fn.BusLimiter] = "limiter", [Fn.BusRetarderToggle] = "retarder", [Fn.BusRetarderUp] = "retarderup", [Fn.BusRetarderDown] = "retarderdown", [Fn.BusStopBrake] = "stopbrake", [Fn.BusAsr] = "asr",
            [Fn.BusRaise] = "raise", [Fn.BusLower] = "lower", [Fn.BusArticulation] = "articulation", [Fn.BusEngine] = "engine", [Fn.BusPower] = "power", [Fn.BusNextStop] = "nextstop",
        };

        // engine brake
        private const int EbMax = 3, EbSweep = 5;
        private int _ebTarget;
        private int _ebAt = -1;         // stage the game is at, counted from the presses sent; -1 = not known
        private int _ebDowns;           // "decrease" presses still to send to be sure it is off
        private bool _ebEnforce, _ebLastUp, _ebSeen;
        private long _ebNext;
        private string _ebTruck = "";

        // wipers
        private int _wiperAssumed;
        private long? _mistReturnAt;
        private bool _mistHeld;

        // speed-limit cruise
        public bool SpeedLimitMode { get; private set; }
        public string SpeedLimitStatus { get; private set; } = "off";
        /// <summary>off | on | waitCruise | noLimit | paused | stopped | active (UI translates it).</summary>
        public string SpeedLimitCode { get; private set; } = "off";
        public double SpeedLimitValue { get; private set; }
        public double SpeedLimitCruise { get; private set; }

        private void SetSl(string code, string text)
        {
            SpeedLimitCode = code;
            SpeedLimitStatus = text;
        }
        private long _slNext;
        private double _slLastLimit = -1;
        private bool _slSuspended, _slVerify;
        private double _slCcAtSend;
        private int _slStuck;

        // sync-on-connect
        private long? _syncAt;
        private int _carSession;   // BeamNG: last car spawn / reset seen
        // The MOZA stalk only pulses a gear position when the lever arrives there, so "where is the lever now"
        // is the last gear pulse seen. Before the first one the lever is taken to be in its rest position, D.
        private int _stalkGear = 1;
        private bool _stalkPark, _stalkGearSeen;
        private long _carSessionLogAt;

        /// <summary>Raised for every confirmed (debounced) button change.</summary>
        public event Action<int, bool>? ConfirmedButton;

        public Engine(IGameLink game, AppConfig cfg)
        {
            _game = game;
            _cfg = cfg;
        }

        public void UpdateConfig(AppConfig cfg) => _cfg = cfg;

        public IReadOnlyCollection<int> ConfirmedButtons => _confirmed;

        private bool CruiseActive => _t.Valid && _t.Cruise > 0.3;

        /// <summary>True when the plugin registered this game control (so a direct-state control can be used).</summary>
        private bool GameHas(string name) => !string.IsNullOrEmpty(name) && Array.IndexOf(_game.PluginInputs, name) >= 0
            && Array.IndexOf(_game.RejectedControls.Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries), name) < 0;

        // =========================================================================================
        // Input from the HID reader (raw) -> debounce -> handlers
        // =========================================================================================

        public void RawButton(int button, bool down)
        {
            _raw[button] = (down, Environment.TickCount64);
            if (_cfg.DebounceMs <= 0) Confirm(button, down, Environment.TickCount64);
        }

        private sealed class Gesture
        {
            public long DownAt;
            public bool LongFired;
            public bool DoubleActive;
            public long TapPendingUntil;
        }

        private readonly Dictionary<int, Gesture> _gest = new Dictionary<int, Gesture>();

        /// <summary>The stalk layout of the game that is connected now (each game has its own).</summary>
        private List<Binding> Binds => _cfg.BindingsFor(_t.GameId);

        private bool Has(int button, Trigger t)
        {
            foreach (var b in Binds)
                if (b.Button == button && b.Trigger == t && b.Function != Fn.None) return true;
            return false;
        }

        private void RunTrigger(int button, Trigger t, bool down, long now, bool momentary)
        {
            foreach (var b in Binds.ToList())
                if (b.Button == button && b.Trigger == t) Run(b, down, now, button, momentary);
        }

        private void Confirm(int button, bool down, long now)
        {
            if (down ? !_confirmed.Add(button) : !_confirmed.Remove(button)) return; // no change
            ConfirmedButton?.Invoke(button, down);
            if (button == 0) return;
            if (button == _cfg.IndicatorCenterButton
                || Binds.Any(x => x.Button == button && (x.Function == Fn.IndicatorLeft || x.Function == Fn.IndicatorRight)))
                Log.Write($"Signal stalk: button {button} {(down ? "on" : "off")}");   // helps tuning the latch detection
            if (button == _cfg.IndicatorCenterButton && down) OnIndicatorCenter(now);
            if (!_gest.TryGetValue(button, out var g)) _gest[button] = g = new Gesture();

            if (down)
            {
                g.DownAt = now;
                g.LongFired = false;
                g.DoubleActive = false;
                if (g.TapPendingUntil > 0 && now <= g.TapPendingUntil)
                {
                    g.TapPendingUntil = 0;
                    g.DoubleActive = true;
                    RunTrigger(button, Trigger.DoubleTap, true, now, false);
                }
                RunTrigger(button, Trigger.Press, true, now, false);
            }
            else
            {
                RunTrigger(button, Trigger.Press, false, now, false);
                RunTrigger(button, Trigger.Release, true, now, true);
                if (g.DoubleActive)
                {
                    g.DoubleActive = false;
                    RunTrigger(button, Trigger.DoubleTap, false, now, false);
                    return;
                }
                if (g.LongFired)
                {
                    RunTrigger(button, Trigger.LongPress, false, now, false);
                    return;
                }
                if (now - g.DownAt < _cfg.LongPressMs)
                {
                    if (Has(button, Trigger.DoubleTap)) g.TapPendingUntil = now + Math.Max(100, _cfg.DoubleTapMs);
                    else RunTrigger(button, Trigger.Tap, true, now, true);
                }
            }
        }

        private void GestureTick(long now)
        {
            foreach (var kv in _gest)
            {
                int b = kv.Key;
                var g = kv.Value;
                if (_confirmed.Contains(b) && !g.LongFired && !g.DoubleActive &&
                    now - g.DownAt >= _cfg.LongPressMs && Has(b, Trigger.LongPress))
                {
                    g.LongFired = true;
                    RunTrigger(b, Trigger.LongPress, true, now, false);
                }
                if (g.TapPendingUntil > 0 && now > g.TapPendingUntil)
                {
                    g.TapPendingUntil = 0;
                    if (!_confirmed.Contains(b)) RunTrigger(b, Trigger.Tap, true, now, true);
                }
            }
        }

        /// <summary>The function of position p (0 rest .. 3 top) of a control set to mode.</summary>
        private (Fn Func, int Level) StalkMode(string mode, int p, bool rightStalk)
        {
            switch (mode)
            {
                case "gears": return (new[] { Fn.GearDrive, Fn.GearNeutral, Fn.GearReverse, Fn.GearPark }[p], 0);
                case "retarder":
                    // right stalk: "top position = retarder off" turns the order round (top P = off ... rest D = 3)
                    int lvl = rightStalk && _cfg.RetarderTopIsOff ? 3 - p : p;
                    return (Fn.RetarderLevel, lvl);
                case "engbrake":
                    int eb = rightStalk && _cfg.RetarderTopIsOff ? 3 - p : p;   // same order as the retarder
                    return (Fn.EngineBrakeLevel, eb);
                default: return (new[] { Fn.WiperOff, Fn.WiperInt, Fn.WiperLow, Fn.WiperHigh }[p], 0);
            }
        }

        private (Fn Func, int Level) Resolve(Binding b)
        {
            Fn fn = b.Function;
            if (_t.GameId == "beamng")
            {
                // BeamNG has its own stalk layout, so the truck layout options (EU light stalk, retarder lever) do not apply.
                // The fog switch works the fog lights; high beam comes from the light ring (off / low / high).
                if (fn == Fn.HeadlightFlasher && b.Button == 7) return (Fn.RainLight, 0);   // 1.5.0 configs that copied the truck layout
                if (fn == Fn.HighBeamToggle) return (Fn.None, 0);
                if (fn == Fn.HeadlightFlash && _cfg.FlashStyle == "flasher") return (Fn.HeadlightFlasher, 0);
                return (fn, 0);
            }
            if (_t.GameId == "acevo")
            {
                // AC EVO has its own layout (wipers on the right stalk, rain light on the fog switch, flash on both
                // push and pull: see AppConfig.ToAcEvoLayout), so the truck layout options do not apply. The high beam
                // comes from the light ring there; a push toggle got out of step until 1.6 (no direct stages before).
                if (fn == Fn.HighBeamToggle && !_cfg.AcEvo.HasLightStages) return (Fn.None, 0);
                if (fn == Fn.HeadlightFlash && _cfg.AcEvoFlashTriple) return (Fn.HeadlightFlashTriple, 0);   // race style: 3 flashes per pull
                if (fn == Fn.HeadlightFlash && _cfg.FlashStyle == "flasher") return (Fn.HeadlightFlasher, 0);
                // wipers on the right stalk (default) or on the wiper slide switch, as in ETS2/ATS - not both
                bool wiperFn = fn == Fn.WiperMist || fn == Fn.WiperOff || fn == Fn.WiperInt || fn == Fn.WiperLow || fn == Fn.WiperHigh;
                if (wiperFn)
                {
                    bool onSwitch = b.Button >= 14 && b.Button <= 18, onStalk = b.Button >= 19 && b.Button <= 24;
                    if (_cfg.AcEvoWiperControl == "switch" ? onStalk : onSwitch) return (Fn.None, 0);
                }
                return (fn, 0);
            }
            if (_cfg.EuLightLayout)
            {
                if (fn == Fn.HighBeamToggle) fn = Fn.HeadlightFlash;
                else if (fn == Fn.HeadlightFlash) fn = Fn.HighBeamToggle;   // only push / pull swap; a strobe switch stays a strobe
            }
            // "Headlight flash" follows the flash behavior setting
            if (fn == Fn.HeadlightFlash)
                fn = _cfg.FlashStyle == "flasher" ? Fn.HeadlightFlasher : Fn.HeadlightFlash;
            if (_t.GameId != "omsi")   // ETS2 / ATS (OMSI has its own layout for this)
            {
                // the right stalk (where the layout has the gears) and the slide switch (where it has the wipers) each do
                // what Settings says for this game: gears, retarder stages, engine brake stages or wipers. Position 0 = rest / OFF, 3 = top / HI.
                int gp = fn switch { Fn.GearDrive => 0, Fn.GearNeutral => 1, Fn.GearReverse => 2, Fn.GearPark => 3, _ => -1 };
                int wp = fn switch { Fn.WiperOff => 0, Fn.WiperInt => 1, Fn.WiperLow => 2, Fn.WiperHigh => 3, _ => -1 };
                string stalk = _cfg.RightStalkFor(_t.GameId), slide = _cfg.SlideSwitchFor(_t.GameId);
                if (gp >= 0 && stalk != "gears") return StalkMode(stalk, gp, true);
                if (wp >= 0 && slide != "wipers") return StalkMode(slide, wp, false);
                if (fn == Fn.WiperMist && slide != "wipers") return (Fn.None, 0);
            }
            int level = 0;
            if (fn == Fn.RetarderLevel || fn == Fn.EngineBrakeLevel) int.TryParse((b.Param ?? "").Trim(), out level);
            return (fn, level);
        }

        /// <param name="momentary">Release-trigger bindings fire a press without a matching hold.</param>
        private void Run(Binding b, bool down, long now, int button, bool momentary)
        {
            var n = _cfg.Names;
            var (fn, level) = Resolve(b);
            switch (fn)
            {
                case Fn.IndicatorLeft:
                case Fn.IndicatorRight:
                {
                    var side = fn == Fn.IndicatorLeft ? Side.Left : Side.Right;
                    if (down)
                    {
                        if (!momentary) _indicatorButtonsDown.Add(button);
                        _comfortOffAt = null;
                        _indPressAt[(int)side] = now;
                        SetIndicator(side);
                    }
                    else
                    {
                        _indicatorButtonsDown.Remove(button);
                        if (_indTarget != side) break; // already replaced by another position
                        long held = now - _indPressAt[(int)side];
                        if (!momentary && _cfg.IndicatorCenterButton > 0 && _centerSeen)
                        {
                            // The MOZA stalk only pulses the signal button when it latches, so a release says nothing.
                            // Decide by the centre position: back to centre right away = tap, otherwise latched.
                            _indRelease = (side, held < _cfg.ComfortTapMaxMs, now + CenterWindowMs);
                            // The centre report can arrive a moment BEFORE the signal button's release (the HID
                            // report order is not fixed). Then the stalk is already back: decide right now.
                            int c = _cfg.IndicatorCenterButton;
                            if (_confirmed.Contains(c) || _centerDownAt >= _indPressAt[(int)side]) OnIndicatorCenter(now, fromRelease: true);
                            break;
                        }
                        if (ComfortOn && held < _cfg.ComfortTapMaxMs)
                            _comfortOffAt = Math.Max(now, _indPressAt[(int)side] + ComfortMs);
                        else
                            SetIndicator(Side.Off);
                    }
                    break;
                }
                case Fn.IndicatorOff:
                    if (down) { _comfortOffAt = null; SetIndicator(Side.Off); }
                    break;

                case Fn.HighBeamToggle:
                    if (down) ToggleHighBeam(now);
                    break;
                case Fn.HeadlightFlash:
                    if (momentary) { if (down) _game.Pulse(n.Flash); }
                    else Hold(n.Flash, down);
                    if (down) _flashButtons.Add(button); else _flashButtons.Remove(button);
                    break;

                case Fn.HeadlightFlashOnce:
                    if (down) FlashOnce(now);
                    break;
                case Fn.HeadlightFlashTriple:
                    // AC EVO: the game's own "Flashing Lights" key flashes race style by itself
                    if (down && _t.GameId == "acevo") _game.Pulse(AcEvoLink.FlashLightsInput);
                    break;
                case Fn.HeadlightFlasher:
                    if (momentary) { if (down) FlashOnce(now); }
                    else if (down) { _flasherActive = true; _flasherOn = false; _flasherNext = now; }
                    else StopFlasher();
                    break;

                case Fn.LightsOff: if (down) SetLights(0); break;
                case Fn.LightsParking: if (down) SetLights(1); break;
                case Fn.LightsLow: if (down) SetLights(2); break;

                case Fn.SpeedLimitCruiseToggle:
                    if (down) ToggleSpeedLimitMode();
                    break;

                case Fn.CruiseToggle: if (down) _game.Pulse(n.Cruise); break;
                case Fn.CruiseOn:
                    if (down && !CruiseActive) _game.Pulse(n.Cruise);
                    break;
                case Fn.CruiseOff:
                    if (down && CruiseActive) _game.Pulse(n.Cruise);
                    break;
                case Fn.CruiseSetMinus:
                case Fn.CruiseResPlus:
                {
                    bool plus = fn == Fn.CruiseResPlus;
                    if (!down) { _repeats.Remove(button); break; }
                    if (!CruiseActive)
                    {
                        // off: SET takes the current speed, RES resumes the last set speed
                        _game.Pulse(plus ? n.CruiseResume : n.Cruise);
                        break;
                    }
                    string input = plus ? n.CruiseInc : n.CruiseDec;
                    _game.Pulse(input);
                    if (!momentary) _repeats[button] = (input, now + _cfg.CruiseRepeatDelayMs);
                    if (SpeedLimitMode && _cfg.ManualCruisePausesAuto && !_slSuspended)
                    {
                        _slSuspended = true;
                        SetSl("paused", "paused (manual change) until the limit changes");
                    }
                    break;
                }
                case Fn.CruiseResume: if (down) _game.Pulse(n.CruiseResume); break;
                case Fn.CruiseUp:
                case Fn.CruiseDown:
                {
                    string input = fn == Fn.CruiseUp ? n.CruiseInc : n.CruiseDec;
                    if (down)
                    {
                        _game.Pulse(input);
                        if (!momentary) _repeats[button] = (input, now + _cfg.CruiseRepeatDelayMs);
                        if (SpeedLimitMode && _cfg.ManualCruisePausesAuto && !_slSuspended)
                        {
                            _slSuspended = true;
                            SetSl("paused", "paused (manual change) until the limit changes");
                        }
                    }
                    else _repeats.Remove(button);
                    break;
                }

                case Fn.GearDrive: if (down) { _stalkGearSeen = true; _stalkGear = 1; _stalkPark = false; SetGear(1, false); } break;
                case Fn.GearNeutral: if (down) { _stalkGearSeen = true; _stalkGear = 0; _stalkPark = false; SetGear(0, false); } break;
                case Fn.GearReverse: if (down) { _stalkGearSeen = true; _stalkGear = -1; _stalkPark = false; SetGear(-1, false); } break;
                case Fn.GearPark: if (down) { _stalkGearSeen = true; _stalkGear = 0; _stalkPark = true; SetGear(0, true); } break;

                case Fn.Horn:
                    if (momentary) { if (down) _game.Pulse(n.Horn); } else Hold(n.Horn, down);
                    break;
                case Fn.AirHorn:
                    if (momentary) { if (down) _game.Pulse(n.AirHorn); } else Hold(n.AirHorn, down);
                    break;
                case Fn.ParkingBrakeToggle:
                    if (down) _game.Pulse(n.ParkingBrake);
                    break;
                case Fn.ParkingBrakeOn:
                    if (down) SetParkingBrake(true, now);
                    break;
                case Fn.ParkingBrakeOff:
                    // the retarder lever option is for ETS2 / ATS only: in AC EVO and BeamNG it must not block this
                    if (down && !(_cfg.RightStalkFor(_t.GameId) != "gears" && _t.GameId != "beamng" && _t.GameId != "acevo" && _t.GameId != "omsi")) SetParkingBrake(false, now);
                    break;
                case Fn.BeaconOn: if (down) SetBeacon(true); break;
                case Fn.BeaconOff: if (down) SetBeacon(false); break;
                case Fn.SirenToggle: if (down && _t.GameId == "beamng") _game.Pulse(BeamNgLink.SirenInput); break;
                case Fn.HazardToggle:
                    if (down) _game.Pulse(n.Hazard);
                    break;

                // OMSI 2 buses (other games ignore these)
                case Fn f when BusCockpit.TryGetValue(f, out var cockpit):
                {
                    if (_t.GameId != "omsi") break;
                    string input = OmsiLink.CockpitPrefix + cockpit;
                    if (f is Fn.BusCruiseUp or Fn.BusCruiseDown)
                    {
                        if (down) { _game.Pulse(input); if (!momentary) _repeats[button] = (input, now + _cfg.CruiseRepeatDelayMs); }
                        else _repeats.Remove(button);
                    }
                    else if (momentary) { if (down) _game.Pulse(input); }
                    else Hold(input, down);      // as long as the button is pressed (switches take it as one press)
                    break;
                }
                case Fn.FogFront: if (down && _t.GameId == "omsi") _game.Pulse(OmsiLink.FogFrontInput); break;
                case Fn.FogRearOn: if (down && _t.GameId == "omsi") _game.Pulse(OmsiLink.FogRearOnInput); break;
                case Fn.FogRearOff: if (down && _t.GameId == "omsi") _game.Pulse(OmsiLink.FogRearOffInput); break;
                case Fn.Door1: if (down && _t.GameId == "omsi") _game.Pulse(OmsiLink.Door1Input); break;
                case Fn.Door2: if (down && _t.GameId == "omsi") _game.Pulse(OmsiLink.Door2Input); break;
                case Fn.Door3: if (down && _t.GameId == "omsi") _game.Pulse(OmsiLink.Door3Input); break;
                case Fn.BusRetarderOff: if (down && _t.GameId == "omsi") _game.Pulse(OmsiLink.Retarder0Input); break;
                case Fn.BusRetarderBrake: if (down && _t.GameId == "omsi") _game.Pulse(OmsiLink.Retarder1Input); break;
                case Fn.BusRetarderOn: if (down && _t.GameId == "omsi") _game.Pulse(OmsiLink.Retarder2Input); break;
                case Fn.BusRetarderLevel:
                    if (down && _t.GameId == "omsi") _game.Pulse(OmsiLink.RetarderLevelPrefix + (string.IsNullOrWhiteSpace(b.Param) ? "0" : b.Param.Trim()));
                    break;
                case Fn.StopDoors: if (down && _t.GameId == "omsi") _game.Pulse(OmsiLink.StopDoorsInput); break;
                case Fn.FogCycle: if (down && _t.GameId == "omsi") _game.Pulse(OmsiLink.FogCycleInput); break;
                case Fn.Door4: if (down && _t.GameId == "omsi") _game.Pulse(OmsiLink.Door4Input); break;
                case Fn.Kneeling: if (down && _t.GameId == "omsi") _game.Pulse(OmsiLink.KneelingInput); break;
                case Fn.Washer:
                    if (_t.GameId != "omsi") break;
                    if (momentary) { if (down) _game.Pulse(OmsiLink.WasherInput); }
                    else Hold(OmsiLink.WasherInput, down);
                    break;

                case Fn.WiperMist:
                    if (down) WiperMist(now);
                    else _mistHeld = false;   // AC EVO: wipes go on while the stalk is held
                    break;
                case Fn.RainLight:
                    // the MOZA fog switch (button 7) springs back: every flick up switches the light on / off
                    if (_t.GameId == "beamng") { if (down) _game.Pulse(BeamNgLink.FogInput); break; }
                    if (_t.GameId != "acevo") break;   // AC EVO rain light / BeamNG fog lights only
                    if (down) _game.Pulse(AcEvoLink.RainLightInput);
                    break;
                case Fn.WiperOff: if (down) { if (TruckGame) _posWiper = 0; SetWiper(0); } break;
                case Fn.WiperInt: if (down) { if (TruckGame) _posWiper = 1; SetWiper(1); } break;
                case Fn.WiperLow: if (down) { if (TruckGame) _posWiper = 2; SetWiper(2); } break;
                case Fn.WiperHigh: if (down) { if (TruckGame) _posWiper = 3; SetWiper(3); } break;

                case Fn.RetarderUp:
                    if (down) { _retEnforce = false; _game.Pulse(n.RetarderUp); }
                    break;
                case Fn.RetarderDown:
                    if (down) { _retEnforce = false; _game.Pulse(n.RetarderDown); }
                    break;
                case Fn.RetarderOff:
                    if (down) SetRetarder(0);
                    break;
                case Fn.RetarderLevel:
                    if (down) { if (TruckGame) _posRetarder = level; SetRetarder(level); }
                    break;

                case Fn.EngineBrakeUp:
                    if (down) { _ebEnforce = false; _ebArmAt = 0; if (_ebAt >= 0) _ebAt = Math.Min(_ebAt + 1, EbMax); _game.Pulse(n.EngineBrakeUp); }
                    break;
                case Fn.EngineBrakeDown:
                    if (down) { _ebEnforce = false; _ebArmAt = 0; if (_ebAt > 0) _ebAt--; _game.Pulse(n.EngineBrakeDown); }
                    break;
                case Fn.EngineBrakeToggle:
                    if (down) { _ebEnforce = false; _ebArmAt = 0; _ebAt = -1; _game.Pulse(n.EngineBrakeToggle); }
                    break;
                case Fn.EngineBrakeOff:
                    if (down) SetEngineBrake(0);
                    break;
                case Fn.EngineBrakeLevel:
                    if (down) { if (TruckGame) _posEngineBrake = level; SetEngineBrake(level); }
                    break;

                case Fn.GameInputPulse:
                    if (down) _game.Pulse(b.Param);
                    break;
                case Fn.GameInputHold:
                    if (momentary) { if (down) _game.Pulse(b.Param); } else Hold(b.Param, down);
                    break;
                case Fn.KeyboardKey:
                    if (momentary)
                    {
                        if (down) { KeySender.Send(b.Param, true); KeySender.Send(b.Param, false); }
                    }
                    else
                    {
                        if (KeySender.Send(b.Param, down))
                        {
                            if (down) _heldKeys.Add(b.Param); else _heldKeys.Remove(b.Param);
                        }
                    }
                    break;
            }
        }

        // =========================================================================================
        // Periodic work (called every ~10 ms from the UI timer)
        // =========================================================================================

        public void Tick()
        {
            long now = Environment.TickCount64;
            _t = _game.Telemetry;
            if (_lastTick > 0 && now - _lastTick > 500) Log.Write($"The app was held up for {now - _lastTick} ms");
            _lastTick = now;

            // debounce
            if (_cfg.DebounceMs > 0)
            {
                foreach (var kv in _raw.ToList())
                {
                    if (now - kv.Value.Since < _cfg.DebounceMs) continue;
                    bool isDown = _confirmed.Contains(kv.Key);
                    if (kv.Value.State != isDown) Confirm(kv.Key, kv.Value.State, now);
                    if (!kv.Value.State) _raw.Remove(kv.Key);
                }
            }

            GestureTick(now);

            // cruise +/- auto-repeat
            foreach (var kv in _repeats.ToList())
            {
                if (now < kv.Value.Next) continue;
                _game.Pulse(kv.Value.Input);
                _repeats[kv.Key] = (kv.Value.Input, now + _cfg.CruiseRepeatMs);
            }

            // single flash / flasher
            if (_flashOnceOffAt.HasValue && now >= _flashOnceOffAt.Value)
            {
                _flashOnceOffAt = null;
                if (!_flasherActive) SetFlash(false);
            }
            if (_flasherActive && now >= _flasherNext)
            {
                _flasherOn = !_flasherOn;
                SetFlash(_flasherOn);
                _flasherNext = now + Math.Max(80, _cfg.FlasherMs);
            }

            // signal released without returning to the centre position: the stalk is latched, keep the signal on
            if (_indRelease.HasValue && now >= _indRelease.Value.Until)
            {
                _indRelease = null;
                _comfortOffAt = null;
                Log.Write("Signal: stalk latched (no return to centre) - signal stays on");
            }

            // comfort indicator expiry
            if (_comfortOffAt.HasValue && now >= _comfortOffAt.Value)
            {
                _comfortOffAt = null;
                if (_indicatorButtonsDown.Count == 0) SetIndicator(Side.Off);
            }

            // MIST return
            if (_mistReturnAt.HasValue && now >= _mistReturnAt.Value && !_mistHeld)
            {
                _mistReturnAt = null;
                SetWiper(0);
            }

            if (!_t.Valid || !_game.Connected) return;

            // BeamNG: a new car (or a reset) starts in N - put it back where the stalk is (D, lights, signals ...)
            if (_t.GameId == "beamng" && _t.CarSession != 0 && _t.CarSession != _carSession)
            {
                bool first = _carSession == 0;
                _carSession = _t.CarSession;
                // first packet: the connect sync may come while the car is still loading, so apply once more a bit later
                if (_cfg.SyncOnConnect)
                {
                    _gearEnforce = _lightEnforce = false;
                    _syncAt = now + (first ? 2500 : 1200);
                    if (!first && now - _carSessionLogAt > 3000) { _carSessionLogAt = now; Log.Write("BeamNG: new car / reset - applying stalk positions"); }
                }
            }

            if (TruckGame && !TruckReady(now)) { SpeedLimitTick(now); return; }   // in a menu or while loading: presses would be lost, so they wait

            if (_syncAt.HasValue && now >= _syncAt.Value)
            {
                _syncAt = null;
                ApplyLatchedPositions(now);
            }
            if (TruckGame && _syncAt.HasValue) return;   // another truck: first the game must see that everything was released

            ReconcileIndicator(now);
            ReconcileLights(now);
            ReconcileHighBeam(now);
            ReconcileGear(now);
            ReconcileRetarder(now);
            ReconcileEngineBrake(now);
            ReconcileBeacon(now);
            if (!_t.Wipers && _wiperAssumed != 0 && !_mistReturnAt.HasValue) _wiperAssumed = 0;
            SpeedLimitTick(now);
        }

        // =========================================================================================
        // Indicators
        // =========================================================================================

        private const int IndicatorSettleMs = 700;
        private const int CenterWindowMs = 600;
        private long _centerDownAt = -1;
        private bool _centerSeen;
        private (Side Side, bool Short, long Until)? _indRelease;

        /// <summary>The left stalk reached its centre position (configurable button, 9 on the MOZA stalk).</summary>
        private void OnIndicatorCenter(long now, bool fromRelease = false)
        {
            _centerSeen = true;
            if (!fromRelease) _centerDownAt = now;
            if (_indRelease.HasValue)
            {
                var r = _indRelease.Value;
                _indRelease = null;
                if (r.Short && ComfortOn && _indTarget == r.Side)
                    _comfortOffAt = Math.Max(now, _indPressAt[(int)r.Side] + ComfortMs);
                else SetIndicator(Side.Off);
                return;
            }
            // a latched stalk was moved back to the centre
            if (_indTarget != Side.Off && _indicatorButtonsDown.Count == 0 && !_comfortOffAt.HasValue) SetIndicator(Side.Off);
        }

        private void SetIndicator(Side s)
        {
            if (s == _indTarget && (_indEnforce || UseBlinkerHold)) return;   // already working on it: do not restart the retry cycle
            _indTarget = s;
            _indEnforce = true;
            _indTries = 0;
            // keep the cooldown of a pulse that was just sent, so its result is read before deciding again
        }

        // Hold-type blinker controls (lblinkerh / rblinkerh): the signal is on exactly while the control is held,
        // so a latched stalk keeps it on and nothing can toggle it back. Falls back to the toggle controls.
        private bool _holdL, _holdR;
        private bool UseBlinkerHold => GameHas(_cfg.Names.LeftBlinkerHold) && GameHas(_cfg.Names.RightBlinkerHold);

        private void ReconcileIndicator(long now)
        {
            if (UseBlinkerHold)
            {
                bool wl = _indTarget == Side.Left, wr = _indTarget == Side.Right;
                if (wl != _holdL) { _holdL = wl; _game.Set(_cfg.Names.LeftBlinkerHold, wl); }
                if (wr != _holdR) { _holdR = wr; _game.Set(_cfg.Names.RightBlinkerHold, wr); }
                _indEnforce = false;
                return;
            }
            if (!_indEnforce || now < _indCooldown) return;
            bool wantL = _indTarget == Side.Left, wantR = _indTarget == Side.Right;
            bool l = _t.LBlinker, r = _t.RBlinker;
            if (l == wantL && r == wantR) { _indEnforce = false; return; }
            if (_indTries >= 3)
            {
                _indEnforce = false;
                Log.Write($"Indicator: game did not reach '{_indTarget}' (game: left={l}, right={r}) - giving up");
                return;
            }
            var n = _cfg.Names;
            if (r && !wantR) _game.Pulse(n.RightBlinker);
            else if (l && !wantL) _game.Pulse(n.LeftBlinker);
            else if (wantL && !l) _game.Pulse(n.LeftBlinker);
            else if (wantR && !r) _game.Pulse(n.RightBlinker);
            _indTries++;
            // one toggle at a time: wait until the game has surely applied it and telemetry has caught up,
            // otherwise a second pulse toggles the signal straight back off
            _indCooldown = now + IndicatorSettleMs;
        }

        // =========================================================================================
        // Lights (light ring: 0 off, 1 parking, 2 low beam)
        // =========================================================================================

        private int _lightSent = -1, _stalkLight = -1;   // mode asked from the game last / last ring position seen
        private long _lightSentAt = -10000, _lightCheckAt;

        private void SetLights(int mode)
        {
            _stalkLight = TruckGame ? mode : -1;   // the ring means something else in other games
            if (_t.GameId == "acevo" && _cfg.AcEvo.HasLightStages)
            {
                // one key per stage: no need to check the result (the game may not report it on some cars)
                var an = _cfg.Names;
                _game.Pulse(mode == 0 ? an.LightOff : mode == 1 ? an.LightPark : an.LightOn);
                _lightEnforce = false;
                return;
            }
            _lightTarget = mode;
            _lightEnforce = true;
            _lightTries = 0;
            _lightCooldown = 0;
        }

        private void ReconcileLights(long now)
        {
            int cur = _t.LightLow ? 2 : (_t.LightParking ? 1 : 0);
            if (!_lightEnforce && _lightCheckAt > 0 && now >= _lightCheckAt)
            {
                // one more look after it was reached
                _lightCheckAt = 0;
                if (cur != _lightTarget) { _lightEnforce = true; Log.Write($"Lights: went to mode {cur} instead of {_lightTarget}, once more"); }
            }
            if (!_lightEnforce || now < _lightCooldown) return;
            if (cur == _lightTarget)
            {
                // A press sent a moment ago may not show in the game's values yet. Turning the ring on quickly (low ->
                // parking -> low) read the old "low" and stopped there, while the parking light press still came through.
                bool late = now - _lightSentAt < 700 && _lightSent != _lightTarget;
                if (!late)
                {
                    _lightEnforce = false;
                    _lightCheckAt = TruckGame && _lightTries > 0 ? now + 1000 : 0;
                    return;
                }
                if (!GameHas(_lightTarget == 0 ? _cfg.Names.LightOff : _lightTarget == 1 ? _cfg.Names.LightPark : _cfg.Names.LightOn)) return;   // one key for all: wait and see
            }
            if (_lightTries >= 6)
            {
                _lightEnforce = false;
                Log.Write($"Lights: game did not reach mode {_lightTarget} (now {cur}) - giving up");
                return;
            }
            var ln = _cfg.Names;
            string direct = _lightTarget == 0 ? ln.LightOff : _lightTarget == 1 ? ln.LightPark : ln.LightOn;
            _game.Pulse(GameHas(direct) ? direct : ln.Light);   // direct control: repeating it is harmless
            if (TruckGame) Log.Write($"Lights: mode {_lightTarget} (game at {cur})");
            _lightSent = _lightTarget; _lightSentAt = now; _lightCheckAt = 0;
            _lightTries++;
            _lightCooldown = now + 600;
        }

        // High beam in ETS2 / ATS: one key for on and off. The result is checked, so a press the game missed is made again.
        private long _hbCheckAt;
        private bool _hbWant;
        private int _hbTries;

        private void ToggleHighBeam(long now)
        {
            _game.Pulse(_cfg.Names.HighBeam);
            if (!TruckGame || !_t.LightLow || FlashActive) { _hbCheckAt = 0; return; }   // not to be judged without low beam or during a flash
            _hbWant = _hbCheckAt > 0 ? !_hbWant : !_t.LightHigh;
            _hbTries = 0;
            _hbCheckAt = now + 700;
            Log.Write($"High beam: {(_hbWant ? "on" : "off")}");
        }

        private void ReconcileHighBeam(long now)
        {
            if (_hbCheckAt == 0 || now < _hbCheckAt) return;
            if (FlashActive) { _hbCheckAt = now + 400; return; }
            if (_t.LightHigh == _hbWant || !_t.LightLow) { _hbCheckAt = 0; return; }
            if (_hbTries >= 2) { _hbCheckAt = 0; Log.Write($"High beam: the game did not go {(_hbWant ? "on" : "off")}"); return; }
            _hbTries++;
            _hbCheckAt = now + 700;
            Log.Write($"High beam: still {(_hbWant ? "off" : "on")} in the game, once more");
            _game.Pulse(_cfg.Names.HighBeam);
        }

        // ETS2 / ATS: is the game taking presses, and is this still the same truck?
        private long _lastTick, _speedAt = -10000, _staleSince;
        private bool _staleSaid;
        private double _speedLast;
        private string _syncTruck = "";
        private bool TruckGame => _t.GameId is "ats" or "eut2";

        private bool TruckReady(long now)
        {
            // values that stand still although the game is running: said in the log, and nothing is decided on them
            bool stale = _t.Frames > 0 && now - _t.FramesAt > 1000;
            if (stale && _staleSince == 0) { _staleSince = _t.FramesAt; _staleSaid = !_t.Paused; if (_staleSaid) Log.Write("The game stopped sending its values"); }
            else if (!stale && _staleSince > 0) { if (_staleSaid) Log.Write($"The game sends its values again after {(now - _staleSince) / 1000.0:0.0} s"); _staleSince = 0; }

            string truck = _t.TruckId ?? "";
            if (truck != _syncTruck)
            {
                _syncTruck = truck;
                if (truck.Length > 0 && _cfg.SyncOnConnect)
                {
                    // Another truck or car starts with its own lights and gear: put them where the stalk is. Everything held
                    // is released first, otherwise the game would see no new press.
                    ResetLocal();
                    _game.ReleaseAll();
                    _syncAt = now + 1500;
                }
            }
            if (Math.Abs(_t.Speed - _speedLast) > 0.01) { _speedLast = _t.Speed; _speedAt = now; }
            bool paused = _t.Paused && now - _speedAt > 1000;   // a speed that changes is not a paused game
            return !paused && !stale;
        }

        // =========================================================================================
        // Gear selector D / N / R / P
        // =========================================================================================

        // Parking brake to a definite state. The game control is a toggle and telemetry lags a little, so two
        // requests close together (P released + new gear selected) must not toggle it twice.
        private long _pbLastPulse = -10000;
        private bool _pbLastWanted;
        private void SetParkingBrake(bool on, long now)
        {
            if (!_t.Valid) return;
            if (now - _pbLastPulse < 900) { if (_pbLastWanted == on) return; }   // same request already on its way
            else if (_t.ParkingBrake == on) return;
            _game.Pulse(_cfg.Names.ParkingBrake);
            _pbLastPulse = now;
            _pbLastWanted = on;
        }

        // The selector stalk passes through the positions in between (24 -> 23 -> 22 -> 21), so wait until it
        // has settled and send only the final gear.
        private const int GearSettleMs = 180;
        private string? _gearHold;   // selector control currently held (drive / reverse / gear0)

        /// <summary>Comfort signal length: AC EVO blinks slower than ETS2/ATS.</summary>
        /// <summary>3-blink comfort signal: off in BeamNG on cars older than the feature (if the realistic option is on).</summary>
        private bool ComfortOn => _cfg.ComfortIndicator
            && !(_t.GameId == "beamng" && _cfg.BeamNgComfortByYear && _t.CarYear > 0 && _t.CarYear < _cfg.BeamNgComfortFromYear);

        private int ComfortMs => _t.GameId == "acevo" ? _cfg.AcEvoComfortDurationMs : _cfg.ComfortDurationMs;

        private void SetGear(int target, bool park)
        {
            if (_t.GameId == "acevo") return;   // cars in AC EVO have no P / R / N / D selector control
            _gearTarget = target;
            _gearEnforce = true;
            _gearTries = 0;
            _gearCooldown = Environment.TickCount64 + GearSettleMs;
            _parkPending = park;
            _releasePbPending = target != 0 && _cfg.ReleaseParkingBrakeOnDrive;
        }

        private void ReconcileGear(long now)
        {
            if (!_gearEnforce || now < _gearCooldown) return;
            var n = _cfg.Names;

            // Direct selector controls (drive / reverse / gear0): held while the stalk is in that position.
            // Retrying on telemetry made the gearbox hop between gears (displayed gear is not reliable at standstill).
            string direct = _gearTarget > 0 ? n.Drive : _gearTarget < 0 ? n.Reverse : n.Neutral;
            if (_t.GameId == "beamng" && _gearTarget == 0 && _parkPending)
            {
                // BeamNG cars have a real P: select it instead of N + parking brake
                direct = BeamNgLink.ParkInput;
                _parkPending = false;
            }
            string shifter = _game.ShifterType;
            if (shifter == "hshifter")
            {
                // an H-shifter decides the gear itself (and forces N when its lever is in neutral)
                _gearEnforce = false;
                Log.Write("Gear: the game transmission is set to H-shifter - P/R/N/D needs Automatic (Options > Controls)");
                return;
            }
            // direct selector controls only work in automatic modes; sequential uses shift up / down below
            if (shifter != "manual" && GameHas(direct))
            {
                // Hold the selector control for as long as the stalk is in that position, like a real gear
                // selector does. A short press was taken back to N by the game right after the shift.
                if (_gearHold != direct)
                {
                    if (_gearHold != null) _game.Set(_gearHold, false);
                    _gearHold = direct;
                    _game.Set(direct, true);
                }
                Log.Write($"Gear: {(_gearTarget > 0 ? "D" : _gearTarget < 0 ? "R" : _parkPending ? "P" : "N")}");
                if (_parkPending) SetParkingBrake(true, now);
                if (_releasePbPending) SetParkingBrake(false, now);
                _parkPending = _releasePbPending = false;
                _gearEnforce = false;
                return;
            }
            int g = _t.Gear;
            bool ok = _gearTarget > 0 ? g > 0 : _gearTarget < 0 ? g < 0 : g == 0;
            if (ok)
            {
                _gearEnforce = false;
                if (_parkPending) SetParkingBrake(true, now);
                if (_releasePbPending) SetParkingBrake(false, now);
                _parkPending = _releasePbPending = false;
                return;
            }
            if (_gearTries >= 8)
            {
                _gearEnforce = false;
                Log.Write($"Gear: could not reach {(_gearTarget > 0 ? "D" : _gearTarget < 0 ? "R" : "N")} (displayed gear {g}). Automatic transmission?");
                return;
            }
            if (_gearTarget > 0) _game.Pulse(n.GearUp);
            else if (_gearTarget < 0) _game.Pulse(n.GearDown);
            else _game.Pulse(g > 0 ? n.GearDown : n.GearUp);
            _gearTries++;
            _gearCooldown = now + 300;
        }

        // =========================================================================================
        // Beacon (closed loop on truck.light.beacon)
        // =========================================================================================

        private void SetBeacon(bool on)
        {
            _beaconTarget = on;
            _beaconEnforce = true;
            _beaconTries = 0;
            _beaconCooldown = 0;
        }

        private void ReconcileBeacon(long now)
        {
            if (!_beaconEnforce || now < _beaconCooldown) return;
            if (_t.Beacon == _beaconTarget) { _beaconEnforce = false; return; }
            if (_beaconTries >= 3)
            {
                _beaconEnforce = false;
                Log.Write("Beacon: game did not switch - truck without beacon, or 'beacon' missing in openstalk_inputs.txt");
                return;
            }
            _game.Pulse(_cfg.Names.Beacon);
            _beaconTries++;
            _beaconCooldown = now + 300;
        }

        // =========================================================================================
        // Retarder (closed loop on truck.brake.retarder)
        // =========================================================================================

        private void SetRetarder(int level)
        {
            _retTarget = Math.Max(0, Math.Min(10, level));
            _retEnforce = true;
            _retTries = 0;
            _retCooldown = 0;
        }

        private void ReconcileRetarder(long now)
        {
            if (!_retEnforce || now < _retCooldown) return;
            int cur = _t.Retarder;
            string stage = _cfg.Names.RetarderStagePrefix + _retTarget;
            bool direct = _retTarget <= 5 && GameHas(stage);
            if (cur == _retTarget)
            {
                // as with the lights: a press for another stage sent a moment ago may not show in the game's values yet, so
                // "on and off again" quickly would leave the retarder on
                if (now - _retSentAt >= 500 || _retSent == _retTarget) { _retEnforce = false; return; }
                if (!direct) return;      // stage by stage: wait and see
            }
            if (_retTries >= 10)
            {
                _retEnforce = false;
                Log.Write($"Retarder: stopped at {cur} (target {_retTarget}) - fewer stages on this truck, or retarder inputs missing in openstalk_inputs.txt");
                return;
            }
            if (direct) _game.Pulse(stage);
            else _game.Pulse(cur < _retTarget ? _cfg.Names.RetarderUp : _cfg.Names.RetarderDown);
            _retTries++;
            _retSent = _retTarget; _retSentAt = now;
            _retCooldown = now + 220;
        }

        // =========================================================================================
        // Engine brake (ETS2 / ATS). The game reports on / off only, not the stage, and has no control for a
        // certain stage. So: decrease until it is surely off, then count the increases. Every "off" counts anew.
        // =========================================================================================

        /// <summary>Stage counted so far, -1 = not known.</summary>
        public int EngineBrakeStage => _ebAt;

        private void SetEngineBrake(int level)
        {
            if (!GameHas(_cfg.Names.EngineBrakeUp) || !GameHas(_cfg.Names.EngineBrakeDown))
            {
                Log.Write("Engine brake: the plugin in the game does not have these controls yet - press Update on the Dashboard with the game closed");
                return;
            }
            _ebTarget = Math.Max(0, Math.Min(EbMax, level)); _ebArmAt = 0;
            if (_ebAt < 0) { if (!_ebEnforce) _ebDowns = EbSweep; }
            else _ebDowns = _ebTarget == 0 ? 2 : 0;   // a few more than counted, in case a key was used in between
            _ebEnforce = true;
        }

        private void ReconcileEngineBrake(long now)
        {
            if (!_t.Valid || _t.GameId is "beamng" or "acevo" or "omsi") return;
            if ((_t.TruckId ?? "") != _ebTruck)
            {
                // another truck: its engine brake may be at any stage
                bool had = (_ebAt >= 0 || _ebEnforce) && (Works("engbrake")
                                                          || Binds.Any(b => b.Function == Fn.EngineBrakeLevel));   // only while the stalk still works it
                _ebTruck = _t.TruckId ?? "";
                _ebAt = -1; _ebDowns = EbSweep;
                _ebEnforce = had;
                _ebNext = now + 1500;
            }
            if (_t.MotorBrake != _ebSeen)
            {
                _ebSeen = _t.MotorBrake;
                if (_ebAt >= 0 || _ebEnforce) Log.Write($"Engine brake: the game says {(_ebSeen ? "on" : "off")} (stage counted: {_ebAt}, wanted: {_ebTarget})");
            }
            if (!_ebEnforce && !_t.Paused && now >= _ebNext) { ArmEngineBrake(now); return; }
            if (!_ebEnforce || _t.Paused || now < _ebNext) return;   // presses in a menu would be lost, so wait
            if (_ebAt < 0)
            {
                if (_ebDowns > 0) { _ebDowns--; EbPress(false, now); return; }
                _ebAt = 0;
            }
            if (_ebAt != _ebTarget)
            {
                bool up = _ebAt < _ebTarget;
                if (up != _ebLastUp && now < _ebNext + 80) return;   // the last press must be over before the other direction starts
                _ebAt += up ? 1 : -1;
                EbPress(up, now);
                return;
            }
            if (_ebTarget == 0 && _ebDowns > 0) { _ebDowns--; EbPress(false, now); return; }
            _ebEnforce = false;
            Log.Write($"Engine brake: stage {_ebTarget} set");
            _ebArmAt = Math.Max(now + 600, _ebArms == 1 ? _ebArmedAt + 900 : 0);
        }

        // On some trucks (or with some game settings) + and - only change the strength, and the engine brake has to be
        // switched on by itself. The game tells whether it is on: when that does not follow, its on / off control is pressed.
        private long _ebArmAt, _ebArmedAt; private int _ebArms; private bool _ebArmWas;
        private void ArmEngineBrake(long now)
        {
            if (_ebArmAt == 0 || now < _ebArmAt) return;
            bool want = _ebTarget > 0;
            if (_ebArms == 1 && _t.MotorBrake != _ebArmWas) _ebArms = 0;      // the press was seen in the game
            if ((_t.MotorBrake == want && _ebArms != 1) || !_t.Engine) { _ebArmAt = _t.Engine ? 0 : now + 500; return; }
            if (!GameHas(_cfg.Names.EngineBrakeToggle)) { _ebArmAt = 0; return; }
            if (_ebArms >= 2)
            {
                // pressed twice: it stands as before
                _ebArmAt = 0; _ebArms = 0; Log.Write("Engine brake: the game does not say " + (want ? "on" : "off") + ", neither with + / - nor with its on / off control");
                return;
            }
            _ebArms++; _ebArmWas = _t.MotorBrake; _ebArmedAt = now; _ebArmAt = now + 900; _ebNext = now + 140;
            Log.Write("Engine brake: still " + (want ? "off" : "on") + " in the game, pressing its on / off control");
            _game.Pulse(_cfg.Names.EngineBrakeToggle);
        }

        private void EbPress(bool up, long now)
        {
            _game.Pulse(up ? _cfg.Names.EngineBrakeUp : _cfg.Names.EngineBrakeDown);
            _ebLastUp = up;
            _ebNext = now + 140;   // one press takes the plugin 120 ms
        }

        // =========================================================================================
        // Wipers (telemetry only says on/off, so the speed position is tracked here)
        // =========================================================================================

        private void SetWiper(int pos)
        {
            _mistReturnAt = null;
            var n = _cfg.Names;
            string level = n.WipersLevelPrefix + pos;
            if (GameHas(level)) { _game.Pulse(level); _wiperAssumed = pos; return; }   // direct wiper position
            int cur = _t.Valid && !_t.Wipers ? 0 : _wiperAssumed;
            if (_t.Valid && _t.Wipers && cur == 0) cur = 1; // changed outside the bridge
            int diff = pos - cur;
            if (diff > 0) _game.Pulse(n.Wipers, diff);
            else if (diff < 0)
            {
                if (!string.IsNullOrWhiteSpace(n.WipersBack)) _game.Pulse(n.WipersBack, -diff);
                else _game.Pulse(n.Wipers, (4 - cur + pos) % 4); // forward cycle wraps HI -> OFF
            }
            _wiperAssumed = pos;
        }

        private void WiperMist(long now)
        {
            int cur = _t.Valid && !_t.Wipers ? 0 : _wiperAssumed;
            if (_t.GameId == "acevo")
            {
                // AC EVO: pulling the stalk wipes at the slowest stage while held (at least one wipe), then off.
                // Does nothing while the wipers already run.
                if (cur != 0) return;
                SetWiper(_cfg.AcEvo.HasWiperStages ? 1 : 2);   // stalk INT = game stage 2, the slowest
                _mistHeld = true;
                _mistReturnAt = now + Math.Max(_cfg.MistDurationMs, _cfg.AcEvo.HasWiperStages ? 1200 : 1800);   // stepping takes ~0.5 s
                return;
            }
            if (cur != 0) { SetWiper(0); return; } // MIST from a running position = switch off
            SetWiper(2);
            _mistReturnAt = now + _cfg.MistDurationMs;
        }

        // =========================================================================================
        // Speed-limit cruise
        // =========================================================================================

        public void ToggleSpeedLimitMode()
        {
            SpeedLimitMode = !SpeedLimitMode;
            _slSuspended = false;
            _slVerify = false;
            _slStuck = 0;
            _slLastLimit = -1;
            SetSl(SpeedLimitMode ? "on" : "off", SpeedLimitMode ? "on" : "off");
            Log.Write("Speed-limit cruise mode " + (SpeedLimitMode ? "ON" : "OFF"));
        }

        private void SpeedLimitTick(long now)
        {
            if (!SpeedLimitMode || now < _slNext) return;
            _slNext = now + Math.Max(100, _cfg.SpeedLimitIntervalMs);

            if (_t.Cruise < 0.3) { SetSl("waitCruise", "waiting for cruise control"); _slVerify = false; return; }
            if (_t.NavLimit < 0.3) { SetSl("noLimit", "no speed limit available"); _slVerify = false; return; }

            if (Math.Abs(_t.NavLimit - _slLastLimit) > 0.05)
            {
                _slLastLimit = _t.NavLimit;
                _slSuspended = false;
                _slStuck = 0;
                _slVerify = false;
            }
            if (_slSuspended) return;

            if (_slVerify)
            {
                _slVerify = false;
                if (Math.Abs(_t.Cruise - _slCcAtSend) < 0.05) _slStuck++;
                else _slStuck = 0;
                if (_slStuck >= 3)
                {
                    _slSuspended = true;
                    SetSl("stopped", "stopped (game refused steps - speed limiter?)");
                    Log.Write("Speed-limit cruise: game does not accept further steps, stopping until the limit changes");
                    return;
                }
            }

            double f = _t.UnitFactor;
            double step = Math.Max(1, _cfg.CruiseStep);
            double targetU = _t.NavLimit * f + _cfg.SpeedLimitOffsetSteps * step;
            double ccU = _t.Cruise * f;
            double diff = targetU - ccU;
            SpeedLimitValue = Math.Round(_t.NavLimit * f);
            SpeedLimitCruise = Math.Round(ccU);
            SetSl("active", $"active: limit {SpeedLimitValue} {_t.Unit}, cruise {SpeedLimitCruise} {_t.Unit}");

            if (diff >= step / 2) Step(_cfg.Names.CruiseInc);
            else if (diff <= -step / 2) Step(_cfg.Names.CruiseDec);

            void Step(string input)
            {
                _game.Pulse(input);
                _slCcAtSend = _t.Cruise;
                _slVerify = true;
            }
        }

        // =========================================================================================
        // Headlight flash helpers
        // =========================================================================================

        /// <summary>The headlight flash is held / flashing right now (for the dashboard's high beam lamp).</summary>
        /// <summary>
        /// The flash is held by the pull (selector), not by the pushed stalk. On the MOZA stalk position 4 is the
        /// latched push = high beam; there the low beam lamp stays on, on a pull only the blue lamp shows.
        /// </summary>
        public bool FlashPulled => FlashActive && _flashButtons.Any(b => b != 4);
        private readonly HashSet<int> _flashButtons = new HashSet<int>();

        public bool FlashActive => _flashSetByUs || (_holds.TryGetValue(_cfg.Names.Flash, out int c) && c > 0);

        private void SetFlash(bool on)
        {
            if (on == _flashSetByUs) return;
            _flashSetByUs = on;
            _game.Set(_cfg.Names.Flash, on);
        }

        private void FlashOnce(long now)
        {
            SetFlash(true);
            _flashOnceOffAt = now + Math.Max(80, _cfg.FlashOnceMs);
        }

        private void StopFlasher()
        {
            _flasherActive = false;
            _flasherOn = false;
            if (!_flashOnceOffAt.HasValue) SetFlash(false);
        }

        // =========================================================================================
        // Holds / safety
        // =========================================================================================

        private void Hold(string input, bool on)
        {
            if (string.IsNullOrWhiteSpace(input)) return;
            _holds.TryGetValue(input, out int c);
            int nc = Math.Max(0, c + (on ? 1 : -1));
            _holds[input] = nc;
            if (c == 0 && nc > 0) _game.Set(input, true);
            else if (c > 0 && nc == 0) _game.Set(input, false);
        }

        /// <summary>Plugin (re)connected: re-apply latched stalk positions after telemetry settles.</summary>
        public void OnGameConnected()
        {
            ResetLocal();
            _syncTruck = "";
            _carSession = 0;
            if (_cfg.SyncOnConnect) _syncAt = Environment.TickCount64 + 1500;
        }

        /// <summary>Plugin gone: it already released everything on its side; drop local holds.</summary>
        public void OnGameDisconnected() => ResetLocal();

        /// <summary>Device/plugin/heartbeat lost: release every held virtual input.</summary>
        public void ReleaseAll(string reason)
        {
            ResetLocal();
            _game.ReleaseAll();
            Log.Write("Release all: " + reason);
        }

        private void ResetLocal()
        {
            _holds.Clear();
            _repeats.Clear();
            _holdL = _holdR = false;
            foreach (var k in _heldKeys) KeySender.Send(k, false);
            _heldKeys.Clear();
            _indEnforce = _lightEnforce = _gearEnforce = _retEnforce = _ebEnforce = _beaconEnforce = false;
            _ebAt = -1; _ebDowns = EbSweep; _ebTruck = "";
            _gearHold = null;
            _indRelease = null;
            _comfortOffAt = null;
            _mistReturnAt = null;
            _mistHeld = false;
            _syncAt = null;
            _flashOnceOffAt = null;
            _flasherActive = _flasherOn = false;
            _flashSetByUs = false;
            _flashButtons.Clear();
        }

        /// <summary>Device lost: forget switch states so nothing stays "pressed".</summary>
        public void ClearButtons()
        {
            _raw.Clear();
            _confirmed.Clear();
            _gest.Clear();
            _indicatorButtonsDown.Clear();
        }

        /// <summary>ETS2 / ATS: the right stalk or the slide switch is set to this.</summary>
        private bool Works(string what) => _cfg.RightStalkFor(_t.GameId) == what || _cfg.SlideSwitchFor(_t.GameId) == what;

        private void ApplyLatchedPositions(long now)
        {
            var latched = new HashSet<Fn>
            {
                Fn.IndicatorLeft, Fn.IndicatorRight, Fn.LightsOff, Fn.LightsParking, Fn.LightsLow,
                Fn.GearDrive, Fn.GearNeutral, Fn.GearReverse, Fn.GearPark,
                Fn.WiperOff, Fn.WiperInt, Fn.WiperLow, Fn.WiperHigh, Fn.BeaconOn, Fn.BeaconOff,
            };
            foreach (var b in Binds)
            {
                if (b.Button == 0 || b.Trigger != Trigger.Press || !_confirmed.Contains(b.Button)) continue;
                bool evoLatched = _t.GameId == "acevo" && b.Button >= 21 && b.Button <= 24;
                if (!latched.Contains(b.Function) && !evoLatched) continue;
                if (_t.GameId == "acevo" && b.Function == Fn.HeadlightFlasher) continue;   // spring switch: nothing to sync
                if (b.Function == Fn.IndicatorLeft || b.Function == Fn.IndicatorRight)
                {
                    // held long already -> plain latched indicator
                    _indicatorButtonsDown.Add(b.Button);
                    _indPressAt[b.Function == Fn.IndicatorLeft ? 1 : 2] = now - 10_000;
                    SetIndicator(b.Function == Fn.IndicatorLeft ? Side.Left : Side.Right);
                    continue;
                }
                Run(b, true, now, b.Button, momentary: false);
            }
            if (_t.GameId == "beamng")
            {
                // A BeamNG car starts in N. The stalk reports no button while it rests, so put the car in the gear
                // of the last lever move (D before any), and send it again even if it was sent to the previous car.
                if (_gearHold != null) { _game.Set(_gearHold, false); _gearHold = null; }
                SetGear(_stalkGear, _stalkPark);
            }
            if (TruckGame)
            {
                // the same for ring and lever positions the stalk only reports in passing
                if (_stalkLight >= 0 && !Binds.Any(b => b.Trigger == Trigger.Press && _confirmed.Contains(b.Button) && b.Function is Fn.LightsOff or Fn.LightsParking or Fn.LightsLow))
                    SetLights(_stalkLight);
                if (_stalkGearSeen && !_gearEnforce && Works("gears")) SetGear(_stalkGear, _stalkPark);
                if (_posRetarder > 0 && !_retEnforce && (Works("retarder") || Binds.Any(b => b.Function == Fn.RetarderLevel))) SetRetarder(_posRetarder);
                if (_posEngineBrake > 0 && !_ebEnforce && (Works("engbrake") || Binds.Any(b => b.Function == Fn.EngineBrakeLevel))) SetEngineBrake(_posEngineBrake);
                if (_posWiper > 0 && !_t.Wipers && Works("wipers")) SetWiper(_posWiper);
            }
            Log.Write("Applied current stalk positions to the game");
        }
    }
}
