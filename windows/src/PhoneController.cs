using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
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
        const string EngineMissing = "Duet's streaming engine is missing. Reinstall Duet.";

        readonly Dispatcher dispatcher;
        readonly Trust trust = Trust.Load();
        public readonly Settings Settings = Settings.Load();
        readonly Discovery discovery;
        readonly BluetoothDevices bluetooth;
        readonly SemaphoreSlim bluetoothGate = new SemaphoreSlim(1);
        readonly DispatcherTimer reconnect = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        readonly Dictionary<string, FoundPhone> found = new Dictionary<string, FoundPhone>();
        PhoneSession session;
        PhoneSession nextSession;
        Process engine;
        BluetoothAudio bluetoothAudio;
        DateTime lastDirectAttempt = DateTime.MinValue;
        bool connecting;
        bool resumeRequested;
        DateTime searchingSince = DateTime.UtcNow;
        DateTime noMoveBefore = DateTime.MinValue;
        TimeSpan bluetoothBackoff = TimeSpan.Zero;
        DateTime nextBluetoothAttempt = DateTime.MinValue;
        DateTime nextNearbyProbe = DateTime.MinValue;
        DateTime bluetoothLookedAt = DateTime.MinValue;
        int linkEpoch;
        int streamAttempt;
        bool identityWarned;
        StreamMode? pendingStream;
        byte[] pairingNonce;
        byte[] phoneNonce;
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
        public string PhoneBluetooth { get; private set; }
        public readonly List<PhoneNotification> Notifications = new List<PhoneNotification>();
        public PairedPhone Phone => trust.Phone;
        public BluetoothRadio BluetoothRadio => bluetooth.State;
        public bool BluetoothAudioSupported => BluetoothDevices.AudioSupported;
        public bool OverBluetooth => session != null && session.Route.IsBluetooth;
        public bool AudioViaBluetooth => bluetoothAudio != null;
        public bool AddingPhone { get; set; }
        bool AllowsWiFi => Settings.ConnectOver != ConnectOver.Bluetooth;
        bool AllowsBluetooth => Settings.ConnectOver != ConnectOver.WiFi;

        public event Action Changed;
        public event Action<string, string, string> Toast;
        public event Action NeedsStreamingSetup;
        public event Action Paired;

        public PhoneController(Dispatcher dispatcher)
        {
            this.dispatcher = dispatcher;
            discovery = new Discovery(trust.PcId, Environment.MachineName);
            discovery.Announced += announce => dispatcher.BeginInvoke(new Action(() => OnAnnounce(announce)));
            bluetooth = new BluetoothDevices(OnUi);
            bluetooth.Changed += () =>
            {
                ResetBluetoothBackoff();
                Notify();
            };
            reconnect.Tick += (s, e) =>
            {
                PruneFound();
                UpdateProbing();
                TryDirectReconnect();
                TryBluetooth();
            };
            SystemEvents.SessionSwitch += (s, e) => { if (e.Reason == SessionSwitchReason.SessionLock) StopForSystem("PC locked"); };
            SystemEvents.PowerModeChanged += (s, e) =>
            {
                if (e.Mode == PowerModes.Suspend) StopForSystem("PC going to sleep");
                if (e.Mode == PowerModes.Resume) OnUi(ResetBluetoothBackoff);
            };
            State = IdleState;
        }

        LinkState IdleState => Phone == null ? LinkState.NotPaired : Phone.Disconnected ? LinkState.Disconnected : LinkState.Searching;

        public void Start()
        {
            if (Phone != null && !Phone.TokenReadable)
            {
                Toast?.Invoke("Pair again", "This PC can no longer read its saved pairing with " + Phone.Name + ". Pair the phone again from Duet.", null);
                trust.Forget(Phone.Id);
                State = IdleState;
            }
            UpdateProbing();
            discovery.Start();
            bluetooth.Start();
            reconnect.Start();
        }

        void Notify() => Changed?.Invoke();

        void OnUi(Action action) => dispatcher.BeginInvoke(action);

        public List<FoundPhone> NearbyPhones => found.Values
            .Select(f => new FoundPhone { WiFi = AllowsWiFi ? f.WiFi : null, Bluetooth = AllowsBluetooth ? f.Bluetooth : null })
            .Where(f => f.Preferred != null && (Phone == null || f.Preferred.Id != Phone.Id))
            .OrderBy(f => f.Preferred.Name)
            .ToList();

        void OnAnnounce(Announce announce)
        {
            if (announce.Route.IsBluetooth ? !AllowsBluetooth : !AllowsWiFi) return;
            if (!found.TryGetValue(announce.Id, out var entry)) found[announce.Id] = entry = new FoundPhone();
            var previous = announce.Route.IsBluetooth ? entry.Bluetooth : entry.WiFi;
            var known = previous != null && previous.Route.Equals(announce.Route) && previous.Name == announce.Name;
            if (announce.Route.IsBluetooth) entry.Bluetooth = announce;
            else entry.WiFi = announce;
            if (Phone == null || announce.Id != Phone.Id)
            {
                if (!known) Notify();
                return;
            }
            if (connecting) return;
            if (session != null)
            {
                if (OverBluetooth && nextSession == null && !announce.Route.IsBluetooth && Settings.ConnectOver == ConnectOver.Auto && State == LinkState.Connected && Mode == StreamMode.Idle && DateTime.UtcNow >= noMoveBefore) Connect(announce.Route, true, false);
            }
            else if (Phone.Disconnected)
            {
                if (announce.Resume) Connect(announce.Route, false, true);
            }
            else if (State == LinkState.Searching) Connect(announce.Route, identityWarned, false);
        }

        void PruneFound()
        {
            var now = DateTime.UtcNow;
            var pruned = false;
            foreach (var entry in found.Values)
            {
                if (entry.WiFi != null && now - entry.WiFi.Seen > TimeSpan.FromSeconds(10))
                {
                    entry.WiFi = null;
                    pruned = true;
                }
                if (entry.Bluetooth != null && bluetoothLookedAt - entry.Bluetooth.Seen > TimeSpan.FromSeconds(10))
                {
                    entry.Bluetooth = null;
                    pruned = true;
                }
            }
            foreach (var id in found.Where(f => f.Value.Preferred == null).Select(f => f.Key).ToList()) found.Remove(id);
            if (pruned) Notify();
        }

        void UpdateProbing() => discovery.Probing = AllowsWiFi && (session == null || AddingPhone || (OverBluetooth && Settings.ConnectOver == ConnectOver.Auto));

        void TryDirectReconnect()
        {
            if (!AllowsWiFi || Phone == null || session != null || connecting || State != LinkState.Searching || Phone.Host == null) return;
            if (DateTime.UtcNow - lastDirectAttempt < TimeSpan.FromSeconds(10)) return;
            lastDirectAttempt = DateTime.UtcNow;
            if (IPAddress.TryParse(Phone.Host, out var host)) Connect(Route.WiFi(host, Phone.Port), true, false);
        }

        void TryBluetooth()
        {
            var now = DateTime.UtcNow;
            if (session != null || (State != LinkState.Searching && State != LinkState.Connecting)) searchingSince = now;
            if (!AllowsBluetooth || bluetooth.State != BluetoothRadio.On) return;
            if (AddingPhone && now >= nextNearbyProbe) ProbeNearbyOverBluetooth();
            else if (Phone != null && session == null && now >= nextBluetoothAttempt)
            {
                if (State == LinkState.Searching && (Settings.ConnectOver == ConnectOver.Bluetooth || now - searchingSince >= TimeSpan.FromSeconds(6))) ConnectOverBluetooth();
                else if (State == LinkState.Disconnected) PollOverBluetooth();
            }
        }

        public void ResetBluetoothBackoff()
        {
            bluetoothBackoff = TimeSpan.Zero;
            nextBluetoothAttempt = DateTime.MinValue;
        }

        void BackOffBluetooth()
        {
            bluetoothBackoff = TimeSpan.FromSeconds(bluetoothBackoff == TimeSpan.Zero ? 15 : Math.Min(120, bluetoothBackoff.TotalSeconds * 2));
            nextBluetoothAttempt = DateTime.UtcNow + bluetoothBackoff;
        }

        List<ulong> BluetoothCandidates()
        {
            var paired = bluetooth.Phones.Select(p => p.Address).ToList();
            return paired.Contains(Phone.BluetoothAddress) ? new List<ulong> { Phone.BluetoothAddress } : paired;
        }

        static T TryRoute<T>(ulong address, Func<Route, T> attempt) where T : class
        {
            var route = Route.Bluetooth(address);
            try
            {
                return attempt(route);
            }
            catch (Exception error) when (error is IOException || error is AuthenticationException || error is SocketException || error is InvalidDataException || Announce.Unreadable(error))
            {
                Log.Write(route + ": " + error.Message);
                return null;
            }
        }

        static T FirstAnswering<T>(IEnumerable<ulong> addresses, Func<Route, T> attempt) where T : class =>
            addresses.Select(address => TryRoute(address, attempt)).FirstOrDefault(result => result != null)
                ?? throw new IOException("No phone paired with this PC answered over Bluetooth");

        bool Run<T>(bool overBluetooth, Func<T> work, Action<Task<T>> done)
        {
            if (overBluetooth && !bluetoothGate.Wait(0)) return false;
            Task.Run(work).ContinueWith(task =>
            {
                if (overBluetooth) bluetoothGate.Release();
                OnUi(() => done(task));
            });
            return true;
        }

        async Task<T> WhenBluetoothFree<T>(Func<T> work)
        {
            await bluetoothGate.WaitAsync();
            try
            {
                return await Task.Run(work);
            }
            finally
            {
                bluetoothGate.Release();
            }
        }

        void ConnectOverBluetooth()
        {
            var fingerprint = Phone.Fingerprint;
            var candidates = BluetoothCandidates();
            Open(null, () => FirstAnswering(candidates, route => TlsChannel.Open(route, Route.SessionService, fingerprint, 4000)), true, false);
        }

        void PollOverBluetooth()
        {
            var fingerprint = Phone.Fingerprint;
            var candidates = BluetoothCandidates();
            Run(true, () => FirstAnswering(candidates, route => discovery.Ask(route, fingerprint)), asked =>
            {
                if (asked.IsFaulted)
                {
                    Log.Write("bluetooth poll: " + asked.Exception.GetBaseException().Message);
                    BackOffBluetooth();
                    return;
                }
                bluetoothBackoff = TimeSpan.Zero;
                nextBluetoothAttempt = DateTime.UtcNow.AddSeconds(15);
                RememberBluetooth(fingerprint, asked.Result.Route);
                OnAnnounce(asked.Result);
            });
        }

        void ProbeNearbyOverBluetooth()
        {
            var addresses = bluetooth.Phones.Select(p => p.Address).Where(a => a != (OverBluetooth ? session.Route.BluetoothAddress : 0)).ToList();
            var started = DateTime.UtcNow;
            Run(true, () => addresses.Select(address => TryRoute(address, route => discovery.Ask(route, null))).Where(a => a != null).ToList(), probed =>
            {
                nextNearbyProbe = DateTime.UtcNow.AddSeconds(10);
                if (probed.IsFaulted)
                {
                    Log.Write("bluetooth probe: " + probed.Exception.GetBaseException().Message);
                    return;
                }
                bluetoothLookedAt = started;
                foreach (var announce in probed.Result) OnAnnounce(announce);
                PruneFound();
            });
        }

        void RememberBluetooth(string fingerprint, Route route)
        {
            if (Phone == null || Phone.Fingerprint != fingerprint || Phone.BluetoothAddress == route.BluetoothAddress) return;
            Phone.BluetoothAddress = route.BluetoothAddress;
            trust.Remember(Phone);
        }

        void Connect(Route route, bool quiet, bool phoneResumed)
        {
            var fingerprint = Phone.Fingerprint;
            Open(route, () => TlsChannel.Open(route, Route.SessionService, fingerprint, 4000), quiet, phoneResumed);
        }

        void Open(Route route, Func<TlsChannel> open, bool quiet, bool phoneResumed)
        {
            var overBluetooth = route == null || route.IsBluetooth;
            var phone = Phone;
            var epoch = linkEpoch;
            if (!Run(overBluetooth, open, opened => OnOpened(opened, route, phone, epoch, overBluetooth, phoneResumed))) return;
            if (!overBluetooth) connecting = true;
            if (quiet) return;
            State = LinkState.Connecting;
            Notify();
        }

        void OnOpened(Task<TlsChannel> opened, Route route, PairedPhone phone, int epoch, bool overBluetooth, bool phoneResumed)
        {
            if (!overBluetooth) connecting = false;
            if (opened.IsFaulted)
            {
                var error = opened.Exception.GetBaseException();
                Log.Write("connect " + (route?.ToString() ?? "over Bluetooth") + ": " + error.Message);
                if (overBluetooth) BackOffBluetooth();
                else if (OverBluetooth) noMoveBefore = DateTime.UtcNow.AddSeconds(60);
                if (error is AuthenticationException && !identityWarned && epoch == linkEpoch && !overBluetooth && route.Host.ToString() == phone.Host && route.Port == phone.Port)
                {
                    identityWarned = true;
                    Toast?.Invoke("Pair " + phone.Name + " again", phone.Name + " has a new identity, so Duet can't confirm it's your phone. Pair it again from Duet.", null);
                }
                if (session == null && State == LinkState.Connecting) State = IdleState;
                Notify();
                return;
            }
            var channel = opened.Result;
            if (epoch != linkEpoch || (session != null && !(OverBluetooth && nextSession == null && !channel.Route.IsBluetooth && State == LinkState.Connected && Mode == StreamMode.Idle)) || Phone == null || Phone.Id != phone.Id || State == LinkState.Pairing
                || (Phone.Disconnected && !phoneResumed) || (channel.Route.IsBluetooth ? !AllowsBluetooth : !AllowsWiFi))
            {
                channel.Dispose();
                if (session == null && State == LinkState.Connecting) State = IdleState;
                Notify();
                return;
            }
            var opening = new PhoneSession(channel);
            Attach(opening);
            opening.Send(Json.Message("hello", "v", 1, "pcId", trust.PcId, "pcName", Environment.MachineName, "token", phone.Token, "app", Program.Version, "resume", !phoneResumed && resumeRequested));
        }

        void Attach(PhoneSession newSession)
        {
            if (session == null) session = newSession;
            else nextSession = newSession;
            UpdateProbing();
            newSession.Received += message => OnUi(() =>
            {
                if (newSession == nextSession && message.Str("t") == "welcome")
                {
                    var bluetoothSession = session;
                    session = newSession;
                    nextSession = null;
                    bluetoothSession?.Close("moved to Wi-Fi");
                }
                if (session == newSession) Handle(message);
            });
            newSession.Closed += reason => OnUi(() =>
            {
                if (newSession == nextSession)
                {
                    nextSession = null;
                    noMoveBefore = DateTime.UtcNow.AddSeconds(60);
                    Log.Write("move to Wi-Fi failed: " + reason);
                }
                OnClosed(newSession, reason);
            });
            newSession.Start();
        }

        void Detach(string reason, Dictionary<string, object> lastMessage = null)
        {
            var moving = nextSession;
            nextSession = null;
            if (lastMessage == null) moving?.Close(reason);
            else moving?.Finish(lastMessage, reason);
            var attached = session;
            if (attached == null) return;
            OnClosed(attached, reason);
            if (lastMessage == null) attached.Close(reason);
            else attached.Finish(lastMessage, reason);
        }

        void OnClosed(PhoneSession closedSession, string reason)
        {
            if (session != closedSession) return;
            Log.Write("session closed: " + reason);
            session = nextSession;
            nextSession = null;
            var wasPairing = State == LinkState.Pairing;
            State = IdleState;
            PairingCode = null;
            PairingWith = null;
            BatteryLevel = null;
            StreamError = null;
            ringing = false;
            UpdateProbing();
            if (session == null && Mode != StreamMode.Idle) StopStream("Your phone is out of reach, so Duet stopped streaming.");
            if (wasPairing) Toast?.Invoke("Pairing stopped", "The phone did not finish pairing.", null);
            Notify();
        }

        void Handle(Dictionary<string, object> message)
        {
            var type = message.Str("t");
            if (State == LinkState.Pairing && type != "pairNonce" && type != "paired" && type != "rejected") return;
            switch (type)
            {
                case "welcome": OnWelcome(message); break;
                case "pairNonce": OnPairNonce(message); break;
                case "paired": OnPaired(message); break;
                case "rejected": OnRejected(message); break;
                case "battery": OnBattery(message); break;
                case "adb": OnAdb(message); break;
                case "notification": OnNotification(message); break;
                case "notificationRemoved": Notifications.RemoveAll(n => n.Key == message.Str("key")); Notify(); break;
                case "clipboard": OnClipboard(message.Str("text")); break;
                case "streamRequest": OnStreamRequest(message.Str("mode")); break;
                case "fileOffer": OnFileOffer(message); break;
                case "ringState": ringing = message.Bool("ringing"); Notify(); break;
                case "bluetooth": PhoneBluetooth = message.Str("state"); Notify(); break;
                case "disconnect": OnPhoneDisconnected(); break;
            }
        }

        void OnWelcome(Dictionary<string, object> message)
        {
            var phone = Phone;
            phone.Name = message.Str("name") ?? phone.Name;
            phone.Model = message.Str("model") ?? phone.Model;
            phone.Manufacturer = message.Str("manufacturer") ?? phone.Manufacturer;
            if (session.Route.IsBluetooth) phone.BluetoothAddress = session.Route.BluetoothAddress;
            else
            {
                phone.Host = session.Route.Host.ToString();
                phone.Port = session.Route.Port;
            }
            phone.Disconnected = false;
            trust.Remember(phone);
            AndroidVersion = message.Str("android");
            resumeRequested = false;
            identityWarned = false;
            ResetBluetoothBackoff();
            State = LinkState.Connected;
            SendStreamState();
            Notify();
        }

        void SetDisconnected(bool disconnected)
        {
            Phone.Disconnected = disconnected;
            trust.Remember(Phone);
            if (session == null && (disconnected || !connecting || State == LinkState.Disconnected)) State = IdleState;
            Notify();
        }

        public void Disconnect()
        {
            if (Phone == null) return;
            StopStream(null);
            resumeRequested = false;
            linkEpoch++;
            SetDisconnected(true);
            Detach("disconnected from the PC", Json.Message("disconnect"));
        }

        public void Reconnect()
        {
            if (Phone == null) return;
            resumeRequested = true;
            lastDirectAttempt = DateTime.MinValue;
            ResetBluetoothBackoff();
            SetDisconnected(false);
            if (AllowsWiFi) discovery.ProbeNow();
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
                var name = PairingWith.Name;
                switch (reason)
                {
                    case "timeout": Toast?.Invoke("Pairing didn't finish", name + " waited a minute for you to tap Pair. Try again.", null); break;
                    case "busy": Toast?.Invoke("Pairing didn't start", name + " is handling another pairing request. Try again in a moment.", null); break;
                    case "malformed": Toast?.Invoke("Update Duet on your phone", name + " has an older Duet than this PC. Update Duet on the phone, then pair again.", null); break;
                    default: Toast?.Invoke("Pairing declined", name + " did not pair with this PC.", null); break;
                }
                Log.Write("pairing rejected: " + reason);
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

        public void StartPairing(FoundPhone nearby)
        {
            var announce = nearby.Preferred;
            StopStream(null);
            linkEpoch++;
            Detach("pairing another phone");
            PairingWith = announce;
            State = LinkState.Pairing;
            pairingNonce = new byte[16];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(pairingNonce);
            phoneNonce = null;
            PairingCode = null;
            Notify();
            Func<TlsChannel> open = () => TlsChannel.Open(announce.Route, Route.SessionService, null, 4000);
            (announce.Route.IsBluetooth ? WhenBluetoothFree(open) : Task.Run(open)).ContinueWith(opened => OnUi(() =>
            {
                if (PairingWith != announce)
                {
                    if (!opened.IsFaulted) opened.Result.Dispose();
                    return;
                }
                if (opened.IsFaulted)
                {
                    Log.Write("pair connect: " + opened.Exception.GetBaseException().Message);
                    CancelPairing();
                    Toast?.Invoke("Could not reach " + announce.Name, announce.Route.IsBluetooth ? "Check that Duet is open on the phone and Bluetooth is on." : "Check that Duet is open on the phone and both are on the same Wi-Fi.", null);
                    return;
                }
                Attach(new PhoneSession(opened.Result) { SilenceLimit = PhoneSession.PairingSilenceLimit });
                session.Send(Json.Message("pair", "v", 1, "pcId", trust.PcId, "pcName", Environment.MachineName, "commit", Convert.ToBase64String(TlsChannel.SHA256Hash(pairingNonce))));
                Notify();
            }));
        }

        void OnPairNonce(Dictionary<string, object> message)
        {
            if (State != LinkState.Pairing) return;
            var nonce = message.Str("nonce");
            if (phoneNonce != null || nonce == null || !Regex.IsMatch(nonce, "^[A-Za-z0-9+/]{22}==$"))
            {
                Toast?.Invoke("Pairing stopped", PairingWith.Name + " sent a pairing reply Duet can't use. Try again.", null);
                CancelPairing();
                return;
            }
            phoneNonce = Convert.FromBase64String(nonce);
            session.Send(Json.Message("pairReveal", "nonce", Convert.ToBase64String(pairingNonce)));
            PairingCode = TlsChannel.PairingCode(session.Certificate, pairingNonce, phoneNonce);
            Notify();
        }

        public void CancelPairing()
        {
            var pairing = State == LinkState.Pairing;
            PairingWith = null;
            PairingCode = null;
            State = IdleState;
            if (pairing) Detach("pairing cancelled");
            Notify();
        }

        void OnPaired(Dictionary<string, object> message)
        {
            var announce = PairingWith;
            if (State != LinkState.Pairing || announce == null || PairingCode == null) return;
            var previous = Phone;
            if (previous != null && previous.Id != announce.Id)
            {
                trust.Forget(previous.Id);
                Notifications.Clear();
            }
            trust.Remember(new PairedPhone
            {
                Id = announce.Id,
                Name = announce.Name,
                Model = announce.Model,
                Manufacturer = announce.Manufacturer,
                Fingerprint = session.Fingerprint,
                Token = message.Str("token")
            });
            PairingWith = null;
            PairingCode = null;
            identityWarned = false;
            PhoneBluetooth = null;
            session.SilenceLimit = session.NormalSilenceLimit;
            State = LinkState.Connecting;
            Notify();
            Paired?.Invoke();
        }

        public void Forget()
        {
            if (Phone == null) return;
            StopStream(null);
            linkEpoch++;
            trust.Forget(Phone.Id);
            Detach("forgotten", Json.Message("unpair"));
            Notifications.Clear();
            ringing = false;
            PhoneBluetooth = null;
            State = LinkState.NotPaired;
            Notify();
        }

        public void ApplyConnectOver()
        {
            ResetBluetoothBackoff();
            UpdateProbing();
            if (!AllowsWiFi)
            {
                nextSession?.Close("connect over changed to " + Settings.ConnectOver);
                nextSession = null;
            }
            if (session != null && (OverBluetooth ? !AllowsBluetooth : !AllowsWiFi))
            {
                StopStream(null);
                Detach("connect over changed to " + Settings.ConnectOver);
            }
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
            Toast?.Invoke("Copied from " + Phone.Name, text.Length + (text.Length == 1 ? " character is" : " characters are") + " on the clipboard.", null);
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
            var message = Json.Message("clipboard", "text", text);
            if (Encoding.UTF8.GetByteCount(Json.Write(message)) >= 1024 * 1024)
            {
                Toast?.Invoke("Too much text to send", "Save the text to a file and send the file instead.", null);
                return;
            }
            session.Send(message);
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
            var route = session.Route;
            var name = message.Str("name") ?? "file";
            Toast?.Invoke("Receiving from " + phone.Name + "…", name, null);
            Task.Run(() => FileTransfer.Fetch(phone, trust.PcId, route, message.Str("id"), name, message.Long("size"))).ContinueWith(fetched => OnUi(() =>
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
            if (session == null || State != LinkState.Connected)
            {
                Toast?.Invoke("Could not send files", "Your phone isn't connected to Duet right now.", null);
                return;
            }
            var phone = Phone;
            var route = session.Route;
            var files = paths.Where(File.Exists).ToList();
            if (files.Count == 0) return;
            Toast?.Invoke(files.Count == 1 ? "Sending " + Path.GetFileName(files[0]) + " to " + phone.Name + "…" : "Sending " + files.Count + " files to " + phone.Name + "…",
                route.IsBluetooth ? "Files travel slowly over Bluetooth. Duet tells you when they're on your phone." : "Duet tells you when they're on your phone.", null);
            Task.Run(() =>
            {
                foreach (var file in files) FileTransfer.Send(phone, trust.PcId, route, file);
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
            var message = Json.Message("streamState", "mode", Mode.ToString().ToLowerInvariant());
            if (StreamError != null) message["error"] = StreamError;
            if (AudioViaBluetooth) message["via"] = "bluetooth";
            session?.Send(message);
        }

        public async void StartStream(StreamMode mode)
        {
            if (session == null || State != LinkState.Connected || Mode == StreamMode.Connecting) return;
            var attempt = ++streamAttempt;
            KillEngine();
            StopBluetoothAudio();
            Mode = StreamMode.Connecting;
            StreamError = null;
            SendStreamState();
            Notify();
            try
            {
                if (mode == StreamMode.Audio && (Settings.AudioOver == AudioOver.Bluetooth || OverBluetooth))
                {
                    await StartBluetoothAudioAsync(attempt);
                    return;
                }
                var serial = await UsbSerialAsync() ?? await ConnectWirelessAdbAsync();
                if (attempt != streamAttempt) return;
                if (!Adb.CanEnable) await GrantAutoEnableAsync(serial);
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
            if (!BluetoothDevices.AudioSupported) throw new StreamFailure("bluetooth-unavailable", "Bluetooth audio needs Windows 10 version 2004 or later.");
            if (bluetooth.State == BluetoothRadio.Missing) throw new StreamFailure("bluetooth-unavailable", "This PC has no Bluetooth, so it can't play your phone's audio over Bluetooth.");
            if (bluetooth.State == BluetoothRadio.Off) throw new StreamFailure("bluetooth-unavailable", "Bluetooth is off on this PC. Turn it on in Windows settings, then try again.");
            var name = Phone.Name;
            var notReachable = PhoneBluetooth == "denied" ? "Allow Nearby devices for Duet on " + name + ", then try again."
                : PhoneBluetooth == "off" ? "Turn on Bluetooth on " + name + ", then try again."
                : "Pair " + name + " with this PC in Windows Bluetooth settings, then try again.";
            var address = OverBluetooth ? session.Route.BluetoothAddress : Phone.BluetoothAddress;
            var device = bluetooth.Phones.FirstOrDefault(p => p.Address == address);
            if (device == null)
            {
                var fingerprint = Phone.Fingerprint;
                var candidates = bluetooth.Phones.Select(p => p.Address).ToList();
                Route answered;
                try
                {
                    answered = await WhenBluetoothFree(() => FirstAnswering(candidates, route =>
                    {
                        TlsChannel.Open(route, Route.SessionService, fingerprint, 4000).Dispose();
                        return route;
                    }));
                }
                catch (IOException error)
                {
                    Log.Write("bluetooth audio: " + error.Message);
                    throw new StreamFailure("bluetooth-unavailable", notReachable);
                }
                if (attempt != streamAttempt) return;
                RememberBluetooth(fingerprint, answered);
                device = bluetooth.Phones.FirstOrDefault(p => p.Address == answered.BluetoothAddress) ?? throw new StreamFailure("bluetooth-unavailable", notReachable);
            }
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
            audio.StateChanged += () => OnUi(ended);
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
            else Toast?.Invoke("Could not start streaming", message, null);
        }

        async Task<bool> GrantAutoEnableAsync(string serial)
        {
            if (!await Task.Run(() => Engine.GrantSecureSettings(serial))) return false;
            session?.Send(Json.Message("enableWirelessDebugging"));
            return true;
        }

        public bool StreamingReady => Adb.CanEnable;

        public async Task<string> SetUpStreamingAsync()
        {
            if (session == null || State != LinkState.Connected) return "Your phone isn't connected to Duet right now.";
            try
            {
                if (!await GrantAutoEnableAsync(await UsbSerialAsync() ?? await ConnectWirelessAdbAsync()))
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
            Toast?.Invoke("Streaming is ready", "From now on Duet connects to " + Phone.Name + " for streaming on its own.", null);
            if (mode != null) StartStream(mode.Value);
            return null;
        }

        Task<string> UsbSerialAsync()
        {
            var model = Phone.Model;
            return Task.Run(() => Engine.UsbSerial(model));
        }

        async Task<string> ConnectWirelessAdbAsync()
        {
            if (session == null) throw new StreamFailure("adb-unavailable", "The phone disconnected.");
            if (OverBluetooth) throw new StreamFailure("needs-wifi", "Screen mirroring needs Wi-Fi or a USB cable.");
            var host = session.Route.Host.ToString();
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
            if (OverBluetooth) return "Wireless debugging needs your phone connected over Wi-Fi.";
            if (session == null || Adb.PairingPort == null) return "Open Pair device with pairing code on the phone first.";
            var target = session.Route.Host + ":" + Adb.PairingPort;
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
            var process = new Process
            {
                StartInfo = new ProcessStartInfo(Engine.ScrcpyPath, EngineArguments(mode, serial))
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WorkingDirectory = Path.GetDirectoryName(Engine.ScrcpyPath),
                    EnvironmentVariables = { [Engine.AdbServerPortVariable] = Engine.AdbServerPort }
                },
                EnableRaisingEvents = true
            };
            var lastError = "";
            process.OutputDataReceived += (s, e) => { if (e.Data != null) Log.Write("scrcpy: " + e.Data); };
            process.ErrorDataReceived += (s, e) => { if (e.Data == null) return; Log.Write("scrcpy: " + e.Data); if (e.Data.StartsWith("ERROR")) lastError = e.Data; };
            var started = DateTime.UtcNow;
            process.Exited += (s, e) =>
            {
                process.WaitForExit();
                OnUi(() =>
                {
                    var exitCode = process.ExitCode;
                    process.Dispose();
                    if (engine != process) return;
                    engine = null;
                    var failedEarly = exitCode != 0 && DateTime.UtcNow - started < TimeSpan.FromSeconds(5);
                    Mode = StreamMode.Idle;
                    StreamError = failedEarly ? "engine-failed" : null;
                    SendStreamState();
                    Notify();
                    if (failedEarly) Toast?.Invoke("Streaming stopped", lastError.Length > 0 ? lastError : "scrcpy exited with code " + exitCode + ".", null);
                });
            };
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

        public void ApplyStreamSettings(bool audio, bool screen)
        {
            if ((Mode == StreamMode.Audio && audio) || (Mode == StreamMode.Screen && screen)) StartStream(Mode);
        }

        void KillEngine()
        {
            var process = engine;
            engine = null;
            if (process == null) return;
            try
            {
                process.Kill();
            }
            catch (InvalidOperationException) when (process.HasExited)
            {
                return;
            }
            process.WaitForExit(2000);
        }

        public void StopStream(string reason)
        {
            streamAttempt++;
            KillEngine();
            StopBluetoothAudio();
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
            OnUi(() => StopStream(null));
            Log.Write("stopped streaming: " + reason);
        }

        public void Shutdown()
        {
            KillEngine();
            StopBluetoothAudio();
            nextSession?.Close("Duet quit");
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
