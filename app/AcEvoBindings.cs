using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace OpenStalkBridge
{
    /// <summary>
    /// Reads and writes the keyboard bindings of Assetto Corsa EVO ("Saved Games\ACE\input_keyboard.keyboardinputconfiguration").
    /// The file is a protobuf message: field 1 = header bytes, repeated field 2 = one binding each:
    ///   { 1: { 1: action, 2: 1, 3: stage (optional), 4: -1, 5: action }, 2: virtual key, 3: { 2: modifier key } (optional) }
    /// Action numbers were read from bindings made in the game's Controls page (AC EVO 0.8).
    /// </summary>
    public static class AcEvoBindings
    {
        public const string FileName = "input_keyboard.keyboardinputconfiguration";

        /// <summary>One game control OpenStalk uses: config key name, game action, stage (0 = none), label as the game shows it.</summary>
        public sealed record Control(string Key, int Action, int Stage, string Label);

        public static readonly Control[] Controls =
        {
            new("LeftIndicator", 132, 0, "Left Direction Indicator"),
            new("RightIndicator", 133, 0, "Right Direction Indicator"),
            new("Hazard", 134, 0, "Hazard Lights"),
            new("Flash", 121, 0, "Flashing Lights"),
            new("RainLights", 131, 0, "Rain Lights"),
            new("LightStage1", 122, 1, "Light Stage 1"),
            new("LightStage2", 122, 2, "Light Stage 2"),
            new("LightStage3", 122, 3, "Light Stage 3"),
            new("WiperStage1", 156, 1, "Wipers Stage 1"),
            new("WiperStage2", 156, 2, "Wipers Stage 2"),
            new("WiperStage4", 156, 4, "Wipers Stage 4"),
            new("WiperStage5", 156, 5, "Wipers Stage 5"),
        };

        /// <summary>Old "cycle +/-" controls (Light Cycle 120, Wiper Cycle 155): replaced by the stage keys, removed from the game.</summary>
        private static readonly int[] Obsolete = { 120, 155 };

        /// <summary>Keys for a control whose own key is taken: the rest of the number pad.</summary>
        private static readonly Keys[] Spare =
        {
            Keys.NumPad0, Keys.NumPad1, Keys.NumPad2, Keys.NumPad3, Keys.NumPad4, Keys.NumPad5, Keys.NumPad6, Keys.NumPad7,
            Keys.NumPad8, Keys.NumPad9, Keys.Decimal, Keys.Divide, Keys.Multiply,
        };

        private sealed class Entry
        {
            public int Action, Stage, Vk;
            public bool Modifier;
            public int Start, End;   // the whole binding in the file (tag .. end)
        }

        // =========================================================================================
        // File
        // =========================================================================================

        /// <summary>The game's keyboard file, or null if it was not found.</summary>
        public static string? FindFile()
        {
            var dirs = new List<string>();
            try
            {
                if (SHGetKnownFolderPath(new Guid("4C5C32FF-BB9D-43b0-B5B4-2D72E54EAAA4"), 0, IntPtr.Zero, out IntPtr p) == 0)
                {
                    string? s = Marshal.PtrToStringUni(p);
                    Marshal.FreeCoTaskMem(p);
                    if (!string.IsNullOrEmpty(s)) dirs.Add(Path.Combine(s, "ACE"));
                }
            }
            catch { }
            dirs.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Saved Games", "ACE"));
            dirs.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ACE"));   // before AC EVO 0.5.2
            foreach (var d in dirs)
            {
                string f = Path.Combine(d, FileName);
                if (File.Exists(f)) return f;
            }
            return null;
        }

        public static bool GameRunning()
        {
            try { return Process.GetProcessesByName("AssettoCorsaEVO").Length > 0; } catch { return false; }
        }

        // =========================================================================================
        // Check / apply
        // =========================================================================================

        /// <summary>
        /// The light / wiper stage keys of OpenStalk are bound in the game to the same keys. Until this is known, those
        /// keys are not sent: with an old setup (cycle keys on the number pad) they would work other controls.
        /// </summary>
        public static bool LightsReady { get; private set; }
        public static bool WipersReady { get; private set; }

        /// <summary>
        /// Labels of the controls that have no key in the game, or another key than OpenStalk sends
        /// (null = file not found or unreadable). Also updates LightsReady / WipersReady.
        /// </summary>
        public static List<string>? Missing(AcEvoKeys keys)
        {
            string? file = FindFile();
            if (file == null) { LightsReady = WipersReady = false; return null; }
            try
            {
                var entries = Parse(File.ReadAllBytes(file), out _).Where(e => !Stale(e)).ToList();
                var bad = Controls.Where(c =>
                {
                    int vk = VkOf(Get(keys, c.Key));
                    return !entries.Any(e => e.Action == c.Action && e.Stage == c.Stage && !e.Modifier && e.Vk == vk);
                }).ToList();
                LightsReady = !bad.Any(c => c.Action == 122);
                WipersReady = !bad.Any(c => c.Action == 156);
                return bad.Select(c => c.Label).ToList();
            }
            catch { LightsReady = WipersReady = false; return null; }
        }

        /// <summary>
        /// Gives every control a key in the game. Controls the user already bound keep their key, and OpenStalk takes
        /// it over (keys changes); the rest get a free key. Writes a backup first. Returns a message for the user (log text).
        /// </summary>
        public static (bool Ok, string Code, int Added) Apply(AcEvoKeys keys)
        {
            if (GameRunning()) return (false, "running", 0);
            string? file = FindFile();
            if (file == null) return (false, "nofile", 0);
            byte[] data;
            List<Entry> entries;
            try { data = File.ReadAllBytes(file); entries = Parse(data, out _); }
            catch (Exception ex) { Log.Write("AC EVO keys: cannot read " + file + ": " + ex.Message); return (false, "read", 0); }

            // drop the old cycle controls, and the F13-F24 keys of the 1.5.1 test build (not on normal keyboards)
            var drop = entries.Where(Stale).ToList();
            entries = entries.Except(drop).ToList();
            foreach (var e in drop) Log.Write($"AC EVO keys: removed old binding (control {e.Action}/{e.Stage}, key {KeyName(e.Vk) ?? e.Vk.ToString()})");

            var used = new HashSet<int>(entries.Where(e => !e.Modifier).Select(e => e.Vk));
            var add = new List<byte>();
            int added = 0;
            foreach (var c in Controls)
            {
                var have = entries.FirstOrDefault(e => e.Action == c.Action && e.Stage == c.Stage && !e.Modifier && KeyName(e.Vk) != null)
                        ?? entries.FirstOrDefault(e => e.Action == c.Action && e.Stage == c.Stage);
                if (have != null)
                {
                    // already bound in the game: use that key (a key with Ctrl / Shift cannot be sent, keep ours then)
                    string? name = have.Modifier ? null : KeyName(have.Vk);
                    if (name != null && !string.Equals(Get(keys, c.Key), name, StringComparison.OrdinalIgnoreCase))
                    {
                        Log.Write($"AC EVO keys: '{c.Label}' is on {name} in the game - using that");
                        Set(keys, c.Key, name);
                    }
                    continue;
                }
                int vk = VkOf(Get(keys, c.Key));
                if (vk == 0 || used.Contains(vk))
                {
                    vk = Spare.Select(k => (int)k).FirstOrDefault(k => !used.Contains(k));
                    if (vk == 0) { Log.Write($"AC EVO keys: no free key for '{c.Label}'"); continue; }
                    Set(keys, c.Key, KeyName(vk)!);
                }
                used.Add(vk);
                add.AddRange(EncodeEntry(c.Action, c.Stage, vk));
                added++;
                Log.Write($"AC EVO keys: '{c.Label}' -> {KeyName(vk)}");
            }
            if (added == 0 && drop.Count == 0) return (true, "ok", 0);
            try
            {
                string backup = file + ".openstalk-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".bak";
                File.Copy(file, backup, false);
                var outBytes = new List<byte>(data.Length + add.Count);
                int pos = 0;
                foreach (var e in drop.OrderBy(x => x.Start))
                {
                    for (int i = pos; i < e.Start; i++) outBytes.Add(data[i]);
                    pos = e.End;
                }
                for (int i = pos; i < data.Length; i++) outBytes.Add(data[i]);
                outBytes.AddRange(add);
                File.WriteAllBytes(file, outBytes.ToArray());
                Log.Write($"AC EVO keys: {added} bindings written to {file} (backup: {Path.GetFileName(backup)})");
                return (true, "ok", added);
            }
            catch (Exception ex)
            {
                Log.Write("AC EVO keys: cannot write " + file + ": " + ex.Message);
                return (false, "write", 0);
            }
        }

        /// <summary>A binding Apply removes: an old cycle control, or an F13-F24 stage key of the 1.5.1 test build.</summary>
        private static bool Stale(Entry e) =>
            Obsolete.Contains(e.Action) || (e.Action == 122 || e.Action == 156) && e.Vk >= (int)Keys.F13 && e.Vk <= (int)Keys.F24;

        // =========================================================================================
        // Keys
        // =========================================================================================

        private static string Get(AcEvoKeys k, string name) => (typeof(AcEvoKeys).GetProperty(name)?.GetValue(k) as string) ?? "";
        private static void Set(AcEvoKeys k, string name, string value) => typeof(AcEvoKeys).GetProperty(name)?.SetValue(k, value);

        private static int VkOf(string name) =>
            !string.IsNullOrWhiteSpace(name) && Enum.TryParse(name.Trim(), true, out Keys key) ? (int)(key & Keys.KeyCode) : 0;

        private static string? KeyName(int vk)
        {
            var k = (Keys)vk;
            if (vk <= 0 || vk > 0xFE || !Enum.IsDefined(typeof(Keys), k)) return null;
            if (k >= Keys.D0 && k <= Keys.D9 || k >= Keys.A && k <= Keys.Z || k >= Keys.NumPad0 && k <= Keys.NumPad9
                || k >= Keys.F1 && k <= Keys.F24 || k == Keys.Add || k == Keys.Subtract || k == Keys.Multiply
                || k == Keys.Divide || k == Keys.Decimal || k == Keys.Insert || k == Keys.Delete || k == Keys.Home
                || k == Keys.End || k == Keys.PageUp || k == Keys.PageDown)
                return k.ToString();
            return null;   // keys OpenStalk does not send (arrows, Enter, Space, ...)
        }

        // =========================================================================================
        // Protobuf
        // =========================================================================================

        private static List<Entry> Parse(byte[] b, out int end)
        {
            var list = new List<Entry>();
            int i = 0;
            while (i < b.Length)
            {
                int start = i;
                ulong tag = Varint(b, ref i);
                int field = (int)(tag >> 3), type = (int)(tag & 7);
                if (type == 2)
                {
                    int len = (int)Varint(b, ref i);
                    if (len < 0 || i + len > b.Length) throw new InvalidDataException("bad length");
                    if (field == 2)
                    {
                        var e = ParseEntry(b, i, i + len);
                        if (e != null) { e.Start = start; e.End = i + len; list.Add(e); }
                    }
                    i += len;
                }
                else if (type == 0) Varint(b, ref i);
                else if (type == 5) i += 4;
                else if (type == 1) i += 8;
                else throw new InvalidDataException("bad wire type");
            }
            end = i;
            return list;
        }

        private static Entry? ParseEntry(byte[] b, int i, int end)
        {
            var e = new Entry();
            bool hasAction = false;
            while (i < end)
            {
                ulong tag = Varint(b, ref i);
                int field = (int)(tag >> 3), type = (int)(tag & 7);
                if (type == 0)
                {
                    ulong v = Varint(b, ref i);
                    if (field == 2) e.Vk = (int)v;
                }
                else if (type == 2)
                {
                    int len = (int)Varint(b, ref i);
                    if (field == 1)
                    {
                        int j = i, j2 = i + len;
                        while (j < j2)
                        {
                            ulong t2 = Varint(b, ref j);
                            int f2 = (int)(t2 >> 3), ty2 = (int)(t2 & 7);
                            if (ty2 != 0) return null;
                            ulong v = Varint(b, ref j);
                            if (f2 == 1) { e.Action = (int)v; hasAction = true; }
                            else if (f2 == 3) e.Stage = (int)v;
                        }
                    }
                    else if (field == 3) e.Modifier = len > 0;   // modifier keys held with it (Ctrl = 0x11, Shift = 0x10), as raw bytes
                    i += len;
                }
                else return null;
            }
            return hasAction ? e : null;
        }

        private static byte[] EncodeEntry(int action, int stage, int vk)
        {
            var inner = new List<byte>();
            inner.Add(0x08); PutVarint(inner, (ulong)action);
            inner.Add(0x10); PutVarint(inner, 1);
            if (stage > 0) { inner.Add(0x18); PutVarint(inner, (ulong)stage); }
            inner.Add(0x20); PutVarint(inner, unchecked((ulong)-1L));
            inner.Add(0x28); PutVarint(inner, (ulong)action);
            var entry = new List<byte> { 0x0A };
            PutVarint(entry, (ulong)inner.Count);
            entry.AddRange(inner);
            entry.Add(0x10); PutVarint(entry, (ulong)vk);
            var outer = new List<byte> { 0x12 };
            PutVarint(outer, (ulong)entry.Count);
            outer.AddRange(entry);
            return outer.ToArray();
        }

        private static ulong Varint(byte[] b, ref int i)
        {
            ulong r = 0;
            for (int s = 0; s < 70; s += 7)
            {
                if (i >= b.Length) throw new InvalidDataException("truncated");
                byte x = b[i++];
                r |= (ulong)(x & 0x7F) << s;
                if (x < 0x80) return r;
            }
            throw new InvalidDataException("bad varint");
        }

        private static void PutVarint(List<byte> o, ulong v)
        {
            while (v >= 0x80) { o.Add((byte)(v | 0x80)); v >>= 7; }
            o.Add((byte)v);
        }

        [DllImport("shell32.dll")]
        private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid rfid, uint flags, IntPtr token, out IntPtr path);
    }
}
