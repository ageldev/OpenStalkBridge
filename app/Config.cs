using System;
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
        HeadlightFlash,
        LightsOff,
        LightsParking,
        LightsLow,
        SpeedLimitCruiseToggle,
        // Cruise
        CruiseToggle,
        CruiseResume,
        CruiseUp,
        CruiseDown,
        // Right stalk
        GearDrive,
        GearNeutral,
        GearReverse,
        GearPark,
        Horn,
        AirHorn,
        ParkingBrakeToggle,
        // Wipers / misc
        WiperMist,
        WiperOff,
        WiperInt,
        WiperLow,
        WiperHigh,
        HazardToggle,
        // Fully custom
        GameInputPulse,
        GameInputHold,
        KeyboardKey,
    }

    public enum Trigger
    {
        Press,
        Release,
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

    [TypeConverter(typeof(ExpandableObjectConverter))]
    public sealed class GameInputNames
    {
        [Description("Left blinker")] public string LeftBlinker { get; set; } = "lblinker";
        [Description("Right blinker")] public string RightBlinker { get; set; } = "rblinker";
        [Description("Light modes (cycles off / parking / low beam)")] public string Light { get; set; } = "light";
        [Description("High beam toggle")] public string HighBeam { get; set; } = "hblight";
        [Description("Headlight flash (held)")] public string Flash { get; set; } = "lighthorn";
        [Description("Hazard warning")] public string Hazard { get; set; } = "flasher";
        [Description("Horn")] public string Horn { get; set; } = "horn";
        [Description("Air horn")] public string AirHorn { get; set; } = "airhorn";
        [Description("Wipers (forward cycle)")] public string Wipers { get; set; } = "wipers";
        [Description("Wipers back (reverse cycle). Empty = only use forward cycle.")] public string WipersBack { get; set; } = "wipersback";
        [Description("Cruise control on/off")] public string Cruise { get; set; } = "cruectrl";
        [Description("Cruise +")] public string CruiseInc { get; set; } = "cruectrlinc";
        [Description("Cruise -")] public string CruiseDec { get; set; } = "cruectrldec";
        [Description("Cruise resume")] public string CruiseResume { get; set; } = "cruectrlres";
        [Description("Parking brake")] public string ParkingBrake { get; set; } = "parkingbrake";
        [Description("Shift up (N->D, R->N)")] public string GearUp { get; set; } = "gearup";
        [Description("Shift down (N->R, D->N)")] public string GearDown { get; set; } = "geardown";
        [Description("Optional direct neutral control (e.g. gear0). Empty = use up/down.")] public string Neutral { get; set; } = "";

        public override string ToString() => "(game control names)";
    }

    public sealed class AppConfig
    {
        // ---- the two options requested on the SCS forum ----
        [Category("1. Stalk behaviour"), DisplayName("EU light stalk layout"),
         Description("Swap pull/push on the left stalk: PULL = headlight flash, PUSH = high beam toggle (common EU layout).")]
        public bool EuLightLayout { get; set; } = false;

        [Category("1. Stalk behaviour"), DisplayName("3-blink comfort turn signal"),
         Description("A short tap on the spring position keeps the indicator on for a few blinks instead of cancelling immediately.")]
        public bool ComfortIndicator { get; set; } = true;

        [Category("1. Stalk behaviour"), DisplayName("Comfort: max tap length (ms)"),
         Description("Releases shorter than this count as a tap (recommended 400-450).")]
        public int ComfortTapMaxMs { get; set; } = 430;

        [Category("1. Stalk behaviour"), DisplayName("Comfort: indicator duration (ms)"),
         Description("How long the indicator stays on after a tap (about 3 flashes = 1900).")]
        public int ComfortDurationMs { get; set; } = 1900;

        [Category("1. Stalk behaviour"), DisplayName("Apply latched positions on connect"),
         Description("When the game connects, apply the current light ring / wiper ring / gear selector / indicator positions.")]
        public bool SyncOnConnect { get; set; } = true;

        [Category("1. Stalk behaviour"), DisplayName("Release parking brake when D/R selected"),
         Description("Selecting D or R releases the parking brake if it is applied.")]
        public bool ReleaseParkingBrakeOnDrive { get; set; } = false;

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

        [Browsable(false)]
        public List<Binding> Bindings { get; set; } = new List<Binding>();

        [Browsable(false)]
        public string LastGamePath { get; set; } = "";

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
                        cfg.Names ??= new GameInputNames();
                        cfg.Bindings ??= new List<Binding>();
                        if (cfg.Bindings.Count == 0) cfg.Bindings = DefaultBindings();
                        return cfg;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("Config could not be read, using defaults: " + ex.Message);
            }
            return new AppConfig { Bindings = DefaultBindings() };
        }

        public void Save()
        {
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOptions()));
        }

        /// <summary>Wizard steps: what to physically do, and which function it maps to.</summary>
        public static readonly (string Prompt, Fn Function)[] WizardSteps =
        {
            ("LEFT stalk: move to LEFT indicator (latched)", Fn.IndicatorLeft),
            ("LEFT stalk: move to RIGHT indicator (latched)", Fn.IndicatorRight),
            ("LEFT stalk: PULL towards you", Fn.HighBeamToggle),
            ("LEFT stalk: PUSH / hold away from you", Fn.HeadlightFlash),
            ("LEFT stalk: press the rocker (speed-limit cruise)", Fn.SpeedLimitCruiseToggle),
            ("LEFT light ring: position 0 (off)  - skip if nothing lights up", Fn.LightsOff),
            ("LEFT light ring: position 1 (parking lights)", Fn.LightsParking),
            ("LEFT light ring: position 2 (low beam)", Fn.LightsLow),
            ("Cruise: rotary/end control (resume)", Fn.CruiseResume),
            ("Cruise: pull (on/off)", Fn.CruiseToggle),
            ("Cruise: hold UP (+)", Fn.CruiseUp),
            ("Cruise: hold DOWN (-)", Fn.CruiseDown),
            ("RIGHT stalk: D position", Fn.GearDrive),
            ("RIGHT stalk: N position", Fn.GearNeutral),
            ("RIGHT stalk: R position", Fn.GearReverse),
            ("RIGHT stalk: P position", Fn.GearPark),
            ("RIGHT stalk: PULL (horn)", Fn.Horn),
            ("RIGHT stalk: push DOWN past lowest position (parking brake)", Fn.ParkingBrakeToggle),
            ("Front wiper ring: MIST", Fn.WiperMist),
            ("Front wiper ring: OFF  - skip if nothing lights up", Fn.WiperOff),
            ("Front wiper ring: INT", Fn.WiperInt),
            ("Front wiper ring: LO", Fn.WiperLow),
            ("Front wiper ring: HI", Fn.WiperHigh),
            ("Rear wiper ring: turn DOWN momentarily from OFF (hazard lights)", Fn.HazardToggle),
        };

        public static List<Binding> DefaultBindings()
        {
            var list = new List<Binding>();
            foreach (var s in WizardSteps)
                list.Add(new Binding { Button = 0, Function = s.Function, Note = s.Prompt });
            return list;
        }
    }
}
