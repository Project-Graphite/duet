using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;

namespace Duet
{
    enum CameraFacing { Back, Front }

    enum CameraState { Off, Unavailable, Idle, NoPhone, Starting, WaitingOnPhone, Streaming, Interrupted }

    partial class Settings
    {
        public bool CameraEnabled = true;
        public CameraFacing CameraFacing;
        public string CameraOrientation = "auto";
        public string CameraQuality = "balanced";
        public int CameraFps = 30;
    }

    sealed class CameraFeature : Feature
    {
        static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(2);
        static readonly TimeSpan LongestRetry = TimeSpan.FromSeconds(30);

        readonly NativeMedia.CameraCallback callback;
        readonly object pushGate = new object();
        readonly DispatcherTimer linger = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        readonly DispatcherTimer retry = new DispatcherTimer();
        IntPtr camera;
        volatile CameraStream stream;
        bool open;
        uint width;
        uint height;
        uint fps;
        TimeSpan retryDelay = FirstRetry;
        string toasted;
        string requestedFacing;

        public CameraFeature(PhoneLink link) : base(link)
        {
            callback = (context, kind, client, openedWidth, openedHeight, openedFps) =>
            {
                if (kind == NativeMedia.CameraKeyFrameNeeded) stream?.Channel?.Send(Json.Message("keyframe"));
                else link.OnUi(() => OnCamera(kind, openedWidth, openedHeight, openedFps));
            };
            linger.Tick += (s, e) =>
            {
                linger.Stop();
                Update();
            };
            retry.Tick += (s, e) =>
            {
                retry.Stop();
                Update();
            };
            link.Connected += Update;
            link.SessionClosed += Update;
            link.Forgotten += () => Facings = null;
            Enabled = link.Share("camera.enabled", value => value is bool, () => link.Settings.CameraEnabled, value =>
            {
                link.Settings.CameraEnabled = (bool)value;
                link.Settings.Save();
                ApplyEnabled();
            });
            Facing = link.Share("camera.facing", value => value is string facing && (facing == "back" || facing == "front"), () => ChosenFacing, value =>
            {
                link.Settings.CameraFacing = (string)value == "front" ? CameraFacing.Front : CameraFacing.Back;
                link.Settings.Save();
                ApplyFacing();
            });
            Orientation = link.Share("camera.orientation", value => value is string orientation && (orientation == "auto" || orientation == "landscape" || orientation == "portrait"), () => link.Settings.CameraOrientation, value =>
            {
                link.Settings.CameraOrientation = (string)value;
                link.Settings.Save();
                stream?.Channel?.Send(Json.Message("orientation", "value", value));
            });
            Quality = link.Share("camera.quality", value => value is string quality && StreamQuality.Scale.ContainsKey(quality), () => link.Settings.CameraQuality, value =>
            {
                link.Settings.CameraQuality = (string)value;
                link.Settings.Save();
                Restart();
            });
            Fps = link.Share("camera.fps", value => value is int fps && (fps == 30 || fps == 60), () => link.Settings.CameraFps, value =>
            {
                link.Settings.CameraFps = (int)value;
                link.Settings.Save();
                Restart();
            });
            if (!Orientation.Valid) link.Settings.CameraOrientation = "auto";
            if (!Quality.Valid) link.Settings.CameraQuality = "balanced";
            if (!Fps.Valid) link.Settings.CameraFps = 30;
            ApplyEnabled();
        }

        public SharedSetting Enabled { get; }
        public SharedSetting Facing { get; }
        public SharedSetting Orientation { get; }
        public SharedSetting Quality { get; }
        public SharedSetting Fps { get; }
        public int[] Rates { get; private set; }

        int RequestedFps => new[] { (int)fps, Link.Settings.CameraFps, Rates?.Max() ?? 30 }.Min();

        void Restart()
        {
            if (stream == null) return;
            StopStream("settings-changed");
            Update();
        }

        public CameraState State { get; private set; }
        public string Detail { get; private set; }
        public string FacingInUse { get; private set; }
        public string[] Facings { get; private set; }
        string ChosenFacing => Link.Settings.CameraFacing == CameraFacing.Front ? "front" : "back";

        public override string Title => "Camera";
        public override string Glyph => "Camera";
        public override bool Active => State == CameraState.Streaming;

        public override string Status
        {
            get
            {
                switch (State)
                {
                    case CameraState.Off: return "Off";
                    case CameraState.Unavailable:
                        return Detail == "needs-windows-11" ? "Needs Windows 11"
                            : Detail == "not-registered" ? "Not installed. Reinstall Duet."
                            : Detail == "native-missing" ? NativeMedia.UnusableMessage
                            : Detail == "in-use" ? "In use by another person on this PC"
                            : "Couldn't start. See the logs.";
                    case CameraState.NoPhone: return Detail == "needs-wifi" ? "Needs Wi-Fi" : "Waiting for your phone";
                    case CameraState.Starting: return "Starting…";
                    case CameraState.WaitingOnPhone:
                        return Detail == "tap" ? "Tap the notification on your phone"
                            : Detail == "permission" ? "Allow the camera on your phone"
                            : "Waiting for your phone";
                    case CameraState.Streaming: return "In use · " + FacingInUse + " camera";
                    case CameraState.Interrupted: return Detail == "declined" ? "Declined on the phone" : "Stopped. Retrying…";
                    default: return "Ready";
                }
            }
        }

        public override FeatureAction MainAction => State == CameraState.Off ? new FeatureAction("Camera", () => Enabled.Set(true)) : null;

        public FeatureAction PageAction => Link.Settings.CameraEnabled ? new FeatureAction("Turn off camera", () => Enabled.Set(false), Enabled.Changeable) : new FeatureAction("Turn on camera", () => Enabled.Set(true), Enabled.Changeable);

        public string Output => State == CameraState.Streaming ? width + "×" + height + " · " + RequestedFps + " fps" : null;

        public override IEnumerable<PageSection> CreateSections()
        {
            yield return new PageSection("Status", new CameraStatusView(Link, this));
            yield return new PageSection("Settings", new CameraView(Link, this));
        }

        public override IEnumerable<FeedItem> Feed()
        {
            if (State == CameraState.Streaming)
                yield return new FeedItem { Key = "camera", Now = true, Time = DateTime.Now, Title = "This PC is using the phone's camera", Kind = Status, Glyph = Glyph, Actions = new[] { new FeatureAction("Switch camera", () => Facing.Set(FacingInUse == "front" ? "back" : "front")), PageAction }, Open = RequestOpen };
        }

        public void ApplyEnabled()
        {
            if (!Link.Settings.CameraEnabled) StopCamera(CameraState.Off, null);
            else if (camera == IntPtr.Zero) StartCamera();
        }

        public void ApplyFacing()
        {
            if (stream == null || ChosenFacing == FacingInUse || (Facings != null && !Facings.Contains(ChosenFacing))) return;
            requestedFacing = ChosenFacing;
            stream.Channel?.Send(Json.Message("facing", "value", ChosenFacing));
        }

        void StartCamera()
        {
            if (!NativeMedia.Usable)
            {
                Set(CameraState.Unavailable, "native-missing");
                return;
            }
            var result = NativeMedia.DuetCameraStart("Duet", callback, IntPtr.Zero, out camera);
            if (result < 0)
            {
                Log.Write("camera: DuetCameraStart failed with 0x" + result.ToString("X8"));
                Set(CameraState.Unavailable, result == NativeMedia.NotSupported ? "needs-windows-11" : result == NativeMedia.ClassNotRegistered ? "not-registered" : result == NativeMedia.AccessDenied ? "in-use" : "failed");
                return;
            }
            Set(CameraState.Idle, null);
        }

        void StopCamera(CameraState state, string detail)
        {
            retry.Stop();
            linger.Stop();
            open = false;
            StopStream("camera-off");
            lock (pushGate)
            {
                if (camera != IntPtr.Zero)
                {
                    var result = NativeMedia.DuetCameraStop(camera);
                    if (result < 0) Log.Write("camera: DuetCameraStop failed with 0x" + result.ToString("X8"));
                    camera = IntPtr.Zero;
                }
            }
            Set(state, detail);
        }

        void OnCamera(int kind, uint openedWidth, uint openedHeight, uint openedFps)
        {
            if (camera == IntPtr.Zero) return;
            if (kind == NativeMedia.CameraOpened)
            {
                width = openedWidth;
                height = openedHeight;
                fps = openedFps;
                linger.Stop();
            }
            else if (open) linger.Start();
            open = kind == NativeMedia.CameraOpened;
            Update();
        }

        void Update()
        {
            if (camera == IntPtr.Zero) return;
            if (!open && !linger.IsEnabled)
            {
                retry.Stop();
                retryDelay = FirstRetry;
                toasted = null;
                StopStream("camera-closed");
                Set(CameraState.Idle, null);
                return;
            }
            if (!Link.IsConnected || Link.OverBluetooth)
            {
                retry.Stop();
                StopStream("no-phone");
                Set(CameraState.NoPhone, Link.IsConnected ? "needs-wifi" : "not-connected");
                return;
            }
            if (stream != null && (stream.Width != width || stream.Height != height)) StopStream("size-changed");
            if (stream != null && stream.Fps != RequestedFps) StopStream("settings-changed");
            if (stream != null || retry.IsEnabled) return;
            var opening = new CameraStream(this, width, height, RequestedFps);
            stream = opening;
            Set(CameraState.Starting, null);
            opening.Channel = Link.OpenStream("camera", new Dictionary<string, object>
            {
                ["facing"] = ChosenFacing,
                ["width"] = (int)width,
                ["height"] = (int)height,
                ["fps"] = opening.Fps,
                ["bitrate"] = (int)((width * height >= 1920 * 1080 ? 8000000 : 4000000) * StreamQuality.Scale[Link.Settings.CameraQuality]),
                ["orientation"] = Link.Settings.CameraOrientation
            }, opening);
        }

        void StopStream(string reason)
        {
            var closing = stream;
            stream = null;
            FacingInUse = null;
            requestedFacing = null;
            closing?.Channel?.Close(reason);
        }

        void Set(CameraState state, string detail)
        {
            State = state;
            Detail = detail;
            Notify();
        }

        void OnPending(CameraStream from, string reason)
        {
            if (from != stream) return;
            Set(CameraState.WaitingOnPhone, reason);
            if (reason == toasted || (reason != "tap" && reason != "permission")) return;
            toasted = reason;
            if (reason == "tap") ShowToast(PopupKind.Errors, "Tap Duet on " + Link.Phone.Name, "An app on this PC wants to use your camera. Tap the Duet notification on your phone to start sharing.");
            else ShowToast(PopupKind.Errors, "Allow the camera on " + Link.Phone.Name, "Open Duet on the phone and allow camera access so this PC can use it.");
        }

        void OnReady(CameraStream from, string facing, string[] facings, int[] rates)
        {
            if (from != stream) return;
            FacingInUse = facing;
            Facings = facings;
            Rates = rates;
            Set(CameraState.Streaming, null);
            if (from.Fps != RequestedFps) Restart();
        }

        void OnFacingConfirmed(CameraStream from)
        {
            if (from != stream || requestedFacing == null) return;
            FacingInUse = requestedFacing;
            requestedFacing = null;
            Notify();
        }

        void OnEnded(CameraStream from, string reason)
        {
            if (from != stream) return;
            StopStream(reason);
            if (reason == "session-ended" || reason == "forgotten" || reason == "not-connected" || reason == "needs-wifi")
            {
                Update();
                return;
            }
            Set(CameraState.Interrupted, reason);
            if (reason == "declined") return;
            retry.Interval = retryDelay;
            retry.Start();
            retryDelay = TimeSpan.FromTicks(Math.Min(retryDelay.Ticks * 2, LongestRetry.Ticks));
        }

        void Push(CameraStream from, PacketFlags flags, long pts, byte[] payload, int length)
        {
            int result;
            lock (pushGate)
            {
                if (from != stream || camera == IntPtr.Zero) return;
                result = NativeMedia.DuetCameraPush(camera, (byte)(flags & (PacketFlags.Config | PacketFlags.KeyFrame)), pts, payload, (uint)length);
            }
            if (result < 0)
            {
                Log.Write("camera: the virtual camera refused a packet of " + length + " bytes (0x" + result.ToString("X8") + ")");
                from.Channel.Close("protocol-error");
                return;
            }
            if (flags.HasFlag(PacketFlags.Config) && pts == 0) Link.OnUi(() => OnFacingConfirmed(from));
        }

        public override void Shutdown() => StopCamera(CameraState.Off, null);

        public override void Resume() => ApplyEnabled();

        sealed class CameraStream : IStreamReceiver
        {
            readonly CameraFeature feature;
            public readonly uint Width;
            public readonly uint Height;
            public readonly int Fps;
            public StreamChannel Channel;

            public CameraStream(CameraFeature feature, uint width, uint height, int fps)
            {
                this.feature = feature;
                Width = width;
                Height = height;
                Fps = fps;
            }

            public void Pending(string reason) => feature.Link.OnUi(() => feature.OnPending(this, reason));

            public void Ready(Dictionary<string, object> parameters)
            {
                var facings = parameters.TryGetValue("facings", out var listed) && listed is object[] items ? items.Select(Convert.ToString).ToArray() : null;
                var rates = parameters.TryGetValue("rates", out var offered) && offered is object[] values ? values.OfType<int>().Where(rate => rate > 0 && rate <= 120).DefaultIfEmpty(30).ToArray() : null;
                feature.Link.OnUi(() => feature.OnReady(this, parameters.Str("facing"), facings, rates));
            }

            public void Packet(PacketFlags flags, long pts, byte[] payload, int length) => feature.Push(this, flags, pts, payload, length);

            public void Ended(string reason) => feature.Link.OnUi(() => feature.OnEnded(this, reason));
        }
    }
}
