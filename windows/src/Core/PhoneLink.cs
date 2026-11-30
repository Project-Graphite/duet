using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Duet
{
    enum LinkState { NotPaired, Searching, Connecting, Pairing, Connected, Disconnected }

    sealed class PhoneLink
    {
        readonly Dispatcher dispatcher;
        readonly Trust trust = Trust.Load();
        public readonly Settings Settings = Settings.Load();
        readonly Discovery discovery;
        readonly BluetoothDevices bluetooth;
        readonly SemaphoreSlim bluetoothGate = new SemaphoreSlim(1);
        readonly DispatcherTimer reconnect = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        readonly Dictionary<string, FoundPhone> found = new Dictionary<string, FoundPhone>();
        readonly Dictionary<string, Action<Dictionary<string, object>>> handlers = new Dictionary<string, Action<Dictionary<string, object>>>();
        readonly List<Feature> features = new List<Feature>();
        readonly List<StreamChannel> streams = new List<StreamChannel>();
        readonly Dictionary<string, SharedSetting> shared = new Dictionary<string, SharedSetting>();
        volatile PhoneSession session;
        bool desktopLocked, desktopSleeping;
        PhoneSession nextSession;
        DateTime lastDirectAttempt = DateTime.MinValue;
        bool connecting;
        string outgoingPipeRoom;
        OutgoingVideoStream outgoingPipe;
        bool resumeRequested;
        DateTime searchingSince = DateTime.UtcNow;
        DateTime noMoveBefore = DateTime.MinValue;
        TimeSpan bluetoothBackoff = TimeSpan.Zero;
        DateTime nextBluetoothAttempt = DateTime.MinValue;
        TimeSpan relayBackoff;
        DateTime nextRelayAttempt;
        CancellationTokenSource relayAttempt;
        DateTime nextNearbyProbe = DateTime.MinValue;
        DateTime bluetoothLookedAt = DateTime.MinValue;
        int linkEpoch;
        bool identityWarned;
        bool reinstallToasted;
        string reinstalledId;
        Route lastAnnounced;
        byte[] pairingNonce;
        byte[] phoneNonce;

        public LinkState State { get; private set; }
        public string AndroidVersion { get; private set; }
        public string PhoneAppVersion { get; private set; }
        public string PairingCode { get; private set; }
        public Announce PairingWith { get; private set; }
        public string PhoneBluetooth { get; private set; }
        public PhoneGrants Grants { get; private set; }
        public bool PhoneReinstalled { get; private set; }
        public SharedSetting StopOnLock { get; }
        public SharedSetting BankingSafe { get; }
        public bool BankingControlBlocked => BankingSafe.Value as bool? == true && Grants?.SecureSettings == false;
        public SharedSetting Away { get; }
        public SharedSetting RelayAddress { get; }
        public string Failure { get; private set; }
        public string ConnectionProblem { get; private set; }
        public bool HadSession { get; private set; }
        public bool? DisconnectedHere { get; private set; }
        public FoundPhone ReinstalledAs => reinstalledId == null ? null : NearbyPhones.FirstOrDefault(nearby => nearby.Preferred.Id == reinstalledId);
        public PairedPhone Phone => trust.Phone;
        public string PcId => trust.PcId;
        public BluetoothRadio BluetoothRadio => bluetooth.State;
        public Route Route => session?.Route;
        public bool OverBluetooth => Route?.Kind == RouteKind.Bluetooth;
        public bool OverRelay => Route?.Kind == RouteKind.Relay;
        public bool IsConnected => session != null && State == LinkState.Connected;
        public bool DesktopLocked => desktopLocked;
        public bool AddingPhone { get; set; }
        bool AllowsWiFi => Settings.ConnectOver != ConnectOver.Bluetooth;
        bool AllowsBluetooth => Settings.ConnectOver != ConnectOver.WiFi;
        bool RouteHeld => features.Any(f => f.HoldsRoute);

        public event Action Changed;
        public event Action<PopupKind, string, string, string> Toast;
        public event Action Paired;
        public event Action Connected;
        public event Action SessionEnding;
        public event Action SessionClosed;
        public event Action Forgotten;
        public event Action GrantsChanged;
        public event Action PcAway;
        public event Action<bool, bool> DesktopStateChanged;
        public event Action DisplaysChanged;
        public event Action PcScreenSessionEnded;
        public event Action PasteRequested;
        public event Action<string[]> FilesDropped;

        public PhoneLink(Dispatcher dispatcher)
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
                TryRelay();
            };
            SystemEvents.SessionSwitch += (s, e) =>
            {
                if (e.Reason == SessionSwitchReason.SessionLock) LeaveForSystem("PC locked");
                if (e.Reason == SessionSwitchReason.SessionLock || e.Reason == SessionSwitchReason.SessionUnlock)
                    OnUi(() => SetDesktopState(e.Reason == SessionSwitchReason.SessionLock, desktopSleeping));
            };
            SystemEvents.PowerModeChanged += (s, e) =>
            {
                if (e.Mode == PowerModes.Suspend) LeaveForSystem("PC going to sleep");
                if (e.Mode == PowerModes.Suspend || e.Mode == PowerModes.Resume) OnUi(() =>
                {
                    SetDesktopState(desktopLocked, e.Mode == PowerModes.Suspend);
                    if (e.Mode == PowerModes.Resume) ResetReconnectBackoff();
                });
            };
            SystemEvents.DisplaySettingsChanged += (s, e) => OnUi(() => DisplaysChanged?.Invoke());
            On("grants", message =>
            {
                Grants = new PhoneGrants(message);
                GrantsChanged?.Invoke();
                Notify();
            });
            On("welcome", OnWelcome);
            On("pairNonce", OnPairNonce);
            On("paired", OnPaired);
            On("rejected", OnRejected);
            On("bluetooth", message =>
            {
                PhoneBluetooth = message.Str("state");
                Notify();
            });
            On("disconnect", message => OnPhoneDisconnected());
            On("unpaired", message =>
            {
                PhoneForgotThisPc();
                session.Close("unpaired by the phone");
            });
            On("relayPipeRefused", message =>
            {
                if (!OverRelay || message.Str("room") == null) return;
                if (message.Str("room") == outgoingPipeRoom) outgoingPipe?.Close(message.Str("reason") == "needs-local" ? "needs-stream-route" : "unavailable");
                streams.FirstOrDefault(stream => stream.RelayPipe == message.Str("room"))?.Close(message.Str("reason") == "needs-local" ? "needs-wifi" : StreamErrors.Rejection(message.Str("reason")));
            });
            On("settings", message =>
            {
                if (!(message.TryGetValue("values", out var sent) && sent is Dictionary<string, object> values)) return;
                var blocked = BankingControlBlocked;
                foreach (var value in values)
                    if (shared.TryGetValue(value.Key, out var setting) && setting.OnPhone) setting.Report(value.Value);
                if (blocked != BankingControlBlocked) GrantsChanged?.Invoke();
                Notify();
            });
            On("setSetting", message =>
            {
                var id = message.Str("id");
                if (id == null || !shared.TryGetValue(id, out var setting) || setting.OnPhone || setting == RelayAddress || !message.TryGetValue("value", out var value)) return;
                if (!setting.Set(value)) PublishSettings();
            });
            StopOnLock = Share("link.stopOnLock", value => value is bool, () => Settings.StopOnLock, value =>
            {
                Settings.StopOnLock = (bool)value;
                Settings.Save();
            });
            BankingSafe = SharePhone("phone.bankingSafe", value => value is bool, readOnly: true);
            Away = Share("link.away", value => value is bool on && (!on || RelayRoom.TryUrl(Settings.RelayUrl, out _)), () => Settings.Away, value =>
            {
                Settings.Away = (bool)value;
                Settings.Save();
                ApplyRelaySettings();
            });
            RelayAddress = Share("link.relayUrl", value => value is string url && (url == Duet.Settings.DefaultRelayUrl || RelayRoom.TryUrl(url, out _)), () => Settings.RelayUrl, value =>
            {
                Settings.RelayUrl = RelayRoom.TryUrl((string)value, out var url) ? url.AbsoluteUri.TrimEnd('/') : Duet.Settings.DefaultRelayUrl;
                if (!RelayRoom.TryUrl(Settings.RelayUrl, out _)) Settings.Away = false;
                Settings.Save();
                ApplyRelaySettings();
            });
            State = IdleState;
        }

        bool WaitsForPhoneInRelay => Phone != null && Phone.Disconnected && DisconnectedHere == false && State == LinkState.Disconnected;

        LinkState IdleState => Phone == null ? LinkState.NotPaired : Phone.Disconnected ? LinkState.Disconnected : LinkState.Searching;

        public void Add(Feature feature) => features.Add(feature);

        public FeatureAction QuickOf(string id) => features.FirstOrDefault(feature => feature.Id == id)?.Quick;

        public SharedSetting Share(string id, Func<object, bool> accepts, Func<object> read, Action<object> write, bool readOnly = false)
        {
            var setting = new SharedSetting(this, id, accepts, read, write, readOnly);
            shared.Add(id, setting);
            return setting;
        }

        public SharedSetting SharePhone(string id, Func<object, bool> accepts, bool readOnly = false) => Share(id, accepts, null, null, readOnly);

        Dictionary<string, object> SettingsMessage() => Json.Message("settings", "values", shared.Values.Where(setting => !setting.OnPhone).ToDictionary(setting => setting.Id, setting => setting.Value));

        void PublishSettings() => Send(SettingsMessage());

        void ApplyRelaySettings()
        {
            if (OverRelay && (!Settings.Away || !RelayRoom.TryUrl(Settings.RelayUrl, out var url) || !url.Equals(Route.RelayUrl)))
            {
                var previous = session;
                OnClosed(previous, "Away settings changed");
                previous.Finish(SettingsMessage(), "Away settings changed");
            }
            ResetRelayBackoff();
        }

        public void SettingChanged()
        {
            PublishSettings();
            Notify();
        }

        public void On(string type, Action<Dictionary<string, object>> handler) => handlers.Add(type, handler);

        public bool Send(Dictionary<string, object> message)
        {
            if (OverRelay && (message.Str("t") == "pair" || message.Str("t") == "discover" || message.Str("t") == "clipboardImage")) return false;
            return session?.Send(message) ?? false;
        }

        public void RequestPaste() => PasteRequested?.Invoke();

        public void DropFiles(string[] paths) => FilesDropped?.Invoke(paths);

        public void OnUi(Action action) => dispatcher.BeginInvoke(action);

        public bool SetPcScreenAllowed(bool allowed)
        {
            var phone = Phone;
            if (phone == null || phone.PcScreenAllowed == allowed) return false;
            phone.PcScreenAllowed = allowed;
            trust.Save();
            return true;
        }

        public bool HasStreamRoute => IsConnected && !OverBluetooth;

        public Func<bool> CurrentStreamSession()
        {
            var source = session;
            return () => session == source && source != null && !source.IsClosed;
        }

        public void OpenOutgoingVideo(OutgoingVideoStream stream, Dictionary<string, object> parameters, Action ready,
            Action<Dictionary<string, object>> input, Action<string> ended)
        {
            var firstLine = Json.Message("pcScreen", "pcId", trust.PcId, "token", Phone.Token);
            foreach (var parameter in parameters) firstLine[parameter.Key] = parameter.Value;
            var route = session.Route;
            if (route.Kind == RouteKind.Relay)
            {
                var forward = ended;
                ended = reason =>
                {
                    OnUi(() =>
                    {
                        if (outgoingPipe != stream) return;
                        outgoingPipe = null;
                        outgoingPipeRoom = null;
                    });
                    forward(reason);
                };
                var room = RelayRoom.NewPipe();
                if (!session.Send(Json.Message("relayPipe", "room", room, "stream", "pcScreen")))
                {
                    ended("connection-lost");
                    return;
                }
                outgoingPipeRoom = room;
                outgoingPipe = stream;
                route = Route.Relay(route.RelayUrl, room);
            }
            stream.Start(firstLine, route, Phone.Fingerprint, ready, input, ended);
        }

        public StreamChannel OpenStream(string kind, Dictionary<string, object> parameters, IStreamReceiver receiver)
        {
            var firstLine = Json.Message(kind, "pcId", trust.PcId, "token", Phone?.Token);
            foreach (var parameter in parameters) firstLine[parameter.Key] = parameter.Value;
            streams.RemoveAll(stream => stream.HasEnded);
            var route = IsConnected ? Route : null;
            string room = null;
            if (route?.Kind == RouteKind.Relay && RelayRoom.AllowsStream(kind))
            {
                room = RelayRoom.NewPipe();
                route = session.Send(Json.Message("relayPipe", "room", room, "stream", kind)) ? Route.Relay(route.RelayUrl, room) : null;
            }
            var opened = new StreamChannel(kind, firstLine, route, Phone?.Fingerprint, receiver, room);
            streams.Add(opened);
            return opened;
        }

        void CloseStreams(string reason)
        {
            foreach (var stream in streams) stream.Close(reason);
            streams.Clear();
        }

        public void Start()
        {
            if (Phone != null && !Phone.TokenReadable)
            {
                Warn("Pair again", "This PC can no longer read its saved pairing with " + Phone.Name + ". Pair the phone again from Duet.");
                ForgetPhone(Phone.Id);
                State = IdleState;
            }
            UpdateProbing();
            discovery.Start();
            bluetooth.Start();
            NetworkChange.NetworkAddressChanged += NetworkChanged;
            reconnect.Start();
        }

        void NetworkChanged(object sender, EventArgs args) => OnUi(ResetReconnectBackoff);

        void Notify() => Changed?.Invoke();

        void Warn(string title, string text)
        {
            ConnectionProblem = title + ". " + text;
            Toast?.Invoke(PopupKind.Connection, title, text, null);
            Notify();
        }

        internal void SetDesktopState(bool locked, bool sleeping)
        {
            desktopLocked = locked;
            desktopSleeping = sleeping;
            DesktopStateChanged?.Invoke(locked, sleeping);
        }

        void LeaveForSystem(string reason)
        {
            if (!Settings.StopOnLock) return;
            Log.Write("stopped streaming: " + reason);
            OnUi(() => PcAway?.Invoke());
        }

        void SuspectReinstall(Announce candidate)
        {
            if (Phone == null || IsConnected || State == LinkState.Pairing) return;
            var changed = !PhoneReinstalled || (candidate != null && candidate.Id != reinstalledId);
            PhoneReinstalled = true;
            if (candidate != null) reinstalledId = candidate.Id;
            if (!changed) return;
            Log.Write("the paired phone looks reinstalled" + (candidate == null ? ": its certificate changed" : ": " + candidate.Name + " answers with a new id"));
            if (!reinstallToasted)
            {
                reinstallToasted = true;
                Warn("Pair " + Phone.Name + " again", "Duet on " + Phone.Name + " was reinstalled or reset, so it no longer knows this PC. Open Duet on this PC and choose Pair again.");
            }
            Notify();
        }

        void ClearReinstall()
        {
            PhoneReinstalled = false;
            reinstalledId = null;
        }

        public void PairAgain()
        {
            var candidate = ReinstalledAs;
            Forget();
            if (candidate != null) StartPairing(candidate);
        }

        void ForgetPhone(string phoneId)
        {
            ClearReinstall();
            Failure = null;
            HadSession = false;
            trust.Forget(phoneId);
            BankingSafe.ClearReport();
            DiskCache.Clear(phoneId);
            CloseStreams("forgotten");
            Forgotten?.Invoke();
        }

        public List<FoundPhone> NearbyPhones => found.Values
            .Select(f => new FoundPhone { WiFi = AllowsWiFi ? f.WiFi : null, Bluetooth = AllowsBluetooth ? f.Bluetooth : null })
            .Where(f => f.Preferred != null && (Phone == null || f.Preferred.Id != Phone.Id))
            .OrderBy(f => f.Preferred.Name)
            .ToList();

        void OnAnnounce(Announce announce)
        {
            if (announce.Route.Kind == RouteKind.Relay || (announce.Route.Kind == RouteKind.Bluetooth ? !AllowsBluetooth : !AllowsWiFi)) return;
            if (!found.TryGetValue(announce.Id, out var entry)) found[announce.Id] = entry = new FoundPhone();
            var previous = announce.Route.Kind == RouteKind.Bluetooth ? entry.Bluetooth : entry.WiFi;
            var known = previous != null && previous.Route.Equals(announce.Route) && previous.Name == announce.Name;
            if (announce.Route.Kind == RouteKind.Bluetooth) entry.Bluetooth = announce;
            else entry.WiFi = announce;
            if (Phone == null || announce.Id != Phone.Id)
            {
                if (Phone != null && ((announce.Name == Phone.Name && announce.Model == Phone.Model) || (announce.Route.Kind == RouteKind.Bluetooth && announce.Route.BluetoothAddress == Phone.BluetoothAddress))) SuspectReinstall(announce);
                if (!known) Notify();
                return;
            }
            if (connecting) return;
            if (session != null)
            {
                if (CanMoveTo(announce.Route.Kind)) Connect(announce.Route, true, false);
            }
            else if (Phone.Disconnected)
            {
                if (announce.Resume) Connect(announce.Route, false, true);
            }
            else if (State == LinkState.Searching)
            {
                lastAnnounced = announce.Route;
                Connect(announce.Route, identityWarned, false);
            }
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

        bool CanMoveTo(RouteKind kind) =>
            (nextSession == null || kind == RouteKind.WiFi && nextSession.Route.Kind == RouteKind.Bluetooth)
            && (OverRelay && kind != RouteKind.Relay && (State == LinkState.Connected || State == LinkState.Connecting)
                || OverBluetooth && kind == RouteKind.WiFi && Settings.ConnectOver == ConnectOver.Auto
                && State == LinkState.Connected && !RouteHeld && DateTime.UtcNow >= noMoveBefore);

        void UpdateProbing() => discovery.Probing = AllowsWiFi && (session == null || AddingPhone || OverRelay || (OverBluetooth && Settings.ConnectOver == ConnectOver.Auto));

        void TryDirectReconnect()
        {
            if (!AllowsWiFi || Phone == null || session != null || connecting || State != LinkState.Searching || Phone.Host == null) return;
            if (DateTime.UtcNow - lastDirectAttempt < TimeSpan.FromSeconds(10)) return;
            lastDirectAttempt = DateTime.UtcNow;
            if (IPAddress.TryParse(Phone.Host, out var host) && !IsOwnAddress(host)) Connect(Route.WiFi(host, Phone.Port), true, false);
        }

        static bool IsOwnAddress(IPAddress address)
        {
            try
            {
                return NetworkInterface.GetAllNetworkInterfaces()
                    .Where(adapter => adapter.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                    .SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses)
                    .Any(unicast => unicast.Address.Equals(address));
            }
            catch (NetworkInformationException)
            {
                return false;
            }
        }

        Func<Route, T> NoticingNewIdentity<T>(Func<Route, T> attempt)
        {
            var address = Phone.BluetoothAddress;
            return route =>
            {
                try
                {
                    return attempt(route);
                }
                catch (AuthenticationException) when (address != 0 && route.BluetoothAddress == address)
                {
                    OnUi(() => SuspectReinstall(null));
                    throw;
                }
            };
        }

        void TryBluetooth()
        {
            var now = DateTime.UtcNow;
            if (session != null || (State != LinkState.Searching && State != LinkState.Connecting && !WaitsForPhoneInRelay)) searchingSince = now;
            if (!AllowsBluetooth || bluetooth.State != BluetoothRadio.On) return;
            if (AddingPhone && now >= nextNearbyProbe) ProbeNearbyOverBluetooth();
            else if (Phone != null && now >= nextBluetoothAttempt)
            {
                if (!connecting && (CanMoveTo(RouteKind.Bluetooth) || (session == null && State == LinkState.Searching
                    && (Settings.ConnectOver == ConnectOver.Bluetooth || now - searchingSince >= TimeSpan.FromSeconds(6))))) ConnectOverBluetooth();
                else if (State == LinkState.Disconnected) PollOverBluetooth();
            }
        }

        void TryRelay()
        {
            var now = DateTime.UtcNow;
            if (relayAttempt != null || session != null || connecting || Phone == null || (Phone.Disconnected ? !WaitsForPhoneInRelay : State != LinkState.Searching) || !Settings.Away
                || !RelayRoom.TryUrl(Settings.RelayUrl, out var url) || now < nextRelayAttempt
                || now - searchingSince < TimeSpan.FromSeconds(AllowsBluetooth && bluetooth.State == BluetoothRadio.On ? 12 : 6)) return;
            var phone = Phone;
            var route = Route.Relay(url, RelayRoom.Control(phone.Token));
            var attempt = relayAttempt = new CancellationTokenSource();
            var epoch = linkEpoch;
            Task.Run(() => TlsChannel.Open(route, Route.SessionService, phone.Fingerprint, 4000, attempt.Token)).ContinueWith(opened => OnUi(() =>
            {
                relayAttempt = null;
                var cancelled = attempt.IsCancellationRequested;
                attempt.Dispose();
                if (!cancelled) OnOpened(opened, route, phone, epoch, false, false);
                else if (opened.IsFaulted) _ = opened.Exception;
                else opened.Result.Dispose();
            }));
        }

        void ResetReconnectBackoff()
        {
            ResetBluetoothBackoff();
            ResetRelayBackoff();
        }

        void ResetRelayBackoff()
        {
            relayAttempt?.Cancel();
            relayBackoff = TimeSpan.Zero;
            nextRelayAttempt = DateTime.MinValue;
        }

        void BackOffRelay()
        {
            relayBackoff = TimeSpan.FromSeconds(relayBackoff == TimeSpan.Zero ? 15 : Math.Min(120, relayBackoff.TotalSeconds * 2));
            nextRelayAttempt = DateTime.UtcNow + relayBackoff;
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
                Log.Write(route + ": " + Log.Describe(error));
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
            Open(null, () => FirstAnswering(candidates, NoticingNewIdentity(route => TlsChannel.Open(route, Route.SessionService, fingerprint, 4000))), true, false);
        }

        void PollOverBluetooth()
        {
            var fingerprint = Phone.Fingerprint;
            var candidates = BluetoothCandidates();
            Run(true, () => FirstAnswering(candidates, NoticingNewIdentity(route => discovery.Ask(route, fingerprint))), asked =>
            {
                if (asked.IsFaulted)
                {
                    Log.Write("bluetooth poll: " + Log.Describe(asked.Exception));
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
                    Log.Write("bluetooth probe: " + Log.Describe(probed.Exception));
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

        public async Task<BluetoothPhone> PairedBluetoothDeviceAsync()
        {
            var address = OverBluetooth ? session.Route.BluetoothAddress : Phone.BluetoothAddress;
            var device = bluetooth.Phones.FirstOrDefault(p => p.Address == address);
            if (device != null) return device;
            var fingerprint = Phone.Fingerprint;
            var candidates = bluetooth.Phones.Select(p => p.Address).ToList();
            var answered = await WhenBluetoothFree(() => FirstAnswering(candidates, route =>
            {
                TlsChannel.Open(route, Route.SessionService, fingerprint, 4000).Dispose();
                return route;
            }));
            RememberBluetooth(fingerprint, answered);
            return bluetooth.Phones.FirstOrDefault(p => p.Address == answered.BluetoothAddress);
        }

        void Connect(Route route, bool quiet, bool phoneResumed)
        {
            var fingerprint = Phone.Fingerprint;
            Open(route, () => TlsChannel.Open(route, Route.SessionService, fingerprint, 4000), quiet, phoneResumed);
        }

        void Open(Route route, Func<TlsChannel> open, bool quiet, bool phoneResumed)
        {
            var overBluetooth = route == null || route.Kind == RouteKind.Bluetooth;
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
            if (!overBluetooth && route.Kind != RouteKind.Relay) connecting = false;
            if (epoch != linkEpoch)
            {
                if (opened.IsFaulted) _ = opened.Exception;
                else opened.Result.Dispose();
                return;
            }
            if (opened.IsFaulted)
            {
                var error = opened.Exception.GetBaseException();
                Log.Write("connect " + (route?.ToString() ?? "over Bluetooth") + ": " + Log.Describe(error));
                if (overBluetooth) BackOffBluetooth();
                else if (route.Kind == RouteKind.Relay) BackOffRelay();
                else if (OverBluetooth) noMoveBefore = DateTime.UtcNow.AddSeconds(60);
                if (session == null && route != null && route.Equals(lastAnnounced))
                    Failure = error is AuthenticationException ? "wrong-pairing" : (error as SocketException ?? error.InnerException as SocketException)?.SocketErrorCode == SocketError.ConnectionRefused ? "refused" : "no-answer";
                if (error is AuthenticationException && !identityWarned && route?.Kind == RouteKind.WiFi && route.Host.ToString() == phone.Host && route.Port == phone.Port)
                {
                    identityWarned = true;
                    SuspectReinstall(null);
                }
                if (session == null && State == LinkState.Connecting && !connecting) State = IdleState;
                Notify();
                return;
            }
            var channel = opened.Result;
            if ((session != null && !CanMoveTo(channel.Route.Kind)) || Phone == null || Phone.Id != phone.Id || State == LinkState.Pairing
                || (Phone.Disconnected && !phoneResumed && !(channel.Route.Kind == RouteKind.Relay && DisconnectedHere == false))
                || (channel.Route.Kind == RouteKind.Bluetooth && !AllowsBluetooth) || (channel.Route.Kind == RouteKind.WiFi && !AllowsWiFi))
            {
                channel.Dispose();
                if (session == null && State == LinkState.Connecting) State = IdleState;
                Notify();
                return;
            }
            var opening = new PhoneSession(channel);
            var openingRelay = session == null && channel.Route.Kind == RouteKind.Relay && !Phone.Disconnected;
            if (openingRelay) State = LinkState.Connecting;
            Attach(opening);
            opening.Send(Json.Message("hello", "v", 1, "pcId", trust.PcId, "pcName", Environment.MachineName, "token", phone.Token, "app", AppInfo.Version, "resume", !phoneResumed && resumeRequested));
            if (openingRelay) Notify();
        }

        internal void Attach(PhoneSession newSession)
        {
            if (newSession.Route.Kind != RouteKind.Relay) relayAttempt?.Cancel();
            if (session == null) session = newSession;
            else
            {
                nextSession?.Close("preferred Wi-Fi");
                nextSession = newSession;
            }
            UpdateProbing();
            newSession.Received += message => OnUi(() =>
            {
                if (newSession == nextSession && message.Str("t") == "welcome")
                {
                    var previous = session;
                    PcScreenSessionEnded?.Invoke();
                    session = newSession;
                    nextSession = null;
                    CloseStreams("session-ended");
                    previous?.Close("moved to " + newSession.Route.Kind);
                    UpdateProbing();
                }
                if (session == newSession) Handle(newSession, message);
            });
            newSession.Closed += reason => OnUi(() =>
            {
                if (newSession == nextSession)
                {
                    nextSession = null;
                    if (newSession.Route.Kind == RouteKind.Bluetooth) BackOffBluetooth();
                    else if (OverBluetooth) noMoveBefore = DateTime.UtcNow.AddSeconds(60);
                    Log.Write("move to " + newSession.Route.Kind + " failed: " + reason);
                }
                OnClosed(newSession, reason);
            });
            newSession.Start();
        }

        void Detach(string reason, Dictionary<string, object> lastMessage = null)
        {
            relayAttempt?.Cancel();
            var moving = nextSession;
            nextSession = null;
            if (lastMessage == null) moving?.Close(reason);
            else moving?.Finish(lastMessage, reason);
            var attached = session;
            if (attached == null) return;
            OnClosed(attached, reason);
            if (lastMessage == null) attached.CloseAfterFlush(reason, 300);
            else attached.Finish(lastMessage, reason);
        }

        void OnClosed(PhoneSession closedSession, string reason)
        {
            if (session != closedSession) return;
            if (State == LinkState.Connected) searchingSince = DateTime.UtcNow;
            if (closedSession.Route.Kind == RouteKind.Relay) BackOffRelay();
            Log.Write("session closed: " + reason);
            CloseStreams("session-ended");
            session = nextSession;
            nextSession = null;
            var wasPairing = State == LinkState.Pairing;
            State = session == null ? IdleState : LinkState.Connecting;
            PairingCode = null;
            PairingWith = null;
            UpdateProbing();
            Grants = null;
            PcScreenSessionEnded?.Invoke();
            SessionClosed?.Invoke();
            if (wasPairing) Warn("Pairing stopped", "The phone did not finish pairing.");
            Notify();
        }

        void Handle(PhoneSession from, Dictionary<string, object> message)
        {
            var type = message.Str("t");
            if (State == LinkState.Pairing && type != "pairNonce" && type != "paired" && type != "rejected") return;
            if (type == null || !handlers.TryGetValue(type, out var handler)) return;
            try
            {
                handler(message);
            }
            catch (Exception error) when (error is FormatException || error is InvalidCastException || error is OverflowException || error is ArgumentOutOfRangeException || error is ArgumentNullException)
            {
                from.Close("unreadable " + type + " message: " + Log.Describe(error));
            }
        }

        void OnWelcome(Dictionary<string, object> message)
        {
            var phone = Phone;
            phone.Name = Announce.Clean(message.Str("name")) ?? phone.Name;
            phone.Model = Announce.Clean(message.Str("model")) ?? phone.Model;
            phone.Manufacturer = Announce.Clean(message.Str("manufacturer")) ?? phone.Manufacturer;
            if (OverBluetooth) phone.BluetoothAddress = session.Route.BluetoothAddress;
            else if (!OverRelay)
            {
                phone.Host = session.Route.Host.ToString();
                phone.Port = session.Route.Port;
            }
            phone.Disconnected = false;
            trust.Remember(phone);
            AndroidVersion = message.Str("android");
            PhoneAppVersion = message.Str("app");
            resumeRequested = false;
            identityWarned = false;
            ClearReinstall();
            Failure = null;
            HadSession = true;
            ResetBluetoothBackoff();
            ResetRelayBackoff();
            State = LinkState.Connected;
            ConnectionProblem = null;
            Connected?.Invoke();
            PublishSettings();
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
            DisconnectedHere = true;
            Failure = null;
            SessionEnding?.Invoke();
            resumeRequested = false;
            linkEpoch++;
            SetDisconnected(true);
            Detach("disconnected from the PC", Json.Message("disconnect"));
        }

        public void Reconnect()
        {
            if (Phone == null) return;
            resumeRequested = true;
            Failure = null;
            lastDirectAttempt = DateTime.MinValue;
            searchingSince = DateTime.UtcNow;
            ResetReconnectBackoff();
            SetDisconnected(false);
            if (AllowsWiFi) discovery.ProbeNow();
            TryDirectReconnect();
        }

        void OnPhoneDisconnected()
        {
            DisconnectedHere = false;
            SessionEnding?.Invoke();
            SetDisconnected(true);
            Toast?.Invoke(PopupKind.Connection, "Disconnected from " + Phone.Name, "The phone disconnected. Connect again from Duet or from the phone.", null);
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
                    case "timeout": Warn("Pairing didn't finish", name + " waited a minute for you to tap Pair. Try again."); break;
                    case "busy": Warn("Pairing didn't start", name + " is handling another pairing request. Try again in a moment."); break;
                    case "malformed": Warn("Update Duet on your phone", name + " has an older Duet than this PC. Update Duet on the phone, then pair again."); break;
                    default: Warn("Pairing declined", name + " did not pair with this PC."); break;
                }
                Log.Write("pairing rejected: " + reason);
                CancelPairing();
                return;
            }
            if (reason == "unknown-pc" || reason == "bad-token") PhoneForgotThisPc();
            if (reason == "disconnected")
            {
                DisconnectedHere = false;
                SetDisconnected(true);
            }
            session.Close("rejected: " + reason);
        }

        void PhoneForgotThisPc()
        {
            relayAttempt?.Cancel();
            var name = Phone?.Name;
            ForgetPhone(Phone.Id);
            Warn("Pair again", name + " no longer knows this PC. Pair it again from Duet.");
        }

        public void StartPairing(FoundPhone nearby)
        {
            var announce = nearby.Preferred;
            if (announce.Route.Kind == RouteKind.Relay) return;
            SessionEnding?.Invoke();
            ConnectionProblem = null;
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
            (announce.Route.Kind == RouteKind.Bluetooth ? WhenBluetoothFree(open) : Task.Run(open)).ContinueWith(opened => OnUi(() =>
            {
                if (PairingWith != announce)
                {
                    if (!opened.IsFaulted) opened.Result.Dispose();
                    return;
                }
                if (opened.IsFaulted)
                {
                    Log.Write("pair connect: " + Log.Describe(opened.Exception));
                    CancelPairing();
                    Warn("Could not reach " + announce.Name, announce.Route.Kind == RouteKind.Bluetooth ? "Check that Duet is open on the phone and Bluetooth is on." : "Check that Duet is open on the phone and both are on the same Wi-Fi.");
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
                Warn("Pairing stopped", PairingWith.Name + " sent a pairing reply Duet can't use. Try again.");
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
            searchingSince = DateTime.UtcNow;
            if (pairing) Detach("pairing cancelled");
            Notify();
        }

        void OnPaired(Dictionary<string, object> message)
        {
            var announce = PairingWith;
            if (State != LinkState.Pairing || announce == null || PairingCode == null) return;
            var paired = new PairedPhone
            {
                Id = announce.Id,
                Name = announce.Name,
                Model = announce.Model,
                Manufacturer = announce.Manufacturer,
                Fingerprint = session.Fingerprint,
                Token = message.Str("token")
            };
            var previous = Phone;
            if (previous != null && previous.Id != announce.Id)
            {
                ForgetPhone(previous.Id);
            }
            trust.Remember(paired);
            ClearReinstall();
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
            SessionEnding?.Invoke();
            linkEpoch++;
            ForgetPhone(Phone.Id);
            Detach("forgotten", Json.Message("unpair"));
            PhoneBluetooth = null;
            State = LinkState.NotPaired;
            Notify();
        }

        public void ApplyConnectOver()
        {
            ResetBluetoothBackoff();
            UpdateProbing();
            if (nextSession != null && (nextSession.Route.Kind == RouteKind.WiFi ? !AllowsWiFi : !AllowsBluetooth))
            {
                nextSession?.Close("connect over changed to " + Settings.ConnectOver);
                nextSession = null;
            }
            if (session != null && (OverBluetooth && !AllowsBluetooth || Route.Kind == RouteKind.WiFi && !AllowsWiFi))
            {
                SessionEnding?.Invoke();
                Detach("connect over changed to " + Settings.ConnectOver);
            }
            Notify();
        }

        public void Shutdown()
        {
            reconnect.Stop();
            NetworkChange.NetworkAddressChanged -= NetworkChanged;
            relayAttempt?.Cancel();
            foreach (var feature in features) feature.Shutdown();
            var ending = session;
            ending?.CloseAfterFlush("Duet quit", 500);
            nextSession?.Close("Duet quit");
            ending?.WaitClosed(600);
            discovery.Dispose();
            Adb.StopServer();
        }
    }
}
