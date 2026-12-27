using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Duet.E2E
{
    sealed class FakePhone : IDisposable
    {
        public const string Id = "fake-phone";

        TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
        readonly X509Certificate2 certificate;
        readonly int wifiPort;

        public FakePhone()
        {
            using (var rsa = RSA.Create(2048))
            using (var created = new CertificateRequest("CN=duet-e2e", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1).CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1)))
                certificate = new X509Certificate2(created.Export(X509ContentType.Pfx));
            listener.Server.KeepFromPrograms();
            listener.Start();
            wifiPort = ((IPEndPoint)listener.LocalEndpoint).Port;
        }

        public string Token { get; } = Convert.ToBase64String(Guid.NewGuid().ToByteArray().Concat(Guid.NewGuid().ToByteArray()).ToArray());
        public byte[] Certificate => certificate.RawData;
        public bool Knocking => listener.Pending();
        public void PauseWiFi() => listener.Stop();
        public void ResumeWiFi()
        {
            listener = new TcpListener(IPAddress.Loopback, wifiPort);
            listener.Server.KeepFromPrograms().SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            listener.Start();
        }

        public FoundPhone Nearby => new FoundPhone
        {
            WiFi = new Announce { Id = Id, Name = "Fake phone", Model = "Fake", Manufacturer = "Duet E2E", Route = Route.WiFi(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port) }
        };

        public Dictionary<string, object> AnnounceAs(string id, string name, string model) =>
            Json.Message("announce", "v", 1, "id", id, "name", name, "model", model, "manufacturer", "Duet E2E", "port", ((IPEndPoint)listener.LocalEndpoint).Port);

        public static Dictionary<string, object> Welcome => Json.Message("welcome", "v", 1, "id", Id, "name", "Fake phone", "model", "Fake", "manufacturer", "Duet E2E", "android", "16", "sdk", 36, "app", "e2e");

        public async Task<FakeSession> AcceptAsync(int seconds)
        {
            var (client, stream) = await AcceptRawAsync(seconds);
            return new FakeSession(client, stream);
        }

        public async Task<FakeSession> JoinAway(IPEndPoint endpoint, byte[] preface)
        {
            var (transport, stream) = await JoinAwayRaw(endpoint, preface);
            return new FakeSession(transport, stream);
        }

        public Task<(IDisposable, SslStream)> JoinAwayRaw(IPEndPoint endpoint, byte[] preface) => Task.Run(() =>
        {
            var client = new TcpClient(endpoint.AddressFamily) { ReceiveTimeout = 8000, SendTimeout = 4000 };
            client.Client.KeepFromPrograms();
            try
            {
                client.Connect(endpoint);
                return ((IDisposable)client, Enter(client.GetStream(), preface));
            }
            catch
            {
                client.Dispose();
                throw;
            }
        });

        SslStream Enter(Stream transport, byte[] preface)
        {
            transport.Write(preface, 0, preface.Length);
            if (transport.ReadByte() != 1) throw new IOException("The PC refused the Away preface");
            var stream = new SslStream(transport);
            stream.AuthenticateAsServer(certificate, false, SslProtocols.Tls12, false);
            transport.ReadTimeout = Timeout.Infinite;
            return stream;
        }

        public static async Task<RelaySocket> CallRelay(string host, RelayKey key, string to)
        {
            var line = await RelaySocket.Open(host, CancellationToken.None);
            var answer = await line.Ask(Json.Message("call", "device", key.Device, "to", to, "proof", key.Prove(host, line.Nonce, "call", to)), CancellationToken.None);
            if (answer.Str("t") == "waiting") answer = await line.Hear(CancellationToken.None);
            return answer?.Str("t") == "joined" ? line : throw new IOException("The relay answered " + answer?.Str("t"));
        }

        public async Task<FakeSession> JoinRelay(string host, RelayKey key, string to, byte[] preface)
        {
            var line = await CallRelay(host, key, to);
            line.ReadTimeout = 8000;
            return new FakeSession(line, await Task.Run(() => Enter(line, preface)));
        }

        public byte[] AwayOpening(byte kind = 0, string id = null, long? time = null, byte[] nonce = null, byte[] key = null)
        {
            key = key ?? AwayPreface.Key(Token);
            return AwayPreface.Create(kind, time ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds(), nonce ?? Guid.NewGuid().ToByteArray(),
                id == null ? Guid.NewGuid().ToByteArray().Concat(Guid.NewGuid().ToByteArray()).ToArray() : HexBytes(id), key);
        }

        public static byte[] HexBytes(string hex) => Enumerable.Range(0, hex.Length / 2).Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16)).ToArray();

        public async Task<(FakeSession, Dictionary<string, object>)> AcceptHelloAsync(int seconds)
        {
            var deadline = DateTime.UtcNow.AddSeconds(seconds);
            while (true)
            {
                FakeSession session;
                try
                {
                    session = await AcceptAsync(Math.Max(1, (int)(deadline - DateTime.UtcNow).TotalSeconds));
                }
                catch (IOException) when (DateTime.UtcNow < deadline)
                {
                    continue;
                }
                var first = await session.ReadAsync(10);
                if (first?.Str("t") == "hello") return (session, first);
                session.Dispose();
            }
        }

        public async Task<(TcpClient, SslStream)> AcceptRawAsync(int seconds)
        {
            var accept = listener.AcceptTcpClientAsync();
            if (await Task.WhenAny(accept, Task.Delay(seconds * 1000)) != accept) throw new TimeoutException("waited " + seconds + " s for the PC to connect to the fake phone");
            var client = accept.Result;
            client.Client.KeepFromPrograms();
            var stream = new SslStream(client.GetStream());
            await stream.AuthenticateAsServerAsync(certificate, false, SslProtocols.Tls12, false);
            return (client, stream);
        }

        public void Dispose()
        {
            listener.Stop();
            certificate.Dispose();
        }
    }

    sealed class FakeSession : IDisposable
    {
        readonly IDisposable transport;
        readonly SslStream stream;
        readonly StreamReader reader;
        readonly BlockingCollection<Dictionary<string, object>> inbox = new BlockingCollection<Dictionary<string, object>>();

        public FakeSession(IDisposable transport, SslStream stream)
        {
            this.transport = transport;
            this.stream = stream;
            reader = new StreamReader(stream, Encoding.UTF8);
            new Thread(ReadLoop) { IsBackground = true, Name = "fake phone" }.Start();
        }

        public string EndReason { get; private set; }

        void ReadLoop()
        {
            try
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    var message = Json.Read(line);
                    if (message?.Str("t") == "ping") Write(Json.Message("pong"));
                    else inbox.Add(message);
                }
                EndReason = "the PC closed the connection";
            }
            catch (Exception error) when (error is IOException || error is ObjectDisposedException)
            {
                EndReason = error.Message;
            }
            finally
            {
                inbox.CompleteAdding();
            }
        }

        public Task<Dictionary<string, object>> ReadAsync(int seconds) => Task.Run(() =>
            inbox.TryTake(out var message, seconds * 1000) ? message
                : throw new TimeoutException(EndReason == null ? "the fake phone waited " + seconds + " s for a line" : "the fake phone's connection ended: " + EndReason));

        public void Write(Dictionary<string, object> message) => WriteRaw(Json.Write(message) + "\n");

        public void WriteRaw(string text) => WriteBytes(Encoding.UTF8.GetBytes(text));

        public void WriteBytes(byte[] bytes)
        {
            lock (stream)
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush();
            }
        }

        public void Dispose()
        {
            stream.Dispose();
            transport.Dispose();
        }
    }
}
