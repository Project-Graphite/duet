using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace Duet
{
    enum AudioOver { WiFi, Bluetooth, Auto, Scrcpy }

    partial class Settings
    {
        public AudioOver AudioOver = AudioOver.Auto;
        public int AudioPlaybackVolume = 100;
    }

    sealed class AudioFeature : Feature
    {
        BluetoothAudio bluetoothAudio;
        readonly WirelessScrcpy wireless;
        readonly Func<bool> usbScrcpyInUse;
        AudioStream stream;
        int attempt;
        string toasted;
        volatile int playbackVolume;

        public AudioFeature(PhoneLink link, WirelessScrcpy wireless, Func<bool> usbScrcpyInUse) : base(link)
        {
            this.wireless = wireless;
            this.usbScrcpyInUse = usbScrcpyInUse;
            link.On("audioRequest", message =>
            {
                if (message.Bool("on")) Start();
                else Stop();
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
                if (wireless.IsOwnedBy(this) || (link.Route == null && State != StreamState.Idle)) Stop("Your phone is out of reach, so Duet stopped its audio.");
            };
            link.PcAway += Stop;
            Over = link.Share("audio.over", value => value is string over && (over == "auto" || over == "wifi" || over == "bluetooth" || over == "scrcpy"),
                () => link.Settings.AudioOver.ToString().ToLowerInvariant(), value =>
            {
                link.Settings.AudioOver = (AudioOver)Enum.Parse(typeof(AudioOver), (string)value, ignoreCase: true);
                link.Settings.Save();
                if (State == StreamState.Idle) return;
                Stop();
                Start();
            });
            SilencePhone = link.SharePhone("audio.silencePhone", value => value is bool);
            playbackVolume = Math.Max(0, Math.Min(100, link.Settings.AudioPlaybackVolume));
            PlaybackVolume = link.Share("audio.playbackVolume", value => value is int level && level >= 0 && level <= 100,
                () => playbackVolume, value =>
                {
                    playbackVolume = (int)value;
                    if (Via == "scrcpy") ApplyScrcpyVolume();
                    link.Settings.AudioPlaybackVolume = playbackVolume;
                    link.Settings.Save();
                });
        }

        public SharedSetting Over { get; }
        public SharedSetting SilencePhone { get; }
        public SharedSetting PlaybackVolume { get; }

        public StreamState State { get; private set; }
        public string Via { get; private set; }
        public string Error { get; private set; }
        public string Waiting { get; private set; }
        public override bool HoldsRoute => State != StreamState.Idle;

        public NativeMedia.Latency? Latency => stream?.Latency;

        public override string Title => "Phone audio";
        public override string Glyph => "Speaker";
        public override bool Active => State == StreamState.On;

        public override string Status => !Link.IsConnected ? null
            : State == StreamState.On ? (Via == "bluetooth" ? "Playing over Bluetooth" : Via == "scrcpy" ? "Playing over Wi-Fi with scrcpy" : SilencePhone.Value as bool? == false ? "Playing · the phone plays too" : "Playing")
            : State == StreamState.Connecting ? StreamText.Waiting(Waiting)
            : StreamText.Problem(Error) ?? "Ready";

        public override IEnumerable<FeatureAction> TrayItems()
        {
            if (!Link.IsConnected) yield break;
            yield return State == StreamState.Idle ? new FeatureAction("Play phone audio", Start) : new FeatureAction(State == StreamState.On ? "Stop phone audio" : "Cancel", Stop);
        }

        public override System.Windows.FrameworkElement CreateView() => new AudioView(Link, this);

        void SendState()
        {
            var message = Json.Message("audioState", "state", State.ToString().ToLowerInvariant());
            if (State == StreamState.On) message["via"] = Via;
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

        public override FeatureAction Quick => new FeatureAction("Play phone audio", Start);

        public async void Start()
        {
            if (!Link.IsConnected || State != StreamState.Idle) return;
            var current = ++attempt;
            toasted = null;
            ClearResult();
            Set(StreamState.Connecting, null, null);
            var mode = Link.Settings.AudioOver;
            if (mode == AudioOver.Scrcpy)
            {
                await StartScrcpy(current);
                return;
            }
            var preferBluetooth = mode == AudioOver.Auto && !Link.OverAway && BluetoothAudio.Supported &&
                Link.BluetoothRadio == BluetoothRadio.On && Link.PhoneBluetooth != "denied" && Link.PhoneBluetooth != "off";
            if (Link.OverBluetooth || mode == AudioOver.Bluetooth || preferBluetooth)
            {
                try
                {
                    await StartBluetoothAsync(current);
                    return;
                }
                catch (StreamFailure failure)
                {
                    if (current != attempt) return;
                    if (!preferBluetooth || !Link.HasStreamRoute)
                    {
                        Set(StreamState.Idle, null, failure.Code);
                        ReportError("Could not play your phone's audio", failure.Message);
                        return;
                    }
                    Log.Write("Bluetooth audio unavailable, trying Wi-Fi: " + failure.Message);
                }
            }
            if (!NativeMedia.Usable)
            {
                Set(StreamState.Idle, null, "unavailable");
                ReportError("Could not play your phone's audio", NativeMedia.UnusableMessage);
                return;
            }
            var opening = new AudioStream(this);
            stream = opening;
            opening.Channel = Link.OpenStream("audio", new Dictionary<string, object> { ["codecs"] = new[] { "aac", "pcm" } }, opening);
        }

        public void Stop() => Stop(null);

        void Stop(string reason)
        {
            attempt++;
            StopBluetooth();
            wireless.Stop(this);
            var closing = stream;
            stream = null;
            closing?.Channel?.Close("stopped-on-pc");
            if (State == StreamState.Idle) return;
            Set(StreamState.Idle, null, null);
            if (reason != null) ReportError("Phone audio stopped", reason);
        }

        void OnPending(AudioStream from, string reason)
        {
            if (from != stream) return;
            Waiting = reason;
            Notify();
            if (reason == toasted) return;
            toasted = reason;
            if (reason == "tap") ShowToast(PopupKind.Errors, "Tap Duet on " + Link.Phone.Name, "Tap the notification on the phone to share its audio with this PC.");
            else if (reason == "consent") ShowToast(PopupKind.Errors, "Allow audio sharing on " + Link.Phone.Name, "Approve the Android dialog to share phone audio.");
            else if (reason == "permission") ShowToast(PopupKind.Errors, "Allow audio recording on " + Link.Phone.Name, "Open Duet on the phone and allow it to record audio, so it can share what plays.");
        }

        void OnReady(AudioStream from, string problem)
        {
            if (from != stream) return;
            if (problem == null)
            {
                Set(StreamState.On, "wifi", null);
                return;
            }
            stream = null;
            from.Channel.Close("player-failed");
            Set(StreamState.Idle, null, "unavailable");
            ReportError("Could not play your phone's audio", problem);
        }

        void OnEnded(AudioStream from, string reason)
        {
            if (from != stream) return;
            stream = null;
            Set(StreamState.Idle, null, from.Failure != null ? "unavailable" : StreamErrors.For(reason));
            var explanation = from.Failure ?? (reason == "declined" ? "Sharing was declined on the phone."
                : reason == "timeout" ? "Nobody allowed sharing on the phone in time."
                : reason == "capture-lost" ? "The phone stopped sharing its audio."
                : reason == "silent" ? "Nothing played on the phone for 5 minutes."
                : reason == "needs-wifi" ? "Audio from the phone needs Wi-Fi."
                : reason == "connection-lost" || reason == "protocol-error" ? "The connection to the phone dropped."
                : reason == "busy" || reason == "unavailable" ? "The phone can't share its audio right now."
                : null);
            if (explanation != null) ReportError("Phone audio stopped", explanation);
        }

        async Task StartBluetoothAsync(int current)
        {
            if (!BluetoothAudio.Supported) throw new StreamFailure("bluetooth-unavailable", "Bluetooth audio needs Windows 10 version 2004 or later.");
            if (Link.BluetoothRadio == BluetoothRadio.Missing) throw new StreamFailure("bluetooth-unavailable", "This PC has no Bluetooth, so it can't play your phone's audio over Bluetooth.");
            if (Link.BluetoothRadio == BluetoothRadio.Off) throw new StreamFailure("bluetooth-unavailable", "Bluetooth is off on this PC. Turn it on in Windows settings, then try again.");
            var name = Link.Phone.Name;
            var notReachable = Link.PhoneBluetooth == "denied" ? "Allow Nearby devices for Duet on " + name + ", then try again."
                : Link.PhoneBluetooth == "off" ? "Turn on Bluetooth on " + name + ", then try again."
                : "Pair " + name + " with this PC in Windows Bluetooth settings, then try again.";
            BluetoothPhone device;
            try
            {
                device = await Link.PairedBluetoothDeviceAsync();
            }
            catch (IOException error)
            {
                Log.Write("bluetooth audio: " + Log.Describe(error));
                throw new StreamFailure("bluetooth-unavailable", notReachable);
            }
            if (current != attempt) return;
            if (device == null) throw new StreamFailure("bluetooth-unavailable", notReachable);
            var audio = await BluetoothAudio.OpenAsync(device);
            if (current != attempt)
            {
                audio.Dispose();
                return;
            }
            bluetoothAudio = audio;
            Action ended = () =>
            {
                if (bluetoothAudio != audio || !audio.IsClosed) return;
                StopBluetooth();
                Set(StreamState.Idle, null, null);
            };
            audio.StateChanged += () => Link.OnUi(ended);
            Set(StreamState.On, "bluetooth", null);
            ended();
        }

        async Task StartScrcpy(int current)
        {
            try
            {
                if (!Link.HasStreamRoute || Link.OverAway) throw new StreamFailure("needs-wifi", "Connect both devices to the same Wi-Fi network.");
                if (Link.Grants?.SecureSettings != true) throw new StreamFailure("needs-extras", "Set up Hands-free extras once with a USB cable to use scrcpy (Wi-Fi).");
                if (usbScrcpyInUse()) throw new StreamFailure("busy", "Stop USB scrcpy before playing phone audio over Wi-Fi.");
                if (!NativeMedia.Usable) throw new StreamFailure("unavailable", NativeMedia.UnusableMessage);
                if (!await wireless.Start(this, new ScrcpyOptions { AudioOnly = true }, (failed, reason) =>
                {
                    if (current != attempt) return;
                    Set(StreamState.Idle, null, failed ? "unavailable" : null);
                    if (failed) ReportError("Phone audio stopped", reason);
                })) return;

                var started = Stopwatch.StartNew();
                while (current == attempt && wireless.IsOwnedBy(this))
                {
                    if (NativeMedia.Headless || ApplyScrcpyVolume())
                    {
                        Set(StreamState.On, "scrcpy", null);
                        return;
                    }
                    if (started.ElapsedMilliseconds >= 10000) throw new StreamFailure("unavailable", "scrcpy didn't start playing audio on this PC.");
                    await Task.Delay(100);
                }
            }
            catch (StreamFailure failure)
            {
                if (current != attempt) return;
                wireless.Stop(this);
                Set(StreamState.Idle, null, failure.Code);
                ReportError("Could not play your phone's audio", failure.Message);
            }
        }

        bool ApplyScrcpyVolume()
        {
            var pid = wireless.IsOwnedBy(this) ? wireless.ProcessId : null;
            return pid.HasValue && !NativeMedia.Headless && NativeMedia.DuetAudioSetProcessVolume((uint)pid.Value, playbackVolume / 100f) == 0;
        }

        void StopBluetooth()
        {
            var audio = bluetoothAudio;
            bluetoothAudio = null;
            audio?.Dispose();
        }

        public override void Shutdown()
        {
            StopBluetooth();
            wireless.Stop(this, sync: true);
            stream?.Channel?.Close("stopped-on-pc");
        }

        internal static void ApplyPlaybackVolume(byte[] pcm, int volume) => ApplyPlaybackVolume(pcm, volume, pcm.Length);

        static void ApplyPlaybackVolume(byte[] pcm, int volume, int length)
        {
            if (volume == 100) return;
            if (volume == 0)
            {
                Array.Clear(pcm, 0, length);
                return;
            }
            for (var index = 0; index + 1 < length; index += 2)
            {
                var sample = (short)(pcm[index] | (pcm[index + 1] << 8));
                var scaled = sample * volume / 100;
                pcm[index] = (byte)scaled;
                pcm[index + 1] = (byte)(scaled >> 8);
            }
        }

        sealed class AudioStream : IStreamReceiver
        {
            readonly AudioFeature feature;
            readonly object gate = new object();
            readonly NativeMedia.AudioPacketCallback decoded;
            IntPtr player;
            IntPtr decoder;
            bool aac;
            int sampleRate;
            int channels;
            int played;
            public StreamChannel Channel;
            public volatile string Failure;

            public AudioStream(AudioFeature feature)
            {
                this.feature = feature;
                decoded = (flags, pts, data, size) =>
                {
                    var pcm = new byte[size];
                    Marshal.Copy(data, pcm, 0, size);
                    played = Play(pcm, size);
                    return 0;
                };
            }

            public NativeMedia.Latency? Latency
            {
                get
                {
                    lock (gate) return player != IntPtr.Zero && NativeMedia.DuetAudioGetLatency(player, out var latency) >= 0 ? latency : (NativeMedia.Latency?)null;
                }
            }

            public void Pending(string reason) => feature.Link.OnUi(() => feature.OnPending(this, reason));

            public void Ready(Dictionary<string, object> parameters)
            {
                var result = NativeMedia.DuetAudioOpen(NativeMedia.Headless ? NativeMedia.AudioMuted : 0, out var opened);
                if (result >= 0) lock (gate)
                {
                    player = opened;
                    aac = parameters.Str("codec") == "aac";
                    sampleRate = parameters.Int("sampleRate") ?? 48000;
                    channels = parameters.Int("channels") ?? 2;
                }
                feature.Link.OnUi(() => feature.OnReady(this, result < 0 ? "Windows couldn't open audio playback (0x" + result.ToString("X8") + ")." : null));
            }

            public void Packet(PacketFlags flags, long pts, byte[] payload, int length)
            {
                int result;
                lock (gate)
                {
                    if (player == IntPtr.Zero) return;
                    if (!aac) result = Play(payload, length);
                    else if (flags.HasFlag(PacketFlags.Config))
                    {
                        if (decoder != IntPtr.Zero) NativeMedia.DuetAacDecoderClose(decoder);
                        decoder = IntPtr.Zero;
                        result = NativeMedia.DuetAacDecoderOpen(sampleRate, channels, payload, length, out decoder);
                    }
                    else if (decoder == IntPtr.Zero) result = 0;
                    else
                    {
                        played = 0;
                        result = NativeMedia.DuetAacDecoderDecode(decoder, payload, length, pts, decoded);
                        if (result >= 0) result = played;
                    }
                }
                if (result >= 0 || Failure != null) return;
                Log.Write("audio: the player refused a packet of " + length + " bytes (0x" + result.ToString("X8") + ")");
                Failure = "The phone sent audio Duet can't play (0x" + result.ToString("X8") + "). Updating Duet on the phone and on this PC usually fixes this.";
                Channel.Close("player-failed");
            }

            int Play(byte[] pcm, int length)
            {
                ApplyPlaybackVolume(pcm, feature.playbackVolume, length);
                return NativeMedia.DuetAudioPush(player, pcm, (uint)length);
            }

            public void Ended(string reason)
            {
                lock (gate)
                {
                    if (decoder != IntPtr.Zero) NativeMedia.DuetAacDecoderClose(decoder);
                    decoder = IntPtr.Zero;
                    if (player != IntPtr.Zero) NativeMedia.DuetAudioClose(player);
                    player = IntPtr.Zero;
                }
                feature.Link.OnUi(() => feature.OnEnded(this, reason));
            }
        }
    }

    sealed class StreamFailure : Exception
    {
        public readonly string Code;

        public StreamFailure(string code, string message) : base(message)
        {
            Code = code;
        }
    }
}
