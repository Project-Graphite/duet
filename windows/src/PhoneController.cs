using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Duet
{
    enum LinkState { NotPaired, Searching, Connecting, Pairing, Connected, Disconnected }

    enum StreamMode { Idle, Connecting, Audio, Screen }

    sealed class PhoneNotification
    {
        public string Key;
        public string App;
        public string Title;
        public string Text;
        public DateTime Time;
    }

    sealed class AdbState
    {
        public bool DeveloperOptions;
        public bool WirelessDebugging;
        public bool CanEnable;
        public int? TlsPort;
        public int? PairingPort;
    }

    sealed class PhoneController
    {
        readonly Dispatcher dispatcher;
        readonly Trust trust = Trust.Load();
        public readonly Settings Settings = Settings.Load();
        readonly Discovery discovery;
        readonly DispatcherTimer reconnect = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        PhoneSession session;
        Process engine;
        DateTime lastDirectAttempt = DateTime.MinValue;
        bool connecting;
        bool resumeOnHello;
        StreamMode? pendingStream;
        byte[] pairingNonce;
        TaskCompletionSource<bool> tlsPortWaiter;
        bool batteryWarned;
        bool ringing;

        public LinkState State { get; private set; }
        public StreamMode Mode { get; private set; }
        public string StreamError { get; private set; }
        public string AndroidVersion { get; private set; }
        public int? BatteryLevel { get; private set; }
        public bool Charging { get; private set; }
        public AdbState Adb { get; } = new AdbState();
        public string PairingCode { get; private set; }
        public Announce PairingWith { get; private set; }
        public bool Ringing => ringing;
        public readonly List<PhoneNotification> Notifications = new List<PhoneNotification>();
        public readonly Dictionary<string, Announce> Found = new Dictionary<string, Announce>();
        public PairedPhone Phone => trust.Phone;

        public event Action Changed;
        public event Action<string, string, string> Toast;
        public event Action NeedsStreamingSetup;

        public PhoneController(Dispatcher dispatcher)
        {
            this.dispatcher = dispatcher;
            discovery = new Discovery(trust.PcId, Environment.MachineName);
            discovery.Announced += announce => dispatcher.BeginInvoke(new Action(() => OnAnnounce(announce)));
            reconnect.Tick += (s, e) => TryDirectReconnect();
            SystemEvents.SessionSwitch += (s, e) => { if (e.Reason == SessionSwitchReason.SessionLock) StopForSystem("PC locked"); };
            SystemEvents.PowerModeChanged += (s, e) => { if (e.Mode == PowerModes.Suspend) StopForSystem("PC going to sleep"); };
            State = IdleState;
        }

        LinkState IdleState => Phone == null ? LinkState.NotPaired : Phone.Disconnected ? LinkState.Disconnected : LinkState.Searching;

        public void Start()
        {
            discovery.Start();
            reconnect.Start();
        }

        void Notify() => Changed?.Invoke();

        void OnUi(Action action) => dispatcher.BeginInvoke(action);

        void OnAnnounce(Announce announce)
        {
            var known = Found.TryGetValue(announce.Id, out var previous) && previous.Address.Equals(announce.Address) && previous.Name == announce.Name;
            Found[announce.Id] = announce;
            if (Phone != null && announce.Id == Phone.Id)
            {
                if (Phone.Disconnected && announce.Resume)
                {
                    resumeOnHello = true;
                    SetDisconnected(false);
                }
                else if (!Phone.Disconnected && announce.Disconnected && !resumeOnHello && session == null)
                {
                    SetDisconnected(true);
                    return;
                }
                if (session == null && !connecting && State == LinkState.Searching) Connect(announce.Address, announce.Port, false);
            }
            else if (!known) Notify();
        }

        public bool AddingPhone { get; set; }

        void TryDirectReconnect()
        {
            discovery.Probing = session == null || AddingPhone;
            if (Phone == null || session != null || connecting || State != LinkState.Searching || Phone.Host == null) return;
            if (DateTime.UtcNow - lastDirectAttempt < TimeSpan.FromSeconds(10)) return;
            lastDirectAttempt = DateTime.UtcNow;
            if (IPAddress.TryParse(Phone.Host, out var host)) Connect(host, Phone.Port, true);
        }

        void Connect(IPAddress host, int port, bool quiet)
        {
            var phone = Phone;
            connecting = true;
            if (!quiet)
            {
                State = LinkState.Connecting;
                Notify();
            }
            Task.Run(() => TlsChannel.Open(host, port, phone.Fingerprint, 4000)).ContinueWith(opened => OnUi(() =>
            {
                connecting = false;
                if (opened.IsFaulted)
                {
                    Log.Write("connect " + host + ":" + port + ": " + opened.Exception.GetBaseException().Message);
                    if (State == LinkState.Connecting) State = IdleState;
                    Notify();
                    return;
                }
                if (Phone == null || Phone.Id != phone.Id || session != null)
                {
                    opened.Result.Dispose();
                    return;
                }
                Attach(new PhoneSession(opened.Result));
                session.Send(Json.Message("hello", "v", 1, "pcId", trust.PcId, "pcName", Environment.MachineName, "token", phone.Token, "app", Program.Version, "resume", resumeOnHello));
            }));
        }

        void Attach(PhoneSession newSession)
        {
            session = newSession;
            discovery.Probing = false;
            newSession.Received += message => OnUi(() => { if (session == newSession) Handle(message); });
            newSession.Closed += reason => OnUi(() => OnClosed(newSession, reason));
            newSession.Start();
        }

        void OnClosed(PhoneSession closedSession, string reason)
        {
            if (session != closedSession) return;
            Log.Write("session closed: " + reason);
            session = null;
            var wasPairing = State == LinkState.Pairing;
            State = IdleState;
            PairingCode = null;
            PairingWith = null;
            BatteryLevel = null;
            discovery.Probing = true;
            if (Mode != StreamMode.Idle) StopStream("Your phone is out of reach, so Duet stopped streaming.");
            if (wasPairing) Toast?.Invoke("Pairing stopped", "The phone did not finish pairing.", null);
            Notify();
        }

        void Handle(Dictionary<string, object> message)
        {
            switch (message.Str("t"))
            {
                case "welcome": OnWelcome(message); break;
                case "paired": OnPaired(message); break;
                case "rejected": OnRejected(message); break;
                case "battery": OnBattery(message); break;
                case "adb": OnAdb(message); break;
                case "notification": OnNotification(message); break;
                case "notificationRemoved": Notifications.RemoveAll(n => n.Key == message.Str("key")); Notify(); break;
                case "clipboard": OnClipboard(message.Str("text")); break;
                case "streamRequest": OnStreamRequest(message.Str("mode")); break;
                case "fileOffer": OnFileOffer(message); break;
                case "disconnect": OnPhoneDisconnected(); break;
            }
        }

        void OnWelcome(Dictionary<string, object> message)
        {
            var phone = Phone;
            phone.Name = message.Str("name") ?? phone.Name;
            phone.Model = message.Str("model") ?? phone.Model;
            phone.Manufacturer = message.Str("manufacturer") ?? phone.Manufacturer;
            phone.Host = session.Host.ToString();
            phone.Port = session.Port;
            trust.Remember(phone);
            AndroidVersion = message.Str("android");
            resumeOnHello = false;
            State = LinkState.Connected;
            SendStreamState();
            Notify();
        }

        void SetDisconnected(bool disconnected)
        {
            Phone.Disconnected = disconnected;
            trust.Remember(Phone);
            if (session == null && !connecting) State = IdleState;
            Notify();
        }

        public void Disconnect()
        {
            if (Phone == null) return;
            StopStream(null);
            resumeOnHello = false;
            SetDisconnected(true);
            if (session != null)
            {
                session.Send(Json.Message("disconnect"));
                session.Close("disconnected from the PC");
            }
        }

        public void Reconnect()
        {
            if (Phone == null) return;
            resumeOnHello = true;
            lastDirectAttempt = DateTime.MinValue;
            SetDisconnected(false);
            discovery.ProbeNow();
            TryDirectReconnect();
        }

        void OnPhoneDisconnected()
        {
            StopStream(null);
            SetDisconnected(true);
            Toast?.Invoke("Disconnected from " + Phone.Name, "The phone disconnected. Connect again from Duet or from the phone.", null);
            session.Close("disconnected from the phone");
        }

        void OnRejected(Dictionary<string, object> message)
        {
            var reason = message.Str("reason");
            if (State == LinkState.Pairing)
            {
                Toast?.Invoke("Pairing declined", PairingWith?.Name + " did not pair with this PC.", null);
                CancelPairing();
                return;
            }
            if (reason == "unknown-pc" || reason == "bad-token")
            {
                var name = Phone?.Name;
                trust.Forget(Phone.Id);
                Toast?.Invoke("Pair again", name + " no longer knows this PC. Pair it again from Duet.", null);
            }
            if (reason == "disconnected") SetDisconnected(true);
            session.Close("rejected: " + reason);
        }

        public void StartPairing(Announce announce)
        {
            if (session != null) session.Close("pairing another phone");
            PairingWith = announce;
            State = LinkState.Pairing;
            pairingNonce = new byte[16];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(pairingNonce);
            PairingCode = null;
            Notify();
            Task.Run(() => TlsChannel.Open(announce.Address, announce.Port, null, 4000)).ContinueWith(opened => OnUi(() =>
            {
                if (PairingWith != announce) return;
                if (opened.IsFaulted)
                {
                    Log.Write("pair connect: " + opened.Exception.GetBaseException().Message);
                    CancelPairing();
                    Toast?.Invoke("Could not reach " + announce.Name, "Check that Duet is open on the phone and both are on the same Wi-Fi.", null);
                    return;
                }
                Attach(new PhoneSession(opened.Result) { SilenceLimit = PhoneSession.PairingSilenceLimit });
                PairingCode = TlsChannel.PairingCode(session.Certificate, pairingNonce);
                session.Send(Json.Message("pair", "v", 1, "pcId", trust.PcId, "pcName", Environment.MachineName, "nonce", Convert.ToBase64String(pairingNonce)));
                Notify();
            }));
        }

        public void CancelPairing()
        {
            var pairingSession = State == LinkState.Pairing ? session : null;
            PairingWith = null;
            PairingCode = null;
            State = IdleState;
            pairingSession?.Close("pairing cancelled");
            Notify();
        }

        void OnPaired(Dictionary<string, object> message)
        {
            var announce = PairingWith;
            if (State != LinkState.Pairing || announce == null) return;
            var previous = Phone;
            if (previous != null && previous.Id != announce.Id) trust.Forget(previous.Id);
            trust.Remember(new PairedPhone
            {
                Id = announce.Id,
                Name = announce.Name,
                Model = announce.Model,
                Manufacturer = announce.Manufacturer,
                Fingerprint = session.Fingerprint,
                Token = message.Str("token"),
                Host = announce.Address.ToString(),
                Port = announce.Port
            });
            PairingWith = null;
            PairingCode = null;
            session.SilenceLimit = PhoneSession.NormalSilenceLimit;
            State = LinkState.Connecting;
            Notify();
        }

        public void Forget()
        {
            if (Phone == null) return;
            StopStream(null);
            session?.Send(Json.Message("unpair"));
            session?.Close("forgotten");
            trust.Forget(Phone.Id);
            Notifications.Clear();
            State = LinkState.NotPaired;
            Notify();
        }

        void OnBattery(Dictionary<string, object> message)
        {
            BatteryLevel = message.Int("level");
            Charging = message.Bool("charging");
            if (Charging || BatteryLevel > 20) batteryWarned = false;
            else if (BatteryLevel <= 15 && !batteryWarned)
            {
                batteryWarned = true;
                Toast?.Invoke(Phone.Name + " battery is low", BatteryLevel + "% left.", null);
            }
            Notify();
        }

        void OnAdb(Dictionary<string, object> message)
        {
            Adb.WirelessDebugging = message.Bool("wirelessDebugging");
            Adb.CanEnable = message.Bool("canEnable");
            Adb.TlsPort = message.Int("tlsPort");
            Adb.PairingPort = message.Int("pairingPort");
            Adb.DeveloperOptions = message.Bool("developerOptions");
            if (Adb.TlsPort != null) tlsPortWaiter?.TrySetResult(true);
            Notify();
        }

        void OnNotification(Dictionary<string, object> message)
        {
            if (!Settings.MirrorNotifications) return;
            var key = message.Str("key");
            var isUpdate = Notifications.RemoveAll(n => n.Key == key) > 0;
            var notification = new PhoneNotification
            {
                Key = key,
                App = message.Str("app") ?? message.Str("package") ?? "Phone",
                Title = message.Str("title") ?? "",
                Text = message.Str("text") ?? "",
                Time = DateTimeOffset.FromUnixTimeMilliseconds(message.Long("time")).LocalDateTime
            };
            Notifications.Insert(0, notification);
            if (Notifications.Count > 30) Notifications.RemoveRange(30, Notifications.Count - 30);
            if (!isUpdate) Toast?.Invoke(notification.App + (notification.Title.Length > 0 ? ": " + notification.Title : ""), notification.Text, null);
            Notify();
        }

        public void ClearNotifications()
        {
            Notifications.Clear();
            Notify();
        }

        void OnClipboard(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (!ClipboardText.TrySet(text))
            {
                Toast?.Invoke("Could not copy from " + Phone.Name, "Another app is holding the clipboard. Try again.", null);
                return;
            }
            Toast?.Invoke("Copied from " + Phone.Name, text.Length > 120 ? text.Substring(0, 120) + "…" : text, null);
        }

        public void SendClipboard()
        {
            if (session == null || State != LinkState.Connected) return;
            var text = ClipboardText.TryGet();
            if (text == null)
            {
                Toast?.Invoke("Could not read the clipboard", "Another app is holding the clipboard. Try again.", null);
                return;
            }
            if (text.Length == 0)
            {
                Toast?.Invoke("Nothing to send", "The clipboard has no text.", null);
                return;
            }
            session.Send(Json.Message("clipboard", "text", text));
            Toast?.Invoke("Sent to " + Phone.Name, "The clipboard text is on your phone.", null);
        }

        public void Ring()
        {
            if (session == null || State != LinkState.Connected) return;
            ringing = !ringing;
            session.Send(Json.Message(ringing ? "ring" : "stopRing"));
            Notify();
        }

        void OnFileOffer(Dictionary<string, object> message)
        {
            var phone = Phone;
            var host = session.Host;
            var port = session.Port;
            var name = message.Str("name") ?? "file";
            Task.Run(() => FileTransfer.Fetch(phone, trust.PcId, host, port, message.Str("id"), name, message.Long("size"))).ContinueWith(fetched => OnUi(() =>
            {
                if (fetched.IsFaulted)
                {
                    Log.Write("file fetch: " + fetched.Exception.GetBaseException());
                    Toast?.Invoke("Could not receive " + name, fetched.Exception.GetBaseException().Message, null);
                }
                else Toast?.Invoke("Received from " + phone.Name, Path.GetFileName(fetched.Result) + " is in Downloads\\Duet.", fetched.Result);
            }));
        }

        public void SendFiles(IEnumerable<string> paths)
        {
            if (session == null || State != LinkState.Connected) return;
            var phone = Phone;
            var host = session.Host;
            var port = session.Port;
            var files = paths.Where(File.Exists).ToList();
            if (files.Count == 0) return;
            Task.Run(() =>
            {
                foreach (var file in files) FileTransfer.Send(phone, trust.PcId, host, port, file);
            }).ContinueWith(sent => OnUi(() =>
            {
                if (sent.IsFaulted)
                {
                    Log.Write("file send: " + sent.Exception.GetBaseException());
                    Toast?.Invoke("Could not send to " + phone.Name, sent.Exception.GetBaseException().Message, null);
                }
                else Toast?.Invoke("Sent to " + phone.Name, files.Count == 1 ? Path.GetFileName(files[0]) + " is in Downloads/Duet on your phone." : files.Count + " files are in Downloads/Duet on your phone.", null);
            }));
        }

        void OnStreamRequest(string mode)
        {
            if (mode == "audio") StartStream(StreamMode.Audio);
            else if (mode == "screen") StartStream(StreamMode.Screen);
            else if (mode == "stop") StopStream(null);
        }

        void SendStreamState()
        {
            var mode = Mode.ToString().ToLowerInvariant();
            session?.Send(StreamError == null ? Json.Message("streamState", "mode", mode) : Json.Message("streamState", "mode", mode, "error", StreamError));
        }

        public async void StartStream(StreamMode mode)
        {
            if (session == null || State != LinkState.Connected || Mode == StreamMode.Connecting) return;
            KillEngine();
            Mode = StreamMode.Connecting;
            StreamError = null;
            SendStreamState();
            Notify();
            try
            {
                var serial = await ConnectAdbAsync();
                if (!Adb.CanEnable) await GrantAutoEnableAsync(serial);
                if (Mode != StreamMode.Connecting) return;
                LaunchEngine(mode, serial);
            }
            catch (StreamFailure failure)
            {
                FailStream(mode, failure.Code, failure.Message);
            }
            catch (System.ComponentModel.Win32Exception error)
            {
                Log.Write("stream start: " + error);
                FailStream(mode, "engine-failed", error.Message);
            }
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
            else Toast?.Invoke("Could not start streaming", message, null);
        }

        async Task GrantAutoEnableAsync(string serial)
        {
            await Task.Run(() => Engine.GrantSecureSettings(serial));
            session?.Send(Json.Message("enableWirelessDebugging"));
        }

        public bool StreamingReady => Adb.CanEnable;

        public async Task<string> SetUpStreamingAsync()
        {
            if (session == null || State != LinkState.Connected) return "Your phone isn't connected to Duet right now.";
            try
            {
                await GrantAutoEnableAsync(await ConnectAdbAsync());
            }
            catch (StreamFailure failure)
            {
                return failure.Message;
            }
            catch (System.ComponentModel.Win32Exception error)
            {
                Log.Write("streaming setup: " + error);
                return "Duet's streaming engine is missing. Reinstall Duet.";
            }
            var mode = pendingStream;
            pendingStream = null;
            Toast?.Invoke("Streaming is ready", "From now on Duet connects to " + Phone.Name + " for streaming on its own.", null);
            if (mode != null) StartStream(mode.Value);
            return null;
        }

        async Task<string> ConnectAdbAsync()
        {
            var model = Phone.Model;
            var usb = await Task.Run(() => Engine.UsbSerial(model));
            if (usb != null) return usb;
            if (session == null) throw new StreamFailure("adb-unavailable", "The phone disconnected.");
            var host = session.Host.ToString();
            if (!Adb.WirelessDebugging && Adb.CanEnable && Adb.TlsPort == null)
            {
                tlsPortWaiter = new TaskCompletionSource<bool>();
                session.Send(Json.Message("enableWirelessDebugging"));
                await Task.WhenAny(tlsPortWaiter.Task, Task.Delay(5000));
                if (session == null) throw new StreamFailure("adb-unavailable", "The phone disconnected.");
            }
            var targets = new List<string>();
            if (Adb.TlsPort != null) targets.Add(host + ":" + Adb.TlsPort);
            targets.Add(host + ":5555");
            foreach (var target in targets)
            {
                var serial = await Task.Run(() => Engine.ConnectedSerial(target));
                if (serial != null) return serial;
            }
            foreach (var target in await Task.Run(() => Engine.MdnsTargets(host)))
            {
                var serial = await Task.Run(() => Engine.ConnectedSerial(target));
                if (serial != null) return serial;
            }
            if (Adb.WirelessDebugging || Adb.TlsPort != null) throw new StreamFailure("needs-adb-pairing", "This PC is not paired for wireless debugging yet.");
            throw new StreamFailure("adb-unavailable", "Turn on Wireless debugging in Developer options on your phone, then try again.");
        }

        public async Task<string> PairWirelessDebuggingAsync(string code)
        {
            if (session == null || Adb.PairingPort == null) return "Open Pair device with pairing code on the phone first.";
            var target = session.Host + ":" + Adb.PairingPort;
            if (!await Task.Run(() => Engine.Pair(target, code))) return "That code didn't work. Check it, or close and reopen the pairing screen on the phone for a new one.";
            return await SetUpStreamingAsync();
        }

        void LaunchEngine(StreamMode mode, string serial)
        {
            var process = new Process
            {
                StartInfo = new ProcessStartInfo(Engine.ScrcpyPath, EngineArguments(mode, serial))
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WorkingDirectory = Path.GetDirectoryName(Engine.ScrcpyPath)
                },
                EnableRaisingEvents = true
            };
            var lastError = "";
            process.OutputDataReceived += (s, e) => { if (e.Data != null) Log.Write("scrcpy: " + e.Data); };
            process.ErrorDataReceived += (s, e) => { if (e.Data == null) return; Log.Write("scrcpy: " + e.Data); if (e.Data.StartsWith("ERROR")) lastError = e.Data; };
            var started = DateTime.UtcNow;
            process.Exited += (s, e) => OnUi(() =>
            {
                if (engine != process) return;
                engine = null;
                var failedEarly = process.ExitCode != 0 && DateTime.UtcNow - started < TimeSpan.FromSeconds(5);
                Mode = StreamMode.Idle;
                StreamError = failedEarly ? "engine-failed" : null;
                SendStreamState();
                Notify();
                if (failedEarly) Toast?.Invoke("Streaming stopped", lastError.Length > 0 ? lastError : "scrcpy exited with code " + process.ExitCode + ".", null);
            });
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            engine = process;
            Mode = mode;
            SendStreamState();
            Notify();
        }

        string EngineArguments(StreamMode mode, string serial)
        {
            var audio = " --audio-codec=raw --audio-buffer=" + Settings.AudioDelayMs + " --audio-output-buffer=20";
            if (mode == StreamMode.Audio) return "-s " + serial + " --no-video --no-control --no-window" + audio;
            return "-s " + serial + " --video-bit-rate=" + Settings.VideoBitrateMbps + "M"
                + (Settings.FrameRateLimit > 0 ? " --max-fps=" + Settings.FrameRateLimit : "")
                + (Settings.MaxSize > 0 ? " --max-size=" + Settings.MaxSize : "")
                + audio
                + (Settings.TurnScreenOff ? " --turn-screen-off" : "")
                + " --window-title=\"" + (Phone?.Name ?? "Phone").Replace("\"", "'") + "\"";
        }

        public void ApplyStreamSettings()
        {
            if (Mode == StreamMode.Audio || Mode == StreamMode.Screen) StartStream(Mode);
        }

        void KillEngine()
        {
            var process = engine;
            engine = null;
            if (process == null || process.HasExited) return;
            process.Kill();
            process.WaitForExit(2000);
        }

        public void StopStream(string reason)
        {
            KillEngine();
            if (Mode == StreamMode.Idle) return;
            Mode = StreamMode.Idle;
            StreamError = null;
            SendStreamState();
            Notify();
            if (reason != null) Toast?.Invoke("Streaming stopped", reason, null);
        }

        void StopForSystem(string reason)
        {
            if (!Settings.StopOnLock) return;
            KillEngine();
            OnUi(() => StopStream(null));
            Log.Write("stopped streaming: " + reason);
        }

        public void Shutdown()
        {
            KillEngine();
            session?.Close("Duet quit");
            discovery.Dispose();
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
