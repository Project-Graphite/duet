using System.Linq;

namespace Duet
{
    sealed class Features
    {
        public readonly Feature[][] Groups;

        public Features(PhoneLink link, IPcScreenHost pcScreenHost = null)
        {
            Groups = new[]
            {
                new Feature[]
                {
                    new StatusFeature(link),
                    new ScreenFeature(link),
                    new PcScreenFeature(link, NativeMedia.Headless ? pcScreenHost : ServicePcScreenHost.Windows(new WindowsPcScreenHost())),
                    new AudioFeature(link),
                    new MediaFeature(link),
                    new CameraFeature(link)
                },
                new Feature[]
                {
                    new MessagesFeature(link),
                    new CallsFeature(link)
                },
                new Feature[]
                {
                    new PhotosFeature(link),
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
