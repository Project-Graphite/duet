using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace Duet
{
    sealed class Announce
    {
        public string Id;
        public string Name;
        public string Model;
        public string Manufacturer;
        public Route Route;
        public bool Resume;
        public readonly DateTime Seen = DateTime.UtcNow;

        public static Announce Read(Dictionary<string, object> message, Route route) =>
            message == null || message.Str("t") != "announce" || message.Str("id") == null ? null : new Announce
            {
                Id = message.Str("id"),
                Name = Clean(message.Str("name")) ?? "Android phone",
                Model = Clean(message.Str("model")) ?? "",
                Manufacturer = Clean(message.Str("manufacturer")) ?? "",
                Route = route,
                Resume = message.Bool("resume")
            };

        public static string Clean(string text)
        {
            var kept = new string((text ?? "").Where(character => !char.IsControl(character)).Take(64).ToArray());
            if (kept.Length > 0 && char.IsHighSurrogate(kept[kept.Length - 1])) kept = kept.Substring(0, kept.Length - 1);
            kept = kept.Trim();
            return kept.Length == 0 ? null : kept;
        }

        public static bool Unreadable(Exception error) => error is ArgumentException || error is FormatException || error is InvalidCastException || error is OverflowException;
    }

    sealed class FoundPhone
    {
        public Announce WiFi;
        public Announce Bluetooth;

        public Announce Preferred => WiFi ?? Bluetooth;
    }

    sealed class Discovery : IDisposable
    {
        public const int Port = 47820;

        readonly UdpClient udp = new UdpClient(new IPEndPoint(IPAddress.Any, 0)) { EnableBroadcast = true };
        readonly Dictionary<string, object> request;
        readonly byte[] probe;
        readonly HashSet<IPAddress> failing = new HashSet<IPAddress>();
        Timer timer;
        TimeSpan interval = TimeSpan.FromSeconds(3);
        volatile IPAddress[] broadcasts;

        public volatile bool Probing = true;
        public event Action<Announce> Announced;

        public TimeSpan Interval
        {
            get { return interval; }
            set
            {
                if (value == interval) return;
                interval = value;
                timer?.Change(value, value);
            }
        }

        public Discovery(string pcId, string pcName)
        {
            udp.Client.KeepFromPrograms();
            request = Json.Message("discover", "v", 1, "pcId", pcId, "pcName", pcName);
            probe = Encoding.UTF8.GetBytes(Json.Write(request));
            NetworkChange.NetworkAddressChanged += ForgetBroadcasts;
        }

        void ForgetBroadcasts(object sender, EventArgs args) => broadcasts = null;

        public Announce Ask(Route route, string pinnedFingerprint)
        {
            if (route.Kind == RouteKind.Away) throw new IOException("Discovery needs a local connection");
            using (var channel = TlsChannel.Open(route, Route.SessionService, pinnedFingerprint, 4000))
            {
                channel.Stream.ReadTimeout = 10000;
                channel.WriteLine(request);
                return Announce.Read(Json.Read(channel.ReadLine() ?? "{}"), route) ?? throw new IOException(route + " did not announce itself");
            }
        }

        public void Start()
        {
            new Thread(ReceiveLoop) { IsBackground = true, Name = "discovery" }.Start();
            timer = new Timer(_ => { if (Probing) ProbeNow(); }, null, TimeSpan.Zero, interval);
        }

        public void ProbeNow()
        {
            IEnumerable<IPAddress> addresses;
            try
            {
                addresses = BroadcastAddresses();
            }
            catch (NetworkInformationException error)
            {
                Log.Write("discovery: the network list is unavailable (" + error.ErrorCode + ")");
                return;
            }
            foreach (var address in addresses)
            {
                try
                {
                    udp.Send(probe, probe.Length, new IPEndPoint(address, LoopbackPort ?? Port));
                    lock (failing) failing.Remove(address);
                }
                catch (SocketException error)
                {
                    bool first;
                    lock (failing) first = failing.Add(address);
                    if (first) Log.Write("discovery send to " + address + ": " + error.SocketErrorCode);
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
            }
        }

        public static int? LoopbackPort { get; set; }

        IPAddress[] BroadcastAddresses()
        {
            if (LoopbackPort != null) return new[] { IPAddress.Loopback };
            return broadcasts ?? (broadcasts = ListBroadcastAddresses());
        }

        static IPAddress[] ListBroadcastAddresses()
        {
            var addresses = new HashSet<IPAddress> { IPAddress.Broadcast };
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up || adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (var unicast in adapter.GetIPProperties().UnicastAddresses.Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork && u.IPv4Mask != null))
                {
                    var ip = unicast.Address.GetAddressBytes();
                    var mask = unicast.IPv4Mask.GetAddressBytes();
                    var broadcast = new byte[4];
                    for (int i = 0; i < 4; i++) broadcast[i] = (byte)(ip[i] | ~mask[i]);
                    addresses.Add(new IPAddress(broadcast));
                }
            }
            return addresses.ToArray();
        }

        void ReceiveLoop()
        {
            while (true)
            {
                var from = new IPEndPoint(IPAddress.Any, 0);
                byte[] data;
                try
                {
                    data = udp.Receive(ref from);
                }
                catch (SocketException error) when (error.SocketErrorCode == SocketError.ConnectionReset)
                {
                    continue;
                }
                catch (SocketException error)
                {
                    Log.Write("discovery receive: " + error.SocketErrorCode);
                    Thread.Sleep(1000);
                    continue;
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
                Announce announce;
                try
                {
                    var message = Json.Read(Encoding.UTF8.GetString(data));
                    announce = Announce.Read(message, Route.WiFi(from.Address, message?.Int("port") ?? 47821));
                }
                catch (Exception error) when (Announce.Unreadable(error))
                {
                    continue;
                }
                if (announce != null) Announced?.Invoke(announce);
            }
        }

        public void Dispose()
        {
            NetworkChange.NetworkAddressChanged -= ForgetBroadcasts;
            timer?.Dispose();
            timer = null;
            udp.Dispose();
        }
    }
}
