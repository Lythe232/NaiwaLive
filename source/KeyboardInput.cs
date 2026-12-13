using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace NaiwaDesktop
{
    [Flags]
    internal enum MouseTransitions : ushort
    {
        LeftDown = 0x0001, LeftUp = 0x0002,
        RightDown = 0x0004, RightUp = 0x0008,
        MiddleDown = 0x0010, MiddleUp = 0x0020,
        Wheel = 0x0400
    }

    internal struct InputChange
    {
        internal int Key;
        internal MouseTransitions Mouse;
        internal bool MouseMotion;
        internal short WheelDelta;
    }

    internal static class KeyboardInput
    {
        internal const int Message = 0x00FF;
        internal const ushort MouseUsage = 2, KeyboardUsage = 6;
        private const uint Input = 0x10000003;
        private static readonly uint HeaderSize = (uint)(8 + 2 * IntPtr.Size);

        [StructLayout(LayoutKind.Sequential)]
        private struct RawInputDevice
        {
            internal ushort UsagePage, Usage;
            internal uint Flags;
            internal IntPtr Window;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct GuiThreadInfo
        {
            internal uint Size, Flags;
            internal IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
            internal int Left, Top, Right, Bottom;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterRawInputDevices(RawInputDevice[] devices, uint count, uint size);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetRegisteredRawInputDevices([Out] RawInputDevice[] devices, ref uint count, uint size);

        internal static bool HasKeyboardSink(IntPtr window)
        {
            uint size = (uint)Marshal.SizeOf(typeof(RawInputDevice));
            uint count = 0;
            // Only inspect this process's registrations. On a query error,
            // leave them alone and retry at the next check.
            if (GetRegisteredRawInputDevices(null, ref count, size) == uint.MaxValue) return true;
            if (count == 0) return false;
            var devices = new RawInputDevice[count];
            uint found = GetRegisteredRawInputDevices(devices, ref count, size);
            if (found == uint.MaxValue) return true;
            for (int i = 0; i < found; i++)
                if (devices[i].UsagePage == 1 && devices[i].Usage == KeyboardUsage &&
                    (devices[i].Flags & 0x100) != 0 && devices[i].Window == window) return true;
            return false;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern unsafe uint GetRawInputData(IntPtr packet, uint command, byte* data, ref uint size, uint headerSize);

        [DllImport("user32.dll", EntryPoint = "MapVirtualKeyW")]
        private static extern uint MapVirtualKey(uint code, uint mapType);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int key);

        internal static bool IsDown(int virtualKey) { return GetAsyncKeyState(virtualKey) < 0; }

        [DllImport("user32.dll")]
        private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong(IntPtr window, int index);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr window, System.Text.StringBuilder name, int capacity);

        internal static bool Subscribe(IntPtr window, ushort usage, bool enabled)
        {
            RawInputDevice device = new RawInputDevice {
                UsagePage = 1, Usage = usage, Flags = enabled ? 0x100u : 1u,
                Window = enabled ? window : IntPtr.Zero
            };
            return RegisterRawInputDevices(new[] { device }, 1, (uint)Marshal.SizeOf(typeof(RawInputDevice)));
        }

        // Consume only the physical scan code and event flags for this animation.
        // The packet lives on the stack and is never converted into typed text.
        internal static unsafe InputChange Read(IntPtr packet)
        {
            uint size = 64;
            byte* data = stackalloc byte[(int)size];
            uint bytes = GetRawInputData(packet, Input, data, ref size, HeaderSize);
            if (bytes == uint.MaxValue || bytes < HeaderSize + 4) return new InputChange();
            uint kind = *(uint*)data;
            byte* payload = data + HeaderSize;
            if (kind == 1 && bytes >= HeaderSize + 16)
            {
                ushort code = *(ushort*)payload, flags = *(ushort*)(payload + 2), key = *(ushort*)(payload + 6);
                // Some input devices report a virtual key without a hardware make code.
                if (code == 0 && key > 0 && key < 0xff && (flags & 1) == 0)
                {
                    int mapped = VirtualScan(key);
                    code = (ushort)(mapped & 0xff);
                    if ((mapped >> 8) == 0xe0) flags |= 2;
                }
                return new InputChange { Key = ScanCode(code, flags, key) };
            }
            // RAWMOUSE's button union is DWORD aligned, after usFlags and two padding bytes.
            if (kind == 0 && bytes >= HeaderSize + 8)
                return new InputChange { Mouse = (MouseTransitions)(*(ushort*)(payload + 4) & 0x043f),
                    MouseMotion = bytes >= HeaderSize + 20 && (*(int*)(payload + 12) != 0 || *(int*)(payload + 16) != 0),
                    WheelDelta = *(short*)(payload + 6) };
            return new InputChange();
        }

        private static int VirtualScan(int key)
        {
            if (key == 0x13) return 0xe11d45;
            if (key == 0x2c) return 0xe037;
            uint mapped = MapVirtualKey((uint)key, 4);
            return ScanCode((ushort)(mapped & 0xff), (ushort)((mapped >> 8) == 0xe0 ? 2 : 0), (ushort)key);
        }

        internal sealed class Compatibility
        {
            private struct KeyState
            {
                internal int VirtualKey, Scan;
                internal bool Down;
            }

            private readonly KeyState[] keys;
            private readonly Dictionary<int, double> raw = new Dictionary<int, double>();
            private readonly Dictionary<int, double> fallback = new Dictionary<int, double>();
            private readonly List<int> pressed = new List<int>();

            internal Compatibility(Func<int, bool> isDeskKey)
            {
                keys = Enumerable.Range(8, 0xff - 8)
                    .Where(key => key != 0x10 && key != 0x11 && key != 0x12) // Generic modifier aliases.
                    .Select(key => new KeyState { VirtualKey = key, Scan = VirtualScan(key) })
                    .Where(key => key.Scan != 0 && isDeskKey(key.Scan))
                    .ToArray();
            }

            internal void Reset(bool enabled)
            {
                raw.Clear();
                fallback.Clear();
                for (int i = 0; i < keys.Length; i++) keys[i].Down = enabled && GetAsyncKeyState(keys[i].VirtualKey) < 0;
            }

            internal bool ObserveRaw(int scan, double now)
            {
                raw[scan] = now;
                return !Recent(fallback, scan, now);
            }

            internal List<int> Poll(double now)
            {
                pressed.Clear();
                for (int i = 0; i < keys.Length; i++)
                {
                    int scan = keys[i].Scan;
                    bool down = GetAsyncKeyState(keys[i].VirtualKey) < 0;
                    bool newPress = down && !keys[i].Down;
                    keys[i].Down = down;
                    if (!newPress) continue;
                    double first;
                    if (Recent(raw, scan, now) ||
                        (fallback.TryGetValue(scan, out first) && now == first)) continue;
                    fallback[scan] = now;
                    pressed.Add(scan);
                }
                return pressed;
            }

            private static bool Recent(Dictionary<int, double> events, int scan, double now)
            {
                double time;
                if (events.TryGetValue(scan, out time) && now - time <= .08) return true;
                int code = scan & 0xff;
                // With Num Lock off, the same keypad press can also report a navigation VK.
                return ((code >= 0x47 && code <= 0x53) && code != 0x4a && code != 0x4e) &&
                    events.TryGetValue(scan ^ 0xe000, out time) && now - time <= .08;
            }
        }

        internal static int ScanCode(ushort code, ushort flags, ushort virtualKey = 0)
        {
            if ((flags & 1) != 0 || code >= 0xff) return 0;
            if (virtualKey == 0x13) return 0xE11D45; // Pause can have an E1 sequence or no make code.
            if (virtualKey == 0x2C) return 0xE037; // Alt+Print Screen has a different make code.
            if ((flags & 4) != 0 || code == 0) return 0;
            if (code == 0x45) return code; // Num Lock can arrive with or without E0.
            return code | ((flags & 2) != 0 ? 0xE000 : 0);
        }

        internal static bool IsNativePasswordField()
        {
            GuiThreadInfo info = new GuiThreadInfo { Size = (uint)Marshal.SizeOf(typeof(GuiThreadInfo)) };
            if (!GetGUIThreadInfo(0, ref info) || info.Focus == IntPtr.Zero) return false;
            if ((GetWindowLong(info.Focus, -16) & 0x20) == 0) return false;
            var name = new System.Text.StringBuilder(48);
            GetClassName(info.Focus, name, name.Capacity);
            string control = name.ToString();
            return control.Equals("Edit", StringComparison.OrdinalIgnoreCase) ||
                control.StartsWith("RichEdit", StringComparison.OrdinalIgnoreCase) ||
                (control.StartsWith("WindowsForms", StringComparison.OrdinalIgnoreCase) &&
                    control.IndexOf(".EDIT.", StringComparison.OrdinalIgnoreCase) >= 0);
        }
    }
}
