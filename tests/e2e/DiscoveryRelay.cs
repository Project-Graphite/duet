using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace Duet.E2E
{
    sealed class DiscoveryRelay : IDisposable
    {
        const int EmulatorDiscoveryPort = 47822;

        readonly string pcId;
        readonly bool forward;
        readonly UdpClient host = new UdpClient();
        readonly UdpClient emulator = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        volatile IPEndPoint pc;

        public DiscoveryRelay(string pcId, bool forward)
        {
            this.pcId = pcId;
            this.forward = forward;
            host.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, !forward);
            host.Client.Bind(new IPEndPoint(IPAddress.Any, Discovery.Port));
            new Thread(FromPc) { IsBackground = true, Name = "relay from PC" }.Start();
            if (forward) new Thread(FromEmulator) { IsBackground = true, Name = "relay from emulator" }.Start();
        }

        public DateTime LastHeard { get; private set; } = DateTime.MinValue;

        void FromPc()
        {
            while (Receive(host, out var data, out var from))
            {
                Dictionary<string, object> message;
                try
                {
                    message = Json.Read(Encoding.UTF8.GetString(data));
                }
                catch (ArgumentException)
                {
                    continue;
                }
                if (message?.Str("t") != "discover" || message.Str("pcId") != pcId) continue;
                LastHeard = DateTime.UtcNow;
                pc = from;
                if (forward) emulator.Send(data, data.Length, new IPEndPoint(IPAddress.Loopback, EmulatorDiscoveryPort));
            }
        }

        void FromEmulator()
        {
            while (Receive(emulator, out var data, out _))
            {
                var target = pc;
                if (target != null) emulator.Send(data, data.Length, new IPEndPoint(IPAddress.Loopback, target.Port));
            }
        }

        static bool Receive(UdpClient socket, out byte[] data, out IPEndPoint from)
        {
            from = new IPEndPoint(IPAddress.Any, 0);
            while (true)
            {
                try
                {
                    data = socket.Receive(ref from);
                    return true;
                }
                catch (SocketException error) when (error.SocketErrorCode == SocketError.ConnectionReset)
                {
                    continue;
                }
                catch (SocketException error) when (error.SocketErrorCode == SocketError.Interrupted)
                {
                    data = null;
                    return false;
                }
                catch (ObjectDisposedException)
                {
                    data = null;
                    return false;
                }
            }
        }

        public void Announce(Dictionary<string, object> message)
        {
            var target = pc;
            if (target == null) return;
            var data = Encoding.UTF8.GetBytes(Json.Write(message));
            emulator.Send(data, data.Length, new IPEndPoint(IPAddress.Loopback, target.Port));
        }

        public void Dispose()
        {
            host.Dispose();
            emulator.Dispose();
        }
    }
}
