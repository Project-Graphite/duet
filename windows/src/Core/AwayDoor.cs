using System;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace Duet
{
    sealed class AwayDoor
    {
        readonly int prefaceMilliseconds;
        readonly Func<AwayPreface, bool> authentic;
        readonly Func<AwayPreface, Action<Stream>> admit;
        long clockLoggedAt;

        public AwayDoor(int prefaceMilliseconds, Func<AwayPreface, bool> authentic, Func<AwayPreface, Action<Stream>> admit)
        {
            this.prefaceMilliseconds = prefaceMilliseconds;
            this.authentic = authentic;
            this.admit = admit;
        }

        void LogClock()
        {
            var now = Stopwatch.GetTimestamp();
            if (clockLoggedAt != 0 && now - clockLoggedAt < 60 * Stopwatch.Frequency) return;
            clockLoggedAt = now;
            Log.Write("Away preface rejected: clock");
        }

        public async Task Enter(Stream transport, Action<bool> judged)
        {
            Action<Stream> handoff = null;
            var handedOff = false;
            try
            {
                var bytes = new byte[AwayPreface.Size];
                using (var deadline = new CancellationTokenSource(prefaceMilliseconds))
                using (deadline.Token.Register(transport.Dispose))
                {
                    for (var offset = 0; offset < bytes.Length;)
                    {
                        var count = await transport.ReadAsync(bytes, offset, bytes.Length - offset).ConfigureAwait(false);
                        if (count == 0) return;
                        offset += count;
                    }
                }
                var preface = AwayPreface.Parse(bytes);
                if (preface == null || !authentic(preface)) return;
                if (!preface.WithinClock(DateTimeOffset.UtcNow.ToUnixTimeSeconds()))
                {
                    LogClock();
                    return;
                }
                handoff = admit(preface);
                if (handoff == null) return;
                judged(true);
                transport.WriteTimeout = 4000;
                transport.WriteByte(1);
                handedOff = true;
                handoff(transport);
            }
            catch (Exception error) when (error is IOException || error is SocketException || error is ObjectDisposedException || error is OperationCanceledException)
            {
                if (handedOff) Log.Write("Away connection: " + Log.Describe(error));
            }
            finally
            {
                if (!handedOff)
                {
                    judged(false);
                    transport.Dispose();
                    handoff?.Invoke(null);
                }
            }
        }
    }
}
