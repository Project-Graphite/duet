using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace Duet
{
    sealed class AwayListener : IDisposable
    {
        public const int Port = 47824;
        const int MaxChecking = 64;
        const int MaxCheckingPerSource = 2;
        const int MaxFailuresPerMinute = 20;
        const int MaxTracked = 4096;
        const int PrefaceMilliseconds = 2000;
        const int TrustedSeconds = 600;
        readonly TcpListener listener;
        readonly object gate = new object();
        readonly HashSet<TcpClient> checking = new HashSet<TcpClient>();
        readonly Dictionary<string, int> checkingBySource = new Dictionary<string, int>();
        readonly Dictionary<string, Queue<long>> failures = new Dictionary<string, Queue<long>>();
        readonly Dictionary<string, long> trusted = new Dictionary<string, long>();
        readonly Func<AwayPreface, bool> authentic;
        readonly Func<AwayListener, AwayPreface, Action<NetworkStream>> admit;
        readonly Action<AwayListener> failed;
        long clockLoggedAt;
        volatile bool stopped;

        public AwayListener(IPEndPoint endpoint, Func<AwayPreface, bool> authentic, Func<AwayListener, AwayPreface, Action<NetworkStream>> admit, Action<AwayListener> failed = null)
        {
            this.authentic = authentic;
            this.admit = admit;
            this.failed = failed;
            listener = new TcpListener(endpoint);
            listener.Server.ExclusiveAddressUse = true;
            if (endpoint.Address.Equals(IPAddress.IPv6Any)) listener.Server.DualMode = true;
            listener.Start(64);
            Endpoint = (IPEndPoint)listener.LocalEndpoint;
            _ = Accept();
        }

        public IPEndPoint Endpoint { get; }

        static long Seconds(long seconds) => seconds * Stopwatch.Frequency;

        static string SourceKey(IPAddress address)
        {
            if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
            return address.AddressFamily == AddressFamily.InterNetworkV6 ? BitConverter.ToString(address.GetAddressBytes(), 0, 8) : address.ToString();
        }

        async Task Accept()
        {
            while (!stopped)
            {
                TcpClient client;
                try
                {
                    client = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
                }
                catch (SocketException error) when (!stopped && (error.SocketErrorCode == SocketError.ConnectionReset || error.SocketErrorCode == SocketError.ConnectionAborted))
                {
                    continue;
                }
                catch (Exception error) when (error is ObjectDisposedException || error is SocketException || error is InvalidOperationException)
                {
                    if (stopped) return;
                    Log.Write("Away listener: " + Log.Describe(error));
                    failed?.Invoke(this);
                    return;
                }
                Begin(client);
            }
        }

        void Begin(TcpClient client)
        {
            string source;
            try
            {
                source = SourceKey(((IPEndPoint)client.Client.RemoteEndPoint).Address);
            }
            catch (Exception error) when (error is SocketException || error is ObjectDisposedException)
            {
                client.Dispose();
                return;
            }
            var now = Stopwatch.GetTimestamp();
            lock (gate)
            {
                checkingBySource.TryGetValue(source, out var open);
                if (stopped || checking.Count >= MaxChecking || open >= MaxCheckingPerSource || OverBudget(source, now))
                {
                    client.Dispose();
                    return;
                }
                checking.Add(client);
                checkingBySource[source] = open + 1;
            }
            _ = Check(client, source);
        }

        bool Trusted(string source, long now) => trusted.TryGetValue(source, out var at) && now - at < Seconds(TrustedSeconds);

        bool OverBudget(string source, long now)
        {
            if (Trusted(source, now) || !failures.TryGetValue(source, out var recent)) return false;
            while (recent.Count > 0 && recent.Peek() <= now - Seconds(60)) recent.Dequeue();
            if (recent.Count == 0) failures.Remove(source);
            return recent.Count >= MaxFailuresPerMinute;
        }

        void Fail(string source)
        {
            var now = Stopwatch.GetTimestamp();
            lock (gate)
            {
                if (stopped || Trusted(source, now)) return;
                if (!failures.TryGetValue(source, out var recent))
                {
                    if (failures.Count >= MaxTracked) Evict(failures, queue => queue.Last(), now - Seconds(60));
                    failures[source] = recent = new Queue<long>();
                }
                if (recent.Count >= MaxFailuresPerMinute) recent.Dequeue();
                recent.Enqueue(now);
            }
        }

        void Trust(string source)
        {
            var now = Stopwatch.GetTimestamp();
            lock (gate)
            {
                if (stopped) return;
                if (!trusted.ContainsKey(source) && trusted.Count >= MaxTracked) Evict(trusted, at => at, now - Seconds(TrustedSeconds));
                trusted[source] = now;
                failures.Remove(source);
            }
        }

        static void Evict<T>(Dictionary<string, T> table, Func<T, long> lastSeen, long staleBefore)
        {
            foreach (var stale in table.Where(entry => lastSeen(entry.Value) <= staleBefore).Select(entry => entry.Key).ToArray()) table.Remove(stale);
            if (table.Count >= MaxTracked) table.Remove(table.OrderBy(entry => lastSeen(entry.Value)).First().Key);
        }

        void Release(TcpClient client, string source)
        {
            lock (gate)
            {
                if (!checking.Remove(client)) return;
                if (--checkingBySource[source] == 0) checkingBySource.Remove(source);
            }
        }

        void LogClock()
        {
            var now = Stopwatch.GetTimestamp();
            if (clockLoggedAt != 0 && now - clockLoggedAt < Seconds(60)) return;
            clockLoggedAt = now;
            Log.Write("Away preface rejected: clock");
        }

        async Task Check(TcpClient client, string source)
        {
            Action<NetworkStream> handoff = null;
            var handedOff = false;
            try
            {
                client.NoDelay = true;
                var transport = new NetworkStream(client.Client, true);
                var bytes = new byte[AwayPreface.Size];
                using (var deadline = new CancellationTokenSource(PrefaceMilliseconds))
                using (deadline.Token.Register(client.Dispose))
                {
                    for (var offset = 0; offset < bytes.Length;)
                    {
                        var count = await transport.ReadAsync(bytes, offset, bytes.Length - offset).ConfigureAwait(false);
                        if (count == 0) return;
                        offset += count;
                    }
                }
                var preface = AwayPreface.Parse(bytes);
                if (preface == null || !authentic(preface)) return;
                Release(client, source);
                if (!preface.WithinClock(DateTimeOffset.UtcNow.ToUnixTimeSeconds()))
                {
                    LogClock();
                    return;
                }
                handoff = admit(this, preface);
                if (handoff == null) return;
                Trust(source);
                transport.WriteTimeout = 4000;
                transport.WriteByte(1);
                handedOff = true;
                handoff(transport);
            }
            catch (Exception error) when (error is IOException || error is SocketException || error is ObjectDisposedException || error is OperationCanceledException)
            {
                if (handedOff) Log.Write("Away connection: " + Log.Describe(error));
            }
            finally
            {
                Release(client, source);
                if (!handedOff)
                {
                    Fail(source);
                    client.Dispose();
                    handoff?.Invoke(null);
                }
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                stopped = true;
                listener.Stop();
                foreach (var client in checking) client.Dispose();
                checking.Clear();
                checkingBySource.Clear();
            }
        }
    }
}
