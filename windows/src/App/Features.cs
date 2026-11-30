using System.Linq;

namespace Duet
{
    sealed class Features
    {
        public readonly Feature[][] Groups;

        public Features(PhoneLink link, IPcScreenHost pcScreenHost = null, IPcAudioHost pcAudioHost = null, IMediaKeySink mediaKeys = null, ILinkOpener linkOpener = null)
        {
            AudioFeature audio = null;
            PcScreenFeature pcScreen = null;
            Groups = new[]
            {
                new Feature[]
                {
                    new StatusFeature(link),
                    new ScreenFeature(link),
                    pcScreen = new PcScreenFeature(link,
                        NativeMedia.Headless ? pcScreenHost : ServicePcScreenHost.Windows(new WindowsPcScreenHost()),
                        NativeMedia.Headless ? pcAudioHost : new WindowsPcAudioHost(),
                        () => audio != null && audio.State != StreamState.Idle),
                    audio = new AudioFeature(link),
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
                    new PcRemoteFeature(link, NativeMedia.Headless ? mediaKeys : new WindowsMediaKeys(), NativeMedia.Headless ? linkOpener : new ShellLinkOpener()),
                    new BeaconFeature(link),
                    new UpdateFeature(link)
                }
            };
            audio.Changed += pcScreen.OnPhoneAudioChanged;
        }

        public Feature[] All => Groups.SelectMany(group => group).ToArray();
    }
}
