using System;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Duet
{
    sealed class WebSocketStream : Stream
    {
        const int FrameSize = 32 * 1024;
        readonly ClientWebSocket socket = new ClientWebSocket();

        WebSocketStream()
        {
            socket.Options.KeepAliveInterval = Timeout.InfiniteTimeSpan;
        }

        public static WebSocketStream Open(Uri url, string room, string role, int timeout, int readyTimeout, CancellationToken stop)
        {
            var stream = new WebSocketStream();
            try
            {
                var address = new Uri(url.AbsoluteUri.TrimEnd('/') + "/v1/room/" + room + "?role=" + role);
                stream.Exchange(token => stream.socket.ConnectAsync(address, token), timeout, stop);
                var ready = new byte[64];
                var length = 0;
                stream.Exchange(async token =>
                {
                    while (length < ready.Length)
                    {
                        var result = await stream.socket.ReceiveAsync(new ArraySegment<byte>(ready, length, ready.Length - length), token).ConfigureAwait(false);
                        if (result.MessageType != WebSocketMessageType.Text) break;
                        length += result.Count;
                        if (result.EndOfMessage && Encoding.UTF8.GetString(ready, 0, length) == "{\"ready\":true}") return;
                        if (result.EndOfMessage) break;
                    }
                    throw new IOException("The relay did not open the pipe");
                }, readyTimeout, stop);
                return stream;
            }
            catch
            {
                stream.Dispose();
                throw;
            }
        }

        void Exchange(Func<CancellationToken, Task> exchange, int timeout, CancellationToken stop)
        {
            using (var cancellation = CancellationTokenSource.CreateLinkedTokenSource(stop))
            {
                cancellation.CancelAfter(timeout);
                try
                {
                    exchange(cancellation.Token).GetAwaiter().GetResult();
                }
                catch (Exception error) when (error is WebSocketException || error is OperationCanceledException || error is InvalidOperationException)
                {
                    throw new IOException(cancellation.IsCancellationRequested ? "Relay operation cancelled or timed out" : "Relay connection ended");
                }
            }
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (count == 0) return 0;
            var bytes = 0;
            Exchange(async token =>
            {
                do
                {
                    var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer, offset, count), token).ConfigureAwait(false);
                    if (result.MessageType == WebSocketMessageType.Close) return;
                    if (result.MessageType != WebSocketMessageType.Binary) throw new IOException("Unexpected relay frame");
                    bytes = result.Count;
                }
                while (bytes == 0);
            }, ReadTimeout, CancellationToken.None);
            return bytes;
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            Exchange(async token =>
            {
                while (count > 0)
                {
                    var length = Math.Min(count, FrameSize);
                    await socket.SendAsync(new ArraySegment<byte>(buffer, offset, length), WebSocketMessageType.Binary, true, token).ConfigureAwait(false);
                    offset += length;
                    count -= length;
                }
            }, WriteTimeout, CancellationToken.None);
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
        public override void Flush() { }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (socket.State == WebSocketState.Open)
                {
                    try
                    {
                        socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None).Wait(1000);
                    }
                    catch (Exception error) when (error is AggregateException || error is ObjectDisposedException || error is InvalidOperationException)
                    {
                        Log.Write("relay close: " + Log.Describe(error));
                    }
                }
                socket.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
