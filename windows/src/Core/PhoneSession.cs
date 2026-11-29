using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace Duet
{
    sealed class PhoneSession
    {
        static readonly TimeSpan PingEvery = TimeSpan.FromSeconds(5);
        public static readonly TimeSpan PairingSilenceLimit = TimeSpan.FromSeconds(75);

        readonly TlsChannel channel;
        readonly BlockingCollection<byte[]> outbox = new BlockingCollection<byte[]>();
        Timer pinger;
        int closed;
        string finishReason;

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
        public TimeSpan NormalSilenceLimit => TimeSpan.FromSeconds(Route.IsBluetooth ? 30 : 15);

        public void Start()
        {
            new Thread(ReadLoop) { IsBackground = true, Name = "phone session" }.Start();
            new Thread(WriteLoop) { IsBackground = true, Name = "phone session writer" }.Start();
            pinger = new Timer(_ => Ping(), null, PingEvery, PingEvery);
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
                if (!outbox.IsAddingCompleted) outbox.Add(frame);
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
            if (DateTime.UtcNow - new DateTime(Interlocked.Read(ref channel.LastReadTicks)) > SilenceLimit)
            {
                Close("no answer for " + SilenceLimit.TotalSeconds + " s");
                return;
            }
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

        public void Close(string reason)
        {
            if (Interlocked.Exchange(ref closed, 1) == 1) return;
            pinger?.Dispose();
            lock (outbox) outbox.CompleteAdding();
            channel.Dispose();
            Closed?.Invoke(reason);
        }
    }
}
