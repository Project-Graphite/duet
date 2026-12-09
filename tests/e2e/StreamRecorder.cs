using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Threading;

namespace Duet.E2E
{
    sealed class RecordedPacket
    {
        public PacketFlags Flags;
        public long Pts;
        public byte[] Payload;
        public double ReceivedMs;
    }

    sealed class StreamRecorder : IStreamReceiver
    {
        readonly Dispatcher ui;
        readonly Stream dump;
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly List<string> pending = new List<string>();
        readonly List<RecordedPacket> packets = new List<RecordedPacket>();

        public StreamRecorder(Dispatcher ui, Stream dump = null)
        {
            this.ui = ui;
            this.dump = dump;
        }

        public Dictionary<string, object> ReadyParameters { get; private set; }
        public string EndReason { get; private set; }
        public bool CalledOnUi { get; private set; }
        public double NowMs => clock.Elapsed.TotalMilliseconds;

        public string[] PendingReasons
        {
            get { lock (pending) return pending.ToArray(); }
        }

        public RecordedPacket[] Packets
        {
            get { lock (packets) return packets.ToArray(); }
        }

        void Seen() => CalledOnUi |= ui.CheckAccess();

        public void Pending(string reason)
        {
            Seen();
            lock (pending) pending.Add(reason);
        }

        public void Ready(Dictionary<string, object> parameters)
        {
            Seen();
            ReadyParameters = parameters;
        }

        public void Packet(PacketFlags flags, long pts, byte[] payload, int length)
        {
            Seen();
            dump?.Write(payload, 0, length);
            lock (packets) packets.Add(new RecordedPacket { Flags = flags, Pts = pts, Payload = payload.Take(length).ToArray(), ReceivedMs = NowMs });
        }

        public void Ended(string reason)
        {
            Seen();
            dump?.Dispose();
            EndReason = reason;
        }

        public static byte[] Encode(PacketFlags flags, long pts, byte[] payload) =>
            new[] { (byte)flags }
                .Concat(Enumerable.Range(0, 8).Select(i => (byte)(pts >> (56 - 8 * i))))
                .Concat(Enumerable.Range(0, 4).Select(i => (byte)((uint)payload.Length >> (24 - 8 * i))))
                .Concat(payload)
                .ToArray();
    }
}
