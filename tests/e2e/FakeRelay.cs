using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Duet.E2E
{
    sealed class FakeRelay : IDisposable
    {
        static readonly Regex Address = new Regex(@"^GET /v1/room/([0-9a-f]{64})\?role=(phone|pc) HTTP/1\.1$");
        const int MaxFrame = 64 * 1024;
        readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly object gate = new object();
        readonly Dictionary<string, Room> rooms = new Dictionary<string, Room>();
        readonly HashSet<TcpClient> clients = new HashSet<TcpClient>();
        readonly Timer expire;
        volatile bool stopped;
        int joins;

        sealed class Room
        {
            public Peer Phone;
            public Peer Pc;
            public long LastFrame;
            public bool Ready => Phone != null && Pc != null;

            public Peer Other(Peer peer) => peer.IsPhone ? Pc : Phone;
        }

        sealed class Peer
        {
            public readonly TcpClient Client;
            public readonly NetworkStream Wire;
            public readonly bool IsPhone;
            public readonly Queue<Tuple<long, int>> Window = new Queue<Tuple<long, int>>();
            public int Bytes;
            public int FragmentOpcode;
            public MemoryStream Fragments;
            public volatile bool Closing;

            public Peer(TcpClient client, bool isPhone)
            {
                Client = client;
                Wire = client.GetStream();
                IsPhone = isPhone;
            }

            public bool WithinLimit(long now, int size)
            {
                while (Window.Count != 0 && now - Window.Peek().Item1 >= 2000) Bytes -= Window.Dequeue().Item2;
                Bytes += size;
                Window.Enqueue(Tuple.Create(now, size));
                return Window.Count <= 600 && Bytes <= 2 * 1024 * 1024;
            }

            public void Send(int header, byte[] payload)
            {
                Wire.WriteByte((byte)header);
                if (payload.Length < 126) Wire.WriteByte((byte)payload.Length);
                else if (payload.Length < 65536)
                {
                    Wire.WriteByte(126);
                    Wire.WriteByte((byte)(payload.Length >> 8));
                    Wire.WriteByte((byte)payload.Length);
                }
                else
                {
                    Wire.WriteByte(127);
                    Wire.Write(new byte[] { 0, 0, 0, 0, 0, 1, 0, 0 }, 0, 8);
                }
                Wire.Write(payload, 0, payload.Length);
            }

            public void Close(int code)
            {
                Closing = true;
                try
                {
                    Send(0x88, new[] { (byte)(code >> 8), (byte)code });
                    Client.Client.Shutdown(SocketShutdown.Send);
                }
                catch (Exception error) when (error is IOException || error is ObjectDisposedException || error is SocketException)
                {
                    Client.Close();
                    return;
                }
                Task.Delay(1000).ContinueWith(_ => Client.Close());
            }
        }

        public FakeRelay()
        {
            listener.Start();
            Url = new Uri("ws://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port);
            expire = new Timer(_ => Expire(), null, 1000, 1000);
            new Thread(Accept) { IsBackground = true, Name = "fake relay" }.Start();
        }

        public Uri Url { get; }
        public int Joins => Volatile.Read(ref joins);

        void Accept()
        {
            while (true)
            {
                TcpClient client;
                try
                {
                    client = listener.AcceptTcpClient();
                }
                catch (SocketException) when (stopped)
                {
                    return;
                }
                catch (ObjectDisposedException) when (stopped)
                {
                    return;
                }
                lock (gate)
                {
                    if (stopped)
                    {
                        client.Close();
                        return;
                    }
                    clients.Add(client);
                }
                Task.Run(() => Serve(client));
            }
        }

        static string ReadHeader(Stream wire)
        {
            using (var header = new MemoryStream())
            {
                var lastFour = 0;
                while (header.Length < 8192)
                {
                    var value = wire.ReadByte();
                    if (value < 0) break;
                    header.WriteByte((byte)value);
                    lastFour = (lastFour << 8) | value;
                    if (lastFour == 0x0D0A0D0A) return Encoding.ASCII.GetString(header.ToArray());
                }
                throw new IOException("Incomplete WebSocket upgrade");
            }
        }

        void Serve(TcpClient client)
        {
            string name = null;
            Peer peer = null;
            try
            {
                client.NoDelay = true;
                client.ReceiveTimeout = 4000;
                client.SendTimeout = 4000;
                var wire = client.GetStream();
                var header = ReadHeader(wire).Split(new[] { "\r\n" }, StringSplitOptions.None);
                var match = Address.Match(header[0]);
                var key = Regex.Match(string.Join("\r\n", header), @"^Sec-WebSocket-Key:[ \t]*([A-Za-z0-9+/]{22}==)\r?$", RegexOptions.IgnoreCase | RegexOptions.Multiline);
                if (!match.Success || !key.Success || !header.Any(line => line.Equals("Upgrade: websocket", StringComparison.OrdinalIgnoreCase)))
                {
                    Write(wire, "HTTP/1.1 400 Bad Request\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                    return;
                }
                string accept;
                using (var sha = SHA1.Create()) accept = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(key.Groups[1].Value + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
                Write(wire, "HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + accept + "\r\n\r\n");
                client.ReceiveTimeout = 0;
                name = match.Groups[1].Value;
                peer = new Peer(client, match.Groups[2].Value == "phone");
                lock (gate) Join(name, peer);
                while (!peer.Closing && Receive(name, peer)) { }
                if (peer.Closing)
                {
                    var discarded = new byte[4096];
                    while (wire.Read(discarded, 0, discarded.Length) != 0) { }
                }
            }
            catch (Exception error) when (error is IOException || error is ObjectDisposedException || error is SocketException)
            {
                lock (gate)
                    if (peer != null) Leave(name, peer, 1001);
            }
            finally
            {
                peer?.Fragments?.Dispose();
                lock (gate) clients.Remove(client);
                client.Close();
            }
        }

        static void Write(Stream wire, string value)
        {
            var bytes = Encoding.ASCII.GetBytes(value);
            wire.Write(bytes, 0, bytes.Length);
        }

        void Join(string name, Peer peer)
        {
            Expire();
            if (stopped) return;
            if (rooms.TryGetValue(name, out var room))
            {
                var previous = peer.IsPhone ? room.Phone : room.Pc;
                if (previous != null)
                {
                    Leave(name, previous, 4001);
                    room = null;
                }
            }
            if (room == null) rooms.Add(name, room = new Room());
            if (peer.IsPhone) room.Phone = peer;
            else room.Pc = peer;
            Interlocked.Increment(ref joins);
            room.LastFrame = clock.ElapsedMilliseconds;
            if (!room.Ready) return;
            var ready = Encoding.ASCII.GetBytes("{\"ready\":true}");
            room.Other(peer).Send(0x81, ready);
            peer.Send(0x81, ready);
        }

        void Leave(string name, Peer peer, int code, int otherCode = 1001)
        {
            if (!rooms.TryGetValue(name, out var room) || (peer != room.Phone && peer != room.Pc)) return;
            rooms.Remove(name);
            peer.Close(code);
            room.Other(peer)?.Close(otherCode);
        }

        bool Receive(string name, Peer peer)
        {
            var first = peer.Wire.ReadByte();
            var second = peer.Wire.ReadByte();
            if (first < 0 || second < 0) return End(name, peer, 1001);
            var opcode = first & 15;
            var final = (first & 128) != 0;
            var control = opcode >= 8;
            var size = (ulong)(second & 127);
            if ((second & 128) == 0 || (first & 112) != 0
                || (control ? !final || size >= 126 || opcode > 10 : peer.FragmentOpcode == 0 ? opcode != 1 && opcode != 2 : opcode != 0))
                return End(name, peer, 1002);
            if (size >= 126)
            {
                var extended = Read(peer.Wire, size == 126 ? 2 : 8);
                size = 0;
                foreach (var b in extended) size = (size << 8) | b;
            }
            if (!control && (size > MaxFrame || size + (ulong)(peer.Fragments?.Length ?? 0) > MaxFrame))
                return End(name, peer, 1009);
            var mask = Read(peer.Wire, 4);
            var payload = Read(peer.Wire, (int)size);
            for (var i = 0; i < payload.Length; i++) payload[i] ^= mask[i % 4];
            lock (gate)
            {
                Expire();
                if (!rooms.TryGetValue(name, out var room) || (peer != room.Phone && peer != room.Pc)) return false;
                if (opcode == 8)
                {
                    var code = payload.Length >= 2 ? (payload[0] << 8) | payload[1] : 1000;
                    return End(name, peer, code >= 3000 && code <= 4999 ? code : 1000);
                }
                if (opcode == 9)
                {
                    peer.Send(0x8A, payload);
                    return true;
                }
                if (opcode == 10) return true;
                if (opcode == 0 || !final)
                {
                    if (peer.Fragments == null)
                    {
                        peer.Fragments = new MemoryStream();
                        peer.FragmentOpcode = opcode;
                    }
                    peer.Fragments.Write(payload, 0, payload.Length);
                    if (!final) return true;
                    payload = peer.Fragments.ToArray();
                    opcode = peer.FragmentOpcode;
                    peer.Fragments.Dispose();
                    peer.Fragments = null;
                    peer.FragmentOpcode = 0;
                }
                var now = clock.ElapsedMilliseconds;
                if (opcode == 1) return End(name, peer, 1003);
                if (!room.Ready) return End(name, peer, 1002);
                if (!peer.WithinLimit(now, payload.Length)) return End(name, peer, 4029);
                room.LastFrame = now;
                room.Other(peer).Send(0x82, payload);
                return true;
            }
        }

        bool End(string name, Peer peer, int code)
        {
            lock (gate) Leave(name, peer, code);
            return false;
        }

        static byte[] Read(Stream stream, int length)
        {
            var bytes = new byte[length];
            for (var read = 0; read < length;)
            {
                var count = stream.Read(bytes, read, length - read);
                if (count == 0) throw new EndOfStreamException();
                read += count;
            }
            return bytes;
        }

        void Expire()
        {
            lock (gate)
            {
                var now = clock.ElapsedMilliseconds;
                foreach (var entry in rooms.ToArray())
                {
                    var room = entry.Value;
                    if (now - room.LastFrame >= (room.Ready ? 150000 : 600000))
                        Leave(entry.Key, room.Phone ?? room.Pc, 4008, 4008);
                }
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                stopped = true;
                listener.Stop();
                expire.Dispose();
                foreach (var client in clients) client.Close();
                rooms.Clear();
            }
        }
    }
}
