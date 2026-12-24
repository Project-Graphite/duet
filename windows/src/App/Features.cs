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
        public readonly string Short;
        public readonly Feature Lead;
        public readonly Func<FeatureAction> Primary;

        public RailPage(string title, string glyph, Feature[] features, Func<Page> create, string shortName = null, Feature lead = null, Func<FeatureAction> primary = null)
        {
            Title = title;
            Glyph = glyph;
            Features = features;
            Create = create;
            Short = shortName;
            Lead = lead;
            Primary = primary;
        }
    }

    sealed class Features
    {
        public readonly Feature[][] Groups;
        public readonly RailPage[] Tabs;
        public readonly RailPage[] PhonePages;
        public readonly RailPage Phone;
        public readonly HotkeysFeature Hotkeys;

        public Features(PhoneLink link, IPcScreenHost pcScreenHost = null, IPcAudioHost pcAudioHost = null, IMediaKeySink mediaKeys = null, ILinkOpener linkOpener = null, INowPlaying nowPlaying = null, int stagehandPort = 0)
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
            LockFeature lockPc;
            PcRemoteFeature pcRemote;
            StagehandFeature stagehand = null;
            BeaconFeature beacon;
            AppsFeature apps;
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
                        () => audio != null && audio.State != StreamState.Idle, on => stagehand.View(on)),
                    audio = new AudioFeature(link, wireless, () => scrcpy?.Running == true || scrcpy?.Starting == true),
                    media = new MediaFeature(link),
                    camera = new CameraFeature(link)
                },
                new Feature[]
                {
                    messages = new MessagesFeature(link),
                    calls = new CallsFeature(link, messages.Reply, number =>
                    {
                        messages.OpenNumber(number);
                        messages.RequestOpen();
                    })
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
                    apps = new AppsFeature(link, wireless, () => setup.RequestOpen()),
                    new BatteryFeature(link),
                    lockPc = new LockFeature(link),
                    pcRemote = new PcRemoteFeature(link, NativeMedia.Headless ? mediaKeys : new WindowsMediaKeys(), NativeMedia.Headless ? linkOpener : new ShellLinkOpener(),
                        NativeMedia.Headless ? nowPlaying : new WindowsNowPlaying(link.OnUi)),
                    stagehand = new StagehandFeature(link, NativeMedia.Headless ? stagehandPort : StagehandFeature.Port),
                    beacon = new BeaconFeature(link),
                    Hotkeys = new HotkeysFeature(link),
                    new UpdateFeature(link)
                }
            };
            Hotkeys.Bind(All, screen.Screenshot, screen.ToggleRecording);
            audio.Changed += pcScreen.OnPhoneAudioChanged;
            screen.Usb = scrcpy;
            RailPage Alone(string title, Feature feature) => new RailPage(title, feature.Glyph, new[] { feature }, () => (Page)feature.CreateView());
            RailPage Merged(string title, string shortName, string glyph, Feature primaryFeature, Func<FeatureAction> primary, params Feature[] parts) => new RailPage(title, glyph, parts, () => new ComposedPage(link, title, primary, primaryFeature, parts), shortName, primaryFeature, primary);
            link.Offer(new[]
            {
                new FeatureChoice("screen", "Phone screen", new Feature[] { screen, scrcpy }),
                new FeatureChoice("pcScreen", "PC screen", new Feature[] { pcScreen }),
                new FeatureChoice("audio", "Phone audio", new Feature[] { audio }),
                new FeatureChoice("media", "Phone media", new Feature[] { media }),
                new FeatureChoice("camera", "Camera", new Feature[] { camera }),
                new FeatureChoice("messages", "Messages", new Feature[] { messages }, PopupKind.Messages),
                new FeatureChoice("calls", "Calls", new Feature[] { calls }, PopupKind.Calls),
                new FeatureChoice("notifications", "Notifications", new Feature[] { notifications }, PopupKind.Banners),
                new FeatureChoice("photos", "Photos", new Feature[] { photos }, PopupKind.Screenshots),
                new FeatureChoice("files", "Files", new Feature[] { files }),
                new FeatureChoice("clipboard", "Clipboard", new Feature[] { clipboard }),
                new FeatureChoice("ring", "Find & lock", new Feature[] { ring, lockPc }, PopupKind.Ringing),
                new FeatureChoice("dnd", "Status and Do Not Disturb", new Feature[] { status }),
                new FeatureChoice("pcRemote", "PC media, Open on PC and Stagehand", new Feature[] { pcRemote, stagehand }),
                new FeatureChoice("agents", "Agents", new Feature[] { beacon }),
                new FeatureChoice("apps", "Apps", new Feature[] { apps })
            });
            Tabs = new[]
            {
                Alone("Messages", messages),
                Alone("Calls", calls),
                Alone("Notifications", notifications),
                Alone("Photos", photos),
                Alone("Files", files),
                Alone("Apps", apps)
            };
            PhonePages = new[]
            {
                Merged("Screens", "Screen", "Screen", screen, () => screen.MainAction, screen, scrcpy, pcScreen),
                Merged("Audio", "Sound", "Speaker", audio, () => audio.MainAction, audio, media),
                Merged("Camera", "Camera", "Camera", camera, () => camera.PageAction, camera),
                Phone = Merged("Phone", "Find phone", "Phone", ring, () => ring.PageAction, clipboard, status, ring, setup, info)
            };
        }

        public Feature[] All => Groups.SelectMany(group => group).ToArray();

        public Feature[] Included => All.Where(feature => feature.Included).ToArray();
    }
}
