using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Threading;

namespace Duet
{
    [Flags]
    enum PacketFlags : byte { None = 0, Config = 1, KeyFrame = 2, End = 4 }

    interface IStreamReceiver
    {
        void Pending(string reason);
        void Ready(Dictionary<string, object> parameters);
        void Packet(PacketFlags flags, long pts, byte[] payload);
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
        TlsChannel channel;
        string closeReason;
        int ended;

        public StreamChannel(string kind, Dictionary<string, object> firstLine, Route route, string fingerprint, IStreamReceiver receiver)
        {
            this.kind = kind;
            this.receiver = receiver;
            new Thread(() => Run(firstLine, route, fingerprint)) { IsBackground = true, Name = "stream " + kind }.Start();
        }

        public bool HasEnded => ended == 1;

        void Run(Dictionary<string, object> firstLine, Route route, string fingerprint)
        {
            if (route == null || route.IsBluetooth)
            {
                End(route == null ? "not-connected" : "needs-wifi", null);
                return;
            }
            TlsChannel opened;
            try
            {
                opened = TlsChannel.Open(route, Route.SessionService, fingerprint, 4000);
            }
            catch (Exception error) when (error is IOException || error is SocketException || error is AuthenticationException)
            {
                End("connect-failed", error.Message);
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
            lock (gate) channel.WriteLine(firstLine);
            while (true)
            {
                var line = channel.ReadLine() ?? throw new IOException("the phone closed the stream before it was ready");
                var message = Json.Read(line);
                var type = message?.Str("t");
                if (type == "streamPending") receiver.Pending(message.Str("reason"));
                else if (type == "rejected") return message.Str("reason") ?? "rejected";
                else if (type == "streamReady")
                {
                    receiver.Ready(message);
                    break;
                }
            }
            channel.Stream.ReadTimeout = PacketTimeoutMs;
            var header = new byte[13];
            while (true)
            {
                var got = ReadFully(header);
                if (got == 0) throw new IOException("the phone closed the stream without an end packet");
                if (got < header.Length) throw new IOException("the phone closed the stream in the middle of a packet");
                var flags = (PacketFlags)header[0];
                var pts = ((long)ReadUInt32(header, 1) << 32) | ReadUInt32(header, 5);
                var length = ReadUInt32(header, 9);
                if (length > MaxPacket) throw new InvalidDataException("packet of " + length + " bytes is larger than 4 MiB");
                var payload = new byte[length];
                if (ReadFully(payload) < length) throw new IOException("the phone closed the stream in the middle of a packet");
                if (flags.HasFlag(PacketFlags.End)) return Encoding.UTF8.GetString(payload);
                receiver.Packet(flags, pts, payload);
            }
        }

        int ReadFully(byte[] buffer)
        {
            var read = 0;
            while (read < buffer.Length)
            {
                var got = channel.Stream.Read(buffer, read, buffer.Length - read);
                if (got <= 0) break;
                read += got;
            }
            return read;
        }

        static uint ReadUInt32(byte[] bytes, int offset) => ((uint)bytes[offset] << 24) | ((uint)bytes[offset + 1] << 16) | ((uint)bytes[offset + 2] << 8) | bytes[offset + 3];

        void End(string reason, string detail)
        {
            if (Interlocked.Exchange(ref ended, 1) == 1) return;
            Log.Write("stream " + kind + " ended: " + reason + (detail == null ? "" : " (" + detail + ")"));
            receiver.Ended(reason);
        }

        public void Send(Dictionary<string, object> message)
        {
            lock (gate)
            {
                if (channel == null || HasEnded) return;
                try
                {
                    channel.WriteLine(message);
                }
                catch (Exception error) when (error is IOException || error is ObjectDisposedException)
                {
                    channel.Dispose();
                }
            }
        }

        public void Close(string reason)
        {
            lock (gate)
            {
                if (closeReason == null) closeReason = reason;
                channel?.Dispose();
            }
        }
    }
}
