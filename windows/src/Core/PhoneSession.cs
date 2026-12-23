using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Threading;

namespace Duet
{
    sealed class PhoneSession
    {
        public static readonly TimeSpan PairingSilenceLimit = TimeSpan.FromSeconds(75);
        public const string ClosedByPhone = "phone closed the connection";

        readonly TlsChannel channel;
        readonly BlockingCollection<byte[]> outbox = new BlockingCollection<byte[]>();
        Timer pinger;
        Timer flushDeadline;
        readonly ManualResetEventSlim closedSignal = new ManualResetEventSlim();
        int closed;
        string finishReason;
        long nextPingTicks;
        long acknowledged;
        int relaxed;
        int saving;
        bool pairing;

        public TimeSpan SilenceLimit
        {
            get => pairing ? PairingSilenceLimit : NormalSilenceLimit;
            set => pairing = value == PairingSilenceLimit;
        }

        public event Action<Dictionary<string, object>> Received;
        public event Action<string> Closed;

        public PhoneSession(TlsChannel channel)
        {
            this.channel = channel;
        }

        public Delivery Delivery { get; set; }
        public long Told { get; set; }
        public bool IsClosed => Volatile.Read(ref closed) != 0;
        public Route Route => channel.Route;
        public byte[] Certificate => channel.Certificate;
        public string Fingerprint => channel.Fingerprint;
        bool Relaxed => Volatile.Read(ref relaxed) != 0 && Route.Kind == RouteKind.WiFi;
        public bool Saving
        {
            get => Volatile.Read(ref saving) != 0;
            set => Pace(ref saving, value);
        }
        TimeSpan CheckEvery => TimeSpan.FromSeconds(Route.Kind == RouteKind.Away ? 1 : 5);
        TimeSpan PingEvery => TimeSpan.FromSeconds(Route.Kind == RouteKind.Away ? Saving ? 90 : 45 : Relaxed ? 20 : 5);
        public TimeSpan NormalSilenceLimit => TimeSpan.FromSeconds(Route.Kind == RouteKind.Away ? Saving ? 210 : 105 : Route.Kind == RouteKind.Bluetooth ? 30 : Relaxed ? 60 : 15);

        public void Start()
        {
            nextPingTicks = (DateTime.UtcNow + PingEvery).Ticks;
            pinger = new Timer(_ => Ping(), null, CheckEvery, CheckEvery);
            new Thread(ReadLoop) { IsBackground = true, Name = "phone session" }.Start();
            new Thread(WriteLoop) { IsBackground = true, Name = "phone session writer" }.Start();
        }

        public bool Send(Dictionary<string, object> message)
        {
            byte[] frame;
            try
            {
                frame = TlsChannel.Encode(message);
            }
            catch (InvalidDataException error)
            {
                Log.Write("session: refused to send, " + Log.Describe(error));
                return false;
            }
            return Send(frame);
        }

        public bool Send(byte[] frame)
        {
            lock (outbox)
            {
                if (outbox.IsAddingCompleted) return false;
                outbox.Add(frame);
            }
            return true;
        }

        public void Acknowledge(int atLeast)
        {
            lock (outbox)
            {
                var received = Delivery?.Received ?? 0;
                if (received - acknowledged < atLeast) return;
                acknowledged = received;
                Send(Json.Message("received", "count", received));
            }
        }

        public void Finish(Dictionary<string, object> message, string reason)
        {
            lock (outbox)
            {
                if (outbox.IsAddingCompleted) return;
                finishReason = reason;
                outbox.Add(TlsChannel.Encode(message));
                outbox.CompleteAdding();
            }
        }

        void Ping()
        {
            var now = DateTime.UtcNow;
            var silence = now.Ticks - Interlocked.Read(ref channel.LastReadTicks);
            if (silence > SilenceLimit.Ticks)
            {
                Close("no answer for " + SilenceLimit.TotalSeconds + " s");
                return;
            }
            var due = Interlocked.Read(ref nextPingTicks);
            if (now.Ticks + CheckEvery.Ticks / 2 >= due && Interlocked.CompareExchange(ref nextPingTicks, (now + PingEvery).Ticks, due) == due)
            {
                Send(Json.Message("ping"));
                Acknowledge(1);
            }
        }

        void Pace(ref int slower, bool slow)
        {
            Volatile.Write(ref slower, slow ? 1 : 0);
            Interlocked.Exchange(ref nextPingTicks, (DateTime.UtcNow + PingEvery).Ticks);
            Send(Json.Message("ping"));
        }

        void WriteLoop()
        {
            try
            {
                foreach (var frame in outbox.GetConsumingEnumerable()) channel.WriteFrame(frame);
                Close(finishReason);
            }
            catch (Exception error) when (error is IOException || error is ObjectDisposedException || error is InvalidOperationException)
            {
                Close("send failed: " + error.Message);
            }
        }

        void ReadLoop()
        {
            var goodbye = ClosedByPhone;
            try
            {
                string line;
                while ((line = channel.ReadLine()) != null)
                {
                    var message = Json.Read(line);
                    if (message == null) continue;
                    if (message.Str("t") == "pace") Pace(ref relaxed, message.TryGetValue("relaxed", out var sent) && true.Equals(sent));
                    if (message.Str("t") == "moving") goodbye = "the phone is moving to another network";
                    Received?.Invoke(message);
                }
                Close(goodbye);
            }
            catch (Exception error) when (error is IOException || error is ObjectDisposedException || error is InvalidOperationException || error is InvalidDataException || error is ArgumentException)
            {
                Close((error.InnerException as SocketException)?.SocketErrorCode == SocketError.ConnectionReset ? goodbye : error is ArgumentException ? "unreadable line: " + Log.Describe(error) : error.Message);
            }
        }

        public void CloseAfterFlush(string reason, int timeoutMs)
        {
            lock (outbox)
            {
                if (outbox.IsAddingCompleted) return;
                finishReason = reason;
                outbox.CompleteAdding();
            }
            flushDeadline = new Timer(_ => Close(reason), null, timeoutMs, Timeout.Infinite);
        }

        public bool WaitClosed(int timeoutMs) => closedSignal.Wait(timeoutMs);

        public void Close(string reason)
        {
            if (Interlocked.Exchange(ref closed, 1) == 1) return;
            pinger?.Dispose();
            flushDeadline?.Dispose();
            lock (outbox) outbox.CompleteAdding();
            channel.Dispose();
            closedSignal.Set();
            Closed?.Invoke(reason);
        }
    }
}
