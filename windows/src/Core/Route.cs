using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;

namespace Duet
{
    enum RouteKind { WiFi, Bluetooth, Away }

    sealed class Route
    {
        public static readonly Guid SessionService = new Guid("6104c8e9-42e7-47b0-a275-6fc77d30f7b7");
        public static readonly Guid TransferService = new Guid("e9d451b0-46f1-4b20-a9a5-316f9f554f27");

        public readonly IPAddress Host;
        public readonly int Port;
        public readonly ulong BluetoothAddress;
        public readonly RouteKind Kind;
        public readonly string Relay;

        Route(RouteKind kind, IPAddress host, int port, ulong bluetoothAddress, string relay = null)
        {
            Kind = kind;
            Host = host;
            Port = port;
            BluetoothAddress = bluetoothAddress;
            Relay = relay;
        }

        public static Route WiFi(IPAddress host, int port) => new Route(RouteKind.WiFi, host, port, 0);

        public static Route Bluetooth(ulong address) => new Route(RouteKind.Bluetooth, null, 0, address);

        public static readonly Route Away = new Route(RouteKind.Away, null, 0, 0);

        public static Route Relayed(string host) => new Route(RouteKind.Away, null, 0, 0, host);

        public EndPoint EndPoint(Guid bluetoothService) => Kind == RouteKind.Bluetooth ? new BluetoothEndPoint(BluetoothAddress, bluetoothService) : (EndPoint)new IPEndPoint(Host, Port);

        public override bool Equals(object other) => other is Route route && Kind == route.Kind && Equals(Host, route.Host)
            && Port == route.Port && BluetoothAddress == route.BluetoothAddress && Relay == route.Relay;

        public override int GetHashCode() => ToString().GetHashCode();

        public override string ToString() => Kind == RouteKind.Away ? Relay == null ? "Away" : "Away through a relay" : Kind == RouteKind.Bluetooth
            ? "Bluetooth " + string.Join(":", Enumerable.Range(0, 6).Select(i => ((BluetoothAddress >> (8 * (5 - i))) & 0xFF).ToString("X2")))
            : "Wi-Fi " + Host + ":" + Port;
    }

    sealed class BluetoothEndPoint : EndPoint
    {
        public const AddressFamily Bluetooth = (AddressFamily)32;
        public const ProtocolType Rfcomm = (ProtocolType)3;

        readonly ulong address;
        readonly Guid service;

        public BluetoothEndPoint(ulong address, Guid service)
        {
            this.address = address;
            this.service = service;
        }

        public override AddressFamily AddressFamily => Bluetooth;

        public override SocketAddress Serialize()
        {
            var socketAddress = new SocketAddress(Bluetooth, 30);
            Write(socketAddress, 2, BitConverter.GetBytes(address));
            Write(socketAddress, 10, service.ToByteArray());
            return socketAddress;
        }

        public override EndPoint Create(SocketAddress socketAddress)
        {
            var bytes = Enumerable.Range(0, socketAddress.Size).Select(i => socketAddress[i]).ToArray();
            return new BluetoothEndPoint(BitConverter.ToUInt64(bytes, 2), new Guid(bytes.Skip(10).Take(16).ToArray()));
        }

        static void Write(SocketAddress target, int offset, byte[] bytes)
        {
            for (var i = 0; i < bytes.Length; i++) target[offset + i] = bytes[i];
        }
    }
}
