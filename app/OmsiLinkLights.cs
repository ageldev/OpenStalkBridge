using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;

namespace OpenStalkBridge
{
    // The lights of a bus whose files are known: its scripts were run beforehand (OmsiLights), so the app knows which key leads
    // where. The stalk says what should be lit, the shortest way there is pressed key by key, and every key is checked at the
    // switches. A bus whose files are not known, or that behaves differently, is handled as before (LightKey, FogStep).
    public sealed partial class OmsiLink
    {
        public Func<List<string>> AskedKeys = () => new List<string>();
        private OmsiLights? _plan;
        private Task<(OmsiLights? Lights, OmsiDoors? Doors, OmsiKneel? Kneel, OmsiWipers? Wipers)>? _planTask;
        private string _planKey = "";
        private readonly Dictionary<string, (OmsiLights? Lights, OmsiDoors? Doors, OmsiKneel? Kneel, OmsiWipers? Wipers)> _planKnown = new Dictionary<string, (OmsiLights?, OmsiDoors?, OmsiKneel?, OmsiWipers?)>(StringComparer.OrdinalIgnoreCase);
        private OmsiBus? _planBus;                 // the bus the plan (or the task) is for
        private string _planFor = "";              // the equipment it was made for
        private HashSet<string>? _planKeys;
        private long _planAgainAt, _planUntil;
        private int _planAt = -1;                  // the state the switches are in
        // what the stalk wants
        private int _wantLevel; private bool _wantHigh, _wantFront, _wantRear;
        private bool _fogOut;                      // the ring was turned to off: the fog lights go out with it and come back with it
        private bool _planGo;                      // still on the way
        private bool _planAuto;                    // the driver put the switch to automatic himself: high beam and fog lights leave it there
        private readonly Queue<Action> _planHeld = new Queue<Action>();   // pressed while the bus is still being worked out
        private OmsiLights.Way? _planWay;          // pressed last, not answered yet
        private long _planWayAt;
        private int _planSteps, _planMisses, _planEnd = -1, _planBad;   // _planEnd: where the last wish ended
        private readonly HashSet<string> _planDead = new HashSet<string>(StringComparer.Ordinal), _planWorked = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>The bus is about to be known: keep what the stalk asks for a moment instead of trying keys.</summary>
        private bool PlanSoon(long now) => _plan == null && _planUntil != 0 && now < _planUntil;

        private static int LevelOf(string var, double x)
        {
            foreach (var s in LightSwitches) if (s.Var.Equals(var, StringComparison.OrdinalIgnoreCase)) return s.Level(x);
            if (var.Equals("cp_lightswitch_rot_mode", StringComparison.OrdinalIgnoreCase) || var.Equals("cp_schluessel_rot_mode", StringComparison.OrdinalIgnoreCase)) return x < 0.5 ? 0 : x < 1.5 ? 1 : 2;
            return -1;
        }

        private string Equipment(OmsiBus b)
        {
            string s = "";
            foreach (string v in b.DoorNeeds) if (Has(v)) s += v + "=" + Math.Round(Raw(v), 1).ToString(CultureInfo.InvariantCulture) + ";";
            foreach (var kv in b.LightNeeds) if (!OmsiBuses.IsIgnition(kv.Key) && Has(kv.Key)) s += kv.Key + "=" + Math.Round(Raw(kv.Key), 1).ToString(CultureInfo.InvariantCulture) + ";";
            return s;
        }

        private void PlanPoll(long now)
        {
            if (!_connected) { _planUntil = 0; return; }
            if (_planTask != null && _planTask.IsCompleted)
            {
                bool done = _planTask.Status == TaskStatus.RanToCompletion; var _planResult = done ? _planTask.Result : default;
                if (done) _planKnown[_planKey] = _planResult;
                var got = _planTask.Status == TaskStatus.RanToCompletion ? _planTask.Result.Lights : null;
                var doors = _planTask.Status == TaskStatus.RanToCompletion ? _planTask.Result.Doors : null;
                var kneel = _planTask.Status == TaskStatus.RanToCompletion ? _planTask.Result.Kneel : null;
                if (_planTask.Exception != null) Log.Write("OMSI: the light script could not be worked out: " + _planTask.Exception.GetBaseException().Message);
                _planTask = null;
                if (_file != null && ReferenceEquals(_planBus, _file))      // (the bus can be gone by now)
                {
                    bool first = _plan == null;
                    if (doors?.Stop != null) TakeStop(doors.Stop);
                    if (doors != null && doors.Known) LearnFrom(doors);
                    var bus0 = _file!;
                    var wip = done ? _planResult.Wipers : null;
                    if (wip != null && wip.Known)
                    {
                        bool same = _wip != null && _wip.Vars.Count == wip.Vars.Count && _wip.States.Count == wip.States.Count;
                        if (!same) { _wip = wip; _wipAt = 0; _wipTo = -1; _wipMisses = 0; _wipSteps = 0; if (_wiperWant < 0 && _wiperStalk > 0) _wiperWant = _wiperStalk; }
                        if (!same) Log.Write($"OMSI: wipers worked out from the bus's script: {wip.States.Count} positions ({string.Join(", ", wip.Vars)}; {string.Join(", ", bus0.WiperKeys)})" + (wip.HasInterval ? ", interval" : "") + (wip.HasFast ? ", two speeds" : "") + (WipSeen ? "" : " (the game does not report them)"));
                    }
                    else if (wip?.Var != null && Has(wip.Var))
                    {
                        _wiperScript = new Sw { Var = wip.Var, Pos = new[] { 0.0, 1, 2, 3 }, Up = wip.Up!, Down = wip.Down! };
                        Log.Write($"OMSI: wipers worked out from the bus's script: {wip.Var} ({wip.Up} / {wip.Down})");
                    }
                    if (kneel != null && kneel.Known)
                    {
                        _kneelNeedsBrake = kneel.NeedsBrake; _kneelState = kneel.State != null && Has(kneel.State) ? kneel.State : null;
                        if (kneel.NeedsBrake) Log.Write("OMSI: this bus kneels only with the stop brake on");
                    }
                    _plan = got != null && got.States.Count > 1 && (got.Levels || got.Highs || got.Fronts || got.Rears) ? got : null;
                    _planAt = _planEnd = -1; _planWay = null; _planDead.Clear();
                    if (_plan != null)
                    {
                        Log.Write($"OMSI: lights worked out from the bus's script: {_plan.States.Count} positions ({string.Join(", ", _plan.Vars)})" + (_plan.Levels ? "" : ", no light switch") + (_plan.Fronts ? ", front fog" : "") + (_plan.Rears ? ", rear fog" : ""));
                        Locate();
                        if (first) { if (_lightWant >= 0) { int w = _lightWant; _lightWant = -1; _lightBefore = null; _lightBatchTo = -100; PlanLevel(w); } _frontWant = _rearWant = -1; }
                    }
                }
                if (_planTask == null) _planUntil = 0;
            }
            if (_planUntil != 0 && now >= _planUntil) _planUntil = 0;
            if (_file == null && _fileAt == 0 && _planTask == null) _planUntil = 0;     // not a known bus
            if (_file != null && _planTask == null && now >= _planAgainAt && _file.Scripts.Length > 0)
            {
                string eq = Equipment(_file);
                if (!ReferenceEquals(_planBus, _file) || (eq != _planFor && !_planGo && !_stopOpen))
                {
                    if (!ReferenceEquals(_planBus, _file)) _plan = null;
                    _planBus = _file; _planFor = eq; _planAgainAt = now + 2000;
                    var bus = _file; var live = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                    foreach (string n in bus.LightNeeds.Keys) if (Has(n)) live[n] = Raw(n);
                    foreach (string n in bus.LightSwitches) if (Has(n)) live[n] = Raw(n);
                    foreach (string n in bus.DoorNeeds) if (Has(n)) live[n] = Raw(n);
                    // worked out before (the same bus again): known at once, if its switches stand where that says
                    _planKey = bus.File + "|" + string.Join(";", bus.Scripts).GetHashCode().ToString(CultureInfo.InvariantCulture) + "|" + eq;
                    if (_planKnown.TryGetValue(_planKey, out var known) && (known.Lights == null || known.Lights.States.Count < 2 || known.Lights.Where(SwitchValue, _ => 0, -1) >= 0)) _planTask = Task.FromResult(known);
                    else _planTask = Task.Run<(OmsiLights?, OmsiDoors?, OmsiKneel?, OmsiWipers?)>(() =>
                    {
                        var p = bus.Program();
                        OmsiLights? l = null; OmsiDoors? d = null; OmsiKneel? k = null; OmsiWipers? w = null;
                        try { if (bus.LightSwitches.Count > 0) l = new OmsiLights(p, bus, live, LevelOf); } catch (Exception ex) { Log.Write("OMSI: light script: " + ex.Message); }
                        try { d = new OmsiDoors(p, bus, live); } catch (Exception ex) { Log.Write("OMSI: door script: " + ex.Message); }
                        try { k = new OmsiKneel(p, bus, live); } catch (Exception ex) { Log.Write("OMSI: kneeling script: " + ex.Message); }
                        try { w = new OmsiWipers(p, bus); } catch (Exception ex) { Log.Write("OMSI: wiper script: " + ex.Message); }
                        return (l, d, k, w);
                    });
                }
            }
            else if (_file != null && _file.Scripts.Length == 0) _planUntil = 0;
            if (!PlanSoon(now)) while (_planHeld.Count > 0) _planHeld.Dequeue()();
            PlanStep(now);
        }

        private int LampFit(OmsiLit x)
        {
            // how many of the four lamps are as in this state; what the bus does not report counts as right
            int n = 0;
            bool? low = Burns(_plan!.Low), stand = Burns(_plan.Stand), high = Burns(_plan.HighLamp), front = Burns(_plan.Front), rear = Burns(_plan.Rear);
            if ((low == null || low == (x.Level == 2)) && (stand == null || x.Level == 2 || stand == (x.Level == 1))) n++;
            if (high == null || high == x.High) n++;
            if (front == null || front == x.Front) n++;
            if (rear == null || rear == x.Rear) n++;
            return n;
        }
        private bool? Burns(string[] lamps)
        {
            bool? r = null;
            foreach (string l in lamps) if (_plan!.Uses(l) && Has(l)) { if (Math.Abs(Raw(l)) > 0.05) return true; r = false; }
            return r;
        }
        private double? SwitchValue(string v) => Has(v) ? Raw(v) : (double?)null;
        private void Locate() { int was = _planAt; _planAt = _plan!.Where(SwitchValue, LampFit, was); }
        private OmsiLit Now => _plan != null && _planAt >= 0 ? _plan.States[_planAt].Lit : default;

        // ---- what the stalk asks for; false = this bus's plan cannot do it, the old way takes over
        private void Follow()
        {
            // what is on now is the starting point, unless the last wish is still being carried out
            if (_planGo) return;
            Locate();
            if (_planAt < 0 || _planAt == _planEnd) return;   // nobody touched the switches since: what the stalk wanted still holds
            var l = Now;
            if (_plan!.Levels || l.Level > 0) _wantLevel = l.Level;
            _wantHigh = l.High;
            // with the lights off no fog light burns, but it comes back with them
            if (l.Level > 0 || l.Front || l.Rear) _fogOut = false;
            if (l.Level > 0 || !_fogOut) 
            {
                _wantFront = l.Front || (_wantFront && l.Level < 2 && !_plan.Can(x => x.Level == l.Level && x.Front));   // (waits for the low beam)
                _wantRear = l.Rear || (_wantRear && l.Level < 2 && !_plan.Can(x => x.Level == l.Level && x.Rear));
            }
        }
        private bool Held(Action again) { if (!PlanSoon(Environment.TickCount64)) return false; if (_planHeld.Count < 8) _planHeld.Enqueue(again); return true; }

        private bool PlanLevel(int level)
        {
            if (_plan == null || !_plan.Levels) return false;
            Follow(); if (_planAt < 0) return false;
            if (level < 2 && _wantLevel == 2) _wantHigh = false;
            _wantLevel = level; if (level < 2) _wantHigh = false;
            _fogOut = level == 0;
            Start(true); return true;
        }
        private bool PlanHigh()
        {
            if (_plan == null || !_plan.Highs) return false;
            Follow(); if (_planAt < 0) return false;
            if (!_wantHigh && _wantLevel < 2) return false;   // only a flash then: the bus's own key
            _wantHigh = !_wantHigh;
            Start(); return true;
        }
        private bool PlanFog(bool? front, bool? rear)
        {
            if (_plan == null || !(_plan.Fronts || _plan.Rears)) return false;
            Follow(); if (_planAt < 0) return false;
            FogAgain();
            if (front != null) { _wantFront = front.Value; if (!_wantFront && !_plan.Can(x => x.Rear && !x.Front)) _wantRear = false; }
            if (rear != null) { _wantRear = rear.Value; }
            Start(); return true;
        }
        private bool PlanFogCycle()
        {
            if (_plan == null || !(_plan.Fronts || _plan.Rears)) return false;
            Follow(); if (_planAt < 0) return false;
            FogAgain();
            bool alone = _plan.Can(x => x.Front && !x.Rear);
            if (_wantRear) _wantFront = _wantRear = false;
            else if (!_wantFront && alone) _wantFront = true;
            else if (_plan.Rears) { _wantRear = true; _wantFront = _plan.Can(x => x.Front && x.Rear); }
            else _wantFront = false;
            Start(); return true;
        }
        /// <summary>The fog switch with the lights off: from dark, not from what is kept for later.</summary>
        private void FogAgain() { if (_fogOut && _plan!.Can(x => x.Level == 0 && (x.Front || x.Rear))) _wantFront = _wantRear = false; _fogOut = false; }
        private long _planRestUntil; private int _planRests;
        private void Start(bool level = false) { _planRestUntil = 0; _planRests = 0; _planAuto = !level && (_planGo ? _planAuto : _planAt >= 0 && _plan!.States[_planAt].Auto); _planGo = true; _planSteps = _planMisses = 0; PlanStep(Environment.TickCount64); }

        /// <summary>How far these lights are from what the stalk wants.</summary>
        private int Penalty(OmsiLit x)
        {
            int p = _plan!.Levels ? 100000 * Math.Abs(x.Level - _wantLevel) : 0;
            if (x.High != _wantHigh) p += 40000;
            if (_fogOut) p += (x.Rear ? 8000 : 0) + (x.Front ? 3000 : 0);
            else
            {
                if (x.Rear != _wantRear) p += _wantRear && x.Level < 2 ? 1000 : 8000;
                if (x.Front != _wantFront) p += _wantFront && x.Level < 2 ? 1000 : 3000;
            }
            return p;
        }

        private void PlanStep(long now)
        {
            if (_plan == null || _flashOn) return;
            if (_planWay != null)
            {
                // the press is answered when the switches stand where it leads; a slow PC gets time
                var to = _plan.States[_planWay.To];
                bool there = _plan.Fits(_planWay.To, SwitchValue) && LampFit(to.Lamps) == 4;
                bool moved = !there && _planAt >= 0 && _plan.Fits(_planWay.To, SwitchValue) && !_plan.Fits(_planAt, SwitchValue);
                if (now - _planWayAt < (there ? 60 : moved ? 200 : AnswerMs)) return;
                int was = _planAt;
                _planAt = _planWay.To; Locate();
                if (_planAt >= 0 && _planAt == was && _planAt != _planWay.To)
                {
                    // nothing moved: another way, without that key
                    if (Powered)
                    {
                        // a key seen to work before is only of no use in this position
                        _planDead.Add(_planWay.Guess || _planWorked.Contains(_planWay.Cmd) ? was + ":" + _planWay.Cmd : _planWay.Cmd);
                        _planMisses = 0; Log.Write("OMSI: " + _planWay.Cmd + " does nothing here");
                    }
                }
                else if (_planAt == _planWay.To && was != _planAt) { _planWorked.Add(_planWay.Cmd); if (_planWay.Guess) { _planWay.Guess = false; _planWay.Cost = 10; Log.Write("OMSI: lights - learnt: " + _planWay.Cmd); } }
                _planWay = null;
            }
            if (!_planGo || now < _planRestUntil) return;
            if (_planAt < 0) Locate();
            var way = _planAt < 0 ? null : _plan.Route(_planAt, Penalty, Usable, _planAuto, _wantFront && !_fogOut, _wantRear && !_fogOut);
            if (way == null && _planDead.Count > 0 && ++_planMisses < 2) { _planDead.Clear(); return; }   // no way left: perhaps the game was only slow
            if (way == null || _planSteps >= 14)
            {
                _planGo = false;
                if (_planAt < 0) Log.Write("OMSI: the light switches stand as the script does not foresee: " + string.Join(", ", _plan.Vars.ConvertAll(v => v + "=" + Raw(v).ToString("0.##", CultureInfo.InvariantCulture))));
                else if (way != null) Log.Write("OMSI: the lights did not get there");
                // the bus does not behave as its script says (another one with the same name?): back to finding out by trying
                if (Powered && (_planAt < 0 || way != null) && Relearn()) return;
                if (Powered && (_planAt < 0 || way != null) && ++_planBad >= 3) { Log.Write("OMSI: going on without the script"); _plan = null; _planEnd = -1; }
                return;
            }
            if (way.Count == 0) { _planGo = false; _planEnd = _planAt; _planBad = 0; return; }
            if (_plan.Flickers(_planAt, way, _wantFront && !_fogOut, _wantRear && !_fogOut))
            {
                if (_plan.Guess(_planAt, _wantLevel)) { Log.Write("OMSI: lights - trying the keys that do it elsewhere rather than going through the fog lights"); return; }
                // only a way that lights the fog lamps is left: first the plain keys again after a moment, then a new plan
                if (_planDead.Count > 0 && _planRests < 2) { _planRests++; _planDead.Clear(); _planRestUntil = now + 900; Log.Write("OMSI: lights - waiting a moment rather than going through the fog lights"); return; }
                if (Powered && Relearn()) { _planGo = false; return; }
                Log.Write("OMSI: lights - no way without the fog lights");
            }
            if (_planSteps == 0) Log.Write("OMSI: lights " + _plan.States[_planAt].Lit + " -> " + (_wantLevel == 0 ? "off" : _wantLevel == 1 ? "parking" : "low") + (_wantHigh ? "+high" : "") + (_wantFront ? "+front fog" : "") + (_wantRear ? "+rear fog" : "") + ": " + string.Join(", ", way.ConvertAll(x => x.Cmd)));
            _planWay = way[0]; _planWayAt = now; _planSteps++;
            Send(_planWay.Cmd);
            if (_planWay.Also != null && Has(_planWay.Also.Substring(2, _planWay.Also.IndexOf('=') - 2))) Send(_planWay.Also);
        }
        private bool Powered => !Has("elec_busbar_main") || Raw("elec_busbar_main") > 0.3;
        private bool Usable(int at, string cmd) => !_planDead.Contains(at + ":" + cmd) && Usable(cmd);
        private bool Usable(string cmd)
        {
            if (_planDead.Contains(cmd)) return false;
            _planKeys ??= new HashSet<string>(AskedKeys(), StringComparer.OrdinalIgnoreCase);
            if (cmd[0] == 'T') return _planKeys.Count == 0 || _planKeys.Contains(cmd.Substring(2));
            return Has(cmd.Substring(2, cmd.IndexOf('=') - 2));
        }

        /// <summary>Headlight flash on a bus whose stalk has other names: the key held down, or its switch set and put back.</summary>
        private bool PlanFlash(bool on)
        {
            if (!on) { var b = _planFlashBack; _planFlashBack = null; if (b == null) return false; Send(b); return true; }
            _planFlashBack = null;
            if (_plan == null) return false;
            Locate(); if (_planAt < 0) return false;
            var s = _plan.States[_planAt];
            foreach (var w in s.Ways)
            {
                if (w.Cmd[0] == 'V' && _plan.States[w.To].Lit.High != s.Lit.High && Usable(w.Cmd))
                    foreach (var r in _plan.States[w.To].Ways)
                        if (r.Cmd[0] == 'V' && r.To == _planAt) { Send(w.Cmd); _planFlashBack = r.Cmd; return true; }
            }
            foreach (var w in s.Ways)
                if (w.Cmd[0] == 'T' && w.To == _planAt && w.Held.High != s.Lit.High && Usable(w.Cmd)) { Send("H:" + w.Cmd.Substring(2) + ":1"); _planFlashBack = "H:" + w.Cmd.Substring(2) + ":0"; return true; }
            return false;
        }
        private string? _planFlashBack;

        private void ResetPlan()
        {
            if (_planFlashBack != null) SendNow(_planFlashBack);
            _planFlashBack = null; _plan = null; _planBus = null; _planFor = ""; _planAt = _planEnd = -1; _planGo = false; _planWay = null; _planHeld.Clear(); _planDead.Clear(); _planWorked.Clear(); _planUntil = 0; _planAgainAt = 0; _planKeys = null;
            _fogOut = false; _planBad = 0; _wantLevel = 0; _wantHigh = _wantFront = _wantRear = false;
        }
    }
}
