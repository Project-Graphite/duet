using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace Duet
{
    sealed class PhoneSession : IDisposable
    {
        static readonly TimeSpan PingEvery = TimeSpan.FromSeconds(5);
        public static readonly TimeSpan NormalSilenceLimit = TimeSpan.FromSeconds(15);
        public static readonly TimeSpan PairingSilenceLimit = TimeSpan.FromSeconds(75);

        readonly TlsChannel channel;
        readonly object sendGate = new object();
        Timer pinger;
        long lastHeardTicks = DateTime.UtcNow.Ticks;
        int closed;

        public TimeSpan SilenceLimit { get; set; } = NormalSilenceLimit;

        public event Action<Dictionary<string, object>> Received;
        public event Action<string> Closed;

        public PhoneSession(TlsChannel channel)
        {
            this.channel = channel;
        }

        public System.Net.IPAddress Host => channel.Host;
        public int Port => channel.Port;
        public byte[] Certificate => channel.Certificate;
        public string Fingerprint => channel.Fingerprint;

        public void Start()
        {
            new Thread(ReadLoop) { IsBackground = true, Name = "phone session" }.Start();
            pinger = new Timer(_ => Ping(), null, PingEvery, PingEvery);
        }

        public void Send(Dictionary<string, object> message)
        {
            try
            {
                lock (sendGate) channel.WriteLine(message);
            }
            catch (Exception error) when (error is IOException || error is ObjectDisposedException || error is InvalidOperationException)
            {
                Close("send failed: " + error.Message);
            }
        }

        void Ping()
        {
            if (DateTime.UtcNow - new DateTime(Interlocked.Read(ref lastHeardTicks)) > SilenceLimit)
            {
                Close("no answer for " + SilenceLimit.TotalSeconds + " s");
                return;
            }
            Send(Json.Message("ping"));
        }

        void ReadLoop()
        {
            try
            {
                string line;
                while ((line = channel.ReadLine()) != null)
                {
                    Interlocked.Exchange(ref lastHeardTicks, DateTime.UtcNow.Ticks);
                    var message = Json.Read(line);
                    if (message != null) Received?.Invoke(message);
                }
                Close("phone closed the connection");
            }
            catch (Exception error) when (error is IOException || error is ObjectDisposedException || error is InvalidOperationException || error is InvalidDataException || error is ArgumentException)
            {
                Close(error.Message);
            }
        }

        public void Close(string reason)
        {
            if (Interlocked.Exchange(ref closed, 1) == 1) return;
            pinger?.Dispose();
            channel.Dispose();
            Closed?.Invoke(reason);
        }

        public void Dispose() => Close("closed by Duet");
    }
}
