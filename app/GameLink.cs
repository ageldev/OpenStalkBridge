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

    /// <summary>Sends to Assetto Corsa EVO while it is being driven, otherwise to the ETS2/ATS plugin.</summary>
    public sealed class GameRouter : IGameLink
    {
        private readonly PipeClient _pipe;
        private readonly AcEvoLink _evo;

        public GameRouter(PipeClient pipe, AcEvoLink evo)
        {
            _pipe = pipe;
            _evo = evo;
        }

        private IGameLink Active => _evo.Connected ? _evo : _pipe;

        public bool IsAcEvo => _evo.Connected;
        public string AcEvoCar => AcEvoLink.Pretty(_evo.CarModel);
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
            _pipe.ReleaseAll();
        }
    }
}
