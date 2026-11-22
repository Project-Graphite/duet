using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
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
        public bool Disconnected;

        [ScriptIgnore]
        public string Token
        {
            get => Convert.ToBase64String(ProtectedData.Unprotect(Convert.FromBase64String(SealedToken), null, DataProtectionScope.CurrentUser));
            set => SealedToken = Convert.ToBase64String(ProtectedData.Protect(Convert.FromBase64String(value), null, DataProtectionScope.CurrentUser));
        }
    }

    sealed class Trust
    {
        static readonly string FilePath = Path.Combine(Log.DataDir, "trust.json");

        public string PcId = Guid.NewGuid().ToString("N");
        public List<PairedPhone> Phones = new List<PairedPhone>();

        public PairedPhone Phone => Phones.FirstOrDefault();

        public static Trust Load()
        {
            if (File.Exists(FilePath)) return new JavaScriptSerializer().Deserialize<Trust>(File.ReadAllText(FilePath, Encoding.UTF8));
            var trust = new Trust();
            trust.Save();
            return trust;
        }

        public void Save()
        {
            Directory.CreateDirectory(Log.DataDir);
            File.WriteAllText(FilePath, new JavaScriptSerializer().Serialize(this), Encoding.UTF8);
        }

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
