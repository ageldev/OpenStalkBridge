using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace OpenStalkBridge
{
    /// <summary>Optional keyboard output for custom mappings (SendInput with scan codes, works in DirectX games).</summary>
    public static class KeySender
    {
        /// <summary>Raised (once per switch) when NumLock was off and the app turned it on for a number pad key.</summary>
        public static event Action? NumLockTurnedOn;

        /// <param name="keyName">A System.Windows.Forms.Keys name, e.g. "F5", "K", "NumPad7", "OemPeriod".</param>
        public static bool Send(string keyName, bool down)
        {
            if (string.IsNullOrWhiteSpace(keyName) || !Enum.TryParse(keyName.Trim(), true, out Keys key))
            {
                if (down) Log.Write($"KeyboardKey: unknown key '{keyName}'");
                return false;
            }
            // Number pad keys are sent as scan codes, and with NumLock off Windows turns those into Home, arrows, End ...
            // (AC EVO's keys are all on the number pad: nothing worked with NumLock off). Switch NumLock on first.
            if (down && IsNumPad(key)) EnsureNumLock();
            ushort vk = (ushort)(key & Keys.KeyCode);
            ushort scan = (ushort)MapVirtualKey(vk, 0);
            uint flags = KEYEVENTF_SCANCODE | (down ? 0u : KEYEVENTF_KEYUP);
            if (IsExtended(key)) flags |= KEYEVENTF_EXTENDEDKEY;

            var input = new INPUT
            {
                type = INPUT_KEYBOARD,
                ki = new KEYBDINPUT { wVk = 0, wScan = scan, dwFlags = flags, time = 0, dwExtraInfo = IntPtr.Zero },
            };
            return SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>()) == 1;
        }

        private static bool IsNumPad(Keys k) =>
            (k >= Keys.NumPad0 && k <= Keys.NumPad9) || k == Keys.Decimal;

        private static void EnsureNumLock()
        {
            if ((GetKeyState(VK_NUMLOCK) & 1) != 0) return;
            var press = new[]
            {
                new INPUT { type = INPUT_KEYBOARD, ki = new KEYBDINPUT { wVk = VK_NUMLOCK, dwFlags = KEYEVENTF_EXTENDEDKEY } },
                new INPUT { type = INPUT_KEYBOARD, ki = new KEYBDINPUT { wVk = VK_NUMLOCK, dwFlags = KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP } },
            };
            SendInput(2, press, Marshal.SizeOf<INPUT>());
            Log.Write("NumLock was off: turned it on (the game's keys are on the number pad)");
            try { NumLockTurnedOn?.Invoke(); } catch { }
        }

        private static bool IsExtended(Keys k) =>
            k == Keys.Insert || k == Keys.Delete || k == Keys.Home || k == Keys.End || k == Keys.PageUp ||
            k == Keys.PageDown || k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down ||
            k == Keys.RControlKey || k == Keys.RMenu || k == Keys.Divide || k == Keys.NumLock;

        private const uint INPUT_KEYBOARD = 1;
        private const ushort VK_NUMLOCK = 0x90;
        private const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const uint KEYEVENTF_SCANCODE = 0x0008;

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        // x64 layout: type (4) + padding (4) + union (32, MOUSEINPUT is the largest) = 40
        [StructLayout(LayoutKind.Explicit, Size = 40)]
        private struct INPUT
        {
            [FieldOffset(0)] public uint type;
            [FieldOffset(8)] public KEYBDINPUT ki;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint count, INPUT[] inputs, int size);

        [DllImport("user32.dll")]
        private static extern uint MapVirtualKey(uint code, uint mapType);

        [DllImport("user32.dll")]
        private static extern short GetKeyState(int virtKey);
    }
}
