using System;
using System.Linq;

namespace Duet
{
    sealed class RailPage
    {
        public readonly string Title;
        public readonly string Glyph;
        public readonly Feature[] Features;
        public readonly Func<Page> Create;

        public RailPage(string title, string glyph, Feature[] features, Func<Page> create)
        {
            Title = title;
            Glyph = glyph;
            Features = features;
            Create = create;
        }
    }

    sealed class Features
    {
        public readonly Feature[][] Groups;
        public readonly RailPage[][] Rail;

        public Features(PhoneLink link, IPcScreenHost pcScreenHost = null, IPcAudioHost pcAudioHost = null, IMediaKeySink mediaKeys = null, ILinkOpener linkOpener = null)
        {
            AudioFeature audio = null;
            PcScreenFeature pcScreen = null;
            ScreenFeature screen;
            ScrcpyFeature scrcpy = null;
            MediaFeature media;
            CameraFeature camera;
            MessagesFeature messages;
            CallsFeature calls;
            PhotosFeature photos;
            FilesFeature files;
            ClipboardFeature clipboard;
            NotificationsFeature notifications;
            RingFeature ring;
            InfoFeature info;
            SetupFeature setup;
            StatusFeature status;
            var wireless = new WirelessScrcpy(link);
            Groups = new[]
            {
                new Feature[]
                {
                    status = new StatusFeature(link),
                    screen = new ScreenFeature(link, wireless),
                    pcScreen = new PcScreenFeature(link,
                        NativeMedia.Headless ? pcScreenHost : ServicePcScreenHost.Windows(new WindowsPcScreenHost()),
                        NativeMedia.Headless ? pcAudioHost : new WindowsPcAudioHost(),
                        () => audio != null && audio.State != StreamState.Idle),
                    audio = new AudioFeature(link, wireless, () => scrcpy?.Running == true || scrcpy?.Starting == true),
                    media = new MediaFeature(link),
                    camera = new CameraFeature(link)
                },
                new Feature[]
                {
                    messages = new MessagesFeature(link),
                    calls = new CallsFeature(link)
                },
                new Feature[]
                {
                    photos = new PhotosFeature(link),
                    files = new FilesFeature(link),
                    clipboard = new ClipboardFeature(link),
                    notifications = new NotificationsFeature(link),
                    ring = new RingFeature(link)
                },
                new Feature[]
                {
                    info = new InfoFeature(link),
                    scrcpy = new ScrcpyFeature(link, wireless),
                    setup = new SetupFeature(link),
                    new BatteryFeature(link),
                    new LockFeature(link),
                    new PcRemoteFeature(link, NativeMedia.Headless ? mediaKeys : new WindowsMediaKeys(), NativeMedia.Headless ? linkOpener : new ShellLinkOpener()),
                    new BeaconFeature(link),
                    new UpdateFeature(link)
                }
            };
            audio.Changed += pcScreen.OnPhoneAudioChanged;
            screen.Usb = scrcpy;
            RailPage Alone(string title, Feature feature) => new RailPage(title, feature.Glyph, new[] { feature }, () => (Page)feature.CreateView());
            RailPage Merged(string title, string glyph, Feature primaryFeature, Func<FeatureAction> primary, params Feature[] parts) => new RailPage(title, glyph, parts, () => new ComposedPage(link, title, primary, primaryFeature, parts));
            Rail = new[]
            {
                new[]
                {
                    Merged("Screens", "Screen", screen, () => screen.MainAction, screen, scrcpy, pcScreen),
                    Merged("Audio", "Speaker", audio, () => audio.MainAction, audio, media),
                    Merged("Camera", "Camera", camera, () => camera.PageAction, camera)
                },
                new[]
                {
                    Alone("Messages", messages),
                    Alone("Calls", calls),
                    Alone("Notifications", notifications)
                },
                new[]
                {
                    Alone("Photos", photos),
                    Alone("Files", files),
                    Merged("Phone", "Phone", ring, () => ring.PageAction, clipboard, status, ring, setup, info)
                }
            };
        }

        public Feature[] All => Groups.SelectMany(group => group).ToArray();
    }
}
