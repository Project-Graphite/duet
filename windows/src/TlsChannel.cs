using System;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;

namespace Duet
{
    sealed class TlsChannel : IDisposable
    {
        const SslProtocols Tls12And13 = SslProtocols.Tls12 | (SslProtocols)12288;

        readonly TcpClient tcp;
        public readonly SslStream Stream;
        public readonly IPAddress Host;
        public readonly int Port;
        public byte[] Certificate { get; private set; }
        public string Fingerprint => Certificate == null ? null : Hex(SHA256Hash(Certificate));

        TlsChannel(TcpClient tcp, IPAddress host, int port, string pinnedFingerprint)
        {
            this.tcp = tcp;
            Host = host;
            Port = port;
            Stream = new SslStream(tcp.GetStream(), false, (sender, certificate, chain, errors) =>
            {
                if (certificate == null) return false;
                Certificate = certificate.GetRawCertData();
                return pinnedFingerprint == null || string.Equals(Fingerprint, pinnedFingerprint, StringComparison.OrdinalIgnoreCase);
            });
        }

        public static TlsChannel Open(IPAddress host, int port, string pinnedFingerprint, int timeoutMs)
        {
            var tcp = new TcpClient(host.AddressFamily) { NoDelay = true };
            try
            {
                if (!tcp.ConnectAsync(host, port).Wait(timeoutMs)) throw new IOException("Timed out connecting to " + host + ":" + port);
                tcp.ReceiveTimeout = timeoutMs;
                tcp.SendTimeout = timeoutMs;
                var channel = new TlsChannel(tcp, host, port, pinnedFingerprint);
                channel.Stream.AuthenticateAsClient("duet", null, Tls12And13, false);
                tcp.ReceiveTimeout = 0;
                return channel;
            }
            catch (AggregateException error)
            {
                tcp.Dispose();
                throw new IOException("Could not connect to " + host + ":" + port, error.InnerException);
            }
            catch
            {
                tcp.Dispose();
                throw;
            }
        }

        public void WriteLine(object message)
        {
            var bytes = Encoding.UTF8.GetBytes(Json.Write(message) + "\n");
            Stream.Write(bytes, 0, bytes.Length);
            Stream.Flush();
        }

        public string ReadLine()
        {
            var buffer = new MemoryStream();
            while (true)
            {
                var next = Stream.ReadByte();
                if (next < 0) return buffer.Length == 0 ? null : Encoding.UTF8.GetString(buffer.ToArray());
                if (next == '\n') return Encoding.UTF8.GetString(buffer.ToArray());
                if (buffer.Length >= 1024 * 1024) throw new InvalidDataException("Line longer than 1 MiB");
                buffer.WriteByte((byte)next);
            }
        }

        public void Dispose()
        {
            Stream.Dispose();
            tcp.Dispose();
        }

        static byte[] SHA256Hash(byte[] data)
        {
            using (var sha = SHA256.Create()) return sha.ComputeHash(data);
        }

        static string Hex(byte[] data) => BitConverter.ToString(data).Replace("-", "").ToLowerInvariant();

        public static string PairingCode(byte[] certificate, byte[] nonce)
        {
            var input = new byte[certificate.Length + nonce.Length];
            Buffer.BlockCopy(certificate, 0, input, 0, certificate.Length);
            Buffer.BlockCopy(nonce, 0, input, certificate.Length, nonce.Length);
            var hash = SHA256Hash(input);
            var value = ((uint)hash[0] << 24) | ((uint)hash[1] << 16) | ((uint)hash[2] << 8) | hash[3];
            return (value % 1000000).ToString("D6");
        }
    }
}
