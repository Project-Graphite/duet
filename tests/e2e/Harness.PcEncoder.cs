using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Duet.E2E
{
    sealed class EncodedCaptureSource : IPcScreenCapture
    {
        [DllImport("DuetMedia.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        static extern int DuetEncoderOpen(int width, int height, int fps, int bitrate, out IntPtr encoder);

        [DllImport("DuetMedia.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        static extern int DuetEncoderEncode(IntPtr encoder, byte[] nv12, int size, long ptsMicroseconds, NativeMedia.DesktopPacketCallback packet);

        [DllImport("DuetMedia.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        static extern void DuetEncoderKeyFrame(IntPtr encoder);

        [DllImport("DuetMedia.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
        static extern void DuetEncoderClose(IntPtr encoder);

        readonly Thread worker;
        readonly Func<PacketFlags, long, byte[], bool> send;
        readonly Action<string> ended;
        readonly ManualResetEventSlim keyFrameRequested = new ManualResetEventSlim(false);
        volatile bool stopping;

        public long Frames;
        public int Result;

        public EncodedCaptureSource(int width, int height, int fps, int bitrate, Func<PacketFlags, long, byte[], bool> send, Action<string> ended,
            Task firstFrame = null)
        {
            this.send = send;
            this.ended = ended;
            worker = new Thread(() =>
            {
                var delivered = new NativeMedia.DesktopPacketCallback((flags, pts, data, size) =>
                {
                    var payload = new byte[size];
                    Marshal.Copy(data, payload, 0, size);
                    return send((PacketFlags)flags, pts, payload) ? 1 : 0;
                });
                Result = DuetEncoderOpen(width, height, fps, bitrate, out var encoder);
                if (Result < 0)
                {
                    ended("unavailable");
                    return;
                }
                try
                {
                    while (firstFrame != null && !firstFrame.Wait(20))
                        if (stopping) return;
                    var frame = new byte[width * height * 3 / 2];
                    for (long index = 0; !stopping; index++)
                    {
                        Pattern(frame, width, height, index);
                        if (keyFrameRequested.IsSet)
                        {
                            keyFrameRequested.Reset();
                            DuetEncoderKeyFrame(encoder);
                        }
                        Result = DuetEncoderEncode(encoder, frame, frame.Length, index * 1000000 / fps, delivered);
                        if (Result < 0)
                        {
                            ended("unavailable");
                            return;
                        }
                        Frames = index + 1;
                        Thread.Sleep(1000 / fps);
                    }
                }
                finally
                {
                    DuetEncoderClose(encoder);
                }
            }) { IsBackground = true, Name = "synthetic PC capture" };
            worker.Start();
        }

        static void Pattern(byte[] frame, int width, int height, long index)
        {
            var bar = (int)(index * 8 % (width - 16));
            for (var row = 0; row < height; row++)
            {
                var line = row * width;
                for (var column = 0; column < width; column++)
                    frame[line + column] = (byte)(row >= height / 2 && column >= bar && column < bar + 16 ? 235 : 40 + column * 150 / width);
            }
            for (var offset = width * height; offset < frame.Length; offset++) frame[offset] = 128;
        }

        public void KeyFrame() => keyFrameRequested.Set();

        public void LocalCursor(bool local)
        {
            if (local) send(PacketFlags.CursorShape, 0, Harness.PcCursor);
        }

        public void DropConnection() => ended("connection-lost");

        public void Dispose()
        {
            stopping = true;
            worker.Join();
        }
    }
}
