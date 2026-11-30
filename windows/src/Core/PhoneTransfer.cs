using System;
using System.Collections.Generic;
using System.IO;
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
        public TransferRefused(string reason) : base(reason == "needs-local" ? LinkText.NeedsLocal
            : reason == "disconnected" || reason == "no-session" ? "The phone has not finished connecting to this PC. Try again in a moment." : "The phone refused the transfer: " + reason)
        {
            Reason = reason;
        }

        public string Reason { get; }
    }

    static class PhoneTransfer
    {
        public static TransferHeader Fetch(PhoneLink link, Dictionary<string, object> first, Stream target, long cap,
            Action<long> accept = null, CancellationToken stop = default(CancellationToken), long prefix = long.MaxValue, PairedPhone expectedPhone = null)
        {
            var phone = link.Phone ?? throw new IOException("No phone is paired");
            if (expectedPhone != null && !ReferenceEquals(phone, expectedPhone)) throw new IOException("The paired phone changed");
            var route = link.Route;
            if (!link.IsConnected || route == null) throw new IOException("The phone is not connected");
            first["pcId"] = link.PcId;
            first["token"] = phone.Token;
            using (var channel = TlsChannel.OpenTransfer(phone, route, stop))
            using (stop.Register(channel.Dispose))
            {
                stop.ThrowIfCancellationRequested();
                channel.WriteLine(first);
                var header = Json.Read(ReadLine(channel.Stream) ?? throw new IOException("The phone closed the transfer")) ?? throw new IOException("The phone sent an unreadable header");
                if (header.Str("t") == "rejected") throw new TransferRefused(header.Str("reason"));
                if (header.Str("error") is string error) throw new IOException("The phone could not send it: " + error);
                var size = header.Number("size", 0, Math.Min(cap, FileSafety.MaxDownload)) ?? throw new IOException("The phone offered a size that is missing, negative or more than " + cap);
                accept?.Invoke(size);
                var buffer = new byte[81920];
                for (var remaining = Math.Min(size, prefix); remaining > 0;)
                {
                    stop.ThrowIfCancellationRequested();
                    var read = channel.Stream.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
                    if (read <= 0) throw new IOException("The phone stopped with " + remaining + " bytes left");
                    target.Write(buffer, 0, read);
                    remaining -= read;
                }
                return new TransferHeader { Size = size, Mime = header.Str("mime") };
            }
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
            var route = link.Route;
            if (!link.IsConnected || route == null) throw new IOException("The phone is not connected");
            first["pcId"] = link.PcId;
            first["token"] = phone.Token;
            using (var channel = TlsChannel.OpenTransfer(phone, route))
            {
                channel.WriteLine(first);
                try
                {
                    source.CopyTo(channel.Stream, 81920);
                    channel.Stream.Flush();
                }
                catch (IOException) when (Refused(channel.Stream, out var refusal))
                {
                    return refusal;
                }
                return Json.Read(ReadLine(channel.Stream) ?? "{}");
            }
        }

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
