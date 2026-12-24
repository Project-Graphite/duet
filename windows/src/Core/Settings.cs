using System.IO;

namespace Duet
{
    enum ConnectOver { Auto, WiFi, Bluetooth }

    sealed partial class Settings
    {
        static string FilePath => Path.Combine(Log.DataDir, "settings.json");

        public ConnectOver ConnectOver;
        public bool StopOnLock = true;
        public bool Away;
        public string AwayAddress = "";

        public static Settings Load()
        {
            var settings = Json.Load<Settings>(FilePath) ?? new Settings();
            if (!File.Exists(FilePath)) return settings;
            var saved = File.ReadAllText(FilePath);
            settings.Upgrade(saved);
            if (!saved.Contains("\"RelayUrl\"")) return settings;
            settings.Away = false;
            settings.Save();
            return settings;
        }

        partial void Upgrade(string saved);

        public void Save() => Json.Save(FilePath, this);
    }
}
