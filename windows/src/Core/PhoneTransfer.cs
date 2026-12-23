using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Runtime.ExceptionServices;
using System.Security.Authentication;
using System.Text;
using System.Threading;

namespace Duet
{
    sealed class TransferHeader
    {
        public long Size;
        public string Mime;
    }

    sealed class TransferRefused : IOException
    {
        public TransferRefused(string reason) : base(reason == "disconnected" || reason == "no-session" ? "The phone has not finished connecting to this PC. Try again in a moment." : "The phone refused the transfer: " + reason)
        {
            Reason = reason;
        }

        public string Reason { get; }
        public bool Final { get; set; }
    }

    sealed class LocalFailure : Exception
    {
        public LocalFailure(Exception error) : base(error.Message, error) { }
    }

    sealed class TransferRoute
    {
        const int EmptyAttempts = 3;
        static readonly TimeSpan ContinueFor = TimeSpan.FromSeconds(30);

        public TransferRoute(Func<TlsChannel> open, bool continues)
        {
            Open = open;
            Continues = continues;
        }

        public Func<TlsChannel> Open { get; }
        public bool Continues { get; }

        public T Run<T>(Func<long> progress, Func<TlsChannel, bool, T> attempt)
        {
            var reached = 0L;
            var empty = 0;
            var until = DateTime.UtcNow + ContinueFor;
            for (var again = false; ; again = true)
            {
                TlsChannel channel = null;
                try
                {
                    using (channel = Open()) return attempt(channel, again);
                }
                catch (LocalFailure error)
                {
                    ExceptionDispatchInfo.Capture(error.InnerException).Throw();
                }
                catch (Exception error) when (Continues && CanContinue(error, channel != null))
                {
                    if (progress() > reached)
                    {
                        reached = progress();
                        empty = 0;
                        until = DateTime.UtcNow + ContinueFor;
                    }
                    else if (channel != null && ++empty > EmptyAttempts || DateTime.UtcNow > until) throw;
                    Thread.Sleep(300);
                }
            }
        }

        static bool CanContinue(Exception error, bool opened) =>
            error is TransferRefused refused ? !refused.Final && (!opened || StreamErrors.Early(refused.Reason))
            : error is IOException || error is SocketException || error is AuthenticationException || error is ObjectDisposedException;

        public static void Locally(Action step)
        {
            try
            {
                step();
            }
            catch (Exception error)
            {
                throw new LocalFailure(error);
            }
        }
    }

    static class PhoneTransfer
    {
        public static TransferHeader Fetch(PhoneLink link, Dictionary<string, object> first, Stream target, long cap,
            Action<long> accept = null, CancellationToken stop = default(CancellationToken), long prefix = long.MaxValue, PairedPhone expectedPhone = null)
        {
            var phone = link.Phone ?? throw new IOException("No phone is paired");
            if (expectedPhone != null && !ReferenceEquals(phone, expectedPhone)) throw new IOException("The paired phone changed");
            if (!link.IsConnected) throw new IOException("The phone is not connected");
            first["pcId"] = link.PcId;
            first["token"] = phone.Token;
            var got = 0L;
            var size = -1L;
            return link.TransferOpener(phone, first.Str("t"), stop).Run(() => got, (channel, again) =>
            {
                using var stopping = stop.Register(channel.Dispose);
                stop.ThrowIfCancellationRequested();
                if (again) first["from"] = got;
                channel.WriteLine(first);
                var header = Json.Read(ReadLine(channel.Stream) ?? throw new IOException("The phone closed the transfer")) ?? throw new IOException("The phone sent an unreadable header");
                if (header.Str("t") == "rejected") throw new TransferRefused(header.Str("reason"));
                if (header.Str("error") is string error) throw new IOException("The phone could not send it: " + error);
                var offered = header.Number("size", 0, Math.Min(cap, FileSafety.MaxDownload)) ?? throw new IOException("The phone offered a size that is missing, negative or more than " + cap);
                if (size < 0) TransferRoute.Locally(() => accept?.Invoke(offered));
                else if (size != offered) throw new IOException("The file changed on the phone while Duet was copying it");
                size = offered;
                var buffer = new byte[81920];
                for (var remaining = Math.Min(size, prefix) - got; remaining > 0;)
                {
                    stop.ThrowIfCancellationRequested();
                    var read = channel.Stream.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
                    if (read <= 0) throw new IOException("The phone stopped with " + remaining + " bytes left");
                    TransferRoute.Locally(() => target.Write(buffer, 0, read));
                    remaining -= read;
                    got += read;
                }
                return new TransferHeader { Size = size, Mime = header.Str("mime") };
            });
        }

        public static byte[] FetchBytes(PhoneLink link, Dictionary<string, object> first, long cap)
        {
            using (var memory = new MemoryStream())
            {
                Fetch(link, first, memory, cap);
                return memory.ToArray();
            }
        }

        public static Dictionary<string, object> Put(PhoneLink link, Dictionary<string, object> first, Stream source)
        {
            var phone = link.Phone ?? throw new IOException("No phone is paired");
            if (!link.IsConnected) throw new IOException("The phone is not connected");
            first["pcId"] = link.PcId;
            first["token"] = phone.Token;
            return Put(link.TransferOpener(phone, first.Str("t")), first, source);
        }

        public static Dictionary<string, object> Put(TransferRoute route, Dictionary<string, object> first, Stream source, Action<long> moved = null)
        {
            if (route.Continues) first["transfer"] = Guid.NewGuid().ToString("N");
            var kept = 0L;
            return route.Run(() => kept, (channel, again) =>
            {
                if (again) first["rejoin"] = true;
                channel.WriteLine(first);
                if (again)
                {
                    var reply = Json.Read(ReadLine(channel.Stream) ?? throw new IOException("The phone closed the transfer"));
                    if (reply.Str("t") == "rejected") return Answer(route, reply);
                    kept = reply.Long("received");
                    TransferRoute.Locally(() => source.Position = kept);
                }
                try
                {
                    var buffer = new byte[81920];
                    while (true)
                    {
                        var read = 0;
                        TransferRoute.Locally(() => read = source.Read(buffer, 0, buffer.Length));
                        if (read == 0) break;
                        channel.Stream.Write(buffer, 0, read);
                        moved?.Invoke(source.Position);
                    }
                    channel.Stream.Flush();
                }
                catch (IOException) when (Refused(channel.Stream, out var refusal))
                {
                    return Answer(route, refusal);
                }
                return Answer(route, Json.Read(ReadLine(channel.Stream) ?? (route.Continues ? throw new IOException("The phone closed the transfer") : "{}")));
            });
        }

        static Dictionary<string, object> Answer(TransferRoute route, Dictionary<string, object> reply) =>
            route.Continues && reply?.Str("t") == "rejected" && StreamErrors.Early(reply.Str("reason")) ? throw new TransferRefused(reply.Str("reason")) : reply;

        static bool Refused(Stream stream, out Dictionary<string, object> refusal)
        {
            try
            {
                refusal = Json.Read(ReadLine(stream) ?? "{}");
            }
            catch (IOException)
            {
                refusal = null;
            }
            return refusal?.Str("t") == "rejected";
        }

        static string ReadLine(Stream stream)
        {
            var line = new MemoryStream();
            for (var next = stream.ReadByte(); next != '\n'; next = stream.ReadByte())
            {
                if (next < 0) return line.Length == 0 ? null : Encoding.UTF8.GetString(line.ToArray());
                if (line.Length > 64 * 1024) throw new IOException("The phone sent a header over 64 KiB");
                line.WriteByte((byte)next);
            }
            return Encoding.UTF8.GetString(line.ToArray());
        }
    }
}
