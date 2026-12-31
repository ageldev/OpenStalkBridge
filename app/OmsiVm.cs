using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenStalkBridge
{
    /// <summary>
    /// A bus's scripts, ready to run (see the OMSI script documentation: postfix notation, eight places on the stack, macros and
    /// keys). Only used to find out what the keys of a bus do before one of them is pressed in the game: nothing here touches the
    /// game or its files.
    /// </summary>
    internal sealed class OmsiProgram
    {
        internal enum Op : byte
        {
            Push, Load, Store, LoadSys, Curve, Call, Jz, Jump, Next, LoadStr, StoreStr, PushStr, LoadReg, StoreReg, LoadZeroPop,
            Add, Sub, Mul, Div, Mod, Eq, Lt, Gt, Le, Ge, And, Or, Min, Max, Not, Neg, Dup, Sin, ArcSin, ArcTan, Exp, Sqrt, Sqr, Sgn, Abs, Trunc, Random,
            SConcat, SEq, SLt, SGt, SLe, SGe, SDup, SRepeat, SLength, STrim, SCutBegin, SCutEnd, SLenL, SLenR, SLenC, SInt, SIntEnh, SFloat, Nop
        }
        internal struct Ins { public Op Code; public int Arg; public float Val; }
        internal sealed class Code
        {
            public string Name = "";
            public bool Key;
            public Ins[] Ops = Array.Empty<Ins>();
        }

        public readonly List<string> VarNames = new List<string>();
        public readonly Dictionary<string, int> Vars = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, int> StrVars = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public readonly List<string> Strings = new List<string>();
        public readonly List<string> SysNames = new List<string>();
        public readonly List<(float X, float Y)[]> Curves = new List<(float, float)[]>();
        public readonly List<Code> Blocks = new List<Code>();
        public readonly Dictionary<string, int> Keys = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _macros = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, float> _consts = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _curves = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public int Init = -1, Frame = -1;

        // variables the game itself has for every vehicle
        private static readonly string[] Own = { "Velocity", "Velocity_Ground", "Throttle", "Brake", "Clutch", "M_Wheel", "n_Wheel", "Brakeforce", "Spot_Select", "Snd_OutsideVol", "AI",
            "AI_Light", "AI_Blinker_L", "AI_Blinker_R", "AI_Engine", "AI_Interiorlight", "AI_Scheduled_AtStation", "schedule_active", "wearlifespan", "Dirt_Norm", "DirtRate", "Envir_Brightness", "StreetCond", "Cabinair_Temp", "Cabinair_absHum", "Cabinair_relHum" };

        private readonly HashSet<string> _reads = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>The scripts ask for this variable somewhere.</summary>
        public bool Reads(string name) => _reads.Contains(name);
        public int Var(string name) => Vars.TryGetValue(name, out int i) ? i : -1;
        private int Declare(string name)
        {
            if (Vars.TryGetValue(name, out int i)) return i;
            Vars[name] = i = VarNames.Count; VarNames.Add(name); return i;
        }

        public OmsiProgram(IEnumerable<string> scripts, IEnumerable<string> varlists, IEnumerable<string> strlists, IEnumerable<string> constfiles)
        {
            foreach (string v in Own) Declare(v);
            foreach (string a in new[] { "Entry", "Exit" }) for (int i = 0; i < 8; i++) { Declare("PAX_" + a + i + "_Open"); Declare("PAX_" + a + i + "_Req"); }
            foreach (string a in new[] { "Suspension", "Springfactor", "Steering", "Brakeforce" }) for (int i = 0; i < 4; i++) { Declare("Axle_" + a + "_" + i + "_L"); Declare("Axle_" + a + "_" + i + "_R"); }
            foreach (string f in varlists) foreach (string v in Lines(f)) if (v.Length > 0) Declare(v);
            foreach (string f in strlists) foreach (string v in Lines(f)) if (v.Length > 0 && !StrVars.ContainsKey(v)) StrVars[v] = StrVars.Count;
            foreach (string f in constfiles) ReadConsts(f);
            var calls = new List<(int Block, int At, string Name)>();
            foreach (string f in scripts) Compile(File.ReadAllLines(f, Encoding.Latin1), calls);
            foreach (var c in calls)
            {
                ref Ins ins = ref Blocks[c.Block].Ops[c.At];
                if (_macros.TryGetValue(c.Name, out int b)) ins.Arg = b; else ins.Code = Op.Nop;
            }
        }

        private static IEnumerable<string> Lines(string file)
        {
            string[] l;
            try { l = File.ReadAllLines(file, Encoding.Latin1); } catch { yield break; }
            foreach (string s in l) yield return s.Trim();
        }

        private static float Num(string s) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 0;

        private void ReadConsts(string file)
        {
            string[] l;
            try { l = File.ReadAllLines(file, Encoding.Latin1); } catch { return; }
            string curve = ""; var pts = new List<(float, float)>();
            void Done() { if (curve.Length > 0 && !_curves.ContainsKey(curve)) { _curves[curve] = Curves.Count; Curves.Add(pts.ToArray()); } curve = ""; pts = new List<(float, float)>(); }
            for (int i = 0; i < l.Length; i++)
            {
                switch (l[i].Trim().ToLowerInvariant())
                {
                    case "[const]": if (i + 2 < l.Length) { string n = l[i + 1].Trim(); if (!_consts.ContainsKey(n)) _consts[n] = Num(l[i + 2].Trim()); i += 2; } break;   // the first one counts
                    case "[newcurve]": Done(); if (i + 1 < l.Length) curve = l[++i].Trim(); break;
                    case "[pnt]": if (i + 2 < l.Length) { pts.Add((Num(l[i + 1].Trim()), Num(l[i + 2].Trim()))); i += 2; } break;
                }
            }
            Done();
        }

        // ---------------------------------------------------------------- reading a script
        private static readonly Dictionary<string, Op> Words = new Dictionary<string, Op>(StringComparer.Ordinal)
        {
            ["+"] = Op.Add, ["-"] = Op.Sub, ["*"] = Op.Mul, ["/"] = Op.Div, ["%"] = Op.Mod, ["="] = Op.Eq, ["<"] = Op.Lt, [">"] = Op.Gt, ["<="] = Op.Le, [">="] = Op.Ge,
            ["&&"] = Op.And, ["||"] = Op.Or, ["!"] = Op.Not, ["/-/"] = Op.Neg, ["d"] = Op.Dup, ["random"] = Op.Random, ["%stackdump%"] = Op.Nop, ["sin"] = Op.Sin,
            ["arcsin"] = Op.ArcSin, ["arctan"] = Op.ArcTan, ["min"] = Op.Min, ["max"] = Op.Max, ["exp"] = Op.Exp, ["sqrt"] = Op.Sqrt, ["sqr"] = Op.Sqr, ["sgn"] = Op.Sgn, ["abs"] = Op.Abs, ["trunc"] = Op.Trunc,
            ["$msg"] = Op.Nop, ["$RemoveSpaces"] = Op.STrim, ["$d"] = Op.SDup, ["$="] = Op.SEq, ["$<"] = Op.SLt, ["$>"] = Op.SGt, ["$<="] = Op.SLe, ["$>="] = Op.SGe, ["$+"] = Op.SConcat, ["$*"] = Op.SRepeat,
            ["$length"] = Op.SLength, ["$cutBegin"] = Op.SCutBegin, ["$cutEnd"] = Op.SCutEnd, ["$SetLengthR"] = Op.SLenR, ["$SetLengthL"] = Op.SLenL, ["$SetLengthC"] = Op.SLenC,
            ["$IntToStr"] = Op.SInt, ["$IntToStrEnh"] = Op.SIntEnh, ["$StrToFloat"] = Op.SFloat
        };

        private void Compile(string[] lines, List<(int, int, string)> calls)
        {
            List<Ins>? ops = null; Code? cur = null;
            var ifs = new List<(int At, bool Else)>();
            var mine = new List<(int At, string Name)>();
            void Finish(bool runsOn)
            {
                if (cur == null || ops == null) return;
                if (runsOn) ops.Add(new Ins { Code = Op.Next, Arg = Blocks.Count + 1 });
                foreach (var f in ifs) { var x = ops[f.At]; x.Arg = ops.Count; ops[f.At] = x; }   // {if} without {endif}
                ifs.Clear();
                cur.Ops = ops.ToArray();
                foreach (var m in mine) calls.Add((Blocks.Count, m.At, m.Name));
                mine.Clear();
                Blocks.Add(cur); cur = null; ops = null;
            }
            foreach (string line in lines)
            {
                int i = 0;
                while (i < line.Length)
                {
                    char c = line[i];
                    if (char.IsWhiteSpace(c)) { i++; continue; }
                    if (c == '\'') break;
                    if (c == '"')
                    {
                        int e = line.IndexOf('"', i + 1); if (e < 0) e = line.Length;
                        if (ops != null) { Strings.Add(line.Substring(i + 1, e - i - 1)); ops.Add(new Ins { Code = Op.PushStr, Arg = Strings.Count - 1 }); }
                        i = e + 1; continue;
                    }
                    if (c == '(')
                    {
                        int depth = 1, j = i + 1;
                        while (j < line.Length && !char.IsWhiteSpace(line[j])) { if (line[j] == '(') depth++; else if (line[j] == ')' && --depth == 0) break; j++; }
                        if (depth != 0) { j = line.IndexOf(')', i + 1); if (j < 0) j = line.Length; }
                        if (ops != null) Access(line.Substring(i + 1, j - i - 1).Trim(), ops, mine);
                        i = j + 1; continue;
                    }
                    if (c == '{')
                    {
                        int e = line.IndexOf('}', i + 1); if (e < 0) e = line.Length;
                        string w = line.Substring(i + 1, e - i - 1).Trim(), lw = w.ToLowerInvariant();
                        i = e + 1;
                        if (lw == "if") { if (ops != null) { ifs.Add((ops.Count, false)); ops.Add(new Ins { Code = Op.Jz }); } }
                        else if (lw == "else")
                        {
                            if (ops != null && ifs.Count > 0)
                            {
                                var f = ifs[ifs.Count - 1]; ifs[ifs.Count - 1] = (ops.Count, true);
                                ops.Add(new Ins { Code = Op.Jump });
                                var x = ops[f.At]; x.Arg = ops.Count; ops[f.At] = x;
                            }
                        }
                        else if (lw == "endif")
                        {
                            if (ops != null && ifs.Count > 0) { var f = ifs[ifs.Count - 1]; ifs.RemoveAt(ifs.Count - 1); var x = ops[f.At]; x.Arg = ops.Count; ops[f.At] = x; }
                        }
                        else if (lw == "end") Finish(false);
                        else if (lw == "init" || lw == "frame" || lw == "frame_ai" || lw.StartsWith("macro:", StringComparison.Ordinal) || lw.StartsWith("trigger:", StringComparison.Ordinal))
                        {
                            Finish(true);     // a block without {end} runs on into this one
                            string name = w.IndexOf(':') is int k && k > 0 ? w.Substring(k + 1).Trim() : lw;
                            cur = new Code { Name = name, Key = lw.StartsWith("trigger:", StringComparison.Ordinal) };
                            ops = new List<Ins>();
                            int id = Blocks.Count;
                            if (lw == "init") { if (Init < 0) Init = id; }
                            else if (lw == "frame") { if (Frame < 0) Frame = id; }
                            else if (cur.Key) Keys[name] = id;
                            else if (lw != "frame_ai") _macros[name] = id;
                        }
                        continue;
                    }
                    int s = i;
                    while (i < line.Length && !char.IsWhiteSpace(line[i]) && line[i] != '(' && line[i] != '{' && line[i] != '"') i++;
                    if (i == s) { i++; continue; }
                    if (ops == null) continue;
                    string word = line.Substring(s, i - s);
                    if (Words.TryGetValue(word, out Op op)) { if (op != Op.Nop) ops.Add(new Ins { Code = op }); }
                    else if (word == "pi") ops.Add(new Ins { Code = Op.Push, Val = (float)Math.PI });
                    else if (word.Length == 2 && (word[0] == 's' || word[0] == 'l') && char.IsDigit(word[1])) ops.Add(new Ins { Code = word[0] == 's' ? Op.StoreReg : Op.LoadReg, Arg = word[1] - '0' });
                    else if (float.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out float v)) ops.Add(new Ins { Code = Op.Push, Val = v });
                }
            }
            Finish(true);
        }

        private void Access(string a, List<Ins> ops, List<(int, string)> mine)
        {
            if (a.Length < 5 || a[1] != '.' || a[3] != '.') return;
            char k = char.ToUpperInvariant(a[0]), s = char.ToUpperInvariant(a[2]);
            string n = a.Substring(4).Trim();
            if (k == 'L' && s == 'L') _reads.Add(n);
            if (k == 'L' && s == 'L') ops.Add(Vars.TryGetValue(n, out int v) ? new Ins { Code = Op.Load, Arg = v } : new Ins { Code = Op.Push });
            else if (k == 'S' && s == 'L') { if (Vars.TryGetValue(n, out int w)) ops.Add(new Ins { Code = Op.Store, Arg = w }); }
            else if (k == 'L' && s == '$') { if (StrVars.TryGetValue(n, out int w)) ops.Add(new Ins { Code = Op.LoadStr, Arg = w }); else { Strings.Add(""); ops.Add(new Ins { Code = Op.PushStr, Arg = Strings.Count - 1 }); } }
            else if (k == 'S' && s == '$') { if (StrVars.TryGetValue(n, out int w)) ops.Add(new Ins { Code = Op.StoreStr, Arg = w }); }
            else if (k == 'L') { SysNames.Add(n); ops.Add(new Ins { Code = Op.LoadSys, Arg = n.Equals("Timegap", StringComparison.OrdinalIgnoreCase) ? 0 : n.Equals("GetTime", StringComparison.OrdinalIgnoreCase) ? 1 : n.Equals("Time", StringComparison.OrdinalIgnoreCase) ? 2 : n.Equals("AutoClutch", StringComparison.OrdinalIgnoreCase) ? 3 : n.Equals("Weather_Temperature", StringComparison.OrdinalIgnoreCase) ? 4
                : n.Equals("SunAlt", StringComparison.OrdinalIgnoreCase) ? 6 : n.StartsWith("Precip", StringComparison.OrdinalIgnoreCase) ? 7 : n.Equals("Envir_Brightness", StringComparison.OrdinalIgnoreCase) ? 8 : 5 }); }
            else if (k == 'C') ops.Add(new Ins { Code = Op.Push, Val = _consts.TryGetValue(n, out float c) ? c : 0 });
            else if (k == 'F') ops.Add(new Ins { Code = Op.Curve, Arg = _curves.TryGetValue(n, out int f) ? f : -1 });
            else if (k == 'M' && s != 'V') { mine.Add((ops.Count, n)); ops.Add(new Ins { Code = Op.Call }); }
            // how many people stand or sit there (the place is on the stack): nobody
            else if (k == 'M' && n.StartsWith("GetHumanCount", StringComparison.OrdinalIgnoreCase)) { ops.Add(new Ins { Code = Op.Push }); ops.Add(new Ins { Code = Op.Mul }); }
            // the game's other functions (M.V. ) and sounds (T. ): nothing to do here
        }
    }

    /// <summary>One bus in one state; can be copied to try something out.</summary>
    internal sealed class OmsiVm
    {
        public readonly OmsiProgram P;
        public float[] V;
        private string[] _str;
        private readonly float[] _st = new float[8];
        private readonly float[] _reg = new float[10];
        private readonly string[] _sst = new string[8];
        private int _top, _depth, _budget;
        private uint _rng = 0x2545F491;
        private float _time;
        public const float Dt = 1f / 30;
        /// <summary>Values that are held: the bus is on, its engine runs, there is air.</summary>
        public readonly List<(int Var, float Val)> Pins = new List<(int, float)>();

        public OmsiVm(OmsiProgram p) { P = p; V = new float[p.VarNames.Count]; _pinned = new bool[p.VarNames.Count]; _str = new string[p.StrVars.Count]; for (int i = 0; i < _str.Length; i++) _str[i] = ""; }

        public (float[], string[], float) Save() => ((float[])V.Clone(), _str, _time);
        public void Load((float[] V, string[] S, float T) s) { V = (float[])s.V.Clone(); _str = s.S; _time = s.T; }

        private readonly bool[] _pinned;
        public void Pin(int v, float val) { Unpin(v); Pins.Add((v, val)); _pinned[v] = true; V[v] = val; }
        public void Unpin(int v) { Pins.RemoveAll(x => x.Var == v); _pinned[v] = false; }
        public bool IsPinned(int v) => _pinned[v];
        public void Unlock(int v) { _pinned[v] = false; }
        public void Hold() { foreach (var p in Pins) V[p.Var] = p.Val; }
        public void Start() { Hold(); if (P.Init >= 0) { _str = (string[])_str.Clone(); Run(P.Init, float.NaN, 20_000_000); } Hold(); }
        private bool _night;
        /// <summary>What a light sensor could look at: dark and wet, or a bright dry day.</summary>
        public static bool HasSky(OmsiProgram p) => (p.Var("Envir_Brightness") >= 0 && p.Reads("Envir_Brightness")) || p.SysNames.Exists(n => n.Equals("SunAlt", StringComparison.OrdinalIgnoreCase) || n.Equals("Envir_Brightness", StringComparison.OrdinalIgnoreCase) || n.Equals("PrecipRate", StringComparison.OrdinalIgnoreCase) || n.Equals("Time", StringComparison.OrdinalIgnoreCase));
        public void Sky(bool night) { _night = night; int i = P.Var("Envir_Brightness"); if (i >= 0) V[i] = night ? 0 : 1; }
        private float _dt = Dt;
        /// <summary>Frames of one second each: for what a script does only after a while.</summary>
        public void Step(float dt) { _dt = dt; try { Frames(1); } finally { _dt = Dt; } }
        public void Slow(int n) { _dt = 1; try { Frames(n); } finally { _dt = Dt; } }
        public void Frames(int n) { for (int i = 0; i < n; i++) { _time += _dt; Hold(); if (P.Frame >= 0) Run(P.Frame, float.NaN, 2_000_000); Hold(); } }
        public bool Key(string name)
        {
            if (!P.Keys.TryGetValue(name, out int b)) return false;
            Run(b, name.EndsWith("_off", StringComparison.OrdinalIgnoreCase) ? 0 : 1, 2_000_000);
            return true;
        }

        private void Run(int block, float push, int budget)
        {
            Array.Clear(_st, 0, 8); Array.Clear(_reg, 0, 10); for (int i = 0; i < 8; i++) _sst[i] = "";
            _top = 0; _depth = 0; _budget = budget;
            if (!float.IsNaN(push)) Push(push);
            Exec(block);
        }

        private void Push(float v) { _top = (_top - 1) & 7; _st[_top] = v; }
        private float Pop() { float v = _st[_top]; _st[_top] = 0; _top = (_top + 1) & 7; return v; }
        private void PushS(string s) { for (int i = 7; i > 0; i--) _sst[i] = _sst[i - 1]; _sst[0] = s.Length > 4000 ? "" : s; }
        private string PopS() { string s = _sst[0]; for (int i = 0; i < 7; i++) _sst[i] = _sst[i + 1]; _sst[7] = ""; return s; }
        private static int Round(float f) => f > 4000 ? 4000 : f > 0 ? (int)Math.Round(f) : 0;

        private void Exec(int block)
        {
            if (_depth >= 60) return;
            _depth++;
            var ops = P.Blocks[block].Ops;
            int pc = 0;
            while (pc < ops.Length)
            {
                if (--_budget < 0) break;
                ref readonly var o = ref ops[pc++];
                switch (o.Code)
                {
                    case OmsiProgram.Op.Push: Push(o.Val); break;
                    case OmsiProgram.Op.Load: Push(V[o.Arg]); break;
                    case OmsiProgram.Op.Store: if (!_pinned[o.Arg]) V[o.Arg] = _st[_top]; break;
                    case OmsiProgram.Op.Call: Exec(o.Arg); break;
                    case OmsiProgram.Op.Next: if (o.Arg < P.Blocks.Count) { ops = P.Blocks[o.Arg].Ops; pc = 0; } break;
                    case OmsiProgram.Op.Jz: if (_st[_top] == 0) pc = o.Arg; break;      // the condition stays on the stack
                    case OmsiProgram.Op.Jump: pc = o.Arg; break;
                    case OmsiProgram.Op.LoadReg: Push(_reg[o.Arg]); break;
                    case OmsiProgram.Op.StoreReg: _reg[o.Arg] = _st[_top]; break;
                    case OmsiProgram.Op.LoadSys: Push(o.Arg switch { 0 => _dt, 1 => _time, 2 => (_night ? 3600 : 43200) + _time, 3 => 1, 4 => 20, 6 => _night ? -30 : 40, 7 => _night ? 1 : 0, 8 => _night ? 0 : 1, _ => 0 }); break;
                    case OmsiProgram.Op.Curve: _st[_top] = Eval(o.Arg, _st[_top]); break;
                    case OmsiProgram.Op.Add: { float a = Pop(); _st[_top] += a; break; }
                    case OmsiProgram.Op.Sub: { float a = Pop(); _st[_top] -= a; break; }
                    case OmsiProgram.Op.Mul: { float a = Pop(); _st[_top] *= a; break; }
                    case OmsiProgram.Op.Div: { float a = Pop(); _st[_top] = a == 0 ? 0 : _st[_top] / a; break; }
                    case OmsiProgram.Op.Mod: { float a = Pop(); _st[_top] = a == 0 ? 0 : _st[_top] % a; break; }
                    case OmsiProgram.Op.Eq: { float a = Pop(); _st[_top] = _st[_top] == a ? 1 : 0; break; }
                    case OmsiProgram.Op.Lt: { float a = Pop(); _st[_top] = _st[_top] < a ? 1 : 0; break; }
                    case OmsiProgram.Op.Gt: { float a = Pop(); _st[_top] = _st[_top] > a ? 1 : 0; break; }
                    case OmsiProgram.Op.Le: { float a = Pop(); _st[_top] = _st[_top] <= a ? 1 : 0; break; }
                    case OmsiProgram.Op.Ge: { float a = Pop(); _st[_top] = _st[_top] >= a ? 1 : 0; break; }
                    case OmsiProgram.Op.And: { float a = Pop(); _st[_top] = _st[_top] != 0 && a != 0 ? 1 : 0; break; }
                    case OmsiProgram.Op.Or: { float a = Pop(); _st[_top] = _st[_top] != 0 || a != 0 ? 1 : 0; break; }
                    case OmsiProgram.Op.Min: { float a = Pop(); if (a < _st[_top]) _st[_top] = a; break; }
                    case OmsiProgram.Op.Max: { float a = Pop(); if (a > _st[_top]) _st[_top] = a; break; }
                    case OmsiProgram.Op.Not: _st[_top] = _st[_top] == 0 ? 1 : 0; break;
                    case OmsiProgram.Op.Neg: _st[_top] = -_st[_top]; break;
                    case OmsiProgram.Op.Dup: Push(_st[_top]); break;
                    case OmsiProgram.Op.Sin: _st[_top] = MathF.Sin(_st[_top]); break;
                    case OmsiProgram.Op.ArcSin: _st[_top] = MathF.Asin(Math.Clamp(_st[_top], -1, 1)); break;
                    case OmsiProgram.Op.ArcTan: _st[_top] = MathF.Atan(_st[_top]); break;
                    case OmsiProgram.Op.Exp: _st[_top] = MathF.Exp(_st[_top]); break;
                    case OmsiProgram.Op.Sqrt: _st[_top] = _st[_top] > 0 ? MathF.Sqrt(_st[_top]) : 0; break;
                    case OmsiProgram.Op.Sqr: _st[_top] *= _st[_top]; break;
                    case OmsiProgram.Op.Sgn: _st[_top] = _st[_top] > 0 ? 1 : _st[_top] < 0 ? -1 : 0; break;
                    case OmsiProgram.Op.Abs: _st[_top] = Math.Abs(_st[_top]); break;
                    case OmsiProgram.Op.Trunc: _st[_top] = MathF.Truncate(_st[_top]); break;
                    case OmsiProgram.Op.Random:
                        {
                            float n = MathF.Abs(MathF.Round(_st[_top]));
                            _rng ^= _rng << 13; _rng ^= _rng >> 17; _rng ^= _rng << 5;
                            _st[_top] = n < 1 ? 0 : MathF.Min(MathF.Floor(_rng / 4294967296f * n), n - 1);
                            break;
                        }
                    default: Text(o); break;
                }
            }
            _depth--;
        }

        private float Eval(int curve, float x)
        {
            if (curve < 0) return 0;
            var p = P.Curves[curve];
            if (p.Length == 0) return 0;
            if (x <= p[0].X) return p[0].Y;
            for (int i = 1; i < p.Length; i++)
                if (x <= p[i].X) return p[i].X == p[i - 1].X ? p[i].Y : p[i - 1].Y + (p[i].Y - p[i - 1].Y) * (x - p[i - 1].X) / (p[i].X - p[i - 1].X);
            return p[p.Length - 1].Y;
        }

        private void Text(in OmsiProgram.Ins o)
        {
            switch (o.Code)
            {
                case OmsiProgram.Op.LoadStr: PushS(_str[o.Arg]); break;
                case OmsiProgram.Op.StoreStr: if (!ReferenceEquals(_str[o.Arg], _sst[0]) && _str[o.Arg] != _sst[0]) { _str = (string[])_str.Clone(); _str[o.Arg] = _sst[0]; } break;
                case OmsiProgram.Op.PushStr: PushS(P.Strings[o.Arg]); break;
                case OmsiProgram.Op.SConcat: { string a = PopS(); if (_sst[0].Length + a.Length < 4000) _sst[0] += a; break; }
                case OmsiProgram.Op.SEq: { string a = PopS(), b = PopS(); Push(a == b ? 1 : 0); break; }
                case OmsiProgram.Op.SLt: { string a = PopS(), b = PopS(); Push(string.CompareOrdinal(b, a) < 0 ? 1 : 0); break; }
                case OmsiProgram.Op.SGt: { string a = PopS(), b = PopS(); Push(string.CompareOrdinal(b, a) > 0 ? 1 : 0); break; }
                case OmsiProgram.Op.SLe: { string a = PopS(), b = PopS(); Push(string.CompareOrdinal(b, a) <= 0 ? 1 : 0); break; }
                case OmsiProgram.Op.SGe: { string a = PopS(), b = PopS(); Push(string.CompareOrdinal(b, a) >= 0 ? 1 : 0); break; }
                case OmsiProgram.Op.SDup: PushS(_sst[0]); break;
                case OmsiProgram.Op.SRepeat:
                    {
                        int n = Round(Pop()); string p = _sst[0];
                        if (p.Length == 0) break;
                        var b = new StringBuilder(); while (b.Length < n) b.Append(p[b.Length % p.Length]);
                        _sst[0] = b.ToString(); break;
                    }
                case OmsiProgram.Op.SLength: Push(_sst[0].Length); break;
                case OmsiProgram.Op.STrim: _sst[0] = _sst[0].Trim(' ', '\t', '\r', '\n', '"'); break;
                case OmsiProgram.Op.SCutBegin: { int n = Math.Min(Round(Pop()), _sst[0].Length); _sst[0] = _sst[0].Substring(n); break; }
                case OmsiProgram.Op.SCutEnd: { int n = Math.Min(Round(Pop()), _sst[0].Length); _sst[0] = _sst[0].Substring(0, _sst[0].Length - n); break; }
                case OmsiProgram.Op.SLenL: { int n = Round(_st[_top]); string s = _sst[0]; _sst[0] = s.Length > n ? s.Substring(0, n) : s.PadRight(n); break; }
                case OmsiProgram.Op.SLenR: { int n = Round(_st[_top]); string s = _sst[0]; _sst[0] = s.Length > n ? s.Substring(s.Length - n) : s.PadLeft(n); break; }
                case OmsiProgram.Op.SLenC: { int n = Round(_st[_top]); string s = _sst[0]; _sst[0] = s.Length > n ? s.Substring((s.Length - n) / 2, n) : s.PadLeft(s.Length + (n - s.Length) / 2).PadRight(n); break; }
                case OmsiProgram.Op.SInt: PushS(((long)Pop()).ToString(CultureInfo.InvariantCulture)); break;
                case OmsiProgram.Op.SIntEnh:
                    {
                        string f = PopS(); string n = ((long)Pop()).ToString(CultureInfo.InvariantCulture);
                        int width = f.Length > 1 && int.TryParse(f.Substring(1), out int w) ? Math.Min(w, 100) : 0;
                        PushS(f.Length > 0 ? n.PadLeft(width, f[0]) : n); break;
                    }
                case OmsiProgram.Op.SFloat: { string s = PopS().Trim(); Push(float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : -1); break; }
            }
        }

        // ---------------------------------------------------------------- a bus ready to drive
        private static readonly string[] On = { "elec_busbar_main", "elec_busbar_main_sw", "elec_busbar_avail", "elec_busbar_aux", "elec_busbar_master", "elec_real_main", "engine_on", "engine_injection_on",
            "cp_batterietrennschalter_sw", "c2_elektronik", "c2_elektronik_an", "c2_cp_initiiert", "vdv_init", "cp_schluessel_trans", "wearlifespan" };
        private static readonly Regex Power = new Regex(@"^(elec_busbar(?!.*(fail|min|load))|elec_bus_|kl_?15|elec_main|elec_master|cg_power|vdv_power|zuendung|elec_ignition)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Air = new Regex(@"^(bremse_p_(tank|vorrat|kreis|t)|.*druck.*tank|air_p|.*_p_tank|p_tank)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>The state in which a driver uses the stalk: electrics on, engine running, air in the tanks.</summary>
        public static OmsiVm Ready(OmsiProgram p)
        {
            var m = new OmsiVm(p);
            foreach (string v in On) Pin(v, 1);
            for (int i = 0; i < p.VarNames.Count; i++) { if (Power.IsMatch(p.VarNames[i])) Pin(p.VarNames[i], 1); if (Air.IsMatch(p.VarNames[i])) Pin(p.VarNames[i], 850000); }
            Pin("engine_n", 700); Pin("c2_cp_zuendschluessel_rot_pos", 2); Pin("engine_ignition", 2);
            m.Start();
            m.Frames(10);
            return m;
            void Pin(string n, float v) { int i = p.Var(n); if (i >= 0) m.Pin(i, v); }
        }
    }
}
