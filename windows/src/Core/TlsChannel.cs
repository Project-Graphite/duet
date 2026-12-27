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
            CancellationToken stop = default(CancellationToken))
        {
            var bluetooth = route.Kind == RouteKind.Bluetooth;
            var socket = bluetooth
                ? new Socket(BluetoothEndPoint.Bluetooth, SocketType.Stream, BluetoothEndPoint.Rfcomm)
                : new Socket(route.Host.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                socket.KeepFromPrograms();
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

        public static TlsChannel Authenticate(Stream transport, Route route, string pinnedFingerprint, int timeoutMs)
        {
            var channel = new TlsChannel(transport, route, pinnedFingerprint);
            try
            {
                if (route.Kind == RouteKind.Away && string.IsNullOrEmpty(pinnedFingerprint)) throw new IOException("Away needs a pinned phone");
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

        readonly byte[] inbox = new byte[16384];
        int inboxStart;
        int inboxEnd;

        public int Read(byte[] buffer, int offset, int count)
        {
            if (inboxStart == inboxEnd) return Stream.Read(buffer, offset, count);
            var taken = Math.Min(count, inboxEnd - inboxStart);
            Buffer.BlockCopy(inbox, inboxStart, buffer, offset, taken);
            inboxStart += taken;
            return taken;
        }

        public void WriteFrame(byte[] header, byte[] payload)
        {
            Stream.Write(header, 0, header.Length);
            Stream.Write(payload, 0, payload.Length);
            Stream.Flush();
        }

        public string ReadLine(int maximumBytes = MaxLineBytes)
        {
            var line = new MemoryStream();
            while (true)
            {
                if (inboxStart == inboxEnd)
                {
                    inboxStart = 0;
                    inboxEnd = Stream.Read(inbox, 0, inbox.Length);
                    Interlocked.Exchange(ref LastReadTicks, DateTime.UtcNow.Ticks);
                    if (inboxEnd == 0) return line.Length == 0 ? null : Encoding.UTF8.GetString(line.GetBuffer(), 0, (int)line.Length);
                }
                var newline = Array.IndexOf(inbox, (byte)'\n', inboxStart, inboxEnd - inboxStart);
                var taken = (newline < 0 ? inboxEnd : newline) - inboxStart;
                if (line.Length + taken > maximumBytes) throw new InvalidDataException("Line exceeded " + maximumBytes + " bytes");
                line.Write(inbox, inboxStart, taken);
                inboxStart += taken;
                if (newline >= 0)
                {
                    inboxStart++;
                    return Encoding.UTF8.GetString(line.GetBuffer(), 0, (int)line.Length);
                }
            }
        }

        Action closed;

        public void OnClosed(Action action) => closed = action;

        public void Dispose()
        {
            Stream.Dispose();
            Interlocked.Exchange(ref closed, null)?.Invoke();
        }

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
