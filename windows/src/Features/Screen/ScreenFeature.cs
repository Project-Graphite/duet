using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;

namespace Duet
{
    partial class Settings
    {
        public string ScreenFps = "auto";
        public string ScreenQuality = "balanced";
        public string ScreenSize = "1920";
    }

    sealed class ScreenFeature : Feature
    {
        static readonly Dictionary<string, int> BaseBitrates = new Dictionary<string, int> { ["1280"] = 4000000, ["1920"] = 8000000, ["2560"] = 14000000, ["native"] = 20000000 };

        [StructLayout(LayoutKind.Sequential)]
        struct CursorPoint
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct MonitorDetails
        {
            public int Size;
            public int MonitorLeft, MonitorTop, MonitorRight, MonitorBottom;
            public int WorkLeft, WorkTop, WorkRight, WorkBottom;
            public uint Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string Device;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DisplayMode
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string DeviceName;
            public short SpecVersion, DriverVersion, Size, DriverExtra;
            public int Fields, PositionX, PositionY, Orientation, FixedOutput;
            public short Color, Duplex, YResolution, TTOption, Collate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string FormName;
            public short LogPixels;
            public int BitsPerPel, PelsWidth, PelsHeight, DisplayFlags, DisplayFrequency;
            public int IcmMethod, IcmIntent, MediaType, DitherType, Reserved1, Reserved2, PanningWidth, PanningHeight;
        }

        [DllImport("user32.dll")]
        static extern bool GetCursorPos(out CursorPoint point);

        [DllImport("user32.dll")]
        static extern IntPtr MonitorFromPoint(CursorPoint point, uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorDetails details);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool EnumDisplaySettings(string device, int mode, ref DisplayMode settings);

        static int MonitorRefresh()
        {
            GetCursorPos(out var cursor);
            var details = new MonitorDetails { Size = Marshal.SizeOf(typeof(MonitorDetails)) };
            var mode = new DisplayMode { Size = (short)Marshal.SizeOf(typeof(DisplayMode)) };
            return GetMonitorInfo(MonitorFromPoint(cursor, 1), ref details) && EnumDisplaySettings(details.Device, -1, ref mode) && mode.DisplayFrequency > 1 ? mode.DisplayFrequency : 60;
        }

        public int RequestedFps => Link.Settings.ScreenFps == "auto" ? Math.Min(120, Math.Max(30, MonitorRefresh())) : int.Parse(Link.Settings.ScreenFps);

        int RequestedBitrate => Math.Max(1000000, Math.Min(50000000, (int)(BaseBitrates[Link.Settings.ScreenSize] * Math.Max(0.5, RequestedFps / 60.0) * StreamQuality.Scale[Link.Settings.ScreenQuality])));

        static object Stored(string value) => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number.ToString(CultureInfo.InvariantCulture) == value ? (object)number : value;

        public static readonly Tuple<string, string>[] ShortcutList =
        {
            Tuple.Create("Click", "Tap"),
            Tuple.Create("Drag", "Swipe"),
            Tuple.Create("Wheel", "Scroll"),
            Tuple.Create("Right-click", "Back"),
            Tuple.Create("Middle-click", "Home"),
            Tuple.Create("Ctrl+H", "Home"),
            Tuple.Create("Ctrl+R", "Recent apps"),
            Tuple.Create("Ctrl+N", "Notifications"),
            Tuple.Create("Ctrl+L", "Lock"),
            Tuple.Create("Ctrl+P", "Wake"),
            Tuple.Create("Ctrl+B", "Back"),
            Tuple.Create("Ctrl+C", "Copy"),
            Tuple.Create("Ctrl+X", "Cut"),
            Tuple.Create("Ctrl+V", "Paste"),
            Tuple.Create("F11", "Full screen")
        };

        public static readonly string Shortcuts = "Right-click: back · Middle-click: home · F11: full screen";

        static readonly Dictionary<int, string> EditingKeys = new Dictionary<int, string>
        {
            [0x0D] = "enter", [0x08] = "backspace", [0x2E] = "delete", [0x09] = "tab", [0x1B] = "escape",
            [0x25] = "left", [0x27] = "right", [0x26] = "up", [0x28] = "down"
        };

        static readonly Dictionary<int, string> ControlShortcuts = new Dictionary<int, string>
        {
            ['H'] = "home", ['R'] = "recents", ['N'] = "notifications", ['L'] = "lock", ['P'] = "wake", ['B'] = "back", ['C'] = "copy", ['X'] = "cut"
        };

        static uint Chord(uint modifiers) => modifiers & (NativeMedia.ModifierControl | NativeMedia.ModifierAlt);

        ScreenStream stream;
        bool phoneAsked;
        string toasted;

        public ScreenFeature(PhoneLink link) : base(link)
        {
            link.On("screenRequest", message =>
            {
                if (!message.Bool("on")) Stop();
                else if (State == StreamState.Idle)
                {
                    phoneAsked = true;
                    Start();
                }
            });
            link.Connected += () =>
            {
                Error = null;
                SendState();
                Notify();
            };
            link.SessionEnding += Stop;
            link.PcAway += Stop;
            link.GrantsChanged += () =>
            {
                if (stream == null || link.Grants == null) return;
                stream.SetControl(link.Grants.Accessibility && !link.BankingControlBlocked);
                Notify();
            };
            Fps = link.Share("screen.fps", value => (value is string auto && auto == "auto") || (value is int fps && (fps == 30 || fps == 60 || fps == 90 || fps == 120)), () => Stored(link.Settings.ScreenFps), value => Restart(() => link.Settings.ScreenFps = value.ToString()));
            Quality = link.Share("screen.quality", value => value is string quality && StreamQuality.Scale.ContainsKey(quality), () => link.Settings.ScreenQuality, value => Restart(() => link.Settings.ScreenQuality = (string)value));
            Size = link.Share("screen.size", value => (value is string native && native == "native") || (value is int size && (size == 1280 || size == 1920 || size == 2560)), () => Stored(link.Settings.ScreenSize), value => Restart(() => link.Settings.ScreenSize = value.ToString()));
            if (!Fps.Valid) link.Settings.ScreenFps = "auto";
            if (!Quality.Valid) link.Settings.ScreenQuality = "balanced";
            if (!Size.Valid) link.Settings.ScreenSize = "1920";
        }

        public SharedSetting Fps { get; }
        public SharedSetting Quality { get; }
        public SharedSetting Size { get; }
        public int? DisplayRefresh { get; private set; }
        public int? ActualFps { get; private set; }

        void Restart(Action change)
        {
            change();
            Link.Settings.Save();
            if (State != StreamState.On) return;
            Stop();
            Start();
        }

        public StreamState State { get; private set; }
        public string Error { get; private set; }
        public string Waiting { get; private set; }
        public bool Control => stream != null && stream.Control;
        public NativeMedia.Latency? Latency => stream?.Latency;
        public override bool HoldsRoute => State != StreamState.Idle;

        public override string Title => "Screen";
        public override string Glyph => "Screen";
        public override bool Active => State == StreamState.On;

        public override string Status => !Link.IsConnected ? null
            : Link.OverRelay ? LinkText.NeedsLocal
            : State == StreamState.On ? (Control ? "On" : "On · control off")
            : State == StreamState.Connecting ? StreamText.Waiting(Waiting)
            : Link.OverBluetooth ? "Needs Wi-Fi"
            : StreamText.Problem(Error) ?? "Ready";

        public override IEnumerable<FeatureAction> TrayItems()
        {
            if (!Link.IsConnected || Link.OverRelay || (State == StreamState.Idle && Link.OverBluetooth)) yield break;
            yield return State == StreamState.Idle ? new FeatureAction("Show screen", Start) : new FeatureAction(State == StreamState.On ? "Stop screen" : "Cancel screen", Stop);
        }

        public override System.Windows.FrameworkElement CreateView() => new ScreenView(Link, this);

        void SendState()
        {
            var message = Json.Message("screenState", "state", State.ToString().ToLowerInvariant());
            if (Error != null) message["error"] = Error;
            Link.Send(message);
        }

        void Set(StreamState state, string error)
        {
            State = state;
            Error = error;
            Waiting = null;
            SendState();
            Notify();
        }

        public override FeatureAction Quick => Link.OverRelay ? null : new FeatureAction("Show phone screen", Start);

        public void Start()
        {
            if (!Link.IsConnected || State != StreamState.Idle) return;
            if (Link.OverRelay)
            {
                phoneAsked = false;
                Set(StreamState.Idle, "needs-wifi");
                return;
            }
            toasted = null;
            ClearResult();
            if (Link.OverBluetooth)
            {
                phoneAsked = false;
                Set(StreamState.Idle, "needs-wifi");
                ReportError("Showing the screen needs Wi-Fi", Link.Phone.Name + " is connected over Bluetooth. Connect both to the same Wi-Fi, or mirror over a USB cable.");
                return;
            }
            if (!NativeMedia.Usable)
            {
                phoneAsked = false;
                Set(StreamState.Idle, "unavailable");
                ReportError("Could not show your phone's screen", NativeMedia.UnusableMessage);
                return;
            }
            var opening = new ScreenStream(this, Link.Phone.Name, phoneAsked);
            phoneAsked = false;
            stream = opening;
            Set(StreamState.Connecting, null);
            opening.Channel = Link.OpenStream("screen", new Dictionary<string, object> { ["maxSize"] = Link.Settings.ScreenSize == "native" ? 8192 : int.Parse(Link.Settings.ScreenSize), ["fps"] = RequestedFps, ["bitrate"] = RequestedBitrate, ["control"] = true }, opening);
        }

        public void Stop()
        {
            phoneAsked = false;
            var closing = stream;
            stream = null;
            closing?.Channel?.Close("stopped-on-pc");
            if (State != StreamState.Idle) Set(StreamState.Idle, null);
        }

        void OnPending(ScreenStream from, string reason)
        {
            if (from != stream) return;
            Waiting = reason;
            Notify();
            if (reason == toasted) return;
            toasted = reason;
            if (reason == "tap") ShowToast(PopupKind.Errors, "Tap Duet on " + Link.Phone.Name, "Tap the notification on the phone to show its screen here.");
            else if (reason == "consent") ShowToast(PopupKind.Errors, "Allow screen sharing on " + Link.Phone.Name, "Start sharing in the dialog on the phone.");
        }

        void OnReady(ScreenStream from, string problem)
        {
            if (from != stream) return;
            if (problem == null)
            {
                Set(StreamState.On, null);
                return;
            }
            stream = null;
            from.Channel.Close("window-failed");
            Set(StreamState.Idle, "unavailable");
            ReportError("Could not show your phone's screen", problem);
        }

        void OnEnded(ScreenStream from, string reason)
        {
            if (from != stream) return;
            stream = null;
            Set(StreamState.Idle, from.Failure != null ? "unavailable" : StreamErrors.For(reason));
            var explanation = from.Failure ?? (reason == "declined" ? "Sharing was declined on the phone."
                : reason == "timeout" ? "Nobody allowed sharing on the phone in time."
                : reason == "capture-lost" ? "The phone stopped sharing its screen."
                : reason == "connection-lost" || reason == "protocol-error" ? "The connection to the phone dropped."
                : reason == "busy" || reason == "unavailable" ? "The phone can't share its screen right now."
                : null);
            if (explanation != null) ReportError("Showing the screen stopped", explanation);
        }

        public override void Shutdown() => stream?.Channel?.Close("stopped-on-pc");

        sealed class ScreenStream : IStreamReceiver
        {
            readonly ScreenFeature feature;
            readonly string phoneName;
            readonly bool inactive;
            readonly object gate = new object();
            readonly NativeMedia.VideoCallback callback;
            IntPtr video;
            MirrorDrop drop;
            bool pointerDown;
            bool controlExplained;
            char highSurrogate;
            volatile bool control;
            public StreamChannel Channel;
            public volatile string Failure;

            public ScreenStream(ScreenFeature feature, string phoneName, bool inactive)
            {
                this.feature = feature;
                this.phoneName = phoneName;
                this.inactive = inactive;
                callback = OnWindow;
            }

            public bool Control => control;

            public NativeMedia.Latency? Latency
            {
                get
                {
                    lock (gate) return video != IntPtr.Zero && NativeMedia.DuetVideoGetLatency(video, out var latency) >= 0 ? latency : (NativeMedia.Latency?)null;
                }
            }

            string Title => control ? phoneName + " · " + Shortcuts : phoneName + " · Control is off";

            public void SetControl(bool enabled)
            {
                control = enabled;
                lock (gate)
                {
                    if (video != IntPtr.Zero) NativeMedia.DuetVideoSetTitle(video, Title);
                }
            }

            public void Pending(string reason) => feature.Link.OnUi(() => feature.OnPending(this, reason));

            public void Ready(Dictionary<string, object> parameters)
            {
                control = parameters.Bool("control");
                var flags = NativeMedia.Headless ? NativeMedia.VideoHidden : inactive ? NativeMedia.VideoShowInactive : 0;
                var result = NativeMedia.DuetVideoCreate(Title, parameters.Int("width") ?? 0, parameters.Int("height") ?? 0, flags, callback, IntPtr.Zero, out var created);
                if (result >= 0)
                {
                    lock (gate)
                    {
                        video = created;
                        drop = new MirrorDrop(NativeMedia.DuetVideoGetWindow(created), paths => feature.Link.OnUi(() => feature.Link.DropFiles(paths)));
                    }
                }
                var refresh = parameters.Int("displayRefresh");
                var fps = parameters.Int("fps");
                feature.Link.OnUi(() =>
                {
                    feature.DisplayRefresh = refresh;
                    feature.ActualFps = fps;
                    feature.OnReady(this, result < 0 ? "Windows couldn't open the mirror window (0x" + result.ToString("X8") + ")." : null);
                });
            }

            public void Packet(PacketFlags flags, long pts, byte[] payload)
            {
                int result;
                lock (gate)
                {
                    if (video == IntPtr.Zero) return;
                    result = NativeMedia.DuetVideoPush(video, (byte)(flags & (PacketFlags.Config | PacketFlags.KeyFrame)), pts, payload, (uint)payload.Length);
                }
                if (result >= 0 || Failure != null) return;
                Log.Write("screen: the mirror window stopped taking the picture (0x" + result.ToString("X8") + ")");
                Failure = "Windows stopped showing the picture (0x" + result.ToString("X8") + "). Try again; restarting the PC helps if it keeps happening.";
                Channel.Close("window-failed");
            }

            public void Ended(string reason)
            {
                IntPtr closing;
                lock (gate)
                {
                    closing = video;
                    video = IntPtr.Zero;
                    drop?.Dispose();
                    drop = null;
                }
                if (closing != IntPtr.Zero) NativeMedia.DuetVideoDestroy(closing);
                feature.Link.OnUi(() => feature.OnEnded(this, reason));
            }

            void OnWindow(IntPtr context, ref NativeMedia.VideoEvent videoEvent)
            {
                if (videoEvent.Kind == NativeMedia.VideoClose)
                {
                    feature.Link.OnUi(() => { if (feature.stream == this) feature.Stop(); });
                    return;
                }
                if (videoEvent.Kind == NativeMedia.VideoKeyFrameNeeded)
                {
                    Channel?.Send(Json.Message("keyframe"));
                    return;
                }
                if (!control)
                {
                    if (videoEvent.Kind == NativeMedia.VideoPointerDown && !controlExplained)
                    {
                        controlExplained = true;
                        feature.Link.OnUi(() => feature.ReportError("Control from this PC is off", feature.Link.BankingControlBlocked
                            ? "Set up Hands-free extras, or turn Safe for banking apps off."
                            : "Open Hands-free extras in Duet and set it up once with a USB cable, or turn on Duet control in Accessibility settings on " + phoneName + "."));
                    }
                    return;
                }
                var x = Math.Round(videoEvent.X, 4);
                var y = Math.Round(videoEvent.Y, 4);
                switch (videoEvent.Kind)
                {
                    case NativeMedia.VideoPointerDown when videoEvent.Code == NativeMedia.PointerLeft:
                        pointerDown = true;
                        Channel?.Send(Json.Message("pointer", "action", "down", "x", x, "y", y));
                        break;
                    case NativeMedia.VideoPointerDown when videoEvent.Code == NativeMedia.PointerRight:
                        Channel?.Send(Json.Message("key", "key", "back"));
                        break;
                    case NativeMedia.VideoPointerDown when videoEvent.Code == NativeMedia.PointerMiddle:
                        Channel?.Send(Json.Message("key", "key", "home"));
                        break;
                    case NativeMedia.VideoPointerMove when pointerDown:
                        Channel?.Send(Json.Message("pointer", "action", "move", "x", x, "y", y));
                        break;
                    case NativeMedia.VideoPointerUp when pointerDown && videoEvent.Code == NativeMedia.PointerLeft:
                        pointerDown = false;
                        Channel?.Send(Json.Message("pointer", "action", "up", "x", x, "y", y));
                        break;
                    case NativeMedia.VideoPointerCancel when pointerDown:
                        pointerDown = false;
                        Channel?.Send(Json.Message("pointer", "action", "cancel", "x", x, "y", y));
                        break;
                    case NativeMedia.VideoWheel:
                        Channel?.Send(Json.Message("scroll", "x", x, "y", y, "dx", 0, "dy", Math.Round(videoEvent.Code / 120.0, 2)));
                        break;
                    case NativeMedia.VideoHorizontalWheel:
                        Channel?.Send(Json.Message("scroll", "x", x, "y", y, "dx", Math.Round(videoEvent.Code / 120.0, 2), "dy", 0));
                        break;
                    case NativeMedia.VideoKeyDown when Chord(videoEvent.Modifiers) == NativeMedia.ModifierControl && videoEvent.Code == 'V':
                        feature.Link.OnUi(() =>
                        {
                            feature.Link.RequestPaste();
                            Channel?.Send(Json.Message("key", "key", "paste"));
                        });
                        break;
                    case NativeMedia.VideoKeyDown when Chord(videoEvent.Modifiers) == NativeMedia.ModifierControl && ControlShortcuts.TryGetValue(videoEvent.Code, out var shortcut):
                        Channel?.Send(Json.Message("key", "key", shortcut));
                        break;
                    case NativeMedia.VideoKeyDown when Chord(videoEvent.Modifiers) == 0 && EditingKeys.TryGetValue(videoEvent.Code, out var key):
                        Channel?.Send(Json.Message("key", "key", key));
                        break;
                    case NativeMedia.VideoCharacter when char.IsHighSurrogate((char)videoEvent.Code):
                        highSurrogate = (char)videoEvent.Code;
                        break;
                    case NativeMedia.VideoCharacter:
                        Channel?.Send(Json.Message("text", "value", char.IsLowSurrogate((char)videoEvent.Code) ? new string(new[] { highSurrogate, (char)videoEvent.Code }) : ((char)videoEvent.Code).ToString()));
                        break;
                }
            }
        }
    }
}
