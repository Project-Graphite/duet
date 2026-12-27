using System.IO;
using System.Linq;
using System.Reflection;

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
            if (!saved.Contains("\"RelayUrl\"")) return settings;
            settings.Away = false;
            settings.Save();
            return settings;
        }

        public void Save() => Json.Save(FilePath, typeof(Settings).GetFields(BindingFlags.Public | BindingFlags.Instance).Where(field => field.GetValue(this) != null).ToDictionary(field => field.Name, field => field.GetValue(this)));
    }
}
