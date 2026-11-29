using System.IO;

namespace Duet
{
    enum ConnectOver { Auto, WiFi, Bluetooth }

    sealed partial class Settings
    {
        public const string DefaultRelayUrl = "";
        static string FilePath => Path.Combine(Log.DataDir, "settings.json");

        public ConnectOver ConnectOver;
        public bool StopOnLock = true;
        public bool Away;
        public string RelayUrl = DefaultRelayUrl;

        public static Settings Load() => Json.Load<Settings>(FilePath) ?? new Settings();

        public void Save() => Json.Save(FilePath, this);
    }
}
