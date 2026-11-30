using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Duet
{
    sealed class WindowsMediaKeys : IMediaKeySink
    {
        [StructLayout(LayoutKind.Sequential)]
        struct KeyInput
        {
            public ushort Key, Scan;
            public uint Flags, Time;
            public IntPtr Extra;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MouseInput
        {
            public int X, Y, Data;
            public uint Flags, Time;
            public IntPtr Extra;
        }

        [StructLayout(LayoutKind.Explicit)]
        struct InputData
        {
            [FieldOffset(0)] public MouseInput Mouse;
            [FieldOffset(0)] public KeyInput Key;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Input
        {
            public uint Type;
            public InputData Data;
        }

        [DllImport("user32.dll", SetLastError = true)]
        static extern uint SendInput(uint count, Input[] events, int size);

        public void Press(ushort key)
        {
            if (NativeMedia.Headless) throw new InvalidOperationException("Key injection is unavailable under the test harness.");
            var down = new Input { Type = 1, Data = new InputData { Key = new KeyInput { Key = key } } };
            var up = down;
            up.Data.Key.Flags = 2;
            if (SendInput(2, new[] { down, up }, Marshal.SizeOf(typeof(Input))) != 2) Log.Write("media key failed: " + Marshal.GetLastWin32Error());
        }
    }

    sealed class ShellLinkOpener : ILinkOpener
    {
        public bool DesktopInteractive => InputDesktop.Interactive();

        public void Open(string url)
        {
            if (NativeMedia.Headless) throw new InvalidOperationException("Opening a browser is unavailable under the test harness.");
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
        }
    }
}
