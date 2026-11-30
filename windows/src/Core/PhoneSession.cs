using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace Duet
{
    sealed class PhoneSession
    {
        public static readonly TimeSpan PairingSilenceLimit = TimeSpan.FromSeconds(75);

        readonly TlsChannel channel;
        readonly BlockingCollection<byte[]> outbox = new BlockingCollection<byte[]>();
        Timer pinger;
        Timer flushDeadline;
        readonly ManualResetEventSlim closedSignal = new ManualResetEventSlim();
        int closed;
        string finishReason;
        long nextPingTicks;

        public TimeSpan SilenceLimit { get; set; }

        public event Action<Dictionary<string, object>> Received;
        public event Action<string> Closed;

        public PhoneSession(TlsChannel channel)
        {
            this.channel = channel;
            SilenceLimit = NormalSilenceLimit;
        }

        public bool IsClosed => Volatile.Read(ref closed) != 0;
        public Route Route => channel.Route;
        public byte[] Certificate => channel.Certificate;
        public string Fingerprint => channel.Fingerprint;
        TimeSpan PingEvery => TimeSpan.FromSeconds(Route.Kind == RouteKind.Relay ? 45 : 5);
        public TimeSpan NormalSilenceLimit => TimeSpan.FromSeconds(Route.Kind == RouteKind.Relay ? 105 : Route.Kind == RouteKind.Bluetooth ? 30 : 15);

        public void Start()
        {
            var checkEvery = Route.Kind == RouteKind.Relay ? TimeSpan.FromSeconds(1) : PingEvery;
            nextPingTicks = (DateTime.UtcNow + PingEvery).Ticks;
            pinger = new Timer(_ => Ping(), null, checkEvery, checkEvery);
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
            lock (outbox)
            {
                if (outbox.IsAddingCompleted) return false;
                outbox.Add(frame);
            }
            return true;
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
            if (Route.Kind != RouteKind.Relay || (now.Ticks >= due && Interlocked.CompareExchange(ref nextPingTicks, (now + PingEvery).Ticks, due) == due))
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
            try
            {
                string line;
                while ((line = channel.ReadLine()) != null)
                {
                    var message = Json.Read(line);
                    if (message != null) Received?.Invoke(message);
                }
                Close("phone closed the connection");
            }
            catch (Exception error) when (error is IOException || error is ObjectDisposedException || error is InvalidOperationException || error is InvalidDataException || error is ArgumentException)
            {
                Close(error is ArgumentException ? "unreadable line: " + Log.Describe(error) : error.Message);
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
