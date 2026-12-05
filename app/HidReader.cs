using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace OpenStalkBridge
{
    public sealed class HidDeviceInfo
    {
        public IntPtr Handle;
        public ushort Vid, Pid;
        public string Name = "";
        public override string ToString() => $"VID_{Vid:X4} PID_{Pid:X4}";
    }

    /// <summary>
    /// Reads game-controller buttons with Windows Raw Input + hid.dll.
    /// Works in the background (RIDEV_INPUTSINK) and supports any number of buttons.
    /// If HidHide is used, OpenStalkBridge.exe must be on the HidHide allow-list.
    /// </summary>
    public sealed class HidReader : IDisposable
    {
        private sealed class Dev
        {
            public HidDeviceInfo Info = new HidDeviceInfo();
            public IntPtr Preparsed;
            public uint MaxUsages;
            public ushort[] Usages = Array.Empty<ushort>();
        }

        private readonly Dictionary<IntPtr, Dev> _devs = new Dictionary<IntPtr, Dev>();
        private readonly HashSet<int> _pressed = new HashSet<int>();
        private IntPtr _activeHandle = IntPtr.Zero;

        public ushort WantVid, WantPid;

        /// <summary>(button usage number, down) raised on the UI thread for the selected device.</summary>
        public event Action<int, bool>? ButtonChanged;
        public event Action<bool>? DeviceStateChanged;

        public bool DeviceActive => _activeHandle != IntPtr.Zero;
        public IReadOnlyCollection<int> Pressed => _pressed;

        public bool Register(IntPtr hwnd)
        {
            var devs = new[]
            {
                new Native.RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x04, dwFlags = Native.RIDEV_INPUTSINK | Native.RIDEV_DEVNOTIFY, hwndTarget = hwnd }, // joystick
                new Native.RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x05, dwFlags = Native.RIDEV_INPUTSINK | Native.RIDEV_DEVNOTIFY, hwndTarget = hwnd }, // gamepad
                new Native.RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x08, dwFlags = Native.RIDEV_INPUTSINK | Native.RIDEV_DEVNOTIFY, hwndTarget = hwnd }, // multi-axis
            };
            bool ok = Native.RegisterRawInputDevices(devs, (uint)devs.Length, (uint)Marshal.SizeOf<Native.RAWINPUTDEVICE>());
            if (!ok) Log.Write("RegisterRawInputDevices failed: " + Marshal.GetLastWin32Error());
            return ok;
        }

        /// <summary>All HID game controllers currently attached.</summary>
        public static List<HidDeviceInfo> Enumerate()
        {
            var result = new List<HidDeviceInfo>();
            uint count = 0;
            uint sz = (uint)Marshal.SizeOf<Native.RAWINPUTDEVICELIST>();
            Native.GetRawInputDeviceList(null, ref count, sz);
            if (count == 0) return result;
            var list = new Native.RAWINPUTDEVICELIST[count];
            if (Native.GetRawInputDeviceList(list, ref count, sz) == uint.MaxValue) return result;
            foreach (var d in list)
            {
                if (d.dwType != Native.RIM_TYPEHID) continue;
                var info = QueryInfo(d.hDevice, out ushort page, out ushort usage);
                if (info == null || page != 0x01 || (usage != 0x04 && usage != 0x05 && usage != 0x08)) continue;
                result.Add(info);
            }
            return result;
        }

        private static HidDeviceInfo? QueryInfo(IntPtr h, out ushort usagePage, out ushort usage)
        {
            usagePage = 0;
            usage = 0;
            var di = new Native.RID_DEVICE_INFO { cbSize = (uint)Marshal.SizeOf<Native.RID_DEVICE_INFO>() };
            uint size = di.cbSize;
            IntPtr buf = Marshal.AllocHGlobal((int)size);
            try
            {
                Marshal.StructureToPtr(di, buf, false);
                if (Native.GetRawInputDeviceInfoW(h, Native.RIDI_DEVICEINFO, buf, ref size) == uint.MaxValue) return null;
                di = Marshal.PtrToStructure<Native.RID_DEVICE_INFO>(buf);
            }
            finally { Marshal.FreeHGlobal(buf); }
            if (di.dwType != Native.RIM_TYPEHID) return null;
            usagePage = di.hid.usUsagePage;
            usage = di.hid.usUsage;

            string name = "";
            uint chars = 0;
            Native.GetRawInputDeviceInfoW(h, Native.RIDI_DEVICENAME, IntPtr.Zero, ref chars);
            if (chars > 0)
            {
                IntPtr nb = Marshal.AllocHGlobal((int)chars * 2 + 2);
                try
                {
                    if (Native.GetRawInputDeviceInfoW(h, Native.RIDI_DEVICENAME, nb, ref chars) != uint.MaxValue)
                        name = Marshal.PtrToStringUni(nb) ?? "";
                }
                finally { Marshal.FreeHGlobal(nb); }
            }
            return new HidDeviceInfo { Handle = h, Vid = (ushort)di.hid.dwVendorId, Pid = (ushort)di.hid.dwProductId, Name = name };
        }

        private Dev? GetDev(IntPtr h)
        {
            if (_devs.TryGetValue(h, out var d)) return d;
            var info = QueryInfo(h, out _, out _);
            if (info == null) return null;
            d = new Dev { Info = info };

            uint size = 0;
            Native.GetRawInputDeviceInfoW(h, Native.RIDI_PREPARSEDDATA, IntPtr.Zero, ref size);
            if (size > 0)
            {
                d.Preparsed = Marshal.AllocHGlobal((int)size);
                if (Native.GetRawInputDeviceInfoW(h, Native.RIDI_PREPARSEDDATA, d.Preparsed, ref size) == uint.MaxValue)
                {
                    Marshal.FreeHGlobal(d.Preparsed);
                    d.Preparsed = IntPtr.Zero;
                }
                else
                {
                    d.MaxUsages = Native.HidP_MaxUsageListLength(Native.HidP_Input, Native.HID_USAGE_PAGE_BUTTON, d.Preparsed);
                    d.Usages = new ushort[Math.Max(1, d.MaxUsages)];
                }
            }
            _devs[h] = d;
            return d;
        }

        private bool Wanted(Dev d) => d.Info.Vid == WantVid && d.Info.Pid == WantPid;

        /// <summary>Call from WndProc for WM_INPUT.</summary>
        public void OnWmInput(IntPtr lParam)
        {
            uint hdrSize = (uint)Marshal.SizeOf<Native.RAWINPUTHEADER>();
            uint size = 0;
            Native.GetRawInputData(lParam, Native.RID_INPUT, IntPtr.Zero, ref size, hdrSize);
            if (size == 0) return;
            IntPtr buf = Marshal.AllocHGlobal((int)size);
            try
            {
                if (Native.GetRawInputData(lParam, Native.RID_INPUT, buf, ref size, hdrSize) == uint.MaxValue) return;
                var header = Marshal.PtrToStructure<Native.RAWINPUTHEADER>(buf);
                if (header.dwType != Native.RIM_TYPEHID) return;

                var dev = GetDev(header.hDevice);
                if (dev == null || dev.Preparsed == IntPtr.Zero || !Wanted(dev)) return;

                if (_activeHandle != header.hDevice)
                {
                    if (_activeHandle != IntPtr.Zero) return; // another identical device already active
                    _activeHandle = header.hDevice;
                    Log.Write($"Stalk active: {dev.Info}");
                    DeviceStateChanged?.Invoke(true);
                }

                var raw = Marshal.PtrToStructure<Native.RAWHID>(buf + (int)hdrSize);
                IntPtr data = buf + (int)hdrSize + Marshal.SizeOf<Native.RAWHID>();
                for (int i = 0; i < raw.dwCount; i++)
                {
                    IntPtr report = data + (int)(i * raw.dwSizeHid);
                    ParseReport(dev, report, raw.dwSizeHid);
                }
            }
            finally { Marshal.FreeHGlobal(buf); }
        }

        private void ParseReport(Dev dev, IntPtr report, uint length)
        {
            if (dev.MaxUsages == 0) return;
            uint n = dev.MaxUsages;
            int status = Native.HidP_GetUsages(Native.HidP_Input, Native.HID_USAGE_PAGE_BUTTON, 0, dev.Usages, ref n,
                                               dev.Preparsed, report, length);
            if (status != Native.HIDP_STATUS_SUCCESS) return; // e.g. report without buttons

            var now = new HashSet<int>();
            for (int i = 0; i < n; i++) now.Add(dev.Usages[i]);

            var released = new List<int>();
            foreach (int b in _pressed) if (!now.Contains(b)) released.Add(b);
            foreach (int b in released)
            {
                _pressed.Remove(b);
                ButtonChanged?.Invoke(b, false);
            }
            foreach (int b in now)
            {
                if (_pressed.Add(b)) ButtonChanged?.Invoke(b, true);
            }
        }

        /// <summary>Call from WndProc for WM_INPUT_DEVICE_CHANGE.</summary>
        public void OnDeviceChange(IntPtr wParam, IntPtr lParam)
        {
            if (wParam.ToInt64() != Native.GIDC_REMOVAL) return;
            if (_devs.TryGetValue(lParam, out var d))
            {
                if (d.Preparsed != IntPtr.Zero) Marshal.FreeHGlobal(d.Preparsed);
                _devs.Remove(lParam);
            }
            if (lParam == _activeHandle) DropActive("Stalk disconnected");
        }

        /// <summary>Forget the active device (e.g. VID/PID changed).</summary>
        public void DropActive(string reason)
        {
            if (_activeHandle == IntPtr.Zero) return;
            _activeHandle = IntPtr.Zero;
            var was = new List<int>(_pressed);
            _pressed.Clear();
            foreach (int b in was) ButtonChanged?.Invoke(b, false);
            Log.Write(reason);
            DeviceStateChanged?.Invoke(false);
        }

        public void Dispose()
        {
            foreach (var d in _devs.Values)
                if (d.Preparsed != IntPtr.Zero) Marshal.FreeHGlobal(d.Preparsed);
            _devs.Clear();
        }
    }

    internal static class Native
    {
        public const int WM_INPUT = 0x00FF;
        public const int WM_INPUT_DEVICE_CHANGE = 0x00FE;
        public const uint RIM_TYPEHID = 2;
        public const uint RIDEV_INPUTSINK = 0x00000100;
        public const uint RIDEV_DEVNOTIFY = 0x00002000;
        public const uint RID_INPUT = 0x10000003;
        public const uint RIDI_PREPARSEDDATA = 0x20000005;
        public const uint RIDI_DEVICENAME = 0x20000007;
        public const uint RIDI_DEVICEINFO = 0x2000000b;
        public const long GIDC_REMOVAL = 2;
        public const int HidP_Input = 0;
        public const ushort HID_USAGE_PAGE_BUTTON = 0x09;
        public const int HIDP_STATUS_SUCCESS = 0x00110000;

        [StructLayout(LayoutKind.Sequential)]
        public struct RAWINPUTDEVICE
        {
            public ushort usUsagePage;
            public ushort usUsage;
            public uint dwFlags;
            public IntPtr hwndTarget;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RAWINPUTHEADER
        {
            public uint dwType;
            public uint dwSize;
            public IntPtr hDevice;
            public IntPtr wParam;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RAWHID
        {
            public uint dwSizeHid;
            public uint dwCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RAWINPUTDEVICELIST
        {
            public IntPtr hDevice;
            public uint dwType;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RID_DEVICE_INFO_HID
        {
            public uint dwVendorId;
            public uint dwProductId;
            public uint dwVersionNumber;
            public ushort usUsagePage;
            public ushort usUsage;
        }

        // sizeof(RID_DEVICE_INFO) == 32 (union is as large as RID_DEVICE_INFO_KEYBOARD)
        [StructLayout(LayoutKind.Explicit, Size = 32)]
        public struct RID_DEVICE_INFO
        {
            [FieldOffset(0)] public uint cbSize;
            [FieldOffset(4)] public uint dwType;
            [FieldOffset(8)] public RID_DEVICE_INFO_HID hid;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterRawInputDevices([In] RAWINPUTDEVICE[] devices, uint numDevices, uint size);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint GetRawInputData(IntPtr hRawInput, uint command, IntPtr data, ref uint size, uint headerSize);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern uint GetRawInputDeviceInfoW(IntPtr device, uint command, IntPtr data, ref uint size);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint GetRawInputDeviceList([Out] RAWINPUTDEVICELIST[]? list, ref uint numDevices, uint size);

        [DllImport("hid.dll")]
        public static extern uint HidP_MaxUsageListLength(int reportType, ushort usagePage, IntPtr preparsedData);

        [DllImport("hid.dll")]
        public static extern int HidP_GetUsages(int reportType, ushort usagePage, ushort linkCollection,
                                                [Out] ushort[] usageList, ref uint usageLength,
                                                IntPtr preparsedData, IntPtr report, uint reportLength);
    }
}
