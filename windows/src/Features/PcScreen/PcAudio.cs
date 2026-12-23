using System;
using System.Collections.Generic;

namespace Duet
{
    interface IPcAudioHost
    {
        IDisposable Start(int bitrate, Action<PacketFlags, long, byte[]> packet, Action<string> ended);
    }

    sealed class PcAudioController
    {
        public const int WiFiBitrate = 128000;
        public const int AwayBitrate = 96000;

        readonly PhoneLink link;
        readonly IPcAudioHost host;
        readonly Func<bool> enabled;
        readonly Func<bool> hasScreen;
        readonly Func<string> desktopError;
        readonly Func<bool> phoneAudioPlaying;
        AudioSession current;
        long lastRequest;

        public StreamState State { get; private set; }

        public PcAudioController(PhoneLink link, IPcAudioHost host, Func<bool> enabled, Func<bool> hasScreen,
            Func<string> desktopError, Func<bool> phoneAudioPlaying)
        {
            this.link = link;
            this.host = host;
            this.enabled = enabled;
            this.hasScreen = hasScreen;
            this.desktopError = desktopError;
            this.phoneAudioPlaying = phoneAudioPlaying;
            link.On("pcAudioRequest", Request);
        }

        public void Connected()
        {
            lastRequest = 0;
            Publish();
        }

        public void PermissionChanged()
        {
            if (!enabled() && Stop(current, "disabled")) return;
            Publish();
        }

        public void OnPhoneAudioChanged()
        {
            if (phoneAudioPlaying() && current != null) Stop(current, "busy");
        }

        public bool Stop(string reason) => Stop(current, reason);

        public void LimitsChanged()
        {
            if (State == StreamState.On && current.Away != link.OverAway) Capture(current);
        }

        void Publish(long? request = null, string reason = null)
        {
            if (!link.IsConnected) return;
            var message = Json.Message("pcAudioState", "enabled", enabled(), "state", State.ToString().ToLowerInvariant());
            if (request.HasValue) message["request"] = request.Value;
            if (reason != null) message["error"] = reason;
            link.Send(message);
        }

        void Request(Dictionary<string, object> message)
        {
            if (!link.IsConnected || !message.TryGetValue("request", out var id) || (!(id is int) && !(id is long)) ||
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

            var error = !enabled() ? "disabled"
                : !link.HasStreamRoute ? "needs-stream-route"
                : !hasScreen() ? "no-session"
                : desktopError() ?? (phoneAudioPlaying() ? "busy" : host == null ? "unavailable" : null);
            if (error != null)
            {
                Publish(request, error);
                return;
            }

            var parameters = new Dictionary<string, object>
            {
                ["request"] = request,
                ["codec"] = "aac",
                ["sampleRate"] = 48000,
                ["channels"] = 2,
                ["bitrate"] = Bitrate
            };

            var session = new AudioSession(request);
            current = session;
            State = StreamState.Connecting;
            Publish(request);
            link.OpenOutgoingAudio(session.Stream, parameters,
                () => link.OnUi(() => Ready(session)),
                reason => link.OnUi(() => Stop(session, reason)));
        }

        int Bitrate => link.OverAway ? AwayBitrate : WiFiBitrate;

        void Ready(AudioSession session)
        {
            if (current != session || session.Stream.IsClosed) return;
            var reason = !enabled() ? "disabled"
                : !hasScreen() ? "no-session"
                : desktopError() ?? (phoneAudioPlaying() ? "busy" : null);
            if (reason != null)
            {
                Stop(session, reason);
                return;
            }
            Capture(session);
        }

        void Capture(AudioSession session)
        {
            var away = session.Away = link.OverAway;
            session.Release();
            var capture = host.Start(Bitrate,
                (flags, pts, payload) => session.Stream.Push(flags, pts, payload),
                ended => link.OnUi(() =>
                {
                    if (session.Away == away) Stop(session, ended);
                }));
            if (capture == null)
            {
                Stop(session, "unavailable");
                return;
            }
            session.Begin(capture);
            State = StreamState.On;
            Publish(session.Request);
        }

        bool Stop(AudioSession session, string reason)
        {
            if (session == null || current != session) return false;
            current = null;
            session.Stop(reason);
            State = StreamState.Idle;
            Publish(session.Request, reason);
            return true;
        }

        sealed class AudioSession
        {
            readonly object gate = new object();
            IDisposable capture;
            bool stopped;

            public readonly long Request;
            public readonly OutgoingVideoStream Stream = new OutgoingVideoStream(audio: true);
            public bool Away;

            public AudioSession(long request)
            {
                Request = request;
            }

            public void Begin(IDisposable opened)
            {
                lock (gate)
                {
                    if (stopped)
                    {
                        opened.Dispose();
                        return;
                    }
                    capture = opened;
                }
            }

            public void Release()
            {
                IDisposable last;
                lock (gate)
                {
                    last = capture;
                    capture = null;
                }
                last?.Dispose();
            }

            public void Stop(string reason)
            {
                lock (gate)
                {
                    stopped = true;
                    Stream.Close(reason ?? "stopped-on-pc");
                }
                Release();
            }
        }
    }
}
