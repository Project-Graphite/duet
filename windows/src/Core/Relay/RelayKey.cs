using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Duet
{
    sealed class RelayKey : IDisposable
    {
        static readonly byte[] PublicKeyInfo =
        {
            0x30, 0x59, 0x30, 0x13, 0x06, 0x07, 0x2a, 0x86, 0x48, 0xce, 0x3d, 0x02, 0x01, 0x06, 0x08,
            0x2a, 0x86, 0x48, 0xce, 0x3d, 0x03, 0x01, 0x07, 0x03, 0x42, 0x00, 0x04
        };
        const int BlobHeader = 8;

        readonly CngKey key;
        readonly ECDsaCng signer;

        RelayKey(CngKey key)
        {
            this.key = key;
            signer = new ECDsaCng(key);
            var encoded = PublicKeyInfo.Concat(key.Export(CngKeyBlobFormat.EccPublicBlob).Skip(BlobHeader)).ToArray();
            Public = Convert.ToBase64String(encoded);
            Device = TlsChannel.Hex(TlsChannel.SHA256Hash(encoded));
        }

        public string Public { get; }
        public string Device { get; }

        public static string CreateSealed()
        {
            using (var created = CngKey.Create(CngAlgorithm.ECDsaP256, null, new CngKeyCreationParameters { ExportPolicy = CngExportPolicies.AllowPlaintextExport }))
                return Convert.ToBase64String(ProtectedData.Protect(created.Export(CngKeyBlobFormat.EccPrivateBlob), null, DataProtectionScope.CurrentUser));
        }

        public static RelayKey Open(string sealedKey) =>
            new RelayKey(CngKey.Import(ProtectedData.Unprotect(Convert.FromBase64String(sealedKey), null, DataProtectionScope.CurrentUser), CngKeyBlobFormat.EccPrivateBlob));

        public string Prove(string host, string nonce, string purpose, string subject) =>
            Convert.ToBase64String(signer.SignData(Encoding.UTF8.GetBytes(string.Join("\n", "duet-relay-1", host, nonce, purpose, subject)), HashAlgorithmName.SHA256));

        public void Dispose()
        {
            signer.Dispose();
            key.Dispose();
        }
    }
}
