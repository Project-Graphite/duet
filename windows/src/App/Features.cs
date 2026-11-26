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
                    new CameraFeature(link),
                    new ScrcpyFeature(link)
                },
                new Feature[]
                {
                    new FilesFeature(link),
                    new ClipboardFeature(link),
                    new RingFeature(link)
                },
                new Feature[]
                {
                    new NotificationsFeature(link),
                    new SetupFeature(link),
                    new BatteryFeature(link)
                }
            };
        }

        public Feature[] All => Groups.SelectMany(group => group).ToArray();
    }
}
