using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Duet
{
    sealed class OutgoingVideoStream
    {
        readonly bool audio;
        readonly object gate = new object();
        readonly Queue<OutgoingPacket> packets = new Queue<OutgoingPacket>();
        byte[] config;
        OutgoingPacket cursorShape;
        bool recovering;
        long congestedAt;
        volatile string closed;
        readonly CancellationTokenSource dialling = new CancellationTokenSource();
        TlsChannel channel;
        bool established;
        Action<string> ended;

        public OutgoingVideoStream(bool audio = false)
        {
            this.audio = audio;
            recovering = !audio;
        }

        public bool IsClosed => closed != null;

        public void Start(Dictionary<string, object> opening, Func<CancellationToken, TlsChannel> open, Action ready,
            Action<Dictionary<string, object>> input, Action<string> ended)
        {
            this.ended = ended;
            new Thread(() => Run(opening, open, ready, input))
                { IsBackground = true, Name = audio ? "PC audio stream" : "PC screen stream" }.Start();
        }

        public bool Push(PacketFlags flags, long pts, byte[] payload)
        {
            if (payload.Length == 0 || payload.Length > StreamChannel.MaxPacket)
            {
                Close("unavailable");
                return false;
            }
            lock (gate)
            {
                if (closed != null) return false;
                if (audio)
                {
                    if (flags != PacketFlags.Config && packets.Count >= 25)
                    {
                        if (congestedAt == 0) congestedAt = Stopwatch.GetTimestamp();
                        if (SecondsSince(congestedAt) >= 5)
                        {
                            Close("timeout");
                            return false;
                        }
                        if ((packets.Peek().Header[0] & (byte)PacketFlags.Config) == 0) packets.Dequeue();
                        else return false;
                    }
                    packets.Enqueue(Frame(flags, pts, payload));
                    Monitor.Pulse(gate);
                    return false;
                }
                if (flags == PacketFlags.CursorShape)
                {
                    cursorShape = Frame(flags, pts, payload);
                    Monitor.Pulse(gate);
                    return false;
                }
                if (flags == PacketFlags.Config)
                {
                    if (config != null && !config.SequenceEqual(payload)) Recover();
                    config = payload;
                    return false;
                }
                if (packets.Count >= 6)
                {
                    if (congestedAt == 0) congestedAt = Stopwatch.GetTimestamp();
                    if (SecondsSince(congestedAt) >= 5)
                    {
                        Close("timeout");
                        return false;
                    }
                    Recover();
                }
                if (recovering)
                {
                    if (flags != PacketFlags.KeyFrame || config == null) return true;
                    recovering = false;
                    packets.Enqueue(Frame(PacketFlags.Config, pts, config));
                }
                packets.Enqueue(Frame(flags, pts, payload));
                Monitor.Pulse(gate);
                return false;
            }
        }

        public void Recover()
        {
            lock (gate)
            {
                packets.Clear();
                recovering = true;
            }
        }

        public void Close(string reason)
        {
            TlsChannel active;
            bool waiting;
            lock (gate)
            {
                if (closed != null) return;
                closed = reason;
                packets.Clear();
                Monitor.Pulse(gate);
                active = channel;
                waiting = !established;
            }
            dialling.Cancel();
            if (active != null)
            {
                if (waiting) active.Dispose();
                else Task.Delay(1000).ContinueWith(_ => active.Dispose());
            }
            ended?.Invoke(reason);
        }

        void Run(Dictionary<string, object> opening, Func<CancellationToken, TlsChannel> open, Action ready,
            Action<Dictionary<string, object>> input)
        {
            try
            {
                using (var channel = open(dialling.Token))
                {
                    lock (gate)
                    {
                        if (closed != null) return;
                        this.channel = channel;
                    }
                    channel.Stream.ReadTimeout = 5000;
                    channel.Stream.WriteTimeout = 3000;
                    channel.WriteLine(opening);
                    var reply = Json.Read(channel.ReadLine(4096) ?? "{}");
                    if (reply?.Str("t") != "streamReady")
                    {
                        var reason = reply?.Str("reason");
                        Close(reason == "declined" || reason == "timeout" || reason == "needs-stream-route" || reason == "no-session" || reason == "busy" ? reason : "unavailable");
                        return;
                    }
                    lock (gate)
                    {
                        if (closed != null) return;
                        established = true;
                    }
                    channel.Stream.ReadTimeout = Timeout.Infinite;
                    ready();
                    new Thread(() => ReadControls(channel, input)) { IsBackground = true, Name = audio ? "PC audio controls" : "PC screen controls" }.Start();
                    WritePackets(channel);
                }
            }
            catch (TransferRefused error)
            {
                Close(error.Reason);
            }
            catch (Exception error) when (error is IOException || error is ObjectDisposedException || error is SocketException || error is AuthenticationException ||
                error is InvalidDataException || error is ArgumentException || error is InvalidOperationException || error is FormatException || error is OverflowException)
            {
                Log.Write((audio ? "PC audio" : "PC screen") + " stream closed: " + error.GetType().Name);
                Close(error is IOException && (error.InnerException as SocketException)?.SocketErrorCode == SocketError.TimedOut
                    ? "timeout" : "connection-lost");
            }
            finally
            {
                Close("connection-lost");
            }
        }

        void ReadControls(TlsChannel channel, Action<Dictionary<string, object>> input)
        {
            var budget = 240.0;
            var previous = Stopwatch.GetTimestamp();
            try
            {
                string line;
                while ((line = channel.ReadLine(4096)) != null)
                {
                    budget = Math.Min(240, budget + SecondsSince(previous) * 180) - 1;
                    previous = Stopwatch.GetTimestamp();
                    if (budget < 0) break;
                    lock (gate) if (closed != null) return;
                    Dictionary<string, object> message;
                    try { message = Json.Read(line); }
                    catch (Exception error) when (error is ArgumentException || error is InvalidOperationException || error is FormatException || error is OverflowException)
                    {
                        continue;
                    }
                    if (message != null) input?.Invoke(message);
                }
            }
            catch (Exception error) when (error is IOException || error is ObjectDisposedException || error is SocketException || error is InvalidDataException || error is InvalidOperationException)
            {
                Close("connection-lost");
                return;
            }
            Close("connection-lost");
        }

        void WritePackets(TlsChannel channel)
        {
            while (true)
            {
                OutgoingPacket next;
                string reason;
                lock (gate)
                {
                    while (closed == null && packets.Count == 0 && cursorShape == null)
                    {
                        congestedAt = 0;
                        Monitor.Wait(gate);
                    }
                    reason = closed;
                    next = reason == null ? cursorShape ?? packets.Dequeue() : Frame(PacketFlags.End, 0, Encoding.UTF8.GetBytes(reason));
                    cursorShape = null;
                }
                channel.WriteFrame(next.Header, next.Payload);
                if (reason != null) return;
            }
        }

        static double SecondsSince(long ticks) => (Stopwatch.GetTimestamp() - ticks) / (double)Stopwatch.Frequency;

        static OutgoingPacket Frame(PacketFlags flags, long pts, byte[] payload)
        {
            var header = new byte[13];
            header[0] = (byte)flags;
            for (var i = 0; i < 8; i++) header[1 + i] = (byte)(pts >> (56 - i * 8));
            for (var i = 0; i < 4; i++) header[9 + i] = (byte)(payload.Length >> (24 - i * 8));
            return new OutgoingPacket { Header = header, Payload = payload };
        }

        sealed class OutgoingPacket
        {
            public byte[] Header;
            public byte[] Payload;
        }
    }
}
