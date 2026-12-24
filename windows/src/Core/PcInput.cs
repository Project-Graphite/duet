using System;
using System.Runtime.InteropServices;

namespace Duet
{
    static class PcInput
    {
        public static Func<TimeSpan> Idle = SinceLastInput;

        [StructLayout(LayoutKind.Sequential)]
        struct LastInput
        {
            public uint Size, Tick;
        }

        [DllImport("user32.dll")]
        static extern bool GetLastInputInfo(ref LastInput info);

        static TimeSpan SinceLastInput()
        {
            var input = new LastInput { Size = (uint)Marshal.SizeOf(typeof(LastInput)) };
            return GetLastInputInfo(ref input) ? TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - input.Tick)) : TimeSpan.Zero;
        }
    }
}
