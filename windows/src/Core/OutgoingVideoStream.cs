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
        string id;
        Action<string> tellEnd;
        TlsChannel channel;
        TlsChannel dropped;
        bool established;
        bool rejoining;
        Action<string> ended;

        public OutgoingVideoStream(bool audio = false)
        {
            this.audio = audio;
            recovering = !audio;
        }

        public bool IsClosed => closed != null;

        public void Start(Dictionary<string, object> opening, Func<CancellationToken, TlsChannel> open, Action<string> tellEnd, Action ready,
            Action<Dictionary<string, object>> input, Action<string> ended)
        {
            this.ended = ended;
            this.tellEnd = tellEnd;
            if (tellEnd != null) opening["stream"] = id = Guid.NewGuid().ToString("N");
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
                if (rejoining && flags != PacketFlags.Config && flags != PacketFlags.CursorShape) return false;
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

        public void Move()
        {
            lock (gate)
                if (id != null && established && !rejoining) Drop(channel);
        }

        void Drop(TlsChannel lost)
        {
            dropped = lost;
            lost.Dispose();
            Monitor.Pulse(gate);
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
            if (id != null) tellEnd(id);
            ended?.Invoke(reason);
        }

        void Run(Dictionary<string, object> opening, Func<CancellationToken, TlsChannel> open, Action ready,
            Action<Dictionary<string, object>> input)
        {
            try
            {
                if (!Serve(opening, open, ready, input)) return;
                opening["rejoin"] = true;
                for (var until = DateTime.UtcNow + StreamChannel.RejoinFor; ;)
                {
                    try
                    {
                        if (!Serve(opening, open, null, input)) return;
                        until = DateTime.UtcNow + StreamChannel.RejoinFor;
                    }
                    catch (Exception error) when (DateTime.UtcNow < until && (error is IOException && (error as TransferRefused)?.Final != true || error is SocketException || error is AuthenticationException || error is ObjectDisposedException))
                    {
                        Thread.Sleep(300);
                    }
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

        bool Serve(Dictionary<string, object> opening, Func<CancellationToken, TlsChannel> open, Action ready, Action<Dictionary<string, object>> input)
        {
            using (var channel = open(dialling.Token))
            {
                lock (gate)
                {
                    if (closed != null) return false;
                    this.channel = channel;
                }
                channel.Stream.ReadTimeout = 5000;
                channel.Stream.WriteTimeout = 3000;
                channel.WriteLine(opening);
                var reply = Json.Read(channel.ReadLine(4096) ?? "{}");
                if (reply?.Str("t") != "streamReady")
                {
                    var reason = reply?.Str("reason");
                    if (ready == null && StreamErrors.Early(reason)) throw new IOException("the phone is still changing routes");
                    Close(reason == "declined" || reason == "timeout" || reason == "needs-stream-route" || reason == "no-session" || reason == "busy" ? reason : "unavailable");
                    return false;
                }
                lock (gate)
                {
                    if (closed != null) return false;
                    established = true;
                    rejoining = false;
                }
                channel.Stream.ReadTimeout = Timeout.Infinite;
                ready?.Invoke();
                new Thread(() => ReadControls(channel, input)) { IsBackground = true, Name = audio ? "PC audio controls" : "PC screen controls" }.Start();
                try
                {
                    WritePackets(channel);
                    return false;
                }
                catch (Exception error) when (id != null && closed == null && (error is IOException || error is ObjectDisposedException))
                {
                    Log.Write((audio ? "PC audio" : "PC screen") + " stream: looking for another route");
                }
                lock (gate)
                {
                    rejoining = true;
                    packets.Clear();
                    recovering = !audio;
                    congestedAt = 0;
                }
                input?.Invoke(Json.Message("pointer", "action", "cancel"));
                return true;
            }
        }

        void Lost(TlsChannel channel)
        {
            if (id == null)
            {
                Close("connection-lost");
                return;
            }
            lock (gate)
                if (closed == null && this.channel == channel) Drop(channel);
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
                Lost(channel);
                return;
            }
            Lost(channel);
        }

        void WritePackets(TlsChannel channel)
        {
            while (true)
            {
                OutgoingPacket next;
                string reason;
                lock (gate)
                {
                    while (closed == null && packets.Count == 0 && cursorShape == null && dropped != channel)
                    {
                        congestedAt = 0;
                        Monitor.Wait(gate);
                    }
                    if (closed == null && dropped == channel) throw new IOException("the route was lost");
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
