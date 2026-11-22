using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace Duet
{
    sealed class Settings
    {
        static readonly string FilePath = Path.Combine(Log.DataDir, "settings.json");

        public int VideoBitrateMbps = 16;
        public int FrameRateLimit;
        public int MaxSize;
        public bool TurnScreenOff = true;
        public int AudioDelayMs = 100;
        public bool StopOnLock = true;
        public bool MirrorNotifications = true;

        public event Action Changed;

        public static Settings Load() =>
            File.Exists(FilePath) ? new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(FilePath, Encoding.UTF8)) : new Settings();

        public void Save()
        {
            Directory.CreateDirectory(Log.DataDir);
            File.WriteAllText(FilePath, new JavaScriptSerializer().Serialize(this), Encoding.UTF8);
            Changed?.Invoke();
        }
    }
}
