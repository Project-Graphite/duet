using System;
using System.Collections.Generic;
using System.Linq;

namespace Duet
{
    sealed class ScreenFeature : Feature
    {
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
            Tuple.Create("F11", "Full screen")
        };

        public static readonly string Shortcuts = string.Join(" · ", ShortcutList.Select(shortcut => shortcut.Item1 + ": " + shortcut.Item2.ToLowerInvariant()));

        static readonly Dictionary<int, string> EditingKeys = new Dictionary<int, string>
        {
            [0x0D] = "enter", [0x08] = "backspace", [0x2E] = "delete", [0x09] = "tab", [0x1B] = "escape",
            [0x25] = "left", [0x27] = "right", [0x26] = "up", [0x28] = "down"
        };

        static readonly Dictionary<int, string> ControlShortcuts = new Dictionary<int, string>
        {
            ['H'] = "home", ['R'] = "recents", ['N'] = "notifications", ['L'] = "lock", ['P'] = "wake", ['B'] = "back"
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
                stream.SetControl(link.Grants.Accessibility);
                Notify();
            };
        }

        public StreamState State { get; private set; }
        public string Error { get; private set; }
        public string Waiting { get; private set; }
        public bool Control => stream != null && stream.Control;
        public NativeMedia.Latency? Latency => stream?.Latency;
        public override bool HoldsRoute => State != StreamState.Idle;

        public override string Title => "Screen";
        public override bool Active => State == StreamState.On;

        public override string Status => !Link.IsConnected ? null
            : State == StreamState.On ? (Control ? "On screen in a window. You can use the phone from it." : "On screen in a window. Control is off.")
            : State == StreamState.Connecting ? StreamText.Waiting(Waiting)
            : Link.OverBluetooth ? "Needs Wi-Fi. Your phone is connected over Bluetooth."
            : StreamText.Problem(Error) ?? "Ready to show your phone's screen in a window here.";

        public override IEnumerable<FeatureAction> TrayItems()
        {
            if (!Link.IsConnected || (State == StreamState.Idle && Link.OverBluetooth)) yield break;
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

        public void Start()
        {
            if (!Link.IsConnected || State != StreamState.Idle) return;
            toasted = null;
            if (Link.OverBluetooth)
            {
                phoneAsked = false;
                Set(StreamState.Idle, "needs-wifi");
                ShowToast("Showing the screen needs Wi-Fi", Link.Phone.Name + " is connected over Bluetooth. Connect both to the same Wi-Fi, or mirror over a USB cable.");
                return;
            }
            if (!NativeMedia.Usable)
            {
                phoneAsked = false;
                Set(StreamState.Idle, "unavailable");
                ShowToast("Could not show your phone's screen", NativeMedia.UnusableMessage);
                return;
            }
            var opening = new ScreenStream(this, Link.Phone.Name, phoneAsked);
            phoneAsked = false;
            stream = opening;
            Set(StreamState.Connecting, null);
            opening.Channel = Link.OpenStream("screen", new Dictionary<string, object> { ["maxSize"] = 1920, ["fps"] = 60, ["bitrate"] = 8000000, ["control"] = true }, opening);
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
            if (reason == "tap") ShowToast("Tap Duet on " + Link.Phone.Name, "Tap the notification on the phone to show its screen here.");
            else if (reason == "consent") ShowToast("Allow screen sharing on " + Link.Phone.Name, "Start sharing in the dialog on the phone.");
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
            ShowToast("Could not show your phone's screen", problem);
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
            if (explanation != null) ShowToast("Showing the screen stopped", explanation);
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

            string Title => control ? phoneName + " · " + Shortcuts : phoneName + " · Control is off: turn on Duet's accessibility service on the phone, or set up Hands-free extras in Duet's settings.";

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
                if (result >= 0) lock (gate) video = created;
                feature.Link.OnUi(() => feature.OnReady(this, result < 0 ? "Windows couldn't open the mirror window (0x" + result.ToString("X8") + ")." : null));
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
                        feature.Link.OnUi(() => feature.ShowToast("Control from this PC is off", "Open Hands-free extras in Duet and set it up once with a USB cable, or turn on Duet control in Accessibility settings on " + phoneName + "."));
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
