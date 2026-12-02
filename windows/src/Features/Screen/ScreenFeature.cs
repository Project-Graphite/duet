using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace Duet
{
    partial class Settings
    {
        public string ScreenMethod = "duet";
        public string ScreenFps = "auto";
        public string ScreenQuality = "balanced";
        public string ScreenSize = "1920";
        public bool ScreenUsb;
    }

    sealed class ScreenFeature : Feature
    {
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

        int RequestedBitrate => StreamQuality.Bitrate(Link.Settings.ScreenSize, RequestedFps, Link.Settings.ScreenQuality);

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

        readonly ScrcpyProcess wirelessEngine;
        ScreenStream stream;
        int wirelessAttempt;
        TaskCompletionSource<Dictionary<string, object>> wirelessReply;
        Task wirelessDisconnect = Task.CompletedTask;
        string wirelessSerial;
        string wirelessId;
        Task wirelessConnect = Task.CompletedTask;
        bool wirelessRequested;
        bool phoneAsked;
        string toasted;

        public ScreenFeature(PhoneLink link) : base(link)
        {
            wirelessEngine = new ScrcpyProcess(link.OnUi);
            link.On("screenRequest", message =>
            {
                if (!message.Bool("on")) Stop();
                else if (State == StreamState.Idle)
                {
                    LeaveUsb();
                    phoneAsked = true;
                    Start();
                }
            });
            link.On("wirelessDebuggingState", message =>
            {
                if (wirelessId != null && message.Str("id") == wirelessId) wirelessReply?.TrySetResult(message);
            });
            link.Connected += () =>
            {
                Error = null;
                SendState();
                Notify();
            };
            link.SessionEnding += Stop;
            link.SessionClosed += () =>
            {
                if (wirelessRequested || wirelessSerial != null || wirelessEngine.Running || (State != StreamState.Idle && stream == null)) Stop();
            };
            link.PcAway += Stop;
            link.GrantsChanged += () =>
            {
                if (stream != null && link.Grants != null) stream.SetControl(link.Grants.Accessibility && !link.BankingControlBlocked);
                Notify();
            };
            Method = link.Share("screen.method", value => value is string method && (method == "duet" || (method == "scrcpy" && CanUseScrcpy)), () => link.Settings.ScreenMethod, value => Restart(() =>
            {
                link.Settings.ScreenMethod = (string)value;
                LeaveUsb();
            }, whileConnecting: true));
            Fps = link.Share("screen.fps", StreamQuality.AcceptsFps, () => StreamQuality.Stored(link.Settings.ScreenFps), value => Restart(() => link.Settings.ScreenFps = value.ToString()));
            Quality = link.Share("screen.quality", value => value is string quality && StreamQuality.Scale.ContainsKey(quality), () => link.Settings.ScreenQuality, value => Restart(() => link.Settings.ScreenQuality = (string)value));
            Size = link.Share("screen.size", StreamQuality.AcceptsSize, () => StreamQuality.Stored(link.Settings.ScreenSize), value => Restart(() => link.Settings.ScreenSize = value.ToString()));
            if (link.Settings.ScreenMethod != "duet" && link.Settings.ScreenMethod != "scrcpy") link.Settings.ScreenMethod = "duet";
            if (!Fps.Valid) link.Settings.ScreenFps = "auto";
            if (!Quality.Valid) link.Settings.ScreenQuality = "balanced";
            if (!Size.Valid) link.Settings.ScreenSize = "1920";
        }

        public SharedSetting Method { get; }
        public SharedSetting Fps { get; }
        public SharedSetting Quality { get; }
        public SharedSetting Size { get; }
        public int? DisplayRefresh { get; private set; }
        public int? ActualFps { get; private set; }
        IUsbMirror usb;

        public IUsbMirror Usb
        {
            get => usb;
            set
            {
                usb = value;
                usb.Changed += Notify;
            }
        }
        public bool UsingUsb => Usb.Chosen;
        public bool UsingScrcpy => Link.Settings.ScreenMethod == "scrcpy";
        public bool CanUseUsb => Usb.Available;
        public string Choice => UsingUsb ? "usb" : Link.Settings.ScreenMethod;

        public string ChoiceProblem => Link.Settings.ScreenUsb && !Usb.Available ? LinkText.NeedsLocal + " for scrcpy (USB)."
            : Choice == "scrcpy" ? ScrcpyUnavailableReason
            : null;

        void LeaveUsb()
        {
            if (!Link.Settings.ScreenUsb) return;
            Usb.Stop();
            Link.Settings.ScreenUsb = false;
            Link.Settings.Save();
            Notify();
        }

        public bool ChooseMethod(string choice)
        {
            if (choice == "usb")
            {
                if (!CanUseUsb || UsingUsb) return false;
                Stop();
                Link.Settings.ScreenUsb = true;
                Link.Settings.Save();
                Notify();
                return true;
            }
            if (choice == "scrcpy" && !CanUseScrcpy) return false;
            LeaveUsb();
            return Method.Set(choice) || Choice == choice;
        }
        public bool CanUseScrcpy => Link.IsConnected && Link.Route?.Kind == RouteKind.WiFi && Link.Grants?.SecureSettings == true;

        public string ScrcpyUnavailableReason
        {
            get
            {
                if (CanUseScrcpy) return null;
                if (!Link.IsConnected) return "Needs Wi-Fi.";
                var wifi = Link.Route?.Kind == RouteKind.WiFi;
                var extras = Link.Grants?.SecureSettings == true;
                return !wifi && !extras ? "Needs Hands-free extras and Wi-Fi." : !extras ? "Needs Hands-free extras." : "Needs Wi-Fi.";
            }
        }

        void Restart(Action change, bool whileConnecting = false)
        {
            change();
            Link.Settings.Save();
            if (State != StreamState.On && !(whileConnecting && State == StreamState.Connecting)) return;
            Stop();
            Start();
        }

        public void SetPhoneDisplayOff(bool off)
        {
            Restart(() => Link.Settings.TurnScreenOff = off, whileConnecting: true);
            if (UsingUsb && (Usb.Running || Usb.Starting))
            {
                Usb.Stop();
                Usb.Start();
            }
        }

        public StreamState State { get; private set; }
        public string Via { get; private set; }
        public string Error { get; private set; }
        public string Waiting { get; private set; }
        public bool Control => stream != null && stream.Control;
        public NativeMedia.Latency? Latency => stream?.Latency;
        public override bool HoldsRoute => State != StreamState.Idle;

        public override string Title => "Phone screen";
        public override string Glyph => "Screen";
        public override bool Active => State == StreamState.On;

        public override string Status => UsingUsb ? Usb.Status
            : !Link.IsConnected ? null
            : State == StreamState.On ? (Via == "scrcpy" ? "Showing with scrcpy" : Control ? "On" : "On · control off")
            : State == StreamState.Connecting ? StreamText.Waiting(Waiting)
            : Link.OverBluetooth ? "Needs Wi-Fi"
            : StreamText.Problem(Error) ?? "Ready";

        public override IEnumerable<FeatureAction> TrayItems()
        {
            if (State != StreamState.Idle) yield return new FeatureAction(State == StreamState.On ? "Stop phone screen" : "Cancel", StopAll);
            else if (Usb.Running || Usb.Starting) yield return new FeatureAction(Usb.Running ? "Stop phone screen" : "Cancel", StopAll);
            else if (UsingUsb ? Usb.Available : Link.IsConnected && !Link.OverBluetooth) yield return new FeatureAction("Show phone screen", Start);
        }

        public override System.Windows.FrameworkElement CreateView() => new ScreenView(Link, this);

        void SendState()
        {
            var message = Json.Message("screenState", "state", State.ToString().ToLowerInvariant());
            if (State == StreamState.On && Via != null) message["via"] = Via;
            if (Error != null) message["error"] = Error;
            Link.Send(message);
        }

        void Set(StreamState state, string via, string error)
        {
            State = state;
            Via = via;
            Error = error;
            Waiting = null;
            SendState();
            Notify();
        }

        public override FeatureAction Quick => new FeatureAction("Show phone screen", Start);

        public void Start()
        {
            if (State != StreamState.Idle || Usb.Running || Usb.Starting) return;
            if (UsingUsb)
            {
                phoneAsked = false;
                Usb.Start();
                return;
            }
            if (!Link.IsConnected) return;
            toasted = null;
            ClearResult();
            if (Link.OverBluetooth)
            {
                phoneAsked = false;
                Set(StreamState.Idle, null, "needs-wifi");
                ReportError("Showing the screen needs Wi-Fi", Link.Phone.Name + " is connected over Bluetooth. Connect both to the same Wi-Fi, or choose scrcpy (USB).");
                return;
            }
            if (UsingScrcpy)
            {
                phoneAsked = false;
                StartWirelessScrcpy();
                return;
            }
            if (!NativeMedia.Usable)
            {
                phoneAsked = false;
                Set(StreamState.Idle, null, "unavailable");
                ReportError("Could not show your phone's screen", NativeMedia.UnusableMessage);
                return;
            }
            var opening = new ScreenStream(this, Link.Phone.Name, phoneAsked);
            phoneAsked = false;
            stream = opening;
            Set(StreamState.Connecting, null, null);
            opening.Channel = Link.OpenStream("screen", new Dictionary<string, object> { ["maxSize"] = Link.Settings.ScreenSize == "native" ? 8192 : int.Parse(Link.Settings.ScreenSize), ["fps"] = RequestedFps, ["bitrate"] = RequestedBitrate, ["control"] = true, ["keepAlive"] = true }, opening);
        }

        static bool IsAdbUnauthorized(string text) => text != null
            && (text.IndexOf("failed to authenticate", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("unauthorized", StringComparison.OrdinalIgnoreCase) >= 0);

        async void StartWirelessScrcpy()
        {
            var current = ++wirelessAttempt;
            var phone = Link.Phone;
            var host = Link.Route?.Host;
            if (host == null || host.AddressFamily != AddressFamily.InterNetwork)
            {
                Set(StreamState.Idle, null, "needs-wifi");
                ReportError("Showing the screen needs Wi-Fi", "scrcpy (Wi-Fi) needs an IPv4 Wi-Fi connection.");
                return;
            }
            Set(StreamState.Connecting, null, null);
            await wirelessEngine.Stopped;
            await wirelessDisconnect;
            if (current != wirelessAttempt || !Link.IsConnected || Link.Route?.Kind != RouteKind.WiFi) return;
            var reply = new TaskCompletionSource<Dictionary<string, object>>();
            wirelessReply = reply;
            wirelessId = Guid.NewGuid().ToString("N").Substring(0, 12);
            wirelessRequested = true;
            if (!Link.Send(Json.Message("wirelessDebugging", "on", true, "id", wirelessId)))
            {
                wirelessReply = null;
                wirelessRequested = false;
                Set(StreamState.Idle, null, "unavailable");
                return;
            }
            var answer = await Task.WhenAny(reply.Task, Task.Delay(15000)) == reply.Task ? reply.Task.Result : null;
            if (wirelessReply == reply) wirelessReply = null;
            if (current != wirelessAttempt) return;
            if (answer == null)
            {
                StopWireless(sendOff: true);
                Set(StreamState.Idle, null, "timeout");
                ReportError("Could not show your phone's screen", phone.Name + " didn't turn on wireless debugging in time.");
                return;
            }
            if (!answer.Bool("on"))
            {
                wirelessRequested = false;
                var reason = answer.Str("error") ?? "unavailable";
                switch (reason)
                {
                    case "needs-extras":
                        Set(StreamState.Idle, null, "needs-extras");
                        ReportError("Hands-free extras needed", "Set up Hands-free extras once with a USB cable to use scrcpy (Wi-Fi).");
                        break;
                    case "needs-wifi":
                        Set(StreamState.Idle, null, "needs-wifi");
                        ReportError("Showing the screen needs Wi-Fi", phone.Name + " must be connected over Wi-Fi to use scrcpy (Wi-Fi).");
                        break;
                    case "network-not-allowed":
                        Set(StreamState.Idle, null, "network-not-allowed");
                        ReportError("Allow wireless debugging on this Wi-Fi", "On " + phone.Name + ", turn on Wireless debugging in Developer options once to allow this Wi-Fi network, then try again.");
                        break;
                    default:
                        Set(StreamState.Idle, null, "unavailable");
                        ReportError("Could not show your phone's screen", phone.Name + " couldn't start wireless debugging.");
                        break;
                }
                return;
            }
            var port = answer.Int("port");
            if (port == null || port < 1024 || port > 65535)
            {
                StopWireless(sendOff: true);
                Set(StreamState.Idle, null, "unavailable");
                ReportError("Could not show your phone's screen", phone.Name + " reported an invalid wireless debugging port.");
                return;
            }
            var target = host + ":" + port.Value;
            string connectOutput;
            string deviceState = null;
            wirelessSerial = target;
            try
            {
                var connecting = Task.Run(() => Adb.Run("connect " + target, 10000));
                wirelessConnect = connecting;
                connectOutput = await connecting;
                if (current != wirelessAttempt) return;
                if (!IsAdbUnauthorized(connectOutput) && connectOutput.IndexOf("connected to", StringComparison.OrdinalIgnoreCase) >= 0)
                    deviceState = await Task.Run(() => Adb.DeviceState(target));
            }
            catch (Win32Exception error)
            {
                if (current != wirelessAttempt) return;
                Log.Write("wireless scrcpy: " + Log.Describe(error));
                StopWireless(sendOff: true);
                Set(StreamState.Idle, null, "unavailable");
                ReportError("Could not show your phone's screen", new[] { 2, 3, 267 }.Contains(error.NativeErrorCode) ? "Duet's scrcpy engine is missing. Reinstall Duet." : "Windows couldn't start adb: " + error.Message);
                return;
            }
            if (current != wirelessAttempt) return;
            if (IsAdbUnauthorized(connectOutput) || deviceState == "unauthorized")
            {
                StopWireless(sendOff: true);
                Set(StreamState.Idle, null, "not-authorised");
                ReportError("Connect the USB cable once to allow this PC", "Turn on USB debugging on " + phone.Name + ", connect the USB cable once and allow this PC, then try again.");
                return;
            }
            if (connectOutput.IndexOf("connected to", StringComparison.OrdinalIgnoreCase) < 0 || deviceState == "offline")
            {
                StopWireless(sendOff: true);
                Set(StreamState.Idle, null, "unavailable");
                ReportError("Could not show your phone's screen", "Could not connect to " + phone.Name + " over wireless debugging.");
                return;
            }
            try
            {
                wirelessEngine.Launch(target, new ScrcpyOptions
                {
                    VideoBitrate = RequestedBitrate.ToString(CultureInfo.InvariantCulture),
                    MaxFps = RequestedFps,
                    MaxSize = Link.Settings.ScreenSize == "native" ? 0 : int.Parse(Link.Settings.ScreenSize),
                    AudioDelayMs = Link.Settings.AudioDelayMs,
                    TurnScreenOff = Link.Settings.TurnScreenOff
                }, phone.Name, (failed, reason) => OnWirelessScrcpyExited(current, failed, reason));
            }
            catch (Win32Exception error)
            {
                Log.Write("wireless scrcpy: " + Log.Describe(error));
                StopWireless(sendOff: true);
                Set(StreamState.Idle, null, "unavailable");
                ReportError("Could not show your phone's screen", new[] { 2, 3, 267 }.Contains(error.NativeErrorCode) ? "Duet's scrcpy engine is missing. Reinstall Duet." : "Windows couldn't start scrcpy: " + error.Message);
                return;
            }
            Set(StreamState.On, "scrcpy", null);
        }

        void OnWirelessScrcpyExited(int current, bool failed, string reason)
        {
            if (current != wirelessAttempt) return;
            StopWireless(sendOff: true);
            if (failed && IsAdbUnauthorized(reason))
            {
                Set(StreamState.Idle, null, "not-authorised");
                ReportError("Connect the USB cable once to allow this PC", "Turn on USB debugging on " + (Link.Phone?.Name ?? "your phone") + ", connect the USB cable once and allow this PC, then try again.");
                return;
            }
            Set(StreamState.Idle, null, failed ? "unavailable" : null);
            if (failed) ReportError("Showing the screen stopped", reason);
        }

        void StopWireless(bool sendOff, bool sync = false)
        {
            wirelessEngine.Kill();
            var serial = wirelessSerial;
            wirelessSerial = null;
            var requested = wirelessRequested;
            wirelessRequested = false;
            if (sendOff && requested) Link.Send(Json.Message("wirelessDebugging", "on", false, "id", wirelessId));
            if (serial != null) DisconnectSerial(serial, sync);
        }

        void DisconnectSerial(string serial, bool sync = false)
        {
            var connecting = wirelessConnect;
            Action disconnect = () =>
            {
                Task.WaitAny(new[] { connecting }, sync ? 3000 : 12000);
                try
                {
                    Adb.Run("disconnect " + serial, 5000);
                }
                catch (Win32Exception error)
                {
                    Log.Write("wireless scrcpy disconnect: " + Log.Describe(error));
                }
            };
            if (sync) disconnect();
            else wirelessDisconnect = Task.Run(disconnect);
        }

        public void StopAll()
        {
            Stop();
            if (Usb.Running || Usb.Starting) Usb.Stop();
        }

        public void Stop()
        {
            phoneAsked = false;
            wirelessAttempt++;
            wirelessReply?.TrySetResult(null);
            wirelessReply = null;
            var closing = stream;
            stream = null;
            closing?.Channel?.Close("stopped-on-pc");
            StopWireless(sendOff: true);
            if (State != StreamState.Idle) Set(StreamState.Idle, null, null);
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
                Set(StreamState.On, "duet", null);
                return;
            }
            stream = null;
            from.Channel.Close("window-failed");
            Set(StreamState.Idle, null, "unavailable");
            ReportError("Could not show your phone's screen", problem);
        }

        void OnEnded(ScreenStream from, string reason)
        {
            if (from != stream) return;
            stream = null;
            Set(StreamState.Idle, null, from.Failure != null ? "unavailable" : StreamErrors.For(reason));
            var explanation = from.Failure ?? (reason == "declined" ? "Sharing was declined on the phone."
                : reason == "timeout" ? "Nobody allowed sharing on the phone in time."
                : reason == "capture-lost" ? "The phone stopped sharing its screen."
                : reason == "connection-lost" || reason == "protocol-error" ? "The connection to the phone dropped."
                : reason == "busy" || reason == "unavailable" ? "The phone can't share its screen right now."
                : null);
            if (explanation != null) ReportError("Showing the screen stopped", explanation);
        }

        public override void Shutdown()
        {
            wirelessAttempt++;
            wirelessReply?.TrySetResult(null);
            wirelessReply = null;
            stream?.Channel?.Close("stopped-on-pc");
            StopWireless(sendOff: true, sync: true);
        }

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
                    feature.OnReady(this, result < 0 ? "Windows couldn't open the screen window (0x" + result.ToString("X8") + ")." : null);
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
                Log.Write("screen: the screen window stopped taking the picture (0x" + result.ToString("X8") + ")");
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
                if (videoEvent.Kind == NativeMedia.VideoPointerCancel)
                {
                    if (pointerDown) Channel?.Send(Json.Message("pointer", "action", "cancel", "x", 0, "y", 0));
                    pointerDown = false;
                    return;
                }
                if (!control)
                {
                    pointerDown = false;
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
                    case NativeMedia.VideoWheel when !pointerDown:
                        Channel?.Send(Json.Message("scroll", "x", x, "y", y, "dx", 0, "dy", Math.Round(videoEvent.Code / 120.0, 2)));
                        break;
                    case NativeMedia.VideoHorizontalWheel when !pointerDown:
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
                        if (char.IsLowSurrogate((char)videoEvent.Code))
                        {
                            if (highSurrogate != 0) Channel?.Send(Json.Message("text", "value", new string(new[] { highSurrogate, (char)videoEvent.Code })));
                        }
                        else Channel?.Send(Json.Message("text", "value", ((char)videoEvent.Code).ToString()));
                        highSurrogate = '\0';
                        break;
                }
            }
        }
    }
}
