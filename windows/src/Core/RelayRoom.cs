using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace Duet
{
    static class RelayRoom
    {
        public static string Control(string token)
        {
            using (var hash = new HMACSHA256(TlsChannel.SHA256Hash(Convert.FromBase64String(token))))
                return TlsChannel.Hex(hash.ComputeHash(Encoding.ASCII.GetBytes("duet-relay-room-v1")));
        }

        public static string NewPipe()
        {
            var bytes = new byte[32];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
            return TlsChannel.Hex(bytes);
        }

        public static readonly HashSet<string> Streams = new HashSet<string> { "pcScreen" };

        public static bool AllowsStream(string kind) => Streams.Contains(kind);

        public static bool TryUrl(string value, out Uri url) =>
            Uri.TryCreate(value, UriKind.Absolute, out url) && url.Host.Length != 0 && url.Port > 0 && url.UserInfo.Length == 0
            && url.Query.Length == 0 && url.Fragment.Length == 0
            && (url.Scheme == "wss" || (url.Scheme == "ws" && url.IsLoopback));
    }
}
