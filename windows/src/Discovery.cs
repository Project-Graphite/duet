using System;
using System.Collections.Generic;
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
        public IPAddress Address;
        public int Port;
        public bool Disconnected;
        public bool Resume;
    }

    sealed class Discovery : IDisposable
    {
        public const int Port = 47820;

        readonly UdpClient udp = new UdpClient(new IPEndPoint(IPAddress.Any, 0)) { EnableBroadcast = true };
        readonly byte[] probe;
        Timer timer;

        public volatile bool Probing = true;
        public event Action<Announce> Announced;

        public Discovery(string pcId, string pcName)
        {
            probe = Encoding.UTF8.GetBytes(Json.Write(Json.Message("discover", "v", 1, "pcId", pcId, "pcName", pcName)));
        }

        public void Start()
        {
            new Thread(ReceiveLoop) { IsBackground = true, Name = "discovery" }.Start();
            timer = new Timer(_ => { if (Probing) ProbeNow(); }, null, TimeSpan.Zero, TimeSpan.FromSeconds(3));
        }

        public void ProbeNow()
        {
            foreach (var address in BroadcastAddresses())
            {
                try
                {
                    udp.Send(probe, probe.Length, new IPEndPoint(address, Port));
                }
                catch (SocketException error)
                {
                    Log.Write("discovery send to " + address + ": " + error.SocketErrorCode);
                }
            }
        }

        static IEnumerable<IPAddress> BroadcastAddresses()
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
            return addresses;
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
                catch (ObjectDisposedException)
                {
                    return;
                }
                Dictionary<string, object> message;
                try
                {
                    message = Json.Read(Encoding.UTF8.GetString(data));
                }
                catch (ArgumentException)
                {
                    continue;
                }
                if (message == null || message.Str("t") != "announce" || message.Str("id") == null) continue;
                Announced?.Invoke(new Announce
                {
                    Id = message.Str("id"),
                    Name = message.Str("name") ?? "Android phone",
                    Model = message.Str("model") ?? "",
                    Manufacturer = message.Str("manufacturer") ?? "",
                    Address = from.Address,
                    Port = message.Int("port") ?? 47821,
                    Disconnected = message.Bool("disconnected"),
                    Resume = message.Bool("resume")
                });
            }
        }

        public void Dispose()
        {
            timer?.Dispose();
            udp.Dispose();
        }
    }
}
