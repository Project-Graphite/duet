using System.Linq;

namespace Duet
{
    sealed class Features
    {
        public readonly Feature[][] Groups;

        public Features(PhoneLink link)
        {
            Groups = new[]
            {
                new Feature[]
                {
                    new ScreenFeature(link),
                    new AudioFeature(link),
                    new CameraFeature(link)
                },
                new Feature[]
                {
                    new FilesFeature(link),
                    new ClipboardFeature(link),
                    new NotificationsFeature(link),
                    new RingFeature(link)
                },
                new Feature[]
                {
                    new InfoFeature(link),
                    new ScrcpyFeature(link),
                    new SetupFeature(link),
                    new BatteryFeature(link),
                    new LockFeature(link),
                    new BeaconFeature(link),
                    new UpdateFeature(link)
                }
            };
        }

        public Feature[] All => Groups.SelectMany(group => group).ToArray();
    }
}
