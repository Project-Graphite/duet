using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Threading;

namespace Duet
{
    [Flags]
    enum PacketFlags : byte { None = 0, Config = 1, KeyFrame = 2, End = 4, CursorShape = 8, KeepAlive = 16 }

    enum StreamState { Idle, Connecting, On }

    static class StreamErrors
    {
        static readonly string[] Reported = { "needs-wifi", "declined", "timeout", "unavailable", "bluetooth-unavailable" };

        static readonly string[] Pending = { "permission", "tap", "consent" };
        static readonly string[] Rejections = { "needs-wifi", "disconnected", "busy", "timeout", "unavailable", "declined", "malformed" };
        static readonly string[] Endings = { "stopped-on-phone", "camera-lost", "capture-lost", "silent" };

        public static string For(string reason) => Reported.Contains(reason) ? reason : reason == "busy" ? "unavailable" : null;

        public static bool Early(string reason) => reason == "needs-stream-route" || reason == "no-session";

        static string Known(string reason, string[] known, string otherwise) => known.Contains(reason) ? reason : otherwise;

        public static string PendingReason(string reason) => Known(reason, Pending, "other");

        public static string Rejection(string reason) => Known(reason, Rejections, "unavailable");

        public static string Ending(string reason) => Known(reason, Endings, "stopped-on-phone");

        public static string Bounded(string text) => text == null || text.Length <= 120 ? text : text.Substring(0, 120) + "…";
    }

    interface IStreamReceiver
    {
        void Pending(string reason);
        void Ready(Dictionary<string, object> parameters);
        void Packet(PacketFlags flags, long pts, byte[] payload, int length);
        void Ended(string reason);
    }

    sealed class StreamChannel
    {
        public const int MaxPacket = 4 * 1024 * 1024;
        const int HandshakeTimeoutMs = 75000;
        const int PacketTimeoutMs = 15000;
        const int RejoinTimeoutMs = 5000;
        public static readonly TimeSpan RejoinFor = TimeSpan.FromSeconds(30);

        readonly string kind;
        readonly string id;
        readonly Dictionary<string, object> firstLine;
        readonly Func<CancellationToken, TlsChannel> open;
        readonly Func<Route, StreamLimits> limits;
        readonly Action<string> tellEnd;
        readonly IStreamReceiver receiver;
        readonly object gate = new object();
        readonly CancellationTokenSource stopping = new CancellationTokenSource();
        readonly LinkedList<Dictionary<string, object>> outgoing = new LinkedList<Dictionary<string, object>>();
        TlsChannel channel;
        volatile TlsChannel writable;
        bool writing;
        string closeReason;
        bool ready;
        int ended;

        public StreamChannel(string kind, Dictionary<string, object> firstLine, Route route, Func<CancellationToken, TlsChannel> open, Func<Route, StreamLimits> limits, Action<string> tellEnd, IStreamReceiver receiver)
        {
            this.kind = kind;
            this.firstLine = firstLine;
            this.open = open;
            this.limits = limits;
            this.tellEnd = tellEnd;
            this.receiver = receiver;
            if (tellEnd != null) firstLine["stream"] = id = Guid.NewGuid().ToString("N");
            new Thread(() => Run(route)) { IsBackground = true, Name = "stream " + kind }.Start();
        }

        public bool HasEnded => ended == 1;

        void Run(Route route)
        {
            if (route == null || route.Kind == RouteKind.Bluetooth)
            {
                End(route == null ? "not-connected" : "needs-wifi", null);
                return;
            }
            TlsChannel opened;
            try
            {
                opened = open(stopping.Token);
            }
            catch (TransferRefused error)
            {
                End(closeReason ?? StreamErrors.Rejection(error.Reason), null);
                return;
            }
            catch (Exception error) when (error is IOException || error is SocketException || error is AuthenticationException || error is ObjectDisposedException)
            {
                End(closeReason ?? "connect-failed", error.Message);
                return;
            }
            lock (gate)
            {
                if (closeReason != null)
                {
                    opened.Dispose();
                    End(closeReason, null);
                    return;
                }
                channel = opened;
            }
            try
            {
                End(Receive(), null);
            }
            catch (Exception error) when (error is IOException || error is ObjectDisposedException || error is InvalidDataException || error is ArgumentException || error is InvalidCastException || error is FormatException || error is OverflowException)
            {
                End(closeReason ?? (error is IOException || error is ObjectDisposedException ? "connection-lost" : "protocol-error"), error.Message);
            }
            finally
            {
                lock (gate) channel.Dispose();
            }
        }

        string Receive()
        {
            channel.Stream.ReadTimeout = HandshakeTimeoutMs;
            channel.WriteLine(limits(channel.Route).Fit(firstLine));
            writable = channel;
            for (var moved = false; ; moved = true)
            {
                try
                {
                    while (!ready)
                        if (Refusal(Answer(channel)) is string refused) return refused;
                    if (moved)
                    {
                        Adjust();
                        Send(Json.Message("keyframe"));
                    }
                    return Packets();
                }
                catch (Exception error) when (id != null && closeReason == null && (error is IOException || error is ObjectDisposedException))
                {
                    Log.Write("stream " + kind + ": looking for another route");
                }
                if (Rejoin() is string reason) return reason;
            }
        }

        static Dictionary<string, object> Answer(TlsChannel from) => Json.Read(from.ReadLine() ?? throw new IOException("the phone closed the stream before it was ready"));

        string Refusal(Dictionary<string, object> answer)
        {
            var type = answer?.Str("t");
            if (type == "rejected") return ready ? Reason(answer.Str("reason"), StreamErrors.Ending) : Reason(answer.Str("reason"), StreamErrors.Rejection);
            if (type == "streamPending") receiver.Pending(StreamErrors.PendingReason(answer.Str("reason")));
            else if (type == "streamReady" && !ready)
            {
                receiver.Ready(answer);
                ready = true;
            }
            return null;
        }

        string Rejoin()
        {
            writable = null;
            channel.Dispose();
            for (var until = DateTime.UtcNow + RejoinFor; ;)
            {
                try
                {
                    var next = open(stopping.Token);
                    lock (gate)
                    {
                        channel = next;
                        if (closeReason != null) throw new IOException("closed");
                    }
                    next.Stream.ReadTimeout = RejoinTimeoutMs;
                    var line = limits(next.Route).Fit(firstLine);
                    line["rejoin"] = true;
                    next.WriteLine(line);
                    var answer = Answer(next);
                    if (StreamErrors.Early(answer?.Str("reason"))) throw new IOException("the phone is still changing routes");
                    next.Stream.ReadTimeout = HandshakeTimeoutMs;
                    writable = next;
                    return Refusal(answer);
                }
                catch (Exception error) when (closeReason == null && DateTime.UtcNow < until && (error is IOException && (error as TransferRefused)?.Final != true || error is SocketException || error is AuthenticationException || error is ObjectDisposedException))
                {
                    Thread.Sleep(300);
                }
                catch (TransferRefused error)
                {
                    return closeReason ?? (error.Reason == "needs-wifi" ? error.Reason : "connection-lost");
                }
            }
        }

        public void Adjust()
        {
            if (writable is TlsChannel current && limits(current.Route).Fit(firstLine).Int("bitrate") is int bitrate) Send(Json.Message("bitrate", "value", bitrate));
        }

        public void Move()
        {
            lock (gate) if (id != null && writable != null) channel.Dispose();
        }

        string Packets()
        {
            channel.Stream.ReadTimeout = PacketTimeoutMs;
            var header = new byte[13];
            var payload = new byte[0];
            while (true)
            {
                var got = ReadFully(header, header.Length);
                if (got == 0) throw new IOException("the phone closed the stream without an end packet");
                if (got < header.Length) throw new IOException("the phone closed the stream in the middle of a packet");
                var flags = (PacketFlags)header[0];
                var pts = ((long)ReadUInt32(header, 1) << 32) | ReadUInt32(header, 5);
                var length = ReadUInt32(header, 9);
                if (kind == "screen" && flags == PacketFlags.KeepAlive && length == 0) continue;
                if (length > MaxPacket) throw new InvalidDataException("packet of " + length + " bytes is larger than 4 MiB");
                if (length > payload.Length) payload = new byte[Math.Max(length, payload.Length * 2)];
                if (ReadFully(payload, (int)length) < length) throw new IOException("the phone closed the stream in the middle of a packet");
                if (flags.HasFlag(PacketFlags.End)) return Reason(Encoding.UTF8.GetString(payload, 0, (int)Math.Min(length, 256)), StreamErrors.Ending);
                receiver.Packet(flags, pts, payload, (int)length);
            }
        }

        string Reason(string sent, Func<string, string> known)
        {
            var reason = known(sent);
            if (reason != sent) Log.Write("stream " + kind + ": the phone gave the unknown reason \"" + StreamErrors.Bounded(sent) + "\", read as " + reason);
            return reason;
        }

        int ReadFully(byte[] buffer, int count)
        {
            var read = 0;
            while (read < count)
            {
                var got = channel.Read(buffer, read, count - read);
                if (got <= 0) break;
                read += got;
            }
            return read;
        }

        static uint ReadUInt32(byte[] bytes, int offset) => ((uint)bytes[offset] << 24) | ((uint)bytes[offset + 1] << 16) | ((uint)bytes[offset + 2] << 8) | bytes[offset + 3];

        void End(string reason, string detail)
        {
            if (Interlocked.Exchange(ref ended, 1) == 1) return;
            Log.Write("stream " + kind + " ended: " + reason + (detail == null ? "" : " (" + StreamErrors.Bounded(detail) + ")"));
            tellEnd?.Invoke(id);
            receiver.Ended(reason);
        }

        static bool Droppable(Dictionary<string, object> message) =>
            message.Str("t") == "keyframe" || message.Str("t") == "scroll" || (message.Str("t") == "pointer" && message.Str("action") == "move");

        public void Send(Dictionary<string, object> message)
        {
            lock (outgoing)
            {
                if (writable == null || HasEnded) return;
                var last = outgoing.Last?.Value;
                if (last != null && Droppable(message) && Droppable(last) && last.Str("t") == message.Str("t") && message.Str("t") != "scroll") outgoing.RemoveLast();
                else if (Droppable(message) && outgoing.Count >= 32) return;
                outgoing.AddLast(message);
                if (writing) return;
                writing = true;
            }
            ThreadPool.QueueUserWorkItem(_ => Write());
        }

        void Write()
        {
            while (true)
            {
                Dictionary<string, object> next;
                var target = writable;
                lock (outgoing)
                {
                    if (outgoing.Count == 0 || HasEnded || target == null)
                    {
                        outgoing.Clear();
                        writing = false;
                        return;
                    }
                    next = outgoing.First.Value;
                    outgoing.RemoveFirst();
                }
                try
                {
                    target.WriteLine(next);
                }
                catch (Exception error) when (error is IOException || error is ObjectDisposedException)
                {
                    target.Dispose();
                    lock (outgoing)
                    {
                        outgoing.Clear();
                        writing = false;
                    }
                    return;
                }
            }
        }

        public void Close(string reason)
        {
            lock (gate)
            {
                if (closeReason != null || HasEnded) return;
                closeReason = reason;
                stopping.Cancel();
                channel?.Dispose();
            }
        }
    }
}
