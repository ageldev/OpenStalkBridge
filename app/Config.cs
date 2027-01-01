using System;
using System.Linq;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenStalkBridge
{
    /// <summary>Everything a stalk position can be mapped to.</summary>
    public enum Fn
    {
        None,
        // Left stalk
        IndicatorLeft,
        IndicatorRight,
        IndicatorOff,
        HighBeamToggle,
        HeadlightFlash,       // on while held
        HeadlightFlashOnce,   // one traditional flash
        HeadlightFlasher,     // repeated flashing while held
        LightsOff,
        LightsParking,
        LightsLow,
        SpeedLimitCruiseToggle,
        // Cruise
        CruiseToggle,
        CruiseResume,
        CruiseUp,
        CruiseDown,
        CruiseOn,        // turns cruise on only if it is off
        CruiseOff,       // turns cruise off only if it is on
        CruiseSetMinus,  // SET/-: off -> set current speed, on -> slower (repeat)
        CruiseResPlus,   // RES/+: off -> resume last speed, on -> faster (repeat)
        // Right stalk
        GearDrive,
        GearNeutral,
        GearReverse,
        GearPark,
        Horn,
        AirHorn,
        ParkingBrakeToggle,
        ParkingBrakeOn,   // only if released
        ParkingBrakeOff,  // only if applied
        // Wipers / misc
        WiperMist,
        WiperOff,
        WiperInt,
        WiperLow,
        WiperHigh,
        HazardToggle,
        BeaconOn,
        BeaconOff,
        SirenToggle,          // BeamNG: light bar siren on / off
        RainLight,        // on while the switch is on (AC EVO: rear rain light)
        // Retarder
        RetarderUp,
        RetarderDown,
        RetarderOff,
        RetarderLevel,
        // Engine brake (ETS2 / ATS)
        EngineBrakeUp,
        EngineBrakeDown,
        EngineBrakeOff,
        EngineBrakeLevel,
        EngineBrakeToggle,
        // Fully custom
        GameInputPulse,
        GameInputHold,
        KeyboardKey,
        // OMSI 2 buses
        FogFront,         // front fog lights on / off
        FogRearOn,
        FogRearOff,
        Door1,            // OMSI door key Num / (front door)
        Door2,            // OMSI door key Num * (rear doors)
        Door3,            // OMSI door key Num - (bus stop brake / door release on many buses)
        Kneeling,
        Washer,           // windscreen washer (held)
        Door4,            // OMSI door key Num +
        FogCycle,         // OMSI fog switch: rear fog on / off (front -> front + rear -> off on buses with front fog)
        StopDoors,        // OMSI bus stop: stop brake + front door (+ rear doors if a stop was requested); again: close, release
        BusRetarderOff,   // OMSI retarder off
        BusRetarderBrake, // OMSI retarder with the brake pedal
        BusRetarderOn,    // OMSI retarder on its own (MAN: "direct", stage 2)
        BusRetarderLevel, // OMSI retarder lever position (Param = 0 .. 4)
        // OMSI: everything else in the cockpit, worked out from the bus's own scripts (see Engine.BusCockpit)
        BusCabinLight, BusCabinStep, BusDriverLight, BusMirrorHeat, BusFan, BusAircon, BusBlindDown, BusBlindUp,
        BusCruiseToggle, BusCruiseUp, BusCruiseDown, BusCruiseOff, BusLimiter,
        BusRetarderToggle, BusRetarderUp, BusRetarderDown,
        BusStopBrake, BusAsr, BusRaise, BusLower, BusArticulation, BusEngine, BusPower, BusNextStop,
        HeadlightFlashTriple, // AC EVO: the game's "Flashing Lights" (race-style flashes)
    }

    public enum Trigger
    {
        Press,      // instantly when pressed (held functions stay on while held)
        Release,    // when the position is left
        Tap,        // short press (waits for the double-tap window if the button also has a DoubleTap row)
        LongPress,  // held longer than LongPressMs
        DoubleTap,  // two presses within DoubleTapMs
    }

    public sealed class Binding
    {
        public int Button { get; set; }
        public Trigger Trigger { get; set; } = Trigger.Press;
        public Fn Function { get; set; }
        public string Param { get; set; } = "";
        public string Note { get; set; } = "";

        public Binding Clone() => (Binding)MemberwiseClone();
    }

    /// <summary>
    /// Keyboard keys OpenStalk presses in Assetto Corsa EVO. The same keys must be bound in the game
    /// (Controls). Names are System.Windows.Forms.Keys names, e.g. "NumPad7", "F9", "K".
    /// </summary>
    public sealed class AcEvoKeys
    {
        public string LeftIndicator { get; set; } = "NumPad7";
        public string RightIndicator { get; set; } = "NumPad9";
        public string Hazard { get; set; } = "NumPad8";
        public string Flash { get; set; } = "NumPad5";
        public string LightUp { get; set; } = "";             // Light Cycle + (only used without stage keys)
        public string LightDown { get; set; } = "";           // Light Cycle - (only used without stage keys)
        public string WiperUp { get; set; } = "";             // Wiper Cycle + (only used without stage keys)
        public string WiperDown { get; set; } = "";           // Wiper Cycle -
        public string Horn { get; set; } = "";               // empty = the horn stays on the wheel
        public string RainLights { get; set; } = "NumPad2";

        // Direct stages (1.5.1): one key per stage, so no stepping and no reading the stage back from the game.
        // All on the number pad (NumLock on), where the old cycle keys were (Num 1 / 3 / 4 / 6).
        public string LightStage1 { get; set; } = "NumPad1";   // headlights off (position lights stay on)
        public string LightStage2 { get; set; } = "NumPad3";   // low beam
        public string LightStage3 { get; set; } = "NumPad6";   // high beam
        public string WiperStage1 { get; set; } = "NumPad0";   // wipers off
        public string WiperStage2 { get; set; } = "NumPad4";   // slowest (stalk INT, single wipe)
        public string WiperStage3 { get; set; } = "";          // not used by the stalk
        public string WiperStage4 { get; set; } = "Decimal";   // stalk LO
        public string WiperStage5 { get; set; } = "Divide";    // stalk HI, fastest

        // stage keys set here AND bound to the same keys in the game (checked when the game starts / keys are written)
        [JsonIgnore] public bool HasLightStages => AcEvoBindings.LightsReady && !string.IsNullOrWhiteSpace(LightStage1) && !string.IsNullOrWhiteSpace(LightStage2) && !string.IsNullOrWhiteSpace(LightStage3);
        [JsonIgnore] public bool HasWiperStages => AcEvoBindings.WipersReady && !string.IsNullOrWhiteSpace(WiperStage1) && !string.IsNullOrWhiteSpace(WiperStage2);
    }

    [TypeConverter(typeof(ExpandableObjectConverter))]
    public sealed class GameInputNames
    {
        /// <summary>Versions up to 1.2.0 shipped wrong names for these controls; correct them in saved configs.</summary>
        public void FixKnownWrongNames()
        {
            if (Hazard == "flasher") Hazard = "flasher4way";
            if (Cruise == "cruectrl") Cruise = "cruiectrl";
            if (CruiseInc == "cruectrlinc") CruiseInc = "cruiectrlinc";
            if (CruiseDec == "cruectrldec") CruiseDec = "cruiectrldec";
            if (CruiseResume == "cruectrlres") CruiseResume = "cruiectrlres";
            if (string.IsNullOrWhiteSpace(Neutral)) Neutral = "gear0";
        }

        [Description("Left blinker")] public string LeftBlinker { get; set; } = "lblinker";
        [Description("Right blinker")] public string RightBlinker { get; set; } = "rblinker";
        [Description("Light modes (cycles off / parking / low beam)")] public string Light { get; set; } = "light";
        [Description("High beam toggle")] public string HighBeam { get; set; } = "hblight";
        [Description("Headlight flash (held)")] public string Flash { get; set; } = "lighthorn";
        [Description("Hazard warning")] public string Hazard { get; set; } = "flasher4way";
        [Description("Horn")] public string Horn { get; set; } = "horn";
        [Description("Air horn")] public string AirHorn { get; set; } = "airhorn";
        [Description("Wipers (forward cycle)")] public string Wipers { get; set; } = "wipers";
        [Description("Wipers back (reverse cycle). Empty = only use forward cycle.")] public string WipersBack { get; set; } = "wipersback";
        [Description("Cruise control on/off")] public string Cruise { get; set; } = "cruiectrl";
        [Description("Cruise +")] public string CruiseInc { get; set; } = "cruiectrlinc";
        [Description("Cruise -")] public string CruiseDec { get; set; } = "cruiectrldec";
        [Description("Cruise resume")] public string CruiseResume { get; set; } = "cruiectrlres";
        [Description("Parking brake")] public string ParkingBrake { get; set; } = "parkingbrake";
        [Description("Shift up (N->D, R->N)")] public string GearUp { get; set; } = "gearup";
        [Description("Shift down (N->R, D->N)")] public string GearDown { get; set; } = "geardown";
        [Description("Direct neutral (gear0). Empty = use up/down.")] public string Neutral { get; set; } = "gear0";
        [Description("Direct drive (automatic). Empty = use shift up.")] public string Drive { get; set; } = "drive";
        [Description("Direct reverse (automatic). Empty = use shift down.")] public string Reverse { get; set; } = "reverse";
        [Description("Left blinker, held (on while held)")] public string LeftBlinkerHold { get; set; } = "lblinkerh";
        [Description("Right blinker, held (on while held)")] public string RightBlinkerHold { get; set; } = "rblinkerh";
        [Description("Lights off (direct)")] public string LightOff { get; set; } = "lightoff";
        [Description("Parking lights (direct)")] public string LightPark { get; set; } = "lightpark";
        [Description("Low beam (direct)")] public string LightOn { get; set; } = "lighton";
        [Description("Direct wiper position prefix: wipers0 = off ... wipers3 = fast")] public string WipersLevelPrefix { get; set; } = "wipers";
        [Description("Direct retarder stage prefix: retarder0 ... retarder5")] public string RetarderStagePrefix { get; set; } = "retarder";
        [Description("Beacon")] public string Beacon { get; set; } = "beacon";
        [Description("Retarder +")] public string RetarderUp { get; set; } = "retarderup";
        [Description("Retarder -")] public string RetarderDown { get; set; } = "retarderdown";
        [Description("Engine brake +")] public string EngineBrakeUp { get; set; } = "engbrakeup";
        [Description("Engine brake -")] public string EngineBrakeDown { get; set; } = "engbrakedwn";
        [Description("Engine brake toggle")] public string EngineBrakeToggle { get; set; } = "engbraketog";

        public override string ToString() => "(game control names)";
    }

    public sealed class AppConfig
    {
        /// <summary>Version of the default layout this config has been filled with (see FillDefaults).</summary>
        public const int CurrentDefaultsVersion = 2;
        public int DefaultsVersion { get; set; }

        // ---- the two options requested on the SCS forum ----
        [Category("1. Stalk behavior"), DisplayName("EU light stalk layout"),
         Description("Swap pull/push on the left stalk: PULL = headlight flash, PUSH = high beam toggle (common EU layout).")]
        public bool EuLightLayout { get; set; } = false;

        [Category("1. Stalk behavior"), DisplayName("3-blink comfort turn signal"),
         Description("A short tap on the spring position keeps the indicator on for a few blinks instead of canceling immediately.")]
        public bool ComfortIndicator { get; set; } = true;

        [Category("1. Stalk behavior"), DisplayName("Comfort: max tap length (ms)"),
         Description("Releases shorter than this count as a tap (recommended 400-450).")]
        public int ComfortTapMaxMs { get; set; } = 430;

        [Category("1. Stalk behavior"), DisplayName("Comfort: indicator duration (ms)"),
         Description("How long the indicator stays on after a tap (about 3 flashes = 1900).")]
        public int ComfortDurationMs { get; set; } = 1900;

        [Category("1. Stalk behavior"), DisplayName("BeamNG: 3-blink signal only on newer cars"),
         Description("Realistic: cars older than the year below have no 3-blink lane change signal; a short tap just turns the signal on and the stalk turns it off.")]
        public bool BeamNgComfortByYear { get; set; } = true;

        [Category("1. Stalk behavior"), DisplayName("BeamNG: first model year with the 3-blink signal"),
         Description("The 3-blink lane change signal came in the late 1990s (Mercedes, BMW, VW) and was common by about 2005-2010.")]
        public int BeamNgComfortFromYear { get; set; } = 2005;

        [Category("1. Stalk behavior"), DisplayName("Signal stalk centre button"),
         Description("Button the left stalk reports in its centre position (9 on the MOZA stalk). The stalk only pulses the signal button when it latches; returning to the centre tells a tap from a latch. 0 = off.")]
        public int IndicatorCenterButton { get; set; } = 9;

        [Category("1. Stalk behavior"), DisplayName("Apply latched positions on connect"),
         Description("When the game connects, apply the current light ring / wiper ring / gear selector / indicator positions.")]
        public bool SyncOnConnect { get; set; } = true;

        [Category("1. Stalk behavior"), DisplayName("Release parking brake when D/R selected"),
         Description("Selecting D or R releases the parking brake if it is applied.")]
        public bool ReleaseParkingBrakeOnDrive { get; set; } = false;

        // ---- headlight flash ----
        [Category("1. Stalk behavior"), DisplayName("Headlight flash behavior"),
         Description("hold = on while held, flasher = strobe while held.")]
        public string FlashStyle { get; set; } = "hold";

        [Browsable(false)]
        public int FlashOnceMs { get; set; } = 300; // used when a strobe binding is only tapped

        [Category("1. Stalk behavior"), DisplayName("Flasher rhythm (ms)"),
         Description("On and off time of each flash while the flasher is held.")]
        public int FlasherMs { get; set; } = 250;

        // ---- gestures ----
        [Category("1. Stalk behavior"), DisplayName("Long press time (ms)")]
        public int LongPressMs { get; set; } = 600;

        [Category("1. Stalk behavior"), DisplayName("Double tap window (ms)")]
        public int DoubleTapMs { get; set; } = 350;

        // ---- retarder ----
        [Category("2. Cruise"), DisplayName("Right stalk as retarder lever"),
         Description("The four latched right-stalk positions select retarder stages instead of D/N/R/P.")]
        public bool RightStalkRetarder { get; set; } = false;   // 1.5 setting, read once into TruckRightStalk

        /// <summary>ETS2 (up to 1.6 also ATS): what the right stalk's four positions do - "gears" (D N R P), "retarder", "engbrake" (stages) or "wipers".</summary>
        [Browsable(false)]
        public string TruckRightStalk { get; set; } = "gears";

        /// <summary>ETS2 (up to 1.6 also ATS): what the wiper slide switch (OFF INT LO HI) does - "wipers", "gears", "retarder" or "engbrake".</summary>
        [Browsable(false)]
        public string TruckSlideSwitch { get; set; } = "wipers";

        /// <summary>The same two for ATS (1.7). Empty = not set yet: taken over from the shared choice of 1.6 once.</summary>
        [Browsable(false)]
        public string AtsRightStalk { get; set; } = "";
        [Browsable(false)]
        public string AtsSlideSwitch { get; set; } = "";

        public string RightStalkFor(string? game) => game == "ats" && !string.IsNullOrEmpty(AtsRightStalk) ? AtsRightStalk : TruckRightStalk;
        public string SlideSwitchFor(string? game) => game == "ats" && !string.IsNullOrEmpty(AtsSlideSwitch) ? AtsSlideSwitch : TruckSlideSwitch;

        /// <summary>Only known choices; ATS starts with what ETS2 has.</summary>
        internal void FixTruckStalks()
        {
            static bool Known(string? m) => m is "gears" or "retarder" or "engbrake" or "wipers";
            if (!Known(TruckRightStalk)) TruckRightStalk = "gears";
            if (!Known(TruckSlideSwitch)) TruckSlideSwitch = "wipers";
            if (!Known(AtsRightStalk)) AtsRightStalk = TruckRightStalk;
            if (!Known(AtsSlideSwitch)) AtsSlideSwitch = TruckSlideSwitch;
        }

        [Category("2. Cruise"), DisplayName("Retarder: top position = off"),
         Description("On: top position (P) = off, then R, N, D = stages 1, 2, 3 downwards. Off: bottom (D) = off, stages upwards.")]
        public bool RetarderTopIsOff { get; set; } = false;

        /// <summary>1 = the order of the right stalk's stages was carried over to the 1.7 default (bottom = off).</summary>
        [Browsable(false)]
        public int StageOrderVersion { get; set; }

        // ---- cruise ----
        [Category("2. Cruise"), DisplayName("Cruise step (5 recommended)"),
         Description("Must match the in-game cruise control step. km/h in ETS2, mph in ATS.")]
        public int CruiseStep { get; set; } = 5;

        [Category("2. Cruise"), DisplayName("Speed-limit adjust interval (ms)")]
        public int SpeedLimitIntervalMs { get; set; } = 300;

        [Category("2. Cruise"), DisplayName("Speed-limit: offset (steps)"),
         Description("Target = navigation speed limit + this many cruise steps (can be negative).")]
        public int SpeedLimitOffsetSteps { get; set; } = 0;

        [Category("2. Cruise"), DisplayName("Manual +/- pauses speed-limit mode"),
         Description("Using cruise +/- by hand pauses automatic adjustment until the speed limit changes.")]
        public bool ManualCruisePausesAuto { get; set; } = true;

        [Category("2. Cruise"), DisplayName("Repeat delay (ms)")]
        public int CruiseRepeatDelayMs { get; set; } = 400;

        [Category("2. Cruise"), DisplayName("Repeat interval (ms)")]
        public int CruiseRepeatMs { get; set; } = 180;

        // ---- wipers ----
        [Category("3. Wipers"), DisplayName("MIST: wipe time (ms)"),
         Description("MIST switches wipers to LO for this long, then back off.")]
        public int MistDurationMs { get; set; } = 1300;

        // ---- device ----
        [Category("4. Device"), DisplayName("Vendor ID (hex)")]
        public string DeviceVid { get; set; } = "346E";

        [Category("4. Device"), DisplayName("Product ID (hex)")]
        public string DevicePid { get; set; } = "0024";

        [Category("4. Device"), DisplayName("Debounce (ms)"),
         Description("A switch state must be stable this long before it is used.")]
        public int DebounceMs { get; set; } = 15;

        // ---- game ----
        [Category("5. Game"), DisplayName("Game control names"),
         Description("Semantic input names sent to the plugin. Must exist in openstalk_inputs.txt.")]
        public GameInputNames Names { get; set; } = new GameInputNames();

        /// <summary>Stalk layout for ETS2 / ATS (and the default when no game is connected).</summary>
        [Browsable(false)]
        public List<Binding> Bindings { get; set; } = new List<Binding>();

        /// <summary>Own stalk layouts for the other games: "acevo", "beamng". Created from the defaults on first use.</summary>
        [Browsable(false)]
        public Dictionary<string, List<Binding>> GameBindings { get; set; } = new Dictionary<string, List<Binding>>();

        /// <summary>1 = the AC EVO layout holds AC EVO functions (wipers, rain light) instead of a copy of the truck layout.</summary>
        [Browsable(false)]
        public int AcEvoLayoutVersion { get; set; }

        /// <summary>1 / 2 = AC EVO keys moved to the direct stage keys on the number pad (1.5.1).</summary>
        [Browsable(false)]
        public int AcEvoKeysVersion { get; set; }

        /// <summary>1 = the BeamNG layout has the cruise control stalk (1.5 pre-releases left it empty).</summary>
        [Browsable(false)]
        public int BeamNgLayoutVersion { get; set; }

        /// <summary>BeamNG.drive first-time setup card dismissed.</summary>
        [Browsable(false)]
        public bool BeamNgSetupDone { get; set; }

        /// <summary>Layout name for a telemetry game id: "truck", "acevo", "beamng" or "omsi".</summary>
        public static string ProfileOf(string? gameId) => gameId == "acevo" ? "acevo" : gameId == "beamng" ? "beamng" : gameId == "omsi" ? "omsi" : "truck";

        /// <summary>The bindings that are active for this game (creates the game's layout from the defaults when missing).</summary>
        public List<Binding> BindingsFor(string? gameId)
        {
            string p = ProfileOf(gameId);
            if (p == "truck") return Bindings;
            GameBindings ??= new Dictionary<string, List<Binding>>();
            if (!GameBindings.TryGetValue(p, out var list) || list == null || list.Count == 0)
            {
                // AC EVO used the truck layout before 1.5: start from a copy of it, so nothing changes for the user
                if (p == "acevo" && Bindings.Count > 0)
                {
                    list = JsonSerializer.Deserialize<List<Binding>>(JsonSerializer.Serialize(Bindings, JsonOptions()), JsonOptions()) ?? DefaultBindings();
                    ToAcEvoLayout(list);
                }
                else list = DefaultBindingsFor(p);
                if (p == "acevo") AcEvoLayoutVersion = 1;
                GameBindings[p] = list;
            }
            return list;
        }

        public void ResetBindings(string profile)
        {
            if (profile == "truck") Bindings = DefaultBindings();
            else
            {
                GameBindings ??= new Dictionary<string, List<Binding>>();
                var list = DefaultBindingsFor(profile);
                if (profile == "omsi") SetOmsiStalks(list, OmsiRightStalk, OmsiSlideSwitch);
                
                GameBindings[profile] = list;
            }
        }

        // ---- Assetto Corsa EVO ----
        /// <summary>Drive Assetto Corsa EVO through keyboard keys (bound in the game) and its shared memory.</summary>
        [Browsable(false)]
        public bool AcEvoEnabled { get; set; } = true;

        [Browsable(false)]
        public AcEvoKeys AcEvo { get; set; } = new AcEvoKeys();

        /// <summary>The user has finished the one-time AC EVO setup (hides the setup card).</summary>
        [Browsable(false)]
        public bool AcEvoSetupDone { get; set; }

        /// <summary>AC EVO blinks slower than ETS2/ATS: comfort signal duration there (3 blinks).</summary>
        [Browsable(false)]
        public int AcEvoComfortDurationMs { get; set; } = 2700;

        /// <summary>AC EVO wipers: "stalk" = the right stalk (pull = single wipe, up = faster), "switch" = the wiper slide switch, as in ETS2/ATS.</summary>
        [Browsable(false)]
        public string AcEvoWiperControl { get; set; } = "stalk";

        /// <summary>AC EVO: how long a key is held, and the gap before the next key (ms). Shorter = quicker light /
        /// wiper / gear changes; too short and the game can miss a press.</summary>
        [Browsable(false)]
        public int AcEvoKeyDownMs { get; set; } = 50;

        [Browsable(false)]
        public int AcEvoKeyGapMs { get; set; } = 30;

        /// <summary>AC EVO: the headlight flash uses the game's own "Flashing Lights" key, which flashes race style.</summary>
        [Browsable(false)]
        public bool AcEvoFlashTriple { get; set; }
        [Description("Control BeamNG.drive (needs the OpenStalk Bridge mod in BeamNG's mods folder)")] public bool BeamNgEnabled { get; set; } = true;
        [Description("Control OMSI 2 / openOMSI buses (needs the OpenStalk plugin in OMSI 2\\plugins)")] public bool OmsiEnabled { get; set; } = true;

        /// <summary>OMSI: a small box over the game says that the stalk works, or that the game has to be started again.</summary>
        [Browsable(false)]
        public bool OmsiNotice { get; set; } = true;

        public const int CurrentOmsiLayout = 6;
        /// <summary>Version of the OMSI layout in GameBindings (older ones are replaced by the default once).</summary>
        [Browsable(false)]
        public int OmsiLayoutVersion { get; set; }

        /// <summary>OMSI 2 right stalk: "wipers" (default; gears on the slide switch) or "gears" (as in ETS2/ATS).</summary>
        [Browsable(false)]
        public string OmsiRightStalk { get; set; } = "wipers";

        /// <summary>OMSI 2 wiper slide switch: "wipers", "gears" (default) or "retarder".</summary>
        [Browsable(false)]
        public string OmsiSlideSwitch { get; set; } = "gears";

        /// <summary>openOMSI's folder (it loads plugins from its own plugins folder); found while it runs.</summary>
        [Browsable(false)]
        public string OpenOmsiPath { get; set; } = "";

        /// <summary>OMSI 2 folder chosen by hand (openOMSI or a copy outside Steam). Empty = find the Steam one.</summary>
        [Browsable(false)]
        public string OmsiPath { get; set; } = "";

        /// <summary>Game seen last ("truck" = ETS2/ATS, "acevo"); the UI opens in that layout when no game runs.</summary>
        [Browsable(false)]
        public string LastGame { get; set; } = "truck";

        /// <summary>"ets2" or "ats": which of the two was played last (the settings page starts with it).</summary>
        [Browsable(false)]
        public string LastTruckGame { get; set; } = "ets2";

        /// <summary>The panel is drawn without the graphics card: switched on by itself where a game in front stops it from being painted.</summary>
        [Browsable(false)]
        public bool PanelSoftware { get; set; }

        [Browsable(false)]
        public string LastGamePath { get; set; } = "";

        /// <summary>UI theme: dark, light or system.</summary>
        [Browsable(false)]
        public string Theme { get; set; } = "dark";

        // ---- Windows integration ----
        /// <summary>Mirrors the HKCU Run entry (the registry is the source of truth).</summary>
        [Browsable(false)]
        public bool StartWithWindows { get; set; } = false;

        /// <summary>When started with Windows, stay in the tray instead of opening the window.</summary>
        [Browsable(false)]
        public bool StartMinimized { get; set; } = true;

        /// <summary>The window's X button hides to the tray; Exit is in the tray menu.</summary>
        [Browsable(false)]
        public bool CloseToTray { get; set; } = true;

        /// <summary>UI language: en, tr, de, zh. Empty = follow Windows.</summary>
        [Browsable(false)]
        public string Language { get; set; } = "";

        // ---- Updates ----
        /// <summary>Check GitHub for a newer release at start and every few hours.</summary>
        [Browsable(false)]
        public bool CheckForUpdates { get; set; } = true;

        /// <summary>A release the user chose to skip ("Skip this version"); no card for it.</summary>
        [Browsable(false)]
        public string SkippedVersion { get; set; } = "";

        // ------------------------------------------------------------------------------------

        public static string FilePath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenStalkBridge");
                Directory.CreateDirectory(dir);
                return Path.Combine(dir, "config.json");
            }
        }

        private static JsonSerializerOptions JsonOptions()
        {
            var o = new JsonSerializerOptions { WriteIndented = true };
            o.Converters.Add(new JsonStringEnumConverter());
            return o;
        }

        public static AppConfig Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var cfg = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(FilePath), JsonOptions());
                    if (cfg != null)
                    {
                        if (string.IsNullOrEmpty(cfg.Language)) cfg.Language = AutoStart.InstallerLanguage();
                        cfg.Names ??= new GameInputNames();
                        cfg.AcEvo ??= new AcEvoKeys();
                        if (cfg.AcEvoKeysVersion < 1)
                        {
                            // 1.5.1: stage keys on the number pad; the cycle keys there are not needed any more
                            var k = cfg.AcEvo; var d = new AcEvoKeys();
                            bool F(string v) => v.Length >= 3 && v[0] == 'F' && int.TryParse(v.Substring(1), out int n) && n >= 13;
                            if (k.LightUp == "NumPad6") k.LightUp = "";
                            if (k.LightDown == "NumPad4") k.LightDown = "";
                            if (k.WiperUp == "NumPad3") k.WiperUp = "";
                            if (k.WiperDown == "NumPad1") k.WiperDown = "";
                            if (F(k.LightStage1)) k.LightStage1 = d.LightStage1;
                            if (F(k.LightStage2)) k.LightStage2 = d.LightStage2;
                            if (F(k.LightStage3)) k.LightStage3 = d.LightStage3;
                            if (F(k.WiperStage1)) k.WiperStage1 = d.WiperStage1;
                            if (F(k.WiperStage2)) k.WiperStage2 = d.WiperStage2;
                            if (F(k.WiperStage3)) k.WiperStage3 = d.WiperStage3;
                            if (F(k.WiperStage4)) k.WiperStage4 = d.WiperStage4;
                            if (F(k.WiperStage5)) k.WiperStage5 = d.WiperStage5;
                            cfg.AcEvoKeysVersion = 1;
                        }
                        if (cfg.AcEvoKeysVersion < 2)
                        {
                            // test builds of 1.5.1 took over keys found in the game (F2, F3 ...): back to the number pad
                            var k = cfg.AcEvo; var d = new AcEvoKeys();
                            k.LightStage1 = d.LightStage1; k.LightStage2 = d.LightStage2; k.LightStage3 = d.LightStage3;
                            k.WiperStage1 = d.WiperStage1; k.WiperStage2 = d.WiperStage2; k.WiperStage3 = d.WiperStage3;
                            k.WiperStage4 = d.WiperStage4; k.WiperStage5 = d.WiperStage5;
                            cfg.AcEvoKeysVersion = 2;
                        }
                        cfg.Names.FixKnownWrongNames();
                        // 1.5: "right stalk as retarder lever" is now the retarder choice of the right stalk
                        if (cfg.RightStalkRetarder) { cfg.TruckRightStalk = "retarder"; cfg.RightStalkRetarder = false; }
                        cfg.FixTruckStalks();   // 1.7: ETS2 and ATS each have their own choice
                        if (cfg.StageOrderVersion < 1)
                        {
                            // 1.7: bottom = off is the default now (at the top the stalk cannot be pulled). Who already
                            // drives with the right stalk as retarder keeps the order they are used to.
                            if (cfg.TruckRightStalk != "retarder" && cfg.AtsRightStalk != "retarder") cfg.RetarderTopIsOff = false;
                            cfg.StageOrderVersion = 1;
                        }
                        cfg.Bindings ??= new List<Binding>();
                        cfg.GameBindings ??= new Dictionary<string, List<Binding>>();
                        // AC EVO layouts made by 1.5 pre-releases still hold truck functions
                        if (cfg.AcEvoLayoutVersion < 1 && cfg.GameBindings.TryGetValue("acevo", out var evoList) && evoList != null)
                            ToAcEvoLayout(evoList);
                        cfg.BindingsFor("acevo"); cfg.BindingsFor("beamng"); cfg.BindingsFor("omsi");   // create the game layouts, so the UI shows them
                        if (cfg.OmsiRightStalk != "gears" && cfg.OmsiRightStalk != "wipers" && cfg.OmsiRightStalk != "retarder") cfg.OmsiRightStalk = "wipers";
                        if (cfg.OmsiSlideSwitch != "gears" && cfg.OmsiSlideSwitch != "wipers" && cfg.OmsiSlideSwitch != "retarder") cfg.OmsiSlideSwitch = "gears";
                        // the OMSI layout changed a lot during the 1.6 tests: start those from the current default once
                        if (cfg.OmsiLayoutVersion < CurrentOmsiLayout)
                        {
                            cfg.GameBindings ??= new Dictionary<string, List<Binding>>();
                            var ol = DefaultBindingsFor("omsi");
                            SetOmsiStalks(ol, cfg.OmsiRightStalk, cfg.OmsiSlideSwitch);
                            cfg.GameBindings["omsi"] = ol;
                            cfg.OmsiLayoutVersion = CurrentOmsiLayout;
                        }
                        cfg.AcEvoLayoutVersion = 1;
                        // BeamNG layouts of 1.5 pre-releases: the cruise stalk was left empty, give it the cruise functions
                        if (cfg.BeamNgLayoutVersion < 1 && cfg.GameBindings.TryGetValue("beamng", out var bngList) && bngList != null)
                        {
                            foreach (var bb in bngList)
                                if (bb.Button >= 25 && bb.Button <= 28 && bb.Trigger == Trigger.Press && bb.Function == Fn.None)
                                {
                                    var d = DefaultBindingsFor("beamng").FirstOrDefault(x => x.Button == bb.Button && x.Trigger == Trigger.Press);
                                    if (d != null) { bb.Function = d.Function; bb.Note = d.Note; }
                                }
                        }
                        cfg.BeamNgLayoutVersion = 1;
                        // configs from earlier versions: give every still-empty button its default function,
                        // keep everything the user has assigned
                        if (cfg.DefaultsVersion < CurrentDefaultsVersion)
                        {
                            int filled = FillDefaults(cfg.Bindings);
                            cfg.DefaultsVersion = CurrentDefaultsVersion;
                            Log.Write($"Default layout applied to {filled} empty button(s)");
                            try { cfg.Save(); } catch { }
                        }
                        return cfg;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("Config could not be read, using defaults: " + ex.Message);
            }
            var fresh = new AppConfig { Bindings = DefaultBindings(), DefaultsVersion = CurrentDefaultsVersion, Language = AutoStart.InstallerLanguage() };
            fresh.FixTruckStalks();
            fresh.BindingsFor("acevo"); fresh.BindingsFor("beamng"); fresh.BindingsFor("omsi");
            fresh.OmsiLayoutVersion = CurrentOmsiLayout;
            fresh.BeamNgLayoutVersion = 1;
            fresh.StageOrderVersion = 1;
            return fresh;
        }

        /// <summary>
        /// For every button that has no function at all (missing, or only "None" rows), replace its rows
        /// with the default rows. Buttons the user has assigned are left untouched. Returns the number filled.
        /// </summary>
        public static int FillDefaults(List<Binding> bindings)
        {
            var defaults = DefaultBindings();
            int filled = 0;
            foreach (int button in defaults.Select(d => d.Button).Distinct())
            {
                var mine = bindings.Where(b => b.Button == button).ToList();
                if (mine.Any(b => b.Function != Fn.None)) continue;
                var def = defaults.Where(d => d.Button == button).ToList();
                if (!def.Any(d => d.Function != Fn.None)) continue;
                bindings.RemoveAll(b => b.Button == button);
                bindings.AddRange(def);
                filled++;
            }
            bindings.Sort((x, y) => x.Button.CompareTo(y.Button));
            return filled;
        }

        public void Save()
        {
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOptions()));
        }

        /// <summary>
        /// Default layout of the MOZA multi-function stalk (button numbers as reported by Windows).
        /// Unknown positions stay "None": press them on the Mapping page and pick a function.
        /// </summary>
        public static List<Binding> DefaultBindings()
        {
            var known = new Dictionary<int, (Fn Func, string Note)>
            {
                [1] = (Fn.LightsOff, "Light switch: all lights off"),
                [2] = (Fn.LightsParking, "Light switch: parking lights"),
                [3] = (Fn.LightsLow, "Light switch: low beam"),
                [4] = (Fn.HighBeamToggle, "Left stalk: high beam"),
                [6] = (Fn.HeadlightFlash, "Left stalk: headlight flash"),
                [7] = (Fn.HeadlightFlasher, "Fog switch (no fog lights in game): strobe"),
                [8] = (Fn.IndicatorRight, "Left stalk: right indicator"),
                [9] = (Fn.None, "Left stalk center - indicators cancel themselves, leave empty"),
                [10] = (Fn.IndicatorLeft, "Left stalk: left indicator"),
                [11] = (Fn.BeaconOff, "REAR ring OFF (no rear wiper in game): beacon off"),
                [12] = (Fn.BeaconOn, "REAR ring ON (no rear wiper in game): beacon on"),
                [13] = (Fn.HazardToggle, "REAR washer slider: hazard lights"),
                [14] = (Fn.WiperMist, "Wiper switch: MIST (single wipe)"),
                [15] = (Fn.WiperOff, "Wiper switch: OFF"),
                [16] = (Fn.WiperInt, "Wiper switch: INT"),
                [17] = (Fn.WiperLow, "Wiper switch: LO"),
                [18] = (Fn.WiperHigh, "Wiper switch: HI"),
                [19] = (Fn.Horn, "Right stalk: washer button - horn"),
                [20] = (Fn.ParkingBrakeToggle, "Right stalk: bottom (spring) - parking brake on / off"),
                [21] = (Fn.GearDrive, "Right stalk: rest position - D"),
                [22] = (Fn.GearNeutral, "Right stalk: one up - N"),
                [23] = (Fn.GearReverse, "Right stalk: two up - R"),
                [24] = (Fn.GearPark, "Right stalk: top - P (N + parking brake)"),
                [25] = (Fn.CruiseOn, "Cruise stalk: ON"),
                [26] = (Fn.CruiseSetMinus, "Cruise stalk: SET / -"),
                [27] = (Fn.CruiseResPlus, "Cruise stalk: RES / +"),
                [28] = (Fn.CruiseOff, "Cruise stalk: OFF (pull)"),
            };
            var list = new List<Binding>();
            for (int n = 1; n <= 28; n++)
            {
                var b = new Binding { Button = n, Function = Fn.None };
                if (known.TryGetValue(n, out var k)) { b.Function = k.Func; b.Note = k.Note; }
                list.Add(b);
            }
            // leaving P releases the parking brake
            list.Add(new Binding { Button = 24, Trigger = Trigger.Release, Function = Fn.ParkingBrakeOff, Note = "Leaving P: release parking brake" });
            return list;
        }

        /// <summary>Default layout of one game: "truck", "acevo" (the truck layout; the engine turns it into the car layout) or "beamng".</summary>
        /// <summary>
        /// Turns a truck layout into the AC EVO one. Until 1.5 the engine did this while driving (by button number);
        /// now the AC EVO layout holds the real functions, so the Mapping page shows what each position does.
        /// Right stalk: 19 = single wipe, 20 = not used, 21 (rest) = off, 22 / 23 / 24 = wiper stage 1 / 2 / 3.
        /// </summary>
        public static void ToAcEvoLayout(List<Binding> list)
        {
            list.RemoveAll(b => b.Button >= 19 && b.Button <= 24 && b.Trigger != Trigger.Press);
            foreach (var b in list)
            {
                if (b.Trigger != Trigger.Press) continue;
                Fn f = b.Function;
                switch (b.Button)
                {
                    case 19: f = Fn.WiperMist; break;
                    case 20: f = Fn.None; break;
                    case 21: f = Fn.WiperOff; break;
                    case 22: f = Fn.WiperInt; break;
                    case 23: f = Fn.WiperLow; break;
                    case 24: f = Fn.WiperHigh; break;
                    default:
                        if (b.Button == 7 && f == Fn.HeadlightFlasher) f = Fn.RainLight;   // the fog switch: rear rain light
                        else if (f == Fn.HighBeamToggle) f = Fn.HeadlightFlash;              // high beam is on the light ring
                        else if (f == Fn.GearDrive) f = Fn.WiperOff;
                        else if (f == Fn.GearNeutral) f = Fn.WiperInt;
                        else if (f == Fn.GearReverse) f = Fn.WiperLow;
                        else if (f == Fn.GearPark) f = Fn.WiperHigh;
                        else if (f == Fn.ParkingBrakeToggle) f = Fn.WiperMist;
                        else if (f == Fn.ParkingBrakeOn || f == Fn.ParkingBrakeOff) f = Fn.None;
                        break;
                }
                if (f != b.Function) { b.Function = f; b.Note = ""; }
            }
        }

        /// <summary>
        /// OMSI 2 layout (from the truck one). Left stalk as in ETS2/ATS; fog switch = fog lights; cruise stalk = front door (ring), requested doors (up), kneeling (down), horn (pull). Right stalk pull = washer.
        /// wipers = true: wipers on the right stalk (off / interval / slow / fast), D / N / R / P on the wiper slide switch.
        /// wipers = false: D / N / R / P on the right stalk as in ETS2/ATS, wipers on the slide switch.
        /// </summary>
        public static void ToOmsiLayout(List<Binding> list, bool wipers)
        {
            void SetFn(int button, Fn f, string note)
            {
                bool found = false;
                foreach (var b in list) if (b.Button == button && b.Trigger == Trigger.Press) { b.Function = f; b.Note = note; b.Param = ""; found = true; }
                if (!found) list.Add(new Binding { Button = button, Function = f, Note = note });
            }
            SetFn(7, Fn.FogCycle, "Fog switch: rear fog light (front fog first on buses that have it)");
            SetFn(11, Fn.None, "");
            SetFn(12, Fn.None, "");
            SetFn(25, Fn.Door1, "Cruise stalk ring: front door (Num /)");
            SetFn(26, Fn.Kneeling, "Cruise stalk down (SET / -): kneeling");
            SetFn(27, Fn.StopDoors, "Cruise stalk up (RES / +): stop brake, then the doors passengers asked for / close them");
            SetFn(28, Fn.Horn, "Cruise stalk pull: horn");
            SetOmsiRightStalk(list, wipers);
        }

        /// <summary>Right stalk / wiper slide switch of the OMSI layout (old two-way choice).</summary>
        public static void SetOmsiRightStalk(List<Binding> list, bool wipers) => SetOmsiStalks(list, wipers ? "wipers" : "gears", wipers ? "gears" : "wipers");

        /// <summary>
        /// The right stalk (positions 21-24, bottom 20) and the wiper slide switch (MIST 14, OFF..HI 15-18) of the OMSI
        /// layout, each "wipers", "gears" or "retarder". Pulling the right stalk (19) is always the washer.
        /// </summary>
        public static void SetOmsiStalks(List<Binding> list, string stalk, string slide)
        {
            list.RemoveAll(b => b.Button >= 14 && b.Button <= 24 && b.Trigger != Trigger.Press);
            void SetFn(int button, Fn f, string note, string param = "")
            {
                bool found = false;
                foreach (var b in list) if (b.Button == button && b.Trigger == Trigger.Press) { b.Function = f; b.Note = note; b.Param = param; found = true; }
                if (!found) list.Add(new Binding { Button = button, Function = f, Note = note, Param = param });
            }
            // extra = the spring position (stalk bottom / slide MIST), first = the four latched positions
            void Group(string mode, int extra, int first, string name)
            {
                switch (mode)
                {
                    case "gears":
                        SetFn(extra, Fn.ParkingBrakeToggle, name + ": parking brake on / off");
                        SetFn(first, Fn.GearDrive, name + ": D");
                        SetFn(first + 1, Fn.GearNeutral, name + ": N");
                        SetFn(first + 2, Fn.GearReverse, name + ": R");
                        SetFn(first + 3, Fn.GearPark, name + ": P (N + parking brake)");
                        list.Add(new Binding { Button = first + 3, Trigger = Trigger.Release, Function = Fn.ParkingBrakeOff, Note = "Leaving P: release parking brake" });
                        break;
                    case "retarder":
                        SetFn(extra, Fn.None, "");
                        for (int lv = 0; lv <= 3; lv++)
                            SetFn(first + lv, Fn.BusRetarderLevel, lv == 0 ? name + ": retarder off" : $"{name}: retarder step {lv}",
                                  lv.ToString(System.Globalization.CultureInfo.InvariantCulture));
                        break;
                    default:
                        SetFn(extra, Fn.None, "");
                        SetFn(first, Fn.WiperOff, name + ": wipers off");
                        SetFn(first + 1, Fn.WiperInt, name + ": wipers interval");
                        SetFn(first + 2, Fn.WiperLow, name + ": wipers slow");
                        SetFn(first + 3, Fn.WiperHigh, name + ": wipers fast");
                        break;
                }
            }
            SetFn(19, Fn.Washer, "Right stalk pull: washer");
            Group(stalk, 20, 21, "Right stalk");
            Group(slide, 14, 15, "Slide switch");
            list.Sort((x, y) => x.Button.CompareTo(y.Button));
        }

        public static List<Binding> DefaultBindingsFor(string profile)
        {
            var list = DefaultBindings();
            if (profile == "acevo") { ToAcEvoLayout(list); return list; }
            if (profile == "omsi") { ToOmsiLayout(list, true); return list; }
            if (profile != "beamng") return list;
            void SetFn(int button, Fn f, string note)
            {
                foreach (var b in list) if (b.Button == button && b.Trigger == Trigger.Press) { b.Function = f; b.Note = note; }
            }
            // high beam is on the light ring in BeamNG, so both push and pull flash the headlights
            SetFn(4, Fn.HeadlightFlash, "Left stalk: headlight flash (high beam is on the light ring)");
            SetFn(7, Fn.RainLight, "Fog switch: fog lights");
            foreach (int n in new[] { 14, 15, 16, 17, 18 }) SetFn(n, Fn.None, "BeamNG cars have no wiper control");
            SetFn(20, Fn.None, "");
            SetFn(11, Fn.BeaconOff, "REAR ring OFF: light bar off");
            SetFn(12, Fn.BeaconOn, "REAR ring ON: light bar on (police and service cars)");
            SetFn(24, Fn.GearPark, "Right stalk: top - P");
            SetFn(25, Fn.CruiseToggle, "Cruise stalk: ON / OFF (on = hold the current speed)");
            SetFn(28, Fn.CruiseOff, "Cruise stalk: cancel (RES brings the speed back)");
            list.RemoveAll(b => b.Button == 24 && b.Trigger == Trigger.Release);
            // police cars: double tap the washer button for the siren (the horn stays on a single press)
            list.Add(new Binding { Button = 19, Trigger = Trigger.DoubleTap, Function = Fn.SirenToggle, Note = "Police cars: siren on / off" });
            return list;
        }
    }
}
