using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Duet
{
    sealed class AwayPreface
    {
        const int BodySize = 61;
        public const int Size = BodySize + 32;
        static readonly byte[] Magic = Encoding.ASCII.GetBytes("DUA1");

        readonly byte[] bytes;
        public byte Kind => bytes[4];
        public string Nonce => TlsChannel.Hex(bytes.Skip(13).Take(16).ToArray());
        public string Id => TlsChannel.Hex(bytes.Skip(29).Take(32).ToArray());

        AwayPreface(byte[] bytes) => this.bytes = bytes;

        public static AwayPreface Parse(byte[] bytes) =>
            bytes.Length == Size && Magic.SequenceEqual(bytes.Take(4)) && bytes[4] <= 1 ? new AwayPreface(bytes) : null;

        public static AwayPreface Read(byte[] bytes, long now)
        {
            var preface = Parse(bytes);
            return preface != null && preface.WithinClock(now) ? preface : null;
        }

        public bool WithinClock(long now)
        {
            long time = 0;
            for (var i = 5; i < 13; i++) time = (time << 8) | bytes[i];
            return time >= now - 120 && time <= now + 120;
        }

        public static byte[] Key(string token) => TlsChannel.SHA256Hash(Convert.FromBase64String(token));

        public bool Matches(byte[] key)
        {
            using (var mac = new HMACSHA256(key))
            {
                var tag = mac.ComputeHash(bytes, 0, BodySize);
                var different = 0;
                for (var i = 0; i < tag.Length; i++) different |= tag[i] ^ bytes[BodySize + i];
                return different == 0;
            }
        }

        public static byte[] Create(byte kind, long time, byte[] nonce, byte[] id, byte[] key)
        {
            var bytes = new byte[Size];
            Magic.CopyTo(bytes, 0);
            bytes[4] = kind;
            for (var i = 0; i < 8; i++) bytes[5 + i] = (byte)(time >> (56 - i * 8));
            nonce.CopyTo(bytes, 13);
            id.CopyTo(bytes, 29);
            using (var mac = new HMACSHA256(key)) mac.ComputeHash(bytes, 0, BodySize).CopyTo(bytes, BodySize);
            return bytes;
        }
    }
}
