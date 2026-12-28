using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;

namespace OpenStalkBridge
{
    /// <summary>
    /// Assetto Corsa EVO: reads the game state from its shared memory ("Local\acevo_pmf_graphics") and operates the
    /// game with keyboard keys bound in the game's Controls (AcEvoBindings can write them). Lights and wipers use the
    /// game's direct "Light Stage N" / "Wipers Stage N" controls: one key per stage, nothing is read back, because
    /// the game does not report the stage on every car / PC (1.5 log from a user: always 0). Without stage keys the
    /// old way is used: "cycle +/-" until the shared memory shows the stage. Keys are only sent while the game is in front.
    /// </summary>
    public sealed class AcEvoLink : IGameLink, IDisposable
    {
        private const string MapName = @"Local\acevo_pmf_graphics";
        private const string ProcessName = "AssettoCorsaEVO";

        // Offsets in SPageFileGraphicEvo (verified in game, AC EVO 0.8)
        private const int OffStatus = 4;          // ACEVO_STATUS: 2 = driving, 3 = paused
        private const int OffEngineRunning = 50;
        private const int OffSpeedKmh = 58;       // short
        private const int OffGear = 68;           // short: 0 = R, 1 = N, 2+ = forward
        private const int OffInstr = 1488;        // SMEvoInstrumentation
        private const int OffLight = OffInstr + 0;
        private const int OffWiper = OffInstr + 3;
        private const int OffRain = OffInstr + 4;
        private const int OffLeft = OffInstr + 5;
        private const int OffRight = OffInstr + 6;
        private const int OffFlash = OffInstr + 7;
        private const int OffHazard = OffInstr + 8;
        // char[33] car_model: after the driver name / surname. Its offset depends on the alignment of the nested
        // session / timing structs (4 or 8 bytes), so both candidates are checked and the one holding a valid name wins.
        private static readonly int[] OffCarModel = { 3086, 3090 };
        private const int CarModelLen = 33;
        private const int ReadLen = 3090 + CarModelLen;
        private const int StatusLive = 2;

        // a key is held this long, so the game surely sees it, then a gap before the next one (1.6: 50 / 30 ms, was 70 / 50;
        // settings AcEvoKeyDownMs / AcEvoKeyGapMs in config.json if a game build misses presses)
        private int KeyDownMs => Math.Max(20, _cfg().AcEvoKeyDownMs);
        private int KeyGapMs => Math.Max(10, _cfg().AcEvoKeyGapMs);
        private const int StepWaitMs = 250; // wait after a cycle step before reading the result

        /// <summary>Pseudo control name for the rear rain light (only AC EVO has it).</summary>
        public const string RainLightInput = "acevo.rainlight";
        /// <summary>The game's own "Flashing Lights" key: in AC EVO it gives the race-style flashes by itself.</summary>
        public const string FlashLightsInput = "acevo.flashlights";

        private readonly Func<AppConfig> _cfg;
        private MemoryMappedFile? _mmf;
        private MemoryMappedViewAccessor? _view;
        private readonly byte[] _buf = new byte[ReadLen];
        private long _nextOpenTry;
        private int _lastPacket = int.MinValue;
        private long _lastPacketChange;
        private long _nextFocusCheck;
        private bool _focused, _live, _connected, _found;
        private TeleSnapshot _tele;
        private string _lastState = "";
        private string _carModel = "";
        private long _nextCarRead;

        /// <summary>Car model of the player's car ("" if unknown), as the game reports it.</summary>
        public string CarModel => _connected ? _carModel : "";
        private readonly HashSet<string> _warned = new HashSet<string>(StringComparer.Ordinal);

        // key output
        private readonly Queue<string> _taps = new Queue<string>();
        private string? _tapKey;
        private long _tapUpAt, _tapNextAt;
        private readonly HashSet<string> _held = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // stage loops
        private readonly StepLoop _lights, _wipers;
        private int _lightBase = -1;   // 0 off, 1 parking, 2 low beam (from the stalk)
        private bool _highBeam;

        // direct stages
        private bool _flashHeld;            // flash with stage keys: high beam while held (low beam if it is on high)
        private long _flashOffAt = -1;      // momentary flash
        private int _flashRestore = 1;      // light stage to go back to when the flash is let go
        private long _stageTapAt = -10_000; // when the last light stage key was sent

        // turn signal lamps: the game reports the signals as steady flags, so the dashboard blink is made here.
        // The period is learned from the hazard flag, which the game does report as a blinking lamp.
        private long _lOnAt = -1, _rOnAt = -1, _hzSeenAt = -1, _hzRiseAt = -1;
        private bool _hzRaw;
        private int _blinkMs = 1000;

        // headlight flash watchdog: the game sometimes keeps it on after the stalk is released
        private bool _flashWant;
        private long _flashChangedAt, _flashNext;
        private int _flashFix = 2;   // 2 = nothing to watch

        // rain light (closed loop on the shared memory flag)
        private bool _rainOn;   // what the bridge switched the rain / fog light to
        private long _rainSeenAt = -1;   // the rain light blinks in the game: "on" = seen lit within the last 1.3 s

        /// <summary>Raised on the polling (UI) thread.</summary>
        public event Action<bool>? ConnectionChanged;

        public AcEvoLink(Func<AppConfig> cfg)
        {
            _cfg = cfg;
            _lights = new StepLoop("Lights", () => _tele.Valid ? _buf[OffLight] : -1,
                () => _cfg().AcEvo.LightUp, () => _cfg().AcEvo.LightDown, Tap);
            _wipers = new StepLoop("Wipers", () => _tele.Valid ? _buf[OffWiper] : -1,   // game wiper stage, 0 = off
                () => _cfg().AcEvo.WiperUp, () => _cfg().AcEvo.WiperDown, Tap);
        }

        // =========================================================================================
        // IGameLink
        // =========================================================================================

        public bool Connected => _connected;
        public TeleSnapshot Telemetry => _tele;
        public string RejectedControls => "";
        public string ShifterType => "";

        /// <summary>Direct controls this link understands (the engine prefers them over cycling controls).</summary>
        public string[] PluginInputs
        {
            get
            {
                var n = _cfg().Names;
                return new[]
                {
                    n.LightOff, n.LightPark, n.LightOn,
                    n.WipersLevelPrefix + "0", n.WipersLevelPrefix + "1", n.WipersLevelPrefix + "2", n.WipersLevelPrefix + "3",
                };
            }
        }

        public void Pulse(string input, int count = 1)
        {
            if (string.IsNullOrWhiteSpace(input) || !_connected) return;
            var n = _cfg().Names;
            var k = _cfg().AcEvo;
            count = Math.Max(1, Math.Min(10, count));

            if (input == RainLightInput) RainSet(!_rainOn);
            else if (input == FlashLightsInput)
            {
                if (string.IsNullOrEmpty(k.Flash)) { WarnOnce(input, "AC EVO: no key for Flashing Lights - click Set up keys on the Dashboard"); return; }
                _flashWant = false; _flashFix = 2;   // the game flashes on its own for a moment: nothing to watch
                Tap(k.Flash);
            }
            else if (k.HasLightStages && input == n.Flash)
            {
                FlashStage(true);
                _flashOffAt = Environment.TickCount64 + 250;
            }
            else if (k.HasLightStages && input == n.HighBeam)
            {
                bool highNow = _highBeam || GameStage() == 3;
                if (!highNow && _lightBase < 1) return;   // like a real car: high beam needs the low beam on
                _highBeam = !highNow;
                if (_lightBase < 0) _lightBase = 1;
                ApplyLightStage();
            }
            else if (input == n.LightOff) SetLightBase(0);
            else if (input == n.LightPark) SetLightBase(1);
            else if (input == n.LightOn) SetLightBase(2);
            else if (input == n.HighBeam)
            {
                int cur = _buf[OffLight];
                if (cur >= 3) _highBeam = false;
                else if (cur == 2) _highBeam = true;
                else return;   // like a real car: high beam needs the low beam on
                _lightBase = 2;
                _lights.Start(LightTarget, "high beam " + (_highBeam ? "on" : "off"));
            }
            else if (input.StartsWith(n.WipersLevelPrefix, StringComparison.Ordinal)
                     && int.TryParse(input.Substring(n.WipersLevelPrefix.Length), out int lvl))
            {
                if (k.HasWiperStages) WiperStage(lvl);
                else _wipers.Start(Math.Max(0, Math.Min(5, lvl)), "stalk");
            }
            else
            {
                string key = input == n.LeftBlinker ? k.LeftIndicator
                           : input == n.RightBlinker ? k.RightIndicator
                           : input == n.Hazard ? k.Hazard
                           : input == n.Flash ? k.Flash
                           : input == n.Horn || input == n.AirHorn ? k.Horn
                           : input == n.Light ? k.LightUp
                           : input == n.Wipers ? k.WiperUp
                           : input == n.WipersBack ? k.WiperDown
                           : "";
                if (key.Length == 0) { WarnOnce(input, $"AC EVO: '{input}' has no key in Assetto Corsa EVO - ignored"); return; }
                if (input == n.Flash) { _flashWant = false; _flashChangedAt = Environment.TickCount64 + 400; _flashFix = 0; }
                for (int i = 0; i < count; i++) Tap(key);
            }
        }

        public void Set(string input, bool on)
        {
            if (string.IsNullOrWhiteSpace(input)) return;
            var n = _cfg().Names;
            var k = _cfg().AcEvo;
            if (input == RainLightInput) { RainSet(on); return; }
            if (input == n.Flash && k.HasLightStages)
            {
                _flashOffAt = -1;
                FlashStage(on);
                return;
            }
            string key = input == n.Flash ? k.Flash
                       : input == n.Horn || input == n.AirHorn ? k.Horn
                       : "";
            if (key.Length == 0)
            {
                if (on) Pulse(input);   // the rest are toggles / stages
                return;
            }
            if (input == n.Flash) { _flashWant = on; _flashChangedAt = Environment.TickCount64; _flashFix = 0; }
            if (on)
            {
                if (!_connected || !_focused) return;
                if (_held.Add(key)) KeySender.Send(key, true);
            }
            else
            {
                _held.Remove(key);
                KeySender.Send(key, false);   // always send the release, even if the press was not seen
            }
        }

        public void ReleaseAll()
        {
            foreach (var key in _held) KeySender.Send(key, false);
            _held.Clear();
            if (_tapKey != null) { KeySender.Send(_tapKey, false); _tapKey = null; }
            _taps.Clear();
            _lights.Stop();
            _wipers.Stop();
            _rainOn = false;
            _flashWant = false;
            _flashFix = 2;
            _flashHeld = false;
            _flashOffAt = -1;
        }

        /// <summary>
        /// The stalk is released but the game still shows the headlight flash: send the key release again, and if
        /// that does not help, press the key once more (the game then treats it as a toggle).
        /// </summary>
        private void FlashWatch(long now)
        {
            if (_flashWant || _buf[OffFlash] == 0 || _flashFix >= 2 || now < _flashNext || now - _flashChangedAt < 350) return;
            string key = _cfg().AcEvo.Flash;
            if (string.IsNullOrWhiteSpace(key)) return;
            if (_flashFix == 0) KeySender.Send(key, false);
            else Tap(key);
            Log.Write(_flashFix == 0 ? "AC EVO: headlight flash still on - releasing the key again" : "AC EVO: headlight flash still on - pressing it once to switch it off");
            _flashFix++;
            _flashNext = now + 450;
        }

        // The rain / fog light is switched open loop: one key tap per switch movement. Its flag in the shared
        // memory blinks or stays 0 on many cars, so reading it back switched the light off again (v1.4.0 test).
        private void RainSet(bool on)
        {
            if (on == _rainOn) return;
            _rainOn = on;
            Tap(_cfg().AcEvo.RainLights);
            Log.Write("AC EVO rain / fog light " + (on ? "on" : "off"));
        }

        private bool RainOn(long now) => _rainSeenAt >= 0 && now - _rainSeenAt < 1300;

        // =========================================================================================
        // Polling (UI thread, every ~10 ms)
        // =========================================================================================

        public void Poll()
        {
            long now = Environment.TickCount64;
            bool enabled = _cfg().AcEvoEnabled;
            if (!enabled) { if (_view != null) Close(); SetConnected(false); return; }

            if (_view == null)
            {
                if (now >= _nextOpenTry) { _nextOpenTry = now + 2000; TryOpen(); }
                if (_view == null) { SetConnected(false); return; }
            }
            try { _view!.ReadArray(0, _buf, 0, ReadLen); }
            catch (Exception ex) { Log.Write("AC EVO: read failed (" + ex.Message + ")"); Close(); SetConnected(false); return; }

            int packet = BitConverter.ToInt32(_buf, 0);
            if (packet != _lastPacket) { _lastPacket = packet; _lastPacketChange = now; }
            _live = now - _lastPacketChange < 1500 && _buf[OffStatus] == StatusLive;
            if (now - _lastPacketChange > 10000)
            {
                // no new data for a while (game closed or long in the menus): let go of the shared memory, so the
                // game can always create it fresh when it starts again
                Close();
                _nextOpenTry = now + 3000;
                SetConnected(false);
                return;
            }

            if (now >= _nextFocusCheck)
            {
                _nextFocusCheck = now + 300;
                _focused = _live && GameInFront();
            }

            bool left = _buf[OffLeft] != 0, right = _buf[OffRight] != 0, hzRaw = _buf[OffHazard] != 0;
            if (hzRaw && !_hzRaw)
            {
                if (_hzRiseAt >= 0) { long p = now - _hzRiseAt; if (p >= 500 && p <= 1600) _blinkMs = (int)p; }
                _hzRiseAt = now;
            }
            _hzRaw = hzRaw;
            if (hzRaw) _hzSeenAt = now;
            bool hazard = _hzSeenAt >= 0 && now - _hzSeenAt < _blinkMs;   // steady while the hazard lamp blinks
            if (!hazard) _hzRiseAt = -1;
            _lOnAt = left ? (_lOnAt < 0 ? now : _lOnAt) : -1;
            _rOnAt = right ? (_rOnAt < 0 ? now : _rOnAt) : -1;
            bool Phase(long since) => (now - since) % _blinkMs < _blinkMs / 2;
            if (_buf[OffRain] != 0) _rainSeenAt = now;

            _tele = !_live ? default : new TeleSnapshot
            {
                Valid = true,
                GameId = "acevo",
                Speed = Math.Max(0, (int)BitConverter.ToInt16(_buf, OffSpeedKmh)) / 3.6,
                LBlinker = left,
                RBlinker = right,
                LBlinkerLight = left ? Phase(_lOnAt) : hazard && hzRaw,
                RBlinkerLight = right ? Phase(_rOnAt) : hazard && hzRaw,
                Hazard = hazard,
                LightParking = _buf[OffLight] >= 1,
                LightLow = _buf[OffLight] >= 2,
                LightHigh = _buf[OffLight] >= 3,
                Wipers = _buf[OffWiper] > 0,
                WiperLevel = _buf[OffWiper],
                RainLight = _rainOn || RainOn(now),
                LightStage = _buf[OffLight],
                Flash = _buf[OffFlash] != 0,
                Engine = _buf[OffEngineRunning] != 0,
                Gear = BitConverter.ToInt16(_buf, OffGear) - 1,
            };

            if (_live && now >= _nextCarRead) { _nextCarRead = now + 2000; ReadCarModel(); }

            SetConnected(_live && _focused);
            if (!_connected) return;

            LogStateChanges();
            _lights.Tick(now);
            _wipers.Tick(now);
            StageTick(now);
            FlashWatch(now);
            TapTick(now);
        }

        private void SetConnected(bool c)
        {
            if (c == _connected) return;
            _connected = c;
            if (!c)
            {
                ReleaseAll();
                _lightBase = -1;
                _highBeam = false;
            }
            Log.Write(c ? "AC EVO: driving - the stalk now controls Assetto Corsa EVO"
                        : (_live ? "AC EVO: game window is not in front - paused" : "AC EVO: not driving"));
            ConnectionChanged?.Invoke(c);
        }

        private void ReadCarModel()
        {
            string found = "";
            foreach (int off in OffCarModel)
            {
                string s = ReadAscii(off, CarModelLen);
                if (s.Length >= 2) { found = s; break; }
            }
            if (found == _carModel) return;
            _carModel = found;
            if (found.Length > 0) Log.Write("AC EVO: car " + found);
        }

        /// <summary>A NUL-terminated printable ASCII string, or "" if the bytes are not one.</summary>
        private string ReadAscii(int off, int len)
        {
            int end = -1;
            for (int i = 0; i < len; i++)
            {
                byte c = _buf[off + i];
                if (c == 0) { end = i; break; }
                if (c < 0x20 || c > 0x7E) return "";
            }
            if (end <= 0) return "";
            return System.Text.Encoding.ASCII.GetString(_buf, off, end).Trim();
        }

        /// <summary>"bmw_m2_cs_racing" -> "BMW M2 CS Racing"-like display text (keeps names that already have spaces).</summary>
        public static string Pretty(string model)
        {
            if (string.IsNullOrWhiteSpace(model) || model.Contains(' ')) return model;
            var parts = model.Replace('-', '_').Split('_', StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i];
                bool shortAlnum = p.Length <= 3 || System.Linq.Enumerable.Any(p, char.IsDigit);
                parts[i] = shortAlnum ? p.ToUpperInvariant() : char.ToUpperInvariant(p[0]) + p.Substring(1);
            }
            return string.Join(" ", parts);
        }

        private void LogStateChanges()
        {
            string s = $"light={_buf[OffLight]} wiper={_buf[OffWiper]} rain={_buf[OffRain]} L={_buf[OffLeft]} R={_buf[OffRight]} hazard={_buf[OffHazard]} flash={_buf[OffFlash]}";
            if (s == _lastState) return;
            _lastState = s;
            Log.Write("AC EVO state: " + s);
        }

        // =========================================================================================
        // Lights / wipers
        // =========================================================================================

        private int LightTarget => _lightBase == 2 && _highBeam ? 3 : Math.Max(0, _lightBase);

        private void SetLightBase(int b)
        {
            if (b == _lightBase) return;   // repeated requests must not restart the loop (see StepLoop)
            _lightBase = b;
            if (b < 2) _highBeam = false;
            if (_cfg().AcEvo.HasLightStages) { _highBeam = false; ApplyLightStage(); return; }   // the ring decides the stage
            _lights.Start(LightTarget, "stalk");
        }

        /// <summary>
        /// Light stage keys: 1 = off, 2 = low beam, 3 = high beam (the game reports stage - 1). The light ring's three
        /// positions are the three stages: 1st = Light Stage 1, 2nd = Light Stage 2, 3rd = Light Stage 3.
        /// A high beam push toggle (if mapped) puts stage 3 on top of the ring.
        /// </summary>
        private int RingStage => _highBeam ? 3 : Math.Max(0, _lightBase) + 1;

        private void ApplyLightStage()
        {
            if (_lightBase < 0) return;   // ring position not known yet
            int stage = RingStage;
            if (_flashHeld) { _flashRestore = stage; return; }   // the flash lets go to the new position
            TapStage(stage);
        }

        private void TapStage(int stage)
        {
            _stageTapAt = Environment.TickCount64;
            var k = _cfg().AcEvo;
            Tap(stage == 1 ? k.LightStage1 : stage == 2 ? k.LightStage2 : k.LightStage3);
        }

        /// <summary>The stage the game shows (1..3), or 0 if it does not tell (the value stays 0 on some PCs).</summary>
        private int GameStage() => _tele.Valid ? Math.Max(0, Math.Min(2, (int)_buf[OffLight])) + 1 : 0;

        /// <summary>
        /// Flash: high beam while held, or low beam while the high beam is on; on release back to where it was.
        /// "Where it was" is the higher of the game's stage and the stalk's, so a high beam switched on in the game
        /// counts too, and a PC where the game reports nothing still goes back to the ring position.
        /// </summary>
        private void FlashStage(bool on)
        {
            if (on == _flashHeld) return;
            _flashHeld = on;
            if (on)
            {
                // the game's stage only counts when no stage key went out just before: right after a flash it still
                // shows the flash stage, and quick flashes in a row would then go back to the wrong one
                int game = Environment.TickCount64 - _stageTapAt > 800 ? GameStage() : 0;
                _flashRestore = Math.Max(_lightBase < 0 ? 1 : RingStage, game);
                TapStage(_flashRestore == 3 ? 2 : 3);
            }
            else TapStage(_flashRestore);
        }

        /// <summary>Stalk wiper position 0 off / 1 INT / 2 LO / 3 HI -> game stage 1 / 2 / 4 / 5 (1 = off, 2 = slowest).</summary>
        private void WiperStage(int pos)
        {
            var k = _cfg().AcEvo;
            int want = pos <= 0 ? 1 : pos == 1 ? 2 : pos == 2 ? 4 : 5;
            string[] keys = { k.WiperStage1, k.WiperStage2, k.WiperStage3, k.WiperStage4, k.WiperStage5 };
            for (int st = want; st >= 1; st--)   // a stage without a key: the next slower one
                if (!string.IsNullOrWhiteSpace(keys[st - 1])) { Tap(keys[st - 1]); return; }
        }

        private void StageTick(long now)
        {
            if (_flashOffAt >= 0 && now >= _flashOffAt) { _flashOffAt = -1; FlashStage(false); }
        }

        /// <summary>
        /// Steps a game stage with "+" / "-" keys until the shared memory shows the target. Stops at the nearest
        /// stage when the car does not have the target (overshoot) and learns the top stage when "+" wraps around.
        /// </summary>
        private sealed class StepLoop
        {
            private readonly string _name;
            private readonly Func<int> _read;
            private readonly Func<string> _up, _down;
            private readonly Action<string> _tap;
            private int _target = -1, _dir, _tries, _prev = -1, _max = 99;
            private long _next;
            private bool _active;

            public StepLoop(string name, Func<int> read, Func<string> up, Func<string> down, Action<string> tap)
            {
                _name = name; _read = read; _up = up; _down = down; _tap = tap;
            }

            public void Start(int target, string reason)
            {
                _target = Math.Min(target, _max);
                _active = true;
                _tries = 0;
                _dir = 0;
                _prev = -1;
            }

            public void Stop() { _active = false; _max = 99; }

            public void Tick(long now)
            {
                if (!_active || now < _next) return;
                int cur = _read();
                if (cur < 0) return;
                if (cur == _target) { _active = false; return; }

                if (_dir > 0 && _prev >= 0 && cur < _prev)
                {
                    // "+" wrapped around: the previous stage was the highest one
                    _max = _prev;
                    _target = Math.Min(_target, _max);
                    Log.Write($"AC EVO {_name}: this car has stages up to {_max}");
                    if (cur == _target) { _active = false; return; }
                }
                else if ((_dir > 0 && cur > _target) || (_dir < 0 && cur < _target))
                {
                    Log.Write($"AC EVO {_name}: stage {_target} not available on this car, staying at {cur}");
                    _active = false;
                    return;
                }
                if (_tries >= 8)
                {
                    Log.Write($"AC EVO {_name}: did not reach stage {_target} (now {cur}) - is the key bound in the game?");
                    _active = false;
                    return;
                }
                _dir = cur < _target ? 1 : -1;
                string key = _dir > 0 ? _up() : _down();
                if (string.IsNullOrWhiteSpace(key)) { _active = false; return; }
                _tap(key);
                _prev = cur;
                _tries++;
                _next = now + StepWaitMs;
            }
        }

        // =========================================================================================
        // Keyboard output
        // =========================================================================================

        private void Tap(string key)
        {
            if (string.IsNullOrWhiteSpace(key) || !_connected) return;
            if (_taps.Count < 20) _taps.Enqueue(key);
        }

        private void TapTick(long now)
        {
            if (_tapKey != null)
            {
                if (now < _tapUpAt) return;
                KeySender.Send(_tapKey, false);
                _tapKey = null;
                _tapNextAt = now + KeyGapMs;
            }
            if (_taps.Count == 0 || now < _tapNextAt || !_focused) return;
            string key = _taps.Dequeue();
            if (!KeySender.Send(key, true)) return;
            _tapKey = key;
            _tapUpAt = now + KeyDownMs;
        }

        private void WarnOnce(string id, string msg)
        {
            if (_warned.Add(id)) Log.Write(msg);
        }

        // =========================================================================================
        // Shared memory / window
        // =========================================================================================

        private void TryOpen()
        {
            try
            {
                _mmf = MemoryMappedFile.OpenExisting(MapName, MemoryMappedFileRights.Read);
                _view = _mmf.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
                if (_view.Capacity < ReadLen) { Log.Write("AC EVO: shared memory too small - game version not supported"); Close(); return; }
                _lastPacket = int.MinValue;
                _lastPacketChange = Environment.TickCount64;
                if (!_found)
                {
                    Log.Write("AC EVO: game found");
                    var miss = AcEvoBindings.Missing(_cfg().AcEvo);
                    if (miss == null) Log.Write("AC EVO: keyboard bindings file not found");
                    else if (miss.Count > 0) Log.Write("AC EVO: no key in the game for: " + string.Join(", ", miss));
                }
                _found = true;
            }
            catch (FileNotFoundException) { _found = false; Close(); }
            catch (Exception ex) { WarnOnce("open", "AC EVO: cannot read the game data: " + ex.Message); Close(); }
        }

        private void Close()
        {
            try { _view?.Dispose(); } catch { }
            try { _mmf?.Dispose(); } catch { }
            _view = null;
            _mmf = null;
            _live = false;
            _tele = default;
            _carModel = "";
        }

        private static bool GameInFront()
        {
            try
            {
                IntPtr h = GetForegroundWindow();
                if (h == IntPtr.Zero) return false;
                GetWindowThreadProcessId(h, out uint pid);
                using var p = Process.GetProcessById((int)pid);
                return string.Equals(p.ProcessName, ProcessName, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        public void Dispose()
        {
            ReleaseAll();
            Close();
        }
    }
}
