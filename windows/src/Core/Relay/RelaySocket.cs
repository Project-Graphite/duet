using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Duet
{
    sealed class RelaySocket : Stream
    {
        const int OpenMilliseconds = 10000;
        const int LongestMessage = 1024 * 1024;

        readonly ClientWebSocket socket = new ClientWebSocket();
        readonly SemaphoreSlim sending = new SemaphoreSlim(1);
        readonly string host;

        RelaySocket(string host) => this.host = host;

        public string Nonce { get; private set; }
        public int CloseCode => (int?)socket.CloseStatus ?? 0;

        public static async Task<RelaySocket> Open(string host, CancellationToken stop)
        {
            var opened = new RelaySocket(host);
            try
            {
                var address = new Uri((host.StartsWith("127.0.0.1:") ? "ws://" : "wss://") + host + "/duet");
                var service = ServicePointManager.FindServicePoint(new UriBuilder(address) { Scheme = address.Scheme == "ws" ? "http" : "https" }.Uri);
                service.UseNagleAlgorithm = false;
                service.ConnectionLimit = 64;
                using (var limit = CancellationTokenSource.CreateLinkedTokenSource(stop))
                {
                    limit.CancelAfter(OpenMilliseconds);
                    await Guard(Done(opened.socket.ConnectAsync(address, limit.Token))).ConfigureAwait(false);
                    var challenge = await opened.Hear(limit.Token).ConfigureAwait(false);
                    opened.Nonce = challenge?.Str("t") == "challenge" && challenge.Int("v") == 1 ? challenge.Str("nonce") : throw new IOException(host + " is not a Duet relay this version can use");
                }
                return opened;
            }
            catch
            {
                opened.Dispose();
                throw;
            }
        }

        public Task Say(Dictionary<string, object> message, CancellationToken stop) => Send(new ArraySegment<byte>(Encoding.UTF8.GetBytes(Json.Write(message))), WebSocketMessageType.Text, stop);

        public async Task<Dictionary<string, object>> Hear(CancellationToken stop)
        {
            var buffer = new byte[4096];
            var heard = new MemoryStream();
            while (true)
            {
                var part = await Guard(socket.ReceiveAsync(new ArraySegment<byte>(buffer), stop)).ConfigureAwait(false);
                if (part.MessageType == WebSocketMessageType.Close) return null;
                if (heard.Length + part.Count > LongestMessage) throw new IOException(host + " sent a message that is too long");
                heard.Write(buffer, 0, part.Count);
                if (!part.EndOfMessage) continue;
                try
                {
                    return Json.Read(Encoding.UTF8.GetString(heard.GetBuffer(), 0, (int)heard.Length)) ?? throw new IOException(host + " sent an unexpected message");
                }
                catch (Exception error) when (error is ArgumentException || error is InvalidOperationException)
                {
                    throw new IOException(host + " sent an unreadable message", error);
                }
            }
        }

        public async Task<Dictionary<string, object>> Ask(Dictionary<string, object> message, CancellationToken stop)
        {
            using (var limit = CancellationTokenSource.CreateLinkedTokenSource(stop))
            {
                limit.CancelAfter(OpenMilliseconds);
                await Say(message, limit.Token).ConfigureAwait(false);
                var answer = await Hear(limit.Token).ConfigureAwait(false) ?? throw new IOException(host + " closed the connection");
                return answer.Str("t") == "refused" ? throw new RelayRefused(answer.Str("reason")) : answer;
            }
        }

        async Task Send(ArraySegment<byte> bytes, WebSocketMessageType type, CancellationToken stop)
        {
            await Guard(Done(sending.WaitAsync(stop))).ConfigureAwait(false);
            try
            {
                await Guard(Done(socket.SendAsync(bytes, type, true, stop))).ConfigureAwait(false);
            }
            finally
            {
                sending.Release();
            }
        }

        static async Task<bool> Done(Task work)
        {
            await work.ConfigureAwait(false);
            return true;
        }

        static async Task<T> Guard<T>(Task<T> work)
        {
            try
            {
                return await work.ConfigureAwait(false);
            }
            catch (Exception error) when (error is WebSocketException || error is WebException || error is OperationCanceledException || error is ObjectDisposedException || error is InvalidOperationException)
            {
                throw new IOException(error is OperationCanceledException ? "The relay did not answer in time" : error.GetBaseException().Message, error);
            }
        }

        public override bool CanRead => true;
        public override bool CanWrite => true;
        public override bool CanSeek => false;
        public override bool CanTimeout => true;
        public override int ReadTimeout { get; set; } = Timeout.Infinite;
        public override int WriteTimeout { get; set; } = Timeout.Infinite;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Flush()
        {
        }

        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken stop)
        {
            while (true)
            {
                var part = await Guard(socket.ReceiveAsync(new ArraySegment<byte>(buffer, offset, count), stop)).ConfigureAwait(false);
                if (part.MessageType == WebSocketMessageType.Close) return 0;
                if (part.Count > 0) return part.Count;
            }
        }

        public override int Read(byte[] buffer, int offset, int count) => count == 0 ? 0 : Within(ReadTimeout, stop => ReadAsync(buffer, offset, count, stop));

        public override void Write(byte[] buffer, int offset, int count) => Within(WriteTimeout, async stop =>
        {
            await Send(new ArraySegment<byte>(buffer, offset, count), WebSocketMessageType.Binary, stop).ConfigureAwait(false);
            return true;
        });

        static T Within<T>(int milliseconds, Func<CancellationToken, Task<T>> work)
        {
            if (milliseconds == Timeout.Infinite) return work(CancellationToken.None).GetAwaiter().GetResult();
            using (var limit = new CancellationTokenSource(milliseconds)) return work(limit.Token).GetAwaiter().GetResult();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) socket.Dispose();
            base.Dispose(disposing);
        }
    }

    sealed class RelayRefused : IOException
    {
        public readonly string Reason;

        public RelayRefused(string reason) : base("The relay refused: " + reason) => Reason = reason;
    }
}
