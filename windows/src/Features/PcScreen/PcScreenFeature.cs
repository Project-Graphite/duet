using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace Duet
{
    partial class Settings
    {
        public string PcScreenFps = "30";
        public string PcScreenSize = "1920";
        public string PcScreenQuality = "saver";
        public bool PcScreenPictures;
    }

    sealed class PcScreenMonitor
    {
        public NativeMedia.DesktopMonitor Native;
        public string Id => Native.Device;
        public string Name => Id.StartsWith(@"\\.\DISPLAY", StringComparison.OrdinalIgnoreCase) ? "Display " + Id.Substring(11) : Id;
        public int Width => Native.Right - Native.Left;
        public int Height => Native.Bottom - Native.Top;
        public bool Primary => Native.Primary != 0;

        public static Int32Rect Around(PcScreenMonitor[] monitors)
        {
            var left = monitors.Min(monitor => monitor.Native.Left);
            var top = monitors.Min(monitor => monitor.Native.Top);
            return new Int32Rect(left, top, monitors.Max(monitor => monitor.Native.Right) - left, monitors.Max(monitor => monitor.Native.Bottom) - top);
        }
    }

    interface IPcScreenCapture : IDisposable
    {
        void KeyFrame();
        void LocalCursor(bool local);
    }

    interface IPcScreenHost
    {
        PcScreenMonitor[] Monitors();
        IPcScreenInputSink Input();
        string DesktopError();
        IDisposable ShowIndicator(string phone, Action stop);
        byte[] Picture(PcScreenMonitor monitor, int side);
        IPcScreenCapture Start(IPcScreenInputSink input, PcScreenMonitor[] monitors, int width, int height, int fps, int bitrate,
            Func<PacketFlags, long, byte[], bool> packet, Action<string> ended);
    }

    sealed class PcScreenFeature : Feature
    {
        const int PictureSide = 640;
        public string AwayNote => Link.SavingData ? "Duet reduces resolution and frame rate to save mobile data." : "Away mode · Capped at 1280p, 30 fps · May use mobile data.";
        readonly IPcScreenHost host;
        readonly PcAudioController audio;
        readonly IPcScreenService service;
        readonly Func<bool, Task> viewing;
        readonly DispatcherTimer desktopWatch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        readonly Dictionary<string, byte[]> sentPictures = new Dictionary<string, byte[]>();
        PcScreenMonitor[] monitors = new PcScreenMonitor[0];
        Session current;
        string error;
        bool locked, sleeping, picturing;
        long lastRequest;

        public readonly SharedSetting Fps;
        public readonly SharedSetting Size;
        public readonly SharedSetting Quality;

        public PcScreenFeature(PhoneLink link, IPcScreenHost host, IPcAudioHost audioHost = null, Func<bool> phoneAudioPlaying = null, Func<bool, Task> viewing = null) : base(link)
        {
            this.host = host;
            this.viewing = viewing ?? (on => Task.CompletedTask);
            audio = new PcAudioController(link, audioHost, () => Enabled, () => State == StreamState.On, DesktopError, phoneAudioPlaying ?? (() => false));
            service = host as IPcScreenService;
            Fps = link.Share("pcScreen.fps", StreamQuality.AcceptsFps, () => StreamQuality.Stored(link.Settings.PcScreenFps),
                value => Save(() => link.Settings.PcScreenFps = value.ToString()));
            Size = link.Share("pcScreen.size", StreamQuality.AcceptsSize, () => StreamQuality.Stored(link.Settings.PcScreenSize),
                value => Save(() => link.Settings.PcScreenSize = value.ToString()));
            Quality = link.Share("pcScreen.quality", value => value is string quality && StreamQuality.Scale.ContainsKey(quality),
                () => link.Settings.PcScreenQuality, value => Save(() => link.Settings.PcScreenQuality = (string)value));
            if (!Fps.Valid) link.Settings.PcScreenFps = "30";
            if (!Size.Valid) link.Settings.PcScreenSize = "1920";
            if (!Quality.Valid) link.Settings.PcScreenQuality = "saver";

            link.On("pcScreenRequest", Request);
            link.On("pcScreenLook", message => SendPictures());
            link.Connected += () =>
            {
                lastRequest = 0;
                error = null;
                RefreshMonitors();
                audio.Connected();
            };
            link.LimitsChanged += () =>
            {
                if (current is Session session && State == StreamState.On && session.Limits != link.Limits)
                {
                    session.Release();
                    Capture(session);
                }
                audio.LimitsChanged();
            };
            link.SessionEnding += () => Stop(current, "connection-lost");
            link.PcScreenSessionEnded += () => Stop(current, "connection-lost");
            link.Forgotten += () =>
            {
                Stop(current, "disabled");
                SetPictures(false);
            };
            link.DesktopStateChanged += (lockState, sleepState) =>
            {
                locked = lockState;
                sleeping = sleepState;
                if (!locked && !sleeping && error == "locked") error = null;
                RefreshMonitors();
            };
            link.DisplaysChanged += RefreshMonitors;
            desktopWatch.Tick += (s, e) =>
            {
                var session = current;
                if (session == null) return;
                var reason = DesktopError() ?? session.Check();
                if (reason != null) Stop(session, reason);
            };
        }

        public override string Title => "PC screen";
        public override string Glyph => "Screen";
        public override bool Active => State == StreamState.On;
        public override bool HoldsRoute => current != null;
        public bool Enabled => Link.Phone?.PcScreenAllowed == true;
        public bool Pictures => Enabled && Link.Settings.PcScreenPictures;
        bool PicturesNow => Pictures && !locked && !sleeping && current == null && host.DesktopError() == null;
        public bool CanSetElevated => service?.Installed == true;
        public bool Elevated => service?.Enabled == true;
        public bool ChangingElevated { get; private set; }
        bool ElevatedNow => current?.Elevated ?? service?.Available == true;
        public StreamState State { get; private set; }
        public StreamState AudioState => audio.State;
        public void OnPhoneAudioChanged() => audio.OnPhoneAudioChanged();
        public override string Status => error == null || !Enabled
            ? State == StreamState.On ? Link.Phone?.Name + " is viewing this PC" : State == StreamState.Connecting ? "Connecting…" : Enabled ? "Ready" : "Off"
            : ReasonText(error);
        public override FrameworkElement CreateView() => new PcScreenView(Link, this);
        public override FeatureAction MainAction => null;
        public FeatureAction StopAction => current == null ? null : new FeatureAction("Stop sharing", () => Stop(current, null));
        public override IEnumerable<FeatureAction> TrayItems()
        {
            if (current != null) yield return StopAction;
        }
        public override void Shutdown() => Stop(current, null);

        public void SetEnabled(bool enabled)
        {
            if (!Link.SetPcScreenAllowed(enabled)) return;
            error = null;
            if (enabled || current == null)
            {
                RefreshMonitors();
                audio.PermissionChanged();
            }
            else
            {
                var hadAudio = audio.State != StreamState.Idle;
                Stop(current, "disabled");
                if (!hadAudio) audio.PermissionChanged();
            }
        }

        public void SetPictures(bool on)
        {
            Save(() => Link.Settings.PcScreenPictures = on);
            RefreshMonitors();
        }

        async void SendPictures()
        {
            if (picturing || !PicturesNow) return;
            picturing = true;
            var shown = monitors;
            try
            {
                var pictures = await Task.Run(() => shown.Select(monitor => host.Picture(monitor, PictureSide)).ToArray());
                if (!PicturesNow || monitors != shown) return;
                for (var index = 0; index < shown.Length; index++)
                {
                    var id = shown[index].Id;
                    if (pictures[index] == null || (sentPictures.TryGetValue(id, out var last) && last.SequenceEqual(pictures[index]))) continue;
                    if (Link.Send(Json.Message("pcScreenPicture", "monitor", id, "data", Convert.ToBase64String(pictures[index])))) sentPictures[id] = pictures[index];
                }
            }
            finally
            {
                picturing = false;
            }
        }

        public async void SetElevated(bool enabled)
        {
            if (!CanSetElevated || ChangingElevated || enabled == Elevated || (enabled && !Enabled)) return;
            ChangingElevated = true;
            Stop(current, "stopped-on-pc");
            Notify();
            try { await Task.Run(() => service.SetEnabled(enabled)); }
            finally
            {
                ChangingElevated = false;
                RefreshMonitors();
            }
        }

        void Save(Action change)
        {
            change();
            Link.Settings.Save();
        }

        string DesktopError() => sleeping || (locked && !ElevatedNow) ? "locked" : ElevatedNow ? null : host?.DesktopError();

        void RefreshMonitors()
        {
            sentPictures.Clear();
            monitors = !Enabled || DesktopError() != null ? new PcScreenMonitor[0] :
                locked && ElevatedNow && monitors.Length > 0 ? monitors : host?.Monitors() ?? new PcScreenMonitor[0];
            var session = current;
            if (session != null)
            {
                var reason = DesktopError() ?? session.Check();
                if (reason != null)
                {
                    Stop(session, reason);
                    return;
                }
            }
            Publish(current?.Request);
        }

        void Publish(long? request = null, string reason = null)
        {
            if (Link.IsConnected)
            {
                var message = Json.Message("pcScreenState", "enabled", Enabled, "state", State.ToString().ToLowerInvariant());
                if (Enabled && ElevatedNow) message["elevated"] = true;
                if (Enabled) message["multi"] = true;
                if (Pictures && !locked) message["pictures"] = true;
                if (Enabled) message["monitors"] = monitors.Select(monitor => new
                {
                    id = monitor.Id, name = monitor.Name, width = monitor.Width, height = monitor.Height, primary = monitor.Primary,
                    x = monitor.Native.Left, y = monitor.Native.Top
                }).ToArray();
                if (request.HasValue) message["request"] = request.Value;
                if (reason != null) message["error"] = reason;
                Link.Send(message);
            }
            Notify();
        }

        void Request(Dictionary<string, object> message)
        {
            if (!Link.IsConnected || !message.TryGetValue("request", out var id) || (!(id is int) && !(id is long)) ||
                !message.TryGetValue("on", out var value) || !(value is bool on)) return;
            var request = message.Long("request");
            if (request <= 0) return;
            if (!on)
            {
                if (current?.Request == request) Stop(current, null);
                return;
            }
            if (current != null || request <= lastRequest) return;
            lastRequest = request;

            var chosen = (message.TryGetValue("monitors", out var several) && several is IList ids ? ids.OfType<string>().Distinct() : new[] { message.Str("monitor") })
                .Select(wanted => monitors.FirstOrDefault(candidate => candidate.Id == wanted)).ToArray();
            var maxSize = message.Int("maxSize", 2, 8192);
            var maxFps = message.Int("maxFps", 1, 120);
            error = !Enabled ? "disabled" : !Link.HasStreamRoute ? "needs-stream-route" :
                host == null || ChangingElevated ? "unavailable" : DesktopError() ?? (chosen.Length == 0 || chosen.Contains(null) ? "monitor-lost" :
                chosen.Length > 8 || !maxSize.HasValue || !maxFps.HasValue ? "unavailable" : null);
            if (error != null)
            {
                Publish(request, error);
                return;
            }

            var limits = Link.Limits;
            var area = PcScreenMonitor.Around(chosen);
            var side = Math.Max(area.Width, area.Height);
            var size = Math.Min(limits.Size, Math.Min(maxSize.Value,
                Size.Value is int preset ? (int)((long)preset * side / chosen.Max(monitor => Math.Max(monitor.Width, monitor.Height))) : 8192));
            var scale = Math.Min(1.0, size / (double)side);
            var width = Math.Max(2, (int)(area.Width * scale) & ~1);
            var height = Math.Max(2, (int)(area.Height * scale) & ~1);
            var fullFps = Math.Min(Math.Min(120, maxFps.Value), Fps.Value is int rate ? rate : Math.Max(1, chosen.Max(monitor => monitor.Native.Refresh)));
            var displays = chosen.Sum(monitor => (double)monitor.Width * monitor.Height) / chosen.Max(monitor => (double)monitor.Width * monitor.Height);
            var session = new Session(request, chosen, host.Input(), Link.CurrentStreamSession(), width, height, limited =>
            {
                var fps = Math.Min(fullFps, limited.Fps);
                return Tuple.Create(fps, Math.Min(limited.Bitrate, StreamQuality.Bitrate(Link.Settings.PcScreenSize, fps, Link.Settings.PcScreenQuality, displays)));
            });
            var pace = session.Pace(limits);
            error = session.Check();
            if (error != null)
            {
                Publish(request, error);
                return;
            }
            current = session;
            State = StreamState.Connecting;
            desktopWatch.Start();
            Publish(request);
            var opening = new Dictionary<string, object>
            {
                ["request"] = request, ["monitor"] = chosen[0].Id, ["codec"] = "h264",
                ["width"] = width, ["height"] = height, ["fps"] = pace.Item1, ["bitrate"] = pace.Item2
            };
            if (chosen.Length > 1) opening["monitors"] = chosen.Select(monitor => monitor.Id).ToArray();
            Link.OpenOutgoingVideo(session.Stream, opening, () => Link.OnUi(() => Ready(session)), session.Control,
                reason => Link.OnUi(() => Stop(session, reason)));
        }

        void Ready(Session session)
        {
            if (current != session || session.Stream.IsClosed) return;
            var reason = DesktopError() ?? session.Check();
            if (reason != null)
            {
                Stop(session, reason);
                return;
            }
            session.Indicator = host.ShowIndicator(Link.Phone.Name, () => Stop(session, null));
            Task.WhenAny(viewing(true), Task.Delay(1000)).ContinueWith(_ => Link.OnUi(() =>
            {
                if (current == session) Capture(session);
            }));
        }

        void Capture(Session session)
        {
            var limits = session.Limits = Link.Limits;
            var pace = session.Pace(limits);
            Task.Run(() => host.Start(session.Sink, session.Monitors, session.Width, session.Height, pace.Item1, pace.Item2, session.Stream.Push,
                ended => Link.OnUi(() =>
                {
                    if (session.Limits == limits) Stop(session, DesktopError() ?? ended);
                }))).ContinueWith(started => Link.OnUi(() =>
            {
                if (started.IsFaulted) Log.Write("PC screen: " + Log.Describe(started.Exception));
                var capture = started.IsFaulted ? null : started.Result;
                if (current != session || session.Limits != limits)
                {
                    if (capture != null) Task.Run(new Action(capture.Dispose));
                    return;
                }
                if (capture == null)
                {
                    Stop(session, "unavailable");
                    return;
                }
                session.Begin(capture);
                State = StreamState.On;
                Publish(session.Request);
                if (limits == Link.Limits) return;
                session.Release();
                Capture(session);
            }));
        }

        void Stop(Session session, string reason)
        {
            if (session == null || current != session) return;
            current = null;
            desktopWatch.Stop();
            session.Revoke(reason);
            audio.Stop(reason);
            session.Release();
            if (session.Indicator != null)
            {
                session.Indicator.Dispose();
                viewing(false);
            }
            if (!Enabled) monitors = new PcScreenMonitor[0];
            else if (reason == "monitor-lost") monitors = host.Monitors();
            State = StreamState.Idle;
            error = reason;
            Publish(session.Request, reason);
        }

        static string ReasonText(string reason)
        {
            switch (reason)
            {
                case "disabled": return "Turn on PC screen in Duet on your PC.";
                case "needs-stream-route": return "Use Wi-Fi or Away mode to share your PC screen.";
                case "no-session": return "Your phone is not connected to this PC.";
                case "declined": return "PC screen was declined.";
                case "timeout": return "PC screen timed out.";
                case "locked": return "Your PC is locked.";
                case "secure-desktop": return "Your PC opened a secure screen.";
                case "monitor-lost": return "The PC display is no longer available.";
                case "connection-lost": return "Connection to PC screen lost.";
                default: return "PC screen is unavailable.";
            }
        }

        sealed class Session
        {
            readonly object gate = new object();
            readonly PcScreenInput input;
            IPcScreenCapture capture;
            bool stopped;
            bool localCursor;
            readonly Func<bool> isCurrent;

            public readonly long Request;
            public readonly PcScreenMonitor[] Monitors;
            public readonly IPcScreenInputSink Sink;
            public readonly bool Elevated;
            public readonly OutgoingVideoStream Stream = new OutgoingVideoStream();
            public readonly int Width, Height;
            public readonly Func<StreamLimits, Tuple<int, int>> Pace;
            public IDisposable Indicator;
            public StreamLimits Limits;

            public Session(long request, PcScreenMonitor[] monitors, IPcScreenInputSink sink, Func<bool> isCurrent, int width, int height, Func<StreamLimits, Tuple<int, int>> pace)
            {
                Width = width;
                Height = height;
                Pace = pace;
                Request = request;
                Monitors = monitors;
                Sink = sink;
                this.isCurrent = isCurrent;
                Elevated = sink is IPcScreenSas;
                input = new PcScreenInput(sink);
            }

            public string Check()
            {
                lock (gate) return input.Check(Monitors);
            }

            public void Begin(IPcScreenCapture opened)
            {
                lock (gate)
                {
                    capture = opened;
                    if (localCursor) capture.LocalCursor(true);
                }
            }

            public void Control(Dictionary<string, object> message)
            {
                lock (gate)
                {
                    if (stopped || Stream.IsClosed || !isCurrent()) return;
                    if (message.Str("t") == "cursor" && message.TryGetValue("local", out var value) && value is bool local)
                    {
                        if (localCursor != local)
                        {
                            localCursor = local;
                            capture?.LocalCursor(local);
                        }
                        return;
                    }
                    if (capture == null) return;
                    var reason = input.Check(Monitors);
                    if (reason == null)
                    {
                        if (message.Str("t") == "keyframe")
                        {
                            Stream.Recover();
                            capture.KeyFrame();
                        }
                        else reason = input.Handle(message);
                    }
                    if (reason == null) return;
                    stopped = true;
                    input.Release();
                    Stream.Close(reason);
                }
            }

            public void Revoke(string reason)
            {
                lock (gate)
                {
                    stopped = true;
                    input.Release();
                    Stream.Close(reason ?? "stopped-on-pc");
                }
            }

            public void Release()
            {
                IPcScreenCapture last;
                lock (gate)
                {
                    last = capture;
                    capture = null;
                }
                last?.Dispose();
            }
        }
    }
}
