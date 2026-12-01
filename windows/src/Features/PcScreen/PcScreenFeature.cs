using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace Duet
{
    partial class Settings
    {
        public string PcScreenFps = "auto";
        public string PcScreenSize = "1920";
        public string PcScreenQuality = "balanced";
    }

    sealed class PcScreenMonitor
    {
        public NativeMedia.DesktopMonitor Native;
        public string Id => Native.Device;
        public string Name => Id.StartsWith(@"\\.\DISPLAY", StringComparison.OrdinalIgnoreCase) ? "Display " + Id.Substring(11) : Id;
        public int Width => Native.Right - Native.Left;
        public int Height => Native.Bottom - Native.Top;
        public bool Primary => Native.Primary != 0;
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
        IPcScreenCapture Start(PcScreenMonitor monitor, int width, int height, int fps, int bitrate,
            Func<PacketFlags, long, byte[], bool> packet, Action<string> ended);
    }

    sealed class PcScreenFeature : Feature
    {
        public const string AwayNote = "Away: lower quality, may use mobile data.";
        readonly IPcScreenHost host;
        readonly PcAudioController audio;
        readonly IPcScreenService service;
        readonly DispatcherTimer desktopWatch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        PcScreenMonitor[] monitors = new PcScreenMonitor[0];
        Session current;
        string error;
        bool locked, sleeping;
        long lastRequest;

        public readonly SharedSetting Fps;
        public readonly SharedSetting Size;
        public readonly SharedSetting Quality;

        public PcScreenFeature(PhoneLink link, IPcScreenHost host, IPcAudioHost audioHost = null, Func<bool> phoneAudioPlaying = null) : base(link)
        {
            this.host = host;
            audio = new PcAudioController(link, audioHost, () => Enabled, () => State == StreamState.On, DesktopError, phoneAudioPlaying ?? (() => false));
            service = host as IPcScreenService;
            Fps = link.Share("pcScreen.fps", StreamQuality.AcceptsFps, () => StreamQuality.Stored(link.Settings.PcScreenFps),
                value => Save(() => link.Settings.PcScreenFps = value.ToString()));
            Size = link.Share("pcScreen.size", StreamQuality.AcceptsSize, () => StreamQuality.Stored(link.Settings.PcScreenSize),
                value => Save(() => link.Settings.PcScreenSize = value.ToString()));
            Quality = link.Share("pcScreen.quality", value => value is string quality && StreamQuality.Scale.ContainsKey(quality),
                () => link.Settings.PcScreenQuality, value => Save(() => link.Settings.PcScreenQuality = (string)value));
            if (!Fps.Valid) link.Settings.PcScreenFps = "auto";
            if (!Size.Valid) link.Settings.PcScreenSize = "1920";
            if (!Quality.Valid) link.Settings.PcScreenQuality = "balanced";

            link.On("pcScreenRequest", Request);
            link.Connected += () =>
            {
                lastRequest = 0;
                error = null;
                RefreshMonitors();
                audio.Connected();
            };
            link.SessionEnding += () => Stop(current, "connection-lost");
            link.PcScreenSessionEnded += () => Stop(current, "connection-lost");
            link.Forgotten += () => { Stop(current, "disabled"); RefreshMonitors(); };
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
        public override IEnumerable<FeatureAction> HeaderActions()
        {
            if (StopAction != null) yield return StopAction;
        }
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
                if (Enabled) message["monitors"] = monitors.Select(monitor => new
                {
                    id = monitor.Id, name = monitor.Name, width = monitor.Width, height = monitor.Height, primary = monitor.Primary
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

            var monitor = monitors.FirstOrDefault(candidate => candidate.Id == message.Str("monitor"));
            var maxSize = message.Int("maxSize", 2, 8192);
            var maxFps = message.Int("maxFps", 1, 120);
            error = !Enabled ? "disabled" : !Link.HasStreamRoute ? "needs-stream-route" :
                host == null || ChangingElevated ? "unavailable" : DesktopError() ?? (monitor == null ? "monitor-lost" :
                !maxSize.HasValue || !maxFps.HasValue ? "unavailable" : null);
            if (error != null)
            {
                Publish(request, error);
                return;
            }

            var away = Link.OverAway;
            var size = Math.Min(away ? StreamQuality.AwaySize : 3840, Math.Min(maxSize.Value, Size.Value is int preset ? preset : 8192));
            var scale = Math.Min(1.0, size / (double)Math.Max(monitor.Width, monitor.Height));
            var width = Math.Max(2, (int)(monitor.Width * scale) & ~1);
            var height = Math.Max(2, (int)(monitor.Height * scale) & ~1);
            var fps = Math.Min(away ? StreamQuality.AwayFps : 120, Math.Min(maxFps.Value, Fps.Value is int rate ? rate : Math.Max(1, monitor.Native.Refresh)));
            var bitrate = StreamQuality.Bitrate(Link.Settings.PcScreenSize, fps, Link.Settings.PcScreenQuality);
            if (away) bitrate = Math.Min(bitrate, StreamQuality.AwayBitrate);
            var session = new Session(request, monitor, host.Input(), Link.CurrentStreamSession());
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
            Link.OpenOutgoingVideo(session.Stream, new Dictionary<string, object>
            {
                ["request"] = request, ["monitor"] = monitor.Id, ["codec"] = "h264",
                ["width"] = width, ["height"] = height, ["fps"] = fps, ["bitrate"] = bitrate
            }, () => Link.OnUi(() => Ready(session, width, height, fps, bitrate)), session.Control,
                reason => Link.OnUi(() => Stop(session, reason)));
        }

        void Ready(Session session, int width, int height, int fps, int bitrate)
        {
            if (current != session || session.Stream.IsClosed) return;
            var reason = DesktopError() ?? session.Check();
            if (reason != null)
            {
                Stop(session, reason);
                return;
            }
            session.Indicator = host.ShowIndicator(Link.Phone.Name, () => Stop(session, null));
            var capture = host.Start(session.Monitor, width, height, fps, bitrate, session.Stream.Push,
                ended => Link.OnUi(() => Stop(session, DesktopError() ?? ended)));
            if (capture == null)
            {
                Stop(session, "unavailable");
                return;
            }
            session.Begin(capture);
            State = StreamState.On;
            Publish(session.Request);
        }

        void Stop(Session session, string reason)
        {
            if (session == null || current != session) return;
            current = null;
            desktopWatch.Stop();
            session.Revoke(reason);
            audio.Stop(reason);
            session.Release();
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
                case "disabled": return "Allow PC screen on your PC.";
                case "needs-stream-route": return "PC screen needs a connection that supports streaming.";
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
            public readonly PcScreenMonitor Monitor;
            public readonly bool Elevated;
            public readonly OutgoingVideoStream Stream = new OutgoingVideoStream();
            public IDisposable Indicator;

            public Session(long request, PcScreenMonitor monitor, IPcScreenInputSink sink, Func<bool> isCurrent)
            {
                Request = request;
                Monitor = monitor;
                this.isCurrent = isCurrent;
                Elevated = sink is IPcScreenSas;
                input = new PcScreenInput(sink);
            }

            public string Check()
            {
                lock (gate) return input.Check(Monitor);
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
                    var reason = input.Check(Monitor);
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
                capture?.Dispose();
                Indicator?.Dispose();
            }
        }
    }
}
