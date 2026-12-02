using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Duet
{
    sealed class WindowsPcAudioHost : IPcAudioHost
    {
        readonly bool synthetic;

        public WindowsPcAudioHost(bool synthetic = false)
        {
            this.synthetic = synthetic;
        }

        public IDisposable Start(bool aac, int bitrate, Action<PacketFlags, long, byte[]> packet, Action<string> ended)
        {
            if (!synthetic && NativeMedia.Headless)
                throw new InvalidOperationException("Real WASAPI capture must not run in headless mode");
            if (!NativeMedia.Usable) return null;
            var capture = new Capture(packet, ended);
            var flags = (aac ? NativeMedia.AudioCaptureAac : 0u) | (synthetic ? NativeMedia.AudioCaptureSynthetic : NativeMedia.AudioCaptureMuteLocal);
            var result = NativeMedia.DuetAudioCaptureStart(flags, bitrate, capture.Packet, capture.Ended, out capture.Handle);
            if (result >= 0) return capture;
            Log.Write("PC audio capture: 0x" + result.ToString("X8"));
            return null;
        }

        sealed class Capture : IDisposable
        {
            public IntPtr Handle;
            public readonly NativeMedia.AudioPacketCallback Packet;
            public readonly NativeMedia.AudioEndedCallback Ended;

            public Capture(Action<PacketFlags, long, byte[]> packet, Action<string> ended)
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
                    packet((PacketFlags)flags, pts, payload);
                    return 0;
                };
                Ended = (reason, result) =>
                {
                    Log.Write("PC audio capture ended: 0x" + result.ToString("X8"));
                    ended(reason == 1 ? "capture-lost" : "unavailable");
                };
            }

            public void Dispose()
            {
                var handle = Interlocked.Exchange(ref Handle, IntPtr.Zero);
                if (handle == IntPtr.Zero) return;
                NativeMedia.DuetAudioCaptureStop(handle);
                GC.KeepAlive(Packet);
                GC.KeepAlive(Ended);
            }
        }
    }
}
