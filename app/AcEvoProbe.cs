using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Text;

namespace OpenStalkBridge
{
    /// <summary>
    /// Diagnostics for Assetto Corsa EVO (read-only). Reads the game's shared memory page
    /// "Local\acevo_pmf_graphics" and writes to the log:
    ///  - the instrumentation values (lights, wipers, signals, hazards, flash) at the computed offset, whenever they change
    ///  - every small byte (0..5) anywhere in the page that changes after having been stable for a while,
    ///    so the real offsets can be found if the computed one is wrong.
    /// Nothing is sent to the game.
    /// </summary>
    public sealed class AcEvoProbe : IDisposable
    {
        private const string MapName = @"Local\acevo_pmf_graphics";

        /// <summary>
        /// Offset of SMEvoInstrumentation inside SPageFileGraphicEvo, computed from the published field list with
        /// default C alignment and the fixed sub-struct sizes (tyre 256, damage 128, pit info 64). To be verified.
        /// </summary>
        public const int InstrumentationOffset = 1488;
        private const int ScanBytes = 16384;
        private const int StableMs = 1500;      // a byte must be unchanged this long before a change is reported
        private const int WarmupMs = 3000;

        private MemoryMappedFile? _mmf;
        private MemoryMappedViewAccessor? _view;
        private long _nextOpenTry;
        private int _len;
        private byte[] _cur = Array.Empty<byte>(), _prev = Array.Empty<byte>();
        private long[] _lastChange = Array.Empty<long>();
        private long _openedAt;
        private int _lastPacket = int.MinValue;
        private long _lastPacketChange;
        private bool _live;
        private string _lastInstr = "";

        public bool Live => _live;

        /// <summary>Call every ~100 ms from the UI thread.</summary>
        public void Poll()
        {
            long now = Environment.TickCount64;
            if (_view == null)
            {
                if (now < _nextOpenTry) return;
                _nextOpenTry = now + 2000;
                if (!TryOpen(now)) return;
            }

            try
            {
                _view!.ReadArray(0, _cur, 0, _len);
            }
            catch (Exception ex)
            {
                Log.Write("AC EVO diag: read failed (" + ex.Message + "), closing");
                Close();
                return;
            }

            int packet = BitConverter.ToInt32(_cur, 0);
            if (packet != _lastPacket) { _lastPacket = packet; _lastPacketChange = now; }
            bool live = now - _lastPacketChange < 3000;
            if (live != _live)
            {
                _live = live;
                Log.Write(live ? "AC EVO diag: game data is updating (drive a car to test)" : "AC EVO diag: game data stopped updating (menu / game closed?)");
                if (live) DumpAround(InstrumentationOffset);
            }

            if (live && _len >= InstrumentationOffset + 16)
            {
                int o = InstrumentationOffset;
                string s = $"light={(sbyte)_cur[o]} special={(sbyte)_cur[o + 1]} cockpit={(sbyte)_cur[o + 2]} wiper={(sbyte)_cur[o + 3]} " +
                           $"rain={_cur[o + 4]} L={_cur[o + 5]} R={_cur[o + 6]} flash={_cur[o + 7]} hazard={_cur[o + 8]} gear={BitConverter.ToInt16(_cur, 68)}";
                if (s != _lastInstr)
                {
                    _lastInstr = s;
                    Log.Write("AC EVO @" + o + ": " + s);
                }
            }

            // generic change scan: small values that flip after being stable
            if (live && now - _openedAt > WarmupMs)
            {
                var sb = new StringBuilder();
                int reported = 0;
                for (int i = 4; i < _len; i++)   // skip packetId
                {
                    byte a = _prev[i], b = _cur[i];
                    if (a == b) continue;
                    bool stableBefore = now - _lastChange[i] >= StableMs;
                    _lastChange[i] = now;
                    if (!stableBefore || a > 5 || b > 5) continue;
                    if (reported++ < 12) sb.Append($" {i}:{a}->{b}");
                }
                if (reported > 0) Log.Write("AC EVO bytes changed:" + sb + (reported > 12 ? $" (+{reported - 12} more)" : ""));
            }
            else
            {
                for (int i = 0; i < _len; i++) if (_prev[i] != _cur[i]) _lastChange[i] = now;
            }
            Buffer.BlockCopy(_cur, 0, _prev, 0, _len);
        }

        private bool TryOpen(long now)
        {
            try
            {
                _mmf = MemoryMappedFile.OpenExisting(MapName, MemoryMappedFileRights.Read);
                _view = _mmf.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
                _len = (int)Math.Min(_view.Capacity, ScanBytes);
                _cur = new byte[_len];
                _prev = new byte[_len];
                _lastChange = new long[_len];
                _view.ReadArray(0, _prev, 0, _len);
                _openedAt = now;
                _lastPacket = int.MinValue;
                _live = false;
                _lastInstr = "";
                Log.Write($"AC EVO diag: shared memory found ({_view.Capacity} bytes)");
                return true;
            }
            catch (FileNotFoundException) { Close(); return false; }
            catch (Exception ex)
            {
                Log.Write("AC EVO diag: cannot open shared memory: " + ex.Message);
                Close();
                return false;
            }
        }

        private void DumpAround(int offset)
        {
            int start = Math.Max(0, offset - 32), end = Math.Min(_len, offset + 48);
            var sb = new StringBuilder();
            for (int i = start; i < end; i += 16)
            {
                sb.Clear().Append("AC EVO dump ").Append(i).Append(':');
                for (int j = i; j < Math.Min(end, i + 16); j++) sb.Append(' ').Append(_cur[j].ToString("X2"));
                Log.Write(sb.ToString());
            }
        }

        private void Close()
        {
            try { _view?.Dispose(); } catch { }
            try { _mmf?.Dispose(); } catch { }
            _view = null;
            _mmf = null;
            if (_live) Log.Write("AC EVO diag: closed");
            _live = false;
        }

        public void Dispose() => Close();
    }
}
