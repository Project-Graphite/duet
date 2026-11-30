using System;
using System.IO;
using System.Linq;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Duet
{
    sealed class TlsChannel : IDisposable
    {
        const SslProtocols Tls12And13 = SslProtocols.Tls12 | (SslProtocols)12288;
        const int BluetoothHandshakeTimeoutMs = 20000;
        public const int MaxLineBytes = 1024 * 1024;

        public readonly SslStream Stream;
        public readonly Route Route;
        public long LastReadTicks = DateTime.UtcNow.Ticks;
        public byte[] Certificate { get; private set; }
        public string Fingerprint => Certificate == null ? null : Hex(SHA256Hash(Certificate));

        TlsChannel(Stream transport, Route route, string pinnedFingerprint)
        {
            Route = route;
            Stream = new SslStream(transport, false, (sender, certificate, chain, errors) =>
            {
                if (certificate == null) return false;
                Certificate = certificate.GetRawCertData();
                return pinnedFingerprint == null || string.Equals(Fingerprint, pinnedFingerprint, StringComparison.OrdinalIgnoreCase);
            });
        }

        public static TlsChannel Open(Route route, Guid bluetoothService, string pinnedFingerprint, int timeoutMs,
            CancellationToken stop = default(CancellationToken), int readyTimeoutMs = 610000)
        {
            if (route.Kind == RouteKind.Relay)
            {
                if (pinnedFingerprint == null) throw new IOException("Pairing and discovery need a local connection");
                var transport = WebSocketStream.Open(route.RelayUrl, route.Room, "pc", timeoutMs, readyTimeoutMs, stop);
                using (stop.Register(transport.Dispose)) return Authenticate(transport, route, pinnedFingerprint, timeoutMs);
            }
            var bluetooth = route.Kind == RouteKind.Bluetooth;
            var socket = bluetooth
                ? new Socket(BluetoothEndPoint.Bluetooth, SocketType.Stream, BluetoothEndPoint.Rfcomm)
                : new Socket(route.Host.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                using (stop.Register(socket.Dispose))
                {
                    if (stop.IsCancellationRequested) throw new IOException("Connection cancelled");
                    if (!Task.Factory.FromAsync(socket.BeginConnect, socket.EndConnect, route.EndPoint(bluetoothService), null).Wait(bluetooth ? 8000 : timeoutMs)) throw new IOException("Timed out connecting to " + route);
                    return Authenticate(new NetworkStream(socket, true), route, pinnedFingerprint, bluetooth ? BluetoothHandshakeTimeoutMs : timeoutMs);
                }
            }
            catch (AggregateException error)
            {
                socket.Dispose();
                throw new IOException("Could not connect to " + route + ": " + error.InnerException.Message, error.InnerException);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }

        static TlsChannel Authenticate(Stream transport, Route route, string pinnedFingerprint, int timeoutMs)
        {
            var channel = new TlsChannel(transport, route, pinnedFingerprint);
            try
            {
                transport.ReadTimeout = timeoutMs;
                transport.WriteTimeout = timeoutMs;
                channel.Stream.AuthenticateAsClient("duet", null, Tls12And13, false);
                transport.ReadTimeout = Timeout.Infinite;
                return channel;
            }
            catch
            {
                channel.Dispose();
                throw;
            }
        }

        public static TlsChannel OpenTransfer(PairedPhone phone, Route route, CancellationToken stop = default(CancellationToken))
        {
            if (route.Kind == RouteKind.Relay) throw new TransferRefused("needs-local");
            var channel = Open(route, Route.TransferService, phone.Fingerprint, 10000, stop);
            channel.Stream.ReadTimeout = 30000;
            channel.Stream.WriteTimeout = 30000;
            return channel;
        }

        public static byte[] Encode(object message)
        {
            var bytes = Encoding.UTF8.GetBytes(Json.Write(message) + "\n");
            if (bytes.Length > MaxLineBytes) throw new InvalidDataException("Line longer than 1 MiB");
            return bytes;
        }

        public void WriteLine(object message) => WriteFrame(Encode(message));

        public void WriteFrame(byte[] bytes)
        {
            Stream.Write(bytes, 0, bytes.Length);
            Stream.Flush();
        }

        public string ReadLine(int maximumBytes = MaxLineBytes)
        {
            var buffer = new MemoryStream();
            while (true)
            {
                var next = Stream.ReadByte();
                Interlocked.Exchange(ref LastReadTicks, DateTime.UtcNow.Ticks);
                if (next < 0) return buffer.Length == 0 ? null : Encoding.UTF8.GetString(buffer.ToArray());
                if (next == '\n') return Encoding.UTF8.GetString(buffer.ToArray());
                if (buffer.Length >= maximumBytes) throw new InvalidDataException("Line exceeded " + maximumBytes + " bytes");
                buffer.WriteByte((byte)next);
            }
        }

        public void Dispose() => Stream.Dispose();

        public static byte[] SHA256Hash(byte[] data)
        {
            using (var sha = SHA256.Create()) return sha.ComputeHash(data);
        }

        public static string Hex(byte[] data) => BitConverter.ToString(data).Replace("-", "").ToLowerInvariant();

        public static string PairingCode(byte[] certificate, byte[] pcNonce, byte[] phoneNonce)
        {
            var hash = SHA256Hash(certificate.Concat(pcNonce).Concat(phoneNonce).ToArray());
            var value = ((uint)hash[0] << 24) | ((uint)hash[1] << 16) | ((uint)hash[2] << 8) | hash[3];
            return (value % 1000000).ToString("D6");
        }
    }
}
