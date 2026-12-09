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

        readonly string kind;
        readonly IStreamReceiver receiver;
        readonly object gate = new object();
        CancellationTokenSource opening;
        readonly LinkedList<Dictionary<string, object>> outgoing = new LinkedList<Dictionary<string, object>>();
        TlsChannel channel;
        volatile TlsChannel writable;
        bool writing;
        string closeReason;
        int ended;

        public StreamChannel(string kind, Dictionary<string, object> firstLine, Route route, Func<CancellationToken, TlsChannel> open, IStreamReceiver receiver)
        {
            this.kind = kind;
            this.receiver = receiver;
            if (route?.Kind == RouteKind.Away) opening = new CancellationTokenSource();
            new Thread(() => Run(firstLine, route, open)) { IsBackground = true, Name = "stream " + kind }.Start();
        }

        public bool HasEnded => ended == 1;

        void Run(Dictionary<string, object> firstLine, Route route, Func<CancellationToken, TlsChannel> open)
        {
            if (route == null || route.Kind == RouteKind.Bluetooth)
            {
                End(route == null ? "not-connected" : "needs-wifi", null);
                return;
            }
            TlsChannel opened;
            try
            {
                opened = open(opening?.Token ?? CancellationToken.None);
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
            finally
            {
                lock (gate)
                {
                    opening?.Dispose();
                    opening = null;
                }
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
                End(Receive(firstLine), null);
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

        string Receive(Dictionary<string, object> firstLine)
        {
            channel.Stream.ReadTimeout = HandshakeTimeoutMs;
            channel.WriteLine(firstLine);
            writable = channel;
            while (true)
            {
                var line = channel.ReadLine() ?? throw new IOException("the phone closed the stream before it was ready");
                var message = Json.Read(line);
                var type = message?.Str("t");
                if (type == "streamPending") receiver.Pending(StreamErrors.PendingReason(message.Str("reason")));
                else if (type == "rejected") return Reason(message.Str("reason"), StreamErrors.Rejection);
                else if (type == "streamReady")
                {
                    receiver.Ready(message);
                    break;
                }
            }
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
                lock (outgoing)
                {
                    if (outgoing.Count == 0 || HasEnded)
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
                    writable.WriteLine(next);
                }
                catch (Exception error) when (error is IOException || error is ObjectDisposedException)
                {
                    writable.Dispose();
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
                if (channel == null && opening != null) opening.Cancel();
                channel?.Dispose();
            }
        }
    }
}
