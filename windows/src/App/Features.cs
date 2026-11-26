namespace Duet
{
    sealed class Features
    {
        public readonly BatteryFeature Battery;
        public readonly NotificationsFeature Notifications;
        public readonly StreamingFeature Streaming;
        public readonly RingFeature Ring;
        public readonly ClipboardFeature Clipboard;
        public readonly FilesFeature Files;
        public readonly CameraFeature Camera;

        public Features(PhoneLink link)
        {
            Battery = new BatteryFeature(link);
            Notifications = new NotificationsFeature(link);
            Streaming = new StreamingFeature(link);
            Ring = new RingFeature(link);
            Clipboard = new ClipboardFeature(link);
            Files = new FilesFeature(link);
            Camera = new CameraFeature(link);
        }

        public Feature[] All => new Feature[] { Battery, Notifications, Streaming, Ring, Clipboard, Files, Camera };

        public Feature[][] TrayGroups => new[] { new Feature[] { Streaming }, new Feature[] { Ring, Clipboard, Files } };
    }
}
