using System;
using System.IO;

namespace Duet
{
    enum ConnectOver { Auto, WiFi, Bluetooth }

    enum AudioOver { WiFiOrUsb, Bluetooth }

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
        public ConnectOver ConnectOver;
        public AudioOver AudioOver;

        public event Action Changed;

        public static Settings Load() => Json.Load<Settings>(FilePath) ?? new Settings();

        public void Save()
        {
            Json.Save(FilePath, this);
            Changed?.Invoke();
        }
    }
}
