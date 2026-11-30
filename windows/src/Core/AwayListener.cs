using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace Duet
{
    sealed class AwayListener : IDisposable
    {
        public const int Port = 47824;
        readonly TcpListener listener;
        readonly HashSet<TcpClient> checking = new HashSet<TcpClient>();
        readonly Dictionary<IPAddress, Queue<long>> attempts = new Dictionary<IPAddress, Queue<long>>();
        readonly Func<AwayListener, AwayPreface, Action<NetworkStream>> admit;
        long purgeAfter;
        bool stopped;

        public AwayListener(IPEndPoint endpoint, Func<AwayListener, AwayPreface, Action<NetworkStream>> admit)
        {
            this.admit = admit;
            listener = new TcpListener(endpoint);
            listener.Server.ExclusiveAddressUse = true;
            if (endpoint.Address.Equals(IPAddress.IPv6Any)) listener.Server.DualMode = true;
            listener.Start(8);
            Endpoint = (IPEndPoint)listener.LocalEndpoint;
            _ = Accept();
        }

        public IPEndPoint Endpoint { get; }

        async Task Accept()
        {
            try
            {
                while (true)
                {
                    var client = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
                    var source = ((IPEndPoint)client.Client.RemoteEndPoint).Address;
                    if (source.IsIPv4MappedToIPv6) source = source.MapToIPv4();
                    var accepted = Stopwatch.GetTimestamp();
                    lock (checking)
                    {
                        if (stopped || !Allow(source, accepted) || checking.Count >= 8)
                        {
                            client.Dispose();
                            continue;
                        }
                        checking.Add(client);
                        _ = Task.Run(() => Check(client, accepted));
                    }
                }
            }
            catch (Exception error) when (error is ObjectDisposedException || error is SocketException)
            {
                lock (checking) if (!stopped) Log.Write("Away listener: " + Log.Describe(error));
            }
        }

        bool Allow(IPAddress source, long now)
        {
            var cutoff = now - 60 * Stopwatch.Frequency;
            if (now >= purgeAfter)
            {
                foreach (var address in attempts.Where(entry => entry.Value.Last() <= cutoff).Select(entry => entry.Key).ToArray())
                    attempts.Remove(address);
                purgeAfter = now + 60 * Stopwatch.Frequency;
            }
            if (!attempts.TryGetValue(source, out var recent)) attempts[source] = recent = new Queue<long>();
            while (recent.Count > 0 && recent.Peek() <= cutoff) recent.Dequeue();
            if (recent.Count >= 20) return false;
            recent.Enqueue(now);
            return true;
        }

        void Check(TcpClient client, long accepted)
        {
            NetworkStream transport = null;
            Action<NetworkStream> handoff = null;
            var handedOff = false;
            try
            {
                client.NoDelay = true;
                transport = new NetworkStream(client.Client, true);
                var bytes = new byte[AwayPreface.Size];
                for (var offset = 0; offset < bytes.Length;)
                {
                    var left = 5000 - (Stopwatch.GetTimestamp() - accepted) * 1000 / Stopwatch.Frequency;
                    if (left <= 0) return;
                    transport.ReadTimeout = (int)left;
                    var count = transport.Read(bytes, offset, bytes.Length - offset);
                    if (count == 0) return;
                    offset += count;
                }
                if (Stopwatch.GetTimestamp() - accepted > 5 * Stopwatch.Frequency) return;
                var preface = AwayPreface.Read(bytes, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                if (preface == null) return;
                handoff = admit(this, preface);
                if (handoff == null) return;
                lock (checking)
                {
                    if (stopped) return;
                    checking.Remove(client);
                }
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
                lock (checking) checking.Remove(client);
                if (!handedOff)
                {
                    client.Dispose();
                    handoff?.Invoke(null);
                }
            }
        }

        public void Dispose()
        {
            lock (checking)
            {
                stopped = true;
                listener.Stop();
                foreach (var client in checking) client.Dispose();
                checking.Clear();
            }
        }
    }
}
