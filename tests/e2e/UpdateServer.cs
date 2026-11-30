using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Duet.E2E
{
    sealed class UpdateServer : IDisposable
    {
        readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);

        public UpdateServer()
        {
            listener.Start();
            Task.Run(Serve);
        }

        public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

        public string Url(string host, string path) => "http://" + host + ":" + Port + path;

        public ConcurrentDictionary<string, byte[]> Files { get; } = new ConcurrentDictionary<string, byte[]>();

        public ConcurrentQueue<string> Requests { get; } = new ConcurrentQueue<string>();

        async Task Serve()
        {
            while (true)
            {
                TcpClient client;
                try
                {
                    client = await listener.AcceptTcpClientAsync();
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
                _ = Task.Run(() => Answer(client));
            }
        }

        void Answer(TcpClient client)
        {
            using (client)
            using (var stream = client.GetStream())
            {
                var reader = new StreamReader(stream, Encoding.ASCII);
                var path = (reader.ReadLine() ?? "").Split(' ')[1];
                while (!string.IsNullOrEmpty(reader.ReadLine()))
                {
                }
                Requests.Enqueue(path);
                var head = path.StartsWith("/redirect/") ? "HTTP/1.1 302 Found\r\nLocation: /files/" + path.Substring("/redirect/".Length) + "\r\nContent-Length: 0\r\n"
                    : Files.TryGetValue(path, out var body) ? "HTTP/1.1 200 OK\r\nContent-Length: " + body.Length + "\r\n"
                    : "HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\n";
                var bytes = Encoding.ASCII.GetBytes(head + "Connection: close\r\n\r\n");
                try
                {
                    if (HeaderDelay > 0) Thread.Sleep(HeaderDelay);
                    stream.Write(bytes, 0, bytes.Length);
                }
                catch (IOException)
                {
                    Aborted++;
                    return;
                }
                if (!head.StartsWith("HTTP/1.1 200")) return;
                var content = Files[path];
                try
                {
                    for (var sent = 0; sent < content.Length; sent += 16384)
                    {
                        stream.Write(content, sent, Math.Min(16384, content.Length - sent));
                        if (ChunkDelay > 0) Thread.Sleep(ChunkDelay);
                    }
                }
                catch (IOException)
                {
                    Aborted++;
                }
            }
        }

        public volatile int ChunkDelay;

        public volatile int HeaderDelay;

        public int Aborted;

        public void Dispose() => listener.Stop();
    }
}
