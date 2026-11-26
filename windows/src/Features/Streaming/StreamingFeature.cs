using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Duet
{
    enum StreamMode { Idle, Connecting, Audio, Screen }

    enum AudioOver { WiFiOrUsb, Bluetooth }

    partial class Settings
    {
        public int VideoBitrateMbps = 16;
        public int FrameRateLimit;
        public int MaxSize;
        public bool TurnScreenOff = true;
        public int AudioDelayMs = 100;
        public bool StopOnLock = true;
        public AudioOver AudioOver;
    }

    sealed class StreamingFeature : Feature
    {
        const string EngineMissing = "Duet's streaming engine is missing. Reinstall Duet.";

        readonly WirelessDebugging adb;
        readonly ScrcpyProcess engine;
        BluetoothAudio bluetoothAudio;
        int streamAttempt;
        StreamMode? pendingStream;

        public StreamingFeature(PhoneLink link) : base(link)
        {
            adb = new WirelessDebugging(link);
            engine = new ScrcpyProcess(link.OnUi);
            link.On("adb", message =>
            {
                adb.Update(message);
                Notify();
            });
            link.On("streamRequest", message => OnStreamRequest(message.Str("mode")));
            link.Connected += SendStreamState;
            link.SessionEnding += () => StopStream(null);
            link.SessionClosed += () =>
            {
                StreamError = null;
                if (link.Route == null && Mode != StreamMode.Idle) StopStream("Your phone is out of reach, so Duet stopped streaming.");
            };
            SystemEvents.SessionSwitch += (s, e) => { if (e.Reason == SessionSwitchReason.SessionLock) StopForSystem("PC locked"); };
            SystemEvents.PowerModeChanged += (s, e) => { if (e.Mode == PowerModes.Suspend) StopForSystem("PC going to sleep"); };
        }

        public StreamMode Mode { get; private set; }
        public string StreamError { get; private set; }
        public AdbState Adb => adb.State;
        public bool AudioViaBluetooth => bluetoothAudio != null;
        public bool StreamingReady => Adb.CanEnable;
        public override bool HoldsRoute => Mode != StreamMode.Idle;

        public event Action NeedsStreamingSetup;

        public override IEnumerable<TrayItem> TrayItems()
        {
            if (Mode != StreamMode.Idle) yield return new TrayItem(Mode == StreamMode.Audio ? "Stop audio" : Mode == StreamMode.Screen ? "Stop mirroring" : "Cancel", () => StopStream(null));
            if (Mode != StreamMode.Audio && Mode != StreamMode.Connecting) yield return new TrayItem("Play phone audio", () => StartStream(StreamMode.Audio));
            if (Mode != StreamMode.Screen && Mode != StreamMode.Connecting) yield return new TrayItem("Mirror phone screen", () => StartStream(StreamMode.Screen));
        }

        void OnStreamRequest(string mode)
        {
            if (mode == "audio") StartStream(StreamMode.Audio);
            else if (mode == "screen") StartStream(StreamMode.Screen);
            else if (mode == "stop") StopStream(null);
        }

        void SendStreamState()
        {
            var message = Json.Message("streamState", "mode", Mode.ToString().ToLowerInvariant());
            if (StreamError != null) message["error"] = StreamError;
            if (AudioViaBluetooth) message["via"] = "bluetooth";
            Link.Send(message);
        }

        public async void StartStream(StreamMode mode)
        {
            if (!Link.IsConnected || Mode == StreamMode.Connecting) return;
            var attempt = ++streamAttempt;
            engine.Kill();
            StopBluetoothAudio();
            Mode = StreamMode.Connecting;
            StreamError = null;
            SendStreamState();
            Notify();
            try
            {
                if (mode == StreamMode.Audio && (Link.Settings.AudioOver == AudioOver.Bluetooth || Link.OverBluetooth))
                {
                    await StartBluetoothAudioAsync(attempt);
                    return;
                }
                var serial = await adb.UsbSerialAsync() ?? await adb.ConnectWirelessAdbAsync();
                if (attempt != streamAttempt) return;
                if (!Adb.CanEnable) await adb.GrantAutoEnableAsync(serial);
                if (attempt != streamAttempt) return;
                LaunchEngine(mode, serial);
            }
            catch (StreamFailure failure)
            {
                if (attempt == streamAttempt) FailStream(mode, failure.Code, failure.Message);
            }
            catch (System.ComponentModel.Win32Exception error)
            {
                Log.Write("stream start: " + error);
                if (attempt == streamAttempt) FailStream(mode, "engine-failed", EngineMissing);
            }
        }

        async Task StartBluetoothAudioAsync(int attempt)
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
                Log.Write("bluetooth audio: " + error.Message);
                throw new StreamFailure("bluetooth-unavailable", notReachable);
            }
            if (attempt != streamAttempt) return;
            if (device == null) throw new StreamFailure("bluetooth-unavailable", notReachable);
            var audio = await BluetoothAudio.OpenAsync(device);
            if (attempt != streamAttempt)
            {
                audio.Dispose();
                return;
            }
            bluetoothAudio = audio;
            Action ended = () =>
            {
                if (bluetoothAudio != audio || !audio.IsClosed) return;
                StopBluetoothAudio();
                Mode = StreamMode.Idle;
                StreamError = null;
                SendStreamState();
                Notify();
            };
            audio.StateChanged += () => Link.OnUi(ended);
            Mode = StreamMode.Audio;
            SendStreamState();
            Notify();
            ended();
        }

        void StopBluetoothAudio()
        {
            var audio = bluetoothAudio;
            bluetoothAudio = null;
            audio?.Dispose();
        }

        void FailStream(StreamMode mode, string code, string message)
        {
            Mode = StreamMode.Idle;
            var needsSetup = !Adb.CanEnable && (code == "needs-adb-pairing" || code == "adb-unavailable");
            StreamError = needsSetup ? null : code;
            SendStreamState();
            Notify();
            if (needsSetup)
            {
                pendingStream = mode;
                NeedsStreamingSetup?.Invoke();
            }
            else ShowToast("Could not start streaming", message);
        }

        public async Task<string> SetUpStreamingAsync()
        {
            if (!Link.IsConnected) return "Your phone isn't connected to Duet right now.";
            try
            {
                if (!await adb.GrantAutoEnableAsync(await adb.UsbSerialAsync() ?? await adb.ConnectWirelessAdbAsync()))
                    return "Your phone refused the permission Duet needs to turn on wireless debugging by itself. On Xiaomi phones, also turn on USB debugging (Security settings) in Developer options.";
            }
            catch (StreamFailure failure)
            {
                return failure.Message;
            }
            catch (System.ComponentModel.Win32Exception error)
            {
                Log.Write("streaming setup: " + error);
                return EngineMissing;
            }
            var mode = pendingStream;
            pendingStream = null;
            ShowToast("Streaming is ready", "From now on Duet connects to " + Link.Phone.Name + " for streaming on its own.");
            if (mode != null) StartStream(mode.Value);
            return null;
        }

        public async Task<string> PairWirelessDebuggingAsync(string code)
        {
            if (Link.OverBluetooth) return "Wireless debugging needs your phone connected over Wi-Fi.";
            if (Link.Route == null || Adb.PairingPort == null) return "Open Pair device with pairing code on the phone first.";
            var target = Link.Route.Host + ":" + Adb.PairingPort;
            bool paired;
            try
            {
                paired = await Task.Run(() => Engine.Pair(target, code));
            }
            catch (System.ComponentModel.Win32Exception error)
            {
                Log.Write("adb pair: " + error);
                return EngineMissing;
            }
            if (!paired) return "That code didn't work. Check it, or close and reopen the pairing screen on the phone for a new one.";
            return await SetUpStreamingAsync();
        }

        void LaunchEngine(StreamMode mode, string serial)
        {
            engine.Launch(mode, serial, Link.Settings, Link.Phone?.Name ?? "Phone", (failedEarly, problem) =>
            {
                Mode = StreamMode.Idle;
                StreamError = failedEarly ? "engine-failed" : null;
                SendStreamState();
                Notify();
                if (failedEarly) ShowToast("Streaming stopped", problem);
            });
            Mode = mode;
            SendStreamState();
            Notify();
        }

        public void ApplyStreamSettings(bool audio, bool screen)
        {
            if ((Mode == StreamMode.Audio && audio) || (Mode == StreamMode.Screen && screen)) StartStream(Mode);
        }

        public void StopStream(string reason)
        {
            streamAttempt++;
            engine.Kill();
            StopBluetoothAudio();
            if (Mode == StreamMode.Idle) return;
            Mode = StreamMode.Idle;
            StreamError = null;
            SendStreamState();
            Notify();
            if (reason != null) ShowToast("Streaming stopped", reason);
        }

        void StopForSystem(string reason)
        {
            if (!Link.Settings.StopOnLock) return;
            Link.OnUi(() => StopStream(null));
            Log.Write("stopped streaming: " + reason);
        }

        public override void Shutdown()
        {
            engine.Kill();
            StopBluetoothAudio();
            Engine.StopAdbServer();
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
