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
        TimeSpan retryDelay = FirstRetry;
        string toasted;
        string requestedFacing;

        public CameraFeature(PhoneLink link) : base(link)
        {
            callback = (context, kind, client, openedWidth, openedHeight) =>
            {
                if (kind == NativeMedia.CameraKeyFrameNeeded) stream?.Channel?.Send(Json.Message("keyframe"));
                else link.OnUi(() => OnCamera(kind, openedWidth, openedHeight));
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
            ApplyEnabled();
        }

        public CameraState State { get; private set; }
        public string Detail { get; private set; }
        public string FacingInUse { get; private set; }
        public string[] Facings { get; private set; }
        string Facing => Link.Settings.CameraFacing == CameraFacing.Front ? "front" : "back";

        public override string Title => "Camera";
        public override bool Active => State == CameraState.Streaming;

        public override string Status
        {
            get
            {
                switch (State)
                {
                    case CameraState.Off: return "Off. Apps on this PC can't pick your phone as a camera.";
                    case CameraState.Unavailable:
                        return Detail == "needs-windows-11" ? "Using your phone as a camera needs Windows 11."
                            : Detail == "not-registered" ? "The Duet camera isn't installed on this PC. Reinstall Duet to add it."
                            : Detail == "native-missing" ? NativeMedia.UnusableMessage
                            : Detail == "in-use" ? "Someone else signed in to this PC is using the Duet camera."
                            : "Windows couldn't start the Duet camera. The logs folder in Settings has the details.";
                    case CameraState.NoPhone:
                        return Detail == "needs-wifi" ? "An app wants the camera, but it needs Wi-Fi and your phone is connected over Bluetooth."
                            : "An app wants the camera. Connect your phone to show its camera.";
                    case CameraState.Starting: return "Starting your phone's camera…";
                    case CameraState.WaitingOnPhone:
                        return Detail == "tap" ? "Tap the Duet notification on your phone to start the camera."
                            : Detail == "permission" ? "Allow camera access for Duet on your phone."
                            : "Waiting for your phone…";
                    case CameraState.Streaming: return "Apps on this PC see your phone's " + FacingInUse + " camera.";
                    case CameraState.Interrupted:
                        return Detail == "declined" ? "Your phone declined the camera. Close the camera in the app and open it again to retry."
                            : "Your phone's camera stopped. Duet tries again shortly.";
                    default: return "Ready. Pick “Duet” as the camera in any app.";
                }
            }
        }

        public override FeatureAction MainAction => State == CameraState.Off ? new FeatureAction("Turn on", () => SetEnabled(true)) : null;

        public void SetEnabled(bool enabled)
        {
            Link.Settings.CameraEnabled = enabled;
            Link.Settings.Save();
            ApplyEnabled();
        }

        public override System.Windows.FrameworkElement CreateView() => new CameraView(Link, this);

        public void ApplyEnabled()
        {
            if (!Link.Settings.CameraEnabled) StopCamera(CameraState.Off, null);
            else if (camera == IntPtr.Zero) StartCamera();
        }

        public void ApplyFacing()
        {
            if (stream == null || Facing == FacingInUse || (Facings != null && !Facings.Contains(Facing))) return;
            requestedFacing = Facing;
            stream.Channel?.Send(Json.Message("facing", "value", Facing));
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

        void OnCamera(int kind, uint openedWidth, uint openedHeight)
        {
            if (camera == IntPtr.Zero) return;
            if (kind == NativeMedia.CameraOpened)
            {
                width = openedWidth;
                height = openedHeight;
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
            if (stream != null || retry.IsEnabled) return;
            var opening = new CameraStream(this, width, height);
            stream = opening;
            Set(CameraState.Starting, null);
            opening.Channel = Link.OpenStream("camera", new Dictionary<string, object>
            {
                ["facing"] = Facing,
                ["width"] = (int)width,
                ["height"] = (int)height,
                ["fps"] = 30,
                ["bitrate"] = width * height >= 1920 * 1080 ? 8000000 : 4000000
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
            if (reason == "tap") ShowToast("Tap Duet on " + Link.Phone.Name, "An app on this PC wants the camera. Tap the Duet notification on the phone to start it.");
            else ShowToast("Allow the camera on " + Link.Phone.Name, "Open Duet on the phone and allow camera access so this PC can use it.");
        }

        void OnReady(CameraStream from, string facing, string[] facings)
        {
            if (from != stream) return;
            FacingInUse = facing;
            Facings = facings;
            Set(CameraState.Streaming, null);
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

        void Push(CameraStream from, PacketFlags flags, long pts, byte[] payload)
        {
            int result;
            lock (pushGate)
            {
                if (from != stream || camera == IntPtr.Zero) return;
                result = NativeMedia.DuetCameraPush(camera, (byte)(flags & (PacketFlags.Config | PacketFlags.KeyFrame)), pts, payload, (uint)payload.Length);
            }
            if (result < 0)
            {
                Log.Write("camera: the virtual camera refused a packet of " + payload.Length + " bytes (0x" + result.ToString("X8") + ")");
                from.Channel.Close("protocol-error");
                return;
            }
            if (flags.HasFlag(PacketFlags.Config) && pts == 0) Link.OnUi(() => OnFacingConfirmed(from));
        }

        public override void Shutdown() => StopCamera(CameraState.Off, null);

        sealed class CameraStream : IStreamReceiver
        {
            readonly CameraFeature feature;
            public readonly uint Width;
            public readonly uint Height;
            public StreamChannel Channel;

            public CameraStream(CameraFeature feature, uint width, uint height)
            {
                this.feature = feature;
                Width = width;
                Height = height;
            }

            public void Pending(string reason) => feature.Link.OnUi(() => feature.OnPending(this, reason));

            public void Ready(Dictionary<string, object> parameters)
            {
                var facings = parameters.TryGetValue("facings", out var listed) && listed is object[] items ? items.Select(Convert.ToString).ToArray() : null;
                feature.Link.OnUi(() => feature.OnReady(this, parameters.Str("facing"), facings));
            }

            public void Packet(PacketFlags flags, long pts, byte[] payload) => feature.Push(this, flags, pts, payload);

            public void Ended(string reason) => feature.Link.OnUi(() => feature.OnEnded(this, reason));
        }
    }
}
