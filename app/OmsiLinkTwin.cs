using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;

namespace OpenStalkBridge
{
    /// <summary>
    /// Looks after the bus: what the driver asked for is kept in mind until it has happened. When a door or the stop brake does
    /// not follow, the twin (OmsiTwin) works out why and what helps, the app does that, checks the result in the game, and
    /// remembers for this bus what worked.
    /// </summary>
    public sealed partial class OmsiLink
    {
        private OmsiTwin? _twin;
        private Task<OmsiTwin?>? _twinTask;
        private OmsiBus? _twinBus;

        private sealed class Need
        {
            public OmsiTwin.Goal Goal = new OmsiTwin.Goal();
            public string Name = "";
            public Func<bool> Done = () => false, Wanted = () => true;
            public readonly HashSet<string> Not = new HashSet<string>(StringComparer.Ordinal);
            public Task<(OmsiTwin.Answer? Way, string? Cause, string Told)>? Thinking;
            public OmsiTwin.Answer? Doing;
            public long CheckAt, ActedAt;
            public int Tries;
            public bool Early;            // looked at in advance: acts only when it is certain
        }
        private Need? _need;
        private string _gaveUp = "";             // not again for the same thing before the driver asks anew
        private long _closeAt, _openSeenAt; private bool _lookedAhead;
        private int _frontGoal = -1; private long _frontGoalAt;      // the front door: 1 = asked to open, 0 = to shut
        private bool FrontShut => Leaf(0) < 0.02 && (RearLeaf(1) || Leaf(1) < 0.02);
        private bool FrontDone => _frontGoal == 1 ? FrontOpen : FrontShut;
        private bool RearShut { get { for (int i = 1; i < 8; i++) if (RearLeaf(i) && Leaf(i) >= 0.02) return false; return true; } }
        private List<int> RearLeaves(bool open) { var l = new List<int>(); for (int i = 1; i < 8; i++) if (RearLeaf(i) && LeafHas(i) && (!open || Leaf(i) >= 0.02)) l.Add(i); return l; }
        private long LastLeafMove { get { long t = 0; foreach (long x in _leafMovedAt) t = Math.Max(t, x); return t; } }
        /// <summary>The engine for the dashboard: 0 = no bus read, 1 = watching, 2 = working something out, 3 = has put something right just now.</summary>
        private int MindState => _twin == null ? 0 : _need != null ? 2 : Environment.TickCount64 - _helpedAt < 20000 && _helpedAt != 0 ? 3 : 1;
        private long _helpedAt, _brakeOnAt; private int _helped;

        /// <summary>Something in here keeps going wrong: forget the bus and get to know it again.</summary>
        public void StartAnew() { _later.Clear(); SetConnected(false); }
        // The lights did not follow the plan: it is made anew, from the state the bus is really in.
        private Task<OmsiLights?>? _relearn; private int _relearnt;
        private bool Relearn()
        {
            if (_relearn != null) return true;
            if (_twin == null || _file == null || _relearnt >= 2) return false;
            _relearnt++;
            var bus = _file; var twin = _twin; var state = twin.Now(); var live = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (string n in bus.LightNeeds.Keys) if (Has(n)) live[n] = Raw(n);
            foreach (string n in bus.LightSwitches) if (Has(n)) live[n] = Raw(n);
            foreach (string n in bus.DoorNeeds) if (Has(n)) live[n] = Raw(n);
            Log.Write("OMSI: the lights did not follow, working them out again from how the bus stands now");
            _relearn = Task.Run<OmsiLights?>(() => new OmsiLights(bus.Program(), bus, live, LevelOf, n => twin.Value(state, n)));
            return true;
        }
        private void RelearnPoll()
        {
            if (_relearn == null || !_relearn.IsCompleted) return;
            var got = _relearn.Status == TaskStatus.RanToCompletion ? _relearn.Result : null; _relearn = null;
            if (got == null || got.States.Count < 2 || _file == null) return;
            _plan = got; _planAt = _planEnd = -1; _planWay = null; _planDead.Clear(); _planWorked.Clear(); _planMisses = 0;
            Log.Write("OMSI: lights worked out again: " + got.States.Count + " positions"); _helpedAt = Environment.TickCount64;
            Start(true);
        }

        private void ForgetTwin() { _relearn = null; _relearnt = 0; ForgetMind(); }
        private void ForgetMind() { _frontGoal = -1; _twin = null; _twinTask = null; _twinBus = null; _need = null; _gaveUp = ""; _closeAt = _openSeenAt = 0; _helpedAt = 0; }

        private void TwinPoll(long now)
        {
            if (!_connected) return;
            if (_twinTask != null && _twinTask.IsCompleted)
            {
                if (ReferenceEquals(_twinBus, _file)) { _twin = _twinTask.Status == TaskStatus.RanToCompletion ? _twinTask.Result : null; if (_twin != null) Log.Write("OMSI: the bus's scripts run along"); }
                _twinTask = null;
            }
            if (_file != null && _twin == null && _twinTask == null && _planTask == null && _cpTask == null && ReferenceEquals(_cpBus, _file) && !ReferenceEquals(_twinBus, _file) && _file.Scripts.Length > 0)
            {
                var bus = _file; _twinBus = bus;
                _twinTask = Task.Run<OmsiTwin?>(() => { try { return new OmsiTwin(bus.Program(OmsiTwin.KeyWords), bus); } catch (Exception ex) { Log.Write("OMSI: the scripts cannot run along: " + ex.Message); return null; } });
            }
            RelearnPoll();
            if (_twin == null) return;
            try { _twin.Feel(_v, _has, now); Mind(now); }
            catch (Exception ex) { Log.Write("OMSI: the scripts no longer run along: " + ex); _twin = null; _need = null; }      // the rest goes on without it
        }

        /// <summary>The driver asked for the doors to be opened or shut: that counts from now on.</summary>
        private void AskedToShut(long now) { _closeAt = now; _gaveUp = ""; _lookedAhead = false; if (_need != null && _need.Goal.What != OmsiTwin.Aim.Shut) _need = null; }
        private long _openAskAt;
        private void AskedToOpen() { _openAskAt = Environment.TickCount64; _closeAt = _openSeenAt = 0; _gaveUp = ""; _need = null; }

        private void Mind(long now)
        {
            if (AnyRearLeafOpen && _stopOpen) _openSeenAt = now;
            if (BrakeVar is string b0 && Raw(b0) > 0.5) _brakeOnAt = now;
            // Some doors wait seconds before they open. Asked to shut in that time they still look shut, and open afterwards.
            bool mayStillOpen = _closeAt != 0 && _closeAt - _openAskAt < 9000 && LastLeafMove < _openAskAt && now - _closeAt < 7000;
            if (_closeAt != 0 && ((RearShut && !mayStillOpen) || _stopOpen || now - _closeAt > 60000))
            {
                if (RearShut && !_stopOpen && LastLeafMove > _closeAt) Remember(m => m.CloseMs = Math.Max(m.CloseMs * 9 / 10, (int)Math.Min(20000, LastLeafMove - _closeAt)));
                _closeAt = 0;
            }
            if (_frontGoal >= 0 && ((FrontDone && now - LastLeafMove > 600) || now - _frontGoalAt > 40000)) _frontGoal = -1;
            if (_need == null) _need = Lacking(now);
            if (_need is Need n) See(n, now);
        }

        /// <summary>Something the driver asked for that has not happened, although it had its time.</summary>
        private Need? Lacking(long now)
        {
            bool power = !Has("elec_busbar_main") || Raw("elec_busbar_main") > 0.3;
            if (!power || Math.Abs(Raw("Velocity")) > 1.5 || _later.Count > 0) return null;
            // passengers still on their way through the door: that takes as long as it takes
            if (_closeAt != 0 && now - _closeAt < 15000 && RequestedExits().Count > 0) return null;
            bool still = now - LastLeafMove > 1300;
            // just asked to shut: will they? What stands in the way is often known at once
            if (_closeAt != 0 && !_lookedAhead && !_stopOpen && !RearShut && now - _closeAt > 900)
            {
                _lookedAhead = true;
                if (LastLeafMove < _closeAt + 60)
                    return new Need { Name = "shut", Early = true, Goal = new OmsiTwin.Goal { What = OmsiTwin.Aim.Shut, Leaves = RearLeaves(false) }, Done = () => RearShut || LastLeafMove > _closeAt + 60, Wanted = () => !_stopOpen && _closeAt != 0 };
            }
            if (_closeAt != 0 && still && !_stopOpen && !RearShut && now - _closeAt > Math.Max(3200, Math.Min(9000, Mine.CloseMs + 1200)) && _gaveUp != "shut")
                return new Need
                {
                    Name = "shut", Goal = new OmsiTwin.Goal { What = OmsiTwin.Aim.Shut, Leaves = RearLeaves(false) },
                    Done = () => RearShut, Wanted = () => !_stopOpen && _closeAt != 0,
                };
            if (_stopOpen && !_noRearDoor && _openSeenAt == 0 && still && !AnyRearLeafOpen && now - _stopAt > (Mine.Fix.ContainsKey("open") ? 2000 : 3800) && _stopAt != 0 && _autoCheckAt == 0 && _gaveUp != "open" && RearLeaves(false).Count > 0)
            {
                var leaves = new List<int>();
                foreach (int e in _stopExits) if (_file!.ExitLeaf.TryGetValue(e, out int l) && !FrontLeaf(l) && LeafHas(l)) leaves.Add(l);
                return new Need
                {
                    Name = "open", Goal = new OmsiTwin.Goal { What = OmsiTwin.Aim.Open, Leaves = leaves.Count > 0 ? leaves : RearLeaves(false) },
                    Done = () => AnyRearLeafOpen, Wanted = () => _stopOpen,
                };
            }
            if (_frontGoal >= 0 && still && !FrontDone && now - _frontGoalAt > 3300 && now - _lastDoorPress > 2500 && LeafHas(0) && _gaveUp != "front")
            {
                bool open = _frontGoal == 1; var front = new List<int> { 0 }; if (!RearLeaf(1) && LeafHas(1)) front.Add(1);
                return new Need
                {
                    Name = open ? "front open" : "front shut", Goal = new OmsiTwin.Goal { What = open ? OmsiTwin.Aim.Open : OmsiTwin.Aim.Shut, Leaves = front },
                    Done = () => _frontGoal < 0 || FrontDone, Wanted = () => _frontGoal == (open ? 1 : 0),
                };
            }
            if (_gasTries >= 2 && Raw("Throttle") > 0.1 && BrakeVar is string bv && Raw(bv) > 0.5 && NearlyShut && _gaveUp != "brake")
            {
                var brakes = new List<string> { bv }; if (_stop?.Switch != null && _stop.Switch != bv) brakes.Add(_stop.Switch);
                var nb = new Need
                {
                    Name = "brake", Goal = new OmsiTwin.Goal { What = OmsiTwin.Aim.BrakeOff, Brakes = brakes, Gas = 0.6f },
                    Done = () => Raw(bv) < 0.5 && Environment.TickCount64 - _brakeOnAt > 350, Wanted = () => NearlyShut && !_stopOpen && Raw("Throttle") > 0.05,
                };
                nb.Not.Add("wait");      // it had its time
                return nb;
            }
            return null;
        }

        private void See(Need n, long now)
        {
            if (n.Done())
            {
                if (n.Doing != null && n.Thinking == null)
                {
                    if (n.Doing.Id != "wait") { _helped++; _helpedAt = now; Log.Write("OMSI: that helped (" + n.Name + ": " + n.Doing.Id + ")"); string id = n.Doing.Id; Remember(m => m.Fix[n.Name] = id); }
                    if (n.Name == "shut" && _rearAuto == true && n.Doing.Id == RearKey(1)) _autoCloseKey = true;
                    if (n.Name == "shut" && RearShut && _brakeOurs && _stopReleaseUntil == 0 && !FrontOpen && StopBrakeLive && StopSwitchOn) BrakeOff(now + 250);
                }
                _need = null; return;
            }
            if (!n.Wanted() || Math.Abs(Raw("Velocity")) > 6) { _need = null; return; }
            if (n.Name == "shut" && n.Doing == null && n.Thinking == null && RequestedExits().Count > 0 && now - _closeAt < 15000) return;
            if (n.Doing != null)
            {
                if (now < n.CheckAt) return;
                if (n.Name != "brake" && now - LastLeafMove < 1200) { n.CheckAt = now + 400; return; }      // on its way
                n.Not.Add(n.Doing.Id); n.Doing = null; n.Tries++;
            }
            if (n.Tries >= 6)
            {
                _gaveUp = n.Name.StartsWith("front", StringComparison.Ordinal) ? "front" : n.Name; _need = null;
                Log.Write("OMSI: could not put it right (" + n.Name + "); tried " + string.Join(", ", n.Not) + "; the bus: " + _twin!.Told(_twin.Now()));
                if (Mine.Fix.TryGetValue(n.Name, out string? bad) && n.Not.Contains(bad)) Remember(m => m.Fix.Remove(n.Name));
                return;
            }
            if (n.Thinking == null)
            {
                var twin = _twin!; var state = twin.Now(now - LastLeafMove > 1200); var not = new HashSet<string>(n.Not, StringComparer.Ordinal); string? first = Mine.Fix.TryGetValue(n.Name, out string? f) ? f : null;
                var asked = new HashSet<string>(AskedKeys(), StringComparer.OrdinalIgnoreCase); var has = new HashSet<string>(_has, StringComparer.OrdinalIgnoreCase);
                n.Thinking = Task.Run<(OmsiTwin.Answer?, string?, string)>(() =>
                {
                    var way = twin.Think(state, n.Goal, not, first, k => asked.Count == 0 || asked.Contains(k), has.Contains);
                    return (way, n.Tries == 0 ? twin.Cause(state, n.Goal) : null, twin.Told(state));
                });
                return;
            }
            if (!n.Thinking.IsCompleted) return;
            var got = n.Thinking.Status == TaskStatus.RanToCompletion ? n.Thinking.Result : (null, null, "?");
            if (n.Thinking.Exception != null) Log.Write("OMSI: thinking failed: " + n.Thinking.Exception.GetBaseException().Message);
            n.Thinking = null;
            var a = got.Item1;
            if (n.Early)
            {
                // sure enough to act now: the game itself tells what stands in the way, or it helped this bus before
                bool sure = a != null && a.Id != "wait" && ((got.Item2 != null && got.Item2[0] != '?') || (Mine.Fix.TryGetValue(n.Name, out string? w) && w == a.Id));
                if (!sure) { _need = null; return; }
                n.Early = false;
            }
            if (n.Tries == 0) Log.Write("OMSI: " + (n.Name == "brake" ? "the stop brake stays on" : n.Name == "open" ? "no door opened" : n.Name == "shut" ? "a door stays open" : "the front door does not follow") + " - " + got.Item3 + (got.Item2 != null ? "; because of " + got.Item2 : ""));
            if (a == null)
            {
                // nothing foreseen helps: the usual key once more, then leave it
                string k = n.Name == "shut" ? OpenDoorKey() : n.Name.StartsWith("front", StringComparison.Ordinal) ? FrontKey : "";
                if (k.Length > 0 && !n.Not.Contains(k)) a = new OmsiTwin.Answer { Keys = new[] { k }, Seconds = 4 };
                else { n.Tries = 99; return; }
            }
            n.Doing = a; n.ActedAt = now; n.CheckAt = now + (long)Math.Min(a.Id == "wait" ? 4500 : 12000, a.Seconds * 1000 + (n.Name == "brake" ? 450 : 2000));
            Log.Write("OMSI: " + (a.Id == "wait" ? "it should come by itself" : "trying " + a.Id));
            if (a.Write != null) Send("V:" + a.Write + "=0");
            int step = 0; foreach (string k in a.Keys) DoorKey(k, now + 800 * step++, watch: false);
        }
        private string OpenDoorKey() { for (int d = 1; d < 4; d++) if (DoorHasLeaf(d) && !DoorShut(d)) { string k = RearKey(d); if (k.Length > 0 && HasKey(k)) return k; } return ""; }

        // ---------------------------------------------------------------- memory
        public sealed class BusMemory
        {
            public Dictionary<string, string> Fix { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);
            public int CloseMs { get; set; }
            public long Seen { get; set; }
        }
        private static Dictionary<string, BusMemory>? _memory; private static readonly object _memLock = new object();
        internal static string MemoryFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenStalkBridge", "omsi_learnt.json");
        private string _mineFor = ""; private BusMemory? _mine; private OmsiBus? _mineBus;
        private static readonly BusMemory Nobody = new BusMemory();
        private BusMemory Mine
        {
            get
            {
                if (_file == null || _file.Scripts.Length == 0) return Nobody;
                if (_mine != null && ReferenceEquals(_mineBus, _file)) return _mine;
                uint h = 2166136261; foreach (string s in _file.Scripts) foreach (char c in s.ToLowerInvariant()) h = (h ^ c) * 16777619;      // (the same in every run)
                _mineBus = _file; _mineFor = Path.GetFileName(_file.File) + "|" + h.ToString("x8");
                lock (_memLock)
                {
                    if (_memory == null) { try { _memory = File.Exists(MemoryFile) ? JsonSerializer.Deserialize<Dictionary<string, BusMemory>>(File.ReadAllText(MemoryFile)) : null; } catch { } _memory ??= new Dictionary<string, BusMemory>(); }
                    if (!_memory.TryGetValue(_mineFor, out var m) || m == null) m = new BusMemory();
                    m.Fix ??= new Dictionary<string, string>();
                    foreach (string k in new List<string>(m.Fix.Keys)) if (m.Fix[k].Length > 1 && m.Fix[k][0] == '=' && !OmsiTwin.MayWrite(m.Fix[k].Substring(1))) m.Fix.Remove(k);      // (learnt before it was known that this is part of how the bus is built)
                    if (m.Fix.Count > 0) Log.Write("OMSI: known from before: " + string.Join(", ", new List<KeyValuePair<string, string>>(m.Fix).ConvertAll(x => x.Key + " = " + x.Value)));
                    return _mine = m;
                }
            }
        }
        private void Remember(Action<BusMemory> what)
        {
            var m = Mine; if (ReferenceEquals(m, Nobody)) return;
            string text;
            lock (_memLock)
            {
                string before = JsonSerializer.Serialize(m); what(m);
                if (JsonSerializer.Serialize(m) == before) return;
                m.Seen = DateTimeOffset.UtcNow.ToUnixTimeSeconds(); _memory![_mineFor] = m;
                if (_memory.Count > 300) { string? old = null; foreach (var kv in _memory) if (old == null || kv.Value.Seen < _memory[old].Seen) old = kv.Key; if (old != null) _memory.Remove(old); }
                text = JsonSerializer.Serialize(_memory, new JsonSerializerOptions { WriteIndented = true });
            }
            Task.Run(() => { try { lock (_memLock) { Directory.CreateDirectory(Path.GetDirectoryName(MemoryFile)!); File.WriteAllText(MemoryFile, text); } } catch (Exception ex) { Log.Write("OMSI: what was learnt could not be saved: " + ex.Message); } });
        }
    }
}
