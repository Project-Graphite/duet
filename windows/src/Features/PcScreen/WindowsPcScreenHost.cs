using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Duet
{
    sealed class WindowsPcScreenHost : IPcScreenHost
    {
        [DllImport("user32.dll")]
        static extern bool SetWindowDisplayAffinity(IntPtr window, uint affinity);

        public static void ExcludeIndicator(IntPtr window) => SetWindowDisplayAffinity(window, 0x11);

        public PcScreenMonitor[] Monitors()
        {
            if (!NativeMedia.Usable) return new PcScreenMonitor[0];
            var monitors = new List<PcScreenMonitor>();
            var result = NativeMedia.DuetDesktopMonitors((ref NativeMedia.DesktopMonitor monitor) =>
                monitors.Add(new PcScreenMonitor { Native = monitor }));
            if (result >= 0) return monitors.ToArray();
            Log.Write("PC screen displays: 0x" + result.ToString("X8"));
            return new PcScreenMonitor[0];
        }

        public IPcScreenInputSink Input() => new WindowsPcScreenInput();

        public string DesktopError() => InputDesktop.Interactive() ? null : "secure-desktop";

        public IDisposable ShowIndicator(string phone, Action stop) => PcScreenView.ShowIndicator(phone, stop);

        public IPcScreenCapture Start(IPcScreenInputSink input, PcScreenMonitor[] monitors, int width, int height, int fps, int bitrate,
            Func<PacketFlags, long, byte[], bool> packet, Action<string> ended)
        {
            var capture = new Capture(packet, ended);
            var result = NativeMedia.DuetDesktopStart(monitors.Select(monitor => monitor.Native).ToArray(), monitors.Length, width, height, fps, bitrate,
                0, capture.Packet, capture.Ended, out capture.Handle);
            if (result >= 0) return capture;
            Log.Write("PC screen capture: 0x" + result.ToString("X8"));
            return null;
        }

        sealed class Capture : IPcScreenCapture
        {
            public IntPtr Handle;
            public readonly NativeMedia.DesktopPacketCallback Packet;
            public readonly NativeMedia.DesktopEndedCallback Ended;

            public Capture(Func<PacketFlags, long, byte[], bool> packet, Action<string> ended)
            {
                Packet = (flags, pts, data, size) =>
                {
                    if (size <= 0 || size > StreamChannel.MaxPacket)
                    {
                        ended("unavailable");
                        return 0;
                    }
                    var payload = new byte[size];
                    Marshal.Copy(data, payload, 0, size);
                    return packet((PacketFlags)flags, pts, payload) ? 1 : 0;
                };
                Ended = (reason, result) =>
                {
                    Log.Write("PC screen capture ended: 0x" + result.ToString("X8"));
                    ended(reason == 1 ? "monitor-lost" : reason == 2 ? "secure-desktop" : reason == 3 ? "timeout" : "unavailable");
                };
            }

            public void KeyFrame() => NativeMedia.DuetDesktopKeyFrame(Handle);

            public void LocalCursor(bool local) => NativeMedia.DuetDesktopLocalCursor(Handle, local ? 1 : 0);

            public void Dispose()
            {
                var handle = Interlocked.Exchange(ref Handle, IntPtr.Zero);
                if (handle == IntPtr.Zero) return;
                NativeMedia.DuetDesktopStop(handle);
                GC.KeepAlive(Packet);
                GC.KeepAlive(Ended);
            }
        }
    }
}
