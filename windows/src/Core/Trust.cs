using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

namespace Duet
{
    sealed class PairedPhone
    {
        public string Id;
        public string Name;
        public string Model;
        public string Manufacturer;
        public string Fingerprint;
        public string SealedToken;
        public string Host;
        public int Port;
        public ulong BluetoothAddress;
        public bool Disconnected;
        public bool PcScreenAllowed;

        [ScriptIgnore]
        public string Token
        {
            get => Convert.ToBase64String(ProtectedData.Unprotect(Convert.FromBase64String(SealedToken), null, DataProtectionScope.CurrentUser));
            set => SealedToken = Convert.ToBase64String(ProtectedData.Protect(Convert.FromBase64String(value), null, DataProtectionScope.CurrentUser));
        }

        [ScriptIgnore]
        public bool TokenReadable
        {
            get
            {
                try
                {
                    return Token != null;
                }
                catch (Exception error) when (error is CryptographicException || error is ArgumentNullException || error is FormatException)
                {
                    Log.Write("token for " + Name + " cannot be unsealed: " + Log.Describe(error));
                    return false;
                }
            }
        }
    }

    sealed class Trust
    {
        static string FilePath => Path.Combine(Log.DataDir, "trust.json");

        public string PcId = Guid.NewGuid().ToString("N");
        public List<PairedPhone> Phones = new List<PairedPhone>();

        public PairedPhone Phone => Phones.FirstOrDefault();

        public static Trust Load()
        {
            var trust = Json.Load<Trust>(FilePath);
            if (trust != null) return trust;
            trust = new Trust();
            trust.Save();
            return trust;
        }

        public void Save() => Json.Save(FilePath, this);

        public void Remember(PairedPhone phone)
        {
            Phones.RemoveAll(p => p.Id == phone.Id);
            Phones.Insert(0, phone);
            Save();
        }

        public void Forget(string phoneId)
        {
            Phones.RemoveAll(p => p.Id == phoneId);
            Save();
        }
    }
}
