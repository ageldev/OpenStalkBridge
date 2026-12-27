using System;

namespace OpenStalkBridge
{
    /// <summary>
    /// What the engine needs from a game: its state (telemetry) and a way to operate named game controls.
    /// Implemented by the ETS2/ATS plugin connection (<see cref="PipeClient"/>) and by Assetto Corsa EVO
    /// (<see cref="AcEvoLink"/>, shared memory + keyboard).
    /// </summary>
    public interface IGameLink
    {
        bool Connected { get; }
        TeleSnapshot Telemetry { get; }
        /// <summary>Control names this game offers (used to pick direct controls over toggles).</summary>
        string[] PluginInputs { get; }
        string RejectedControls { get; }
        string ShifterType { get; }
        void Pulse(string input, int count = 1);
        void Set(string input, bool on);
        void ReleaseAll();
    }

    /// <summary>Sends to Assetto Corsa EVO or BeamNG.drive while one is being driven, otherwise to the ETS2/ATS plugin.</summary>
    public sealed class GameRouter : IGameLink
    {
        private readonly PipeClient _pipe;
        private readonly AcEvoLink _evo;
        private readonly BeamNgLink _bng;
        private readonly OmsiLink _omsi;

        public GameRouter(PipeClient pipe, AcEvoLink evo, BeamNgLink bng, OmsiLink omsi)
        {
            _pipe = pipe;
            _evo = evo;
            _bng = bng;
            _omsi = omsi;
        }

        private IGameLink Active => _evo.Connected ? _evo : _bng.Connected ? _bng : _omsi.Connected ? _omsi : _pipe;

        public bool IsAcEvo => _evo.Connected;
        public bool IsBeamNg => !_evo.Connected && _bng.Connected;
        public bool IsOmsi => !_evo.Connected && !_bng.Connected && _omsi.Connected;
        public string BeamNgCar => _bng.CarName;
        public string BeamNgGear => _bng.GearLetter;
        public bool BeamNgManual => _bng.Manual;
        public string BeamNgGearText => _bng.GearText;
        public bool BeamNgSiren => _bng.Siren;
        public string AcEvoCar => AcEvoCars.Name(_evo.CarModel);
        public bool AcEvoFrontFog => AcEvoCars.FrontFog(_evo.CarModel);
        public bool AcEvoRearFog => AcEvoCars.RearFog(_evo.CarModel);
        public bool AcEvoRainLight => AcEvoCars.RainLight(_evo.CarModel);
        public bool Connected => Active.Connected;
        public TeleSnapshot Telemetry => Active.Telemetry;
        public string[] PluginInputs => Active.PluginInputs;
        public string RejectedControls => Active.RejectedControls;
        public string ShifterType => Active.ShifterType;
        public void Pulse(string input, int count = 1) => Active.Pulse(input, count);
        public void Set(string input, bool on) => Active.Set(input, on);
        public void ReleaseAll()
        {
            _evo.ReleaseAll();
            _bng.ReleaseAll();
            _omsi.ReleaseAll();
            _pipe.ReleaseAll();
        }
    }
}

namespace OpenStalkBridge
{
    /// <summary>
    /// What we know about AC EVO cars, checked in the game by the user (v1.4.0): a shorter official name for
    /// the long ones, and which fog lights the car has. Cars are matched by words in the game's car id, so a
    /// renamed id only loses the short name. Unknown cars: no front fog light, a rear fog / rain light.
    /// </summary>
    public static class AcEvoCars
    {
        // Rain = the car has a race rain light (red RAIN switch) instead of / next to a rear fog light
        private record Car(string[] Words, string? Name, bool FrontFog, bool RearFog, bool Rain = false);

        // order matters: the first entry whose words are all in the car id wins
        private static readonly Car[] Cars =
        {
            new(new[] { "abarth" },                 null, true,  true),
            new(new[] { "trueno" },                 "Toyota AE86 Trueno", false, false),
            new(new[] { "ae86" },                   "Toyota AE86 Trueno", false, false),
            new(new[] { "supra" },                  null, false, false),
            new(new[] { "camaro" },                 null, false, false),
            new(new[] { "240z" },                   null, false, false),
            new(new[] { "rx7" },                    null, false, false),
            new(new[] { "golf", "mk1" },            null, false, false),
            new(new[] { "r8", "gt4" },              null, false, false),
            // race cars with a rain light
            new(new[] { "academy" },                null, false, true, true),   // Caterham Academy: rear fog + rain light
            new(new[] { "r8", "gt2" },              null, false, false, true),
            new(new[] { "r8", "gt3" },              null, false, false, true),
            new(new[] { "m4", "gt3" },              null, false, false, true),
            new(new[] { "296", "gt3" },             null, false, false, true),
            new(new[] { "488" },                    null, false, false, true),
            new(new[] { "f2004" },                  "Ferrari F2004", false, false, true),
            new(new[] { "sf25" },                   null, false, false, true),
            new(new[] { "mustang", "gt3" },         null, false, false, true),
            new(new[] { "nsx" },                    null, false, false, true),
            new(new[] { "xbow" },                   null, false, false, true),
            new(new[] { "trofeo" },                 "Lamborghini Huracán ST EVO2", false, false, true),
            new(new[] { "amg", "gt2" },             null, false, false, true),
            new(new[] { "cayman", "clubsport" },    "Porsche 718 Cayman GT4 CS", false, false, true),
            new(new[] { "gt2", "clubsport" },       "Porsche 911 GT2 RS CS Evo", false, false, true),
            new(new[] { "gt3", "cup" },             null, false, false, true),
            new(new[] { "rennsport" },              "Porsche 911 GT3 R Rennsport", false, false, true),
            new(new[] { "935" },                    null, false, false, true),
            new(new[] { "a290" },                   null, false, false, true),
            new(new[] { "sprint", "gta" },          null, false, false, true),
            // long names, rear fog light
            new(new[] { "delta", "integrale" },     "Lancia Delta Integrale Evo II", false, true),
            new(new[] { "190e" },                   "Mercedes-Benz 190E Evo II", false, true),
            new(new[] { "a45" },                    "Mercedes-AMG A45 S", false, true),
            new(new[] { "countach" },               "Lamborghini Countach QV", false, true),
            new(new[] { "r8", "v10" },              "Audi R8 V10 Performance", false, true),
            new(new[] { "964" },                    "Porsche 911 Turbo 3.6", false, true),
        };

        private static Car? Find(string? model)
        {
            if (string.IsNullOrWhiteSpace(model)) return null;
            var sb = new System.Text.StringBuilder();
            foreach (char c in model.ToLowerInvariant()) if (char.IsLetterOrDigit(c)) sb.Append(c);
            string id = sb.ToString();
            foreach (var car in Cars)
                if (System.Linq.Enumerable.All(car.Words, w => id.Contains(w))) return car;
            return null;
        }

        public static string Name(string? model)
        {
            var car = Find(model);
            if (car?.Name != null) return car.Name;
            string pretty = AcEvoLink.Pretty(model ?? "");
            return pretty.Length > 30 ? pretty.Substring(0, 29).TrimEnd() + "…" : pretty;
        }

        public static bool FrontFog(string? model) => Find(model)?.FrontFog ?? false;
        public static bool RearFog(string? model) => Find(model)?.RearFog ?? true;
        public static bool RainLight(string? model) => Find(model)?.Rain ?? false;
    }
}
