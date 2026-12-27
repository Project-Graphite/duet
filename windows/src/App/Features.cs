using System;
using System.ComponentModel;
using System.IO;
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

        public Features(PhoneLink link, IPcScreenHost pcScreenHost = null, IPcAudioHost pcAudioHost = null, IMediaKeySink mediaKeys = null, ILinkOpener linkOpener = null, INowPlaying nowPlaying = null)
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
            ModsFeature mods = null;
            BatteryFeature battery;
            AppsFeature apps;
            var wireless = new WirelessScrcpy(link);
            var browser = NativeMedia.Headless ? linkOpener : new ShellLinkOpener();
            Groups = new[]
            {
                new Feature[]
                {
                    status = new StatusFeature(link),
                    screen = new ScreenFeature(link, wireless),
                    pcScreen = new PcScreenFeature(link,
                        NativeMedia.Headless ? pcScreenHost : ServicePcScreenHost.Windows(new WindowsPcScreenHost()),
                        NativeMedia.Headless ? pcAudioHost : new WindowsPcAudioHost(),
                        () => audio != null && audio.State != StreamState.Idle, on => mods.View(on)),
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
                    battery = new BatteryFeature(link),
                    lockPc = new LockFeature(link),
                    pcRemote = new PcRemoteFeature(link, NativeMedia.Headless ? mediaKeys : new WindowsMediaKeys(), browser,
                        NativeMedia.Headless ? nowPlaying : new WindowsNowPlaying(link.OnUi)),
                    mods = new ModsFeature(link, new[]
                    {
                        new ModTopic("phone", "your phone's name and battery, and whether it is connected", battery, () => new { name = link.Phone?.Name, connected = link.IsConnected, over = link.IsConnected ? link.Route.Kind.ToString().ToLowerInvariant() : null, battery = battery.Level, charging = battery.Charging }),
                        new ModTopic("media", "what plays on your phone", media, () => media.Included && link.IsConnected && media.Present ? new { app = media.App, title = media.Track, artist = media.Artist, album = media.Album, playing = media.Playing } : null),
                        new ModTopic("pc-screen", "whether your phone looks at this PC's screen", pcScreen, () => new { viewing = pcScreen.Active })
                    }, new[]
                    {
                        new ModAct("open", "open a page in your browser", null, (mod, act) =>
                        {
                            try
                            {
                                browser.Open(act.Str("link"));
                                return null;
                            }
                            catch (Win32Exception)
                            {
                                return "This PC has no browser that opens it";
                            }
                        }),
                        new ModAct("phone.ring", "ring your phone", ring, (mod, act) =>
                        {
                            if (!ring.Ringing) ring.Ring();
                            return null;
                        }),
                        new ModAct("phone.send", "send a file to your phone when you say yes to it", files, (mod, act) =>
                        {
                            if (!File.Exists(act.Str("path"))) return "There is no such file";
                            files.SendFiles(new[] { act.Str("path") });
                            return null;
                        }) { Question = act => File.Exists(act.Str("path")) ? "Send " + Path.GetFileName(act.Str("path")) + " to " + link.Phone.Name + "?" : null },
                        new ModAct("phone.clip", "put a text on your phone's clipboard", clipboard, (mod, act) => string.IsNullOrEmpty(act.Str("text")) ? "There is no text" : clipboard.Pasted(act.Str("text")) ? null : "The text is too long")
                    }),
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
                new FeatureChoice("pcRemote", "PC media and Open on PC", new Feature[] { pcRemote }),
                new FeatureChoice("apps", "Apps", new Feature[] { apps })
            });
            Tabs = new[]
            {
                Alone("Messages", messages),
                Alone("Calls", calls),
                Alone("Notifications", notifications),
                Alone("Photos", photos),
                Alone("Files", files),
                Alone("Apps", apps),
                Alone("Mods", mods)
            };
            PhonePages = new[]
            {
                Merged("Screens", "Screen", "Screen", screen, () => screen.MainAction, screen, scrcpy, pcScreen),
                Merged("Audio", "Sound", "Speaker", audio, () => audio.MainAction, audio, media),
                Merged("Camera", "Camera", "Camera", camera, () => camera.PageAction, camera),
                Phone = Merged("Phone", "Ring phone", "Phone", ring, () => ring.PageAction, clipboard, status, ring, setup, info)
            };
        }

        public Feature[] All => Groups.SelectMany(group => group).ToArray();

        public Feature[] Included => All.Where(feature => feature.Included).ToArray();
    }
}
