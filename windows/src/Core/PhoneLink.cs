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

    sealed partial class PhoneLink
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
        bool connecting, shutDown;
        bool resumeRequested;
        DateTime searchingSince = DateTime.UtcNow;
        DateTime fastProbingUntil = DateTime.UtcNow.AddMinutes(2);
        DateTime noMoveBefore = DateTime.MinValue;
        readonly HashSet<string> connectFailures = new HashSet<string>();
        TimeSpan bluetoothBackoff = TimeSpan.Zero;
        DateTime nextBluetoothAttempt = DateTime.MinValue;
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
        public string Failure { get; private set; }
        public bool LocalBlocked { get; private set; }
        public string ConnectionProblem { get; private set; }
        public bool HadSession { get; private set; }
        public bool? DisconnectedHere { get; private set; }
        public FoundPhone ReinstalledAs => reinstalledId == null ? null : NearbyPhones.FirstOrDefault(nearby => nearby.Preferred.Id == reinstalledId);
        public PairedPhone Phone => trust.Phone;
        public string PcId => trust.PcId;
        public BluetoothRadio BluetoothRadio => bluetooth.State;
        public Route Route => session?.Route ?? heldRoute;
        public bool OverBluetooth => Route?.Kind == RouteKind.Bluetooth;
        public bool OverAway => Route?.Kind == RouteKind.Away;
        public bool IsConnected => (session != null || Held) && State == LinkState.Connected;
        public bool DesktopLocked => desktopLocked;
        public bool AddingPhone { get; set; }
        bool AllowsWiFi => Settings.ConnectOver != ConnectOver.Bluetooth;
        bool AllowsBluetooth => Settings.ConnectOver != ConnectOver.WiFi;
        bool RouteHeld => features.Any(f => f.HoldsRoute);

        public event Action Changed;
        public event Action<PopupKind, string, string, string> Toast;
        public event Action Paired;
        public event Action Forgotten;
        public event Action GrantsChanged;
        public event Action PcAway;
        public event Action PcScreenSessionEnded;

        public PhoneLink(Dispatcher dispatcher, IAwayPortMapper portMapper = null, IPEndPoint awayBind = null, Func<int, string[]> ipv6Endpoints = null)
        {
            this.dispatcher = dispatcher;
            this.portMapper = NativeMedia.Headless ? portMapper ?? throw new InvalidOperationException("The harness must supply a fake port mapper") : new AwayPortMapper();
            this.awayBind = NativeMedia.Headless ? awayBind ?? throw new InvalidOperationException("The harness must supply a loopback Away address") : new IPEndPoint(Socket.OSSupportsIPv6 ? IPAddress.IPv6Any : IPAddress.Any, AwayListener.Port);
            this.ipv6Endpoints = NativeMedia.Headless ? ipv6Endpoints ?? throw new InvalidOperationException("The harness must supply its IPv6 addresses") : AwayEndpoints.GlobalIPv6;
            relayDoor = new AwayDoor(10000, AwayAuthentic, preface => dispatcher.Invoke(() => AdmitAway(preface, Route.Relayed(Relay.Host))));
            Relay = new Relay(Settings, OnUi, () => Phone?.Name, line => _ = relayDoor.Enter(line, admitted => { }));
            Relay.Changed += () =>
            {
                UpdateAwayEndpoints();
                Notify();
            };
            discovery = new Discovery(trust.PcId, Environment.MachineName);
            discovery.Announced += announce => dispatcher.BeginInvoke(new Action(() => OnAnnounce(announce)));
            bluetooth = new BluetoothDevices(OnUi);
            bluetooth.Changed += () =>
            {
                ResetBackoff();
                Notify();
            };
            reconnect.Tick += (s, e) =>
            {
                PruneFound();
                UpdateProbing();
                TryDirectReconnect();
                TryBluetooth();
                if (DirectWanted && awayListener == null && DateTime.UtcNow >= refreshMappingAt) ApplyAwaySettings();
                else RefreshMapping();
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
                    if (e.Mode == PowerModes.Resume) RefreshAfterNetworkChange();
                });
            };
            SystemEvents.DisplaySettingsChanged += (s, e) => OnUi(() => displaysChanged?.Invoke());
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
            On("received", message => delivery?.Confirm(message.Long("count")));
            On("reachable", message => MoveToWiFi(message.Str("host"), message.Int("port", 1, 65535)));
            On("saver", message => Save(message.Bool("on")));
            On("ending", message => EndSession(session, "the phone ended the session"));
            On("unpaired", message =>
            {
                PhoneForgotThisPc();
                session.Close("unpaired by the phone");
            });
            On("awayPipeRefused", RefuseAwayPipe);
            On("relayKey", message => Relay.Welcome(message.Str("key", 200)));
            On("features", ReceiveFeatures);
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
                if (id == null || !shared.TryGetValue(id, out var setting) || setting.OnPhone || setting == AwayAddress || !message.TryGetValue("value", out var value)) return;
                if (setting == Away && true.Equals(value))
                {
                    PublishSettings();
                    return;
                }
                if (!setting.Set(value)) PublishSettings();
            });
            StopOnLock = Share("link.stopOnLock", value => value is bool, () => Settings.StopOnLock, value =>
            {
                Settings.StopOnLock = (bool)value;
                Settings.Save();
            });
            BankingSafe = SharePhone("phone.bankingSafe", value => value is bool, readOnly: true);
            Away = Share("link.away", value => value is bool, () => Settings.Away, value =>
            {
                Settings.Away = (bool)value;
                Settings.Save();
                ApplyAwaySettings();
            });
            AwayAddress = Share("link.awayAddress", value => value is string address && AwayEndpoints.Normalize(address) != null, () => Settings.AwayAddress, value =>
            {
                Settings.AwayAddress = AwayEndpoints.Normalize((string)value);
                Settings.Save();
                UpdateAwayEndpoints();
            });
            State = IdleState;
        }

        LinkState IdleState => Phone == null ? LinkState.NotPaired : Phone.Disconnected ? LinkState.Disconnected : LinkState.Searching;

        public SharedSetting Share(string id, Func<object, bool> accepts, Func<object> read, Action<object> write, bool readOnly = false)
        {
            var setting = new SharedSetting(this, id, accepts, read, write, readOnly);
            shared.Add(id, setting);
            return setting;
        }

        public SharedSetting SharePhone(string id, Func<object, bool> accepts, bool readOnly = false) => Share(id, accepts, null, null, readOnly);

        Dictionary<string, object> SettingsMessage() => Json.Message("settings", "values", shared.Values.Where(setting => !setting.OnPhone).ToDictionary(setting => setting.Id, setting => setting.Value));

        void PublishSettings() => Send(SettingsMessage());

        public void SettingChanged()
        {
            PublishSettings();
            Notify();
        }

        public bool Send(Dictionary<string, object> message)
        {
            if (OverAway && (message.Str("t") == "pair" || message.Str("t") == "discover")) return false;
            return delivery?.Send(message) ?? (State == LinkState.Connected && session?.Send(message) == true);
        }

        public void RequestPaste() => pasteRequested?.Invoke();

        public void DropFiles(string[] paths) => filesDropped?.Invoke(paths);

        public void OnUi(Action action) => dispatcher.BeginInvoke(action);

        public void Retry(Func<bool> attempt, Action<bool> done, int remaining = 9)
        {
            if (attempt()) done(true);
            else if (remaining == 0) done(false);
            else Task.Delay(100).ContinueWith(_ => OnUi(() => Retry(attempt, done, remaining - 1)));
        }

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
            var conversation = Conversation;
            return () => conversation != null && Conversation == conversation;
        }

        public void OpenOutgoingVideo(OutgoingVideoStream stream, Dictionary<string, object> parameters, Action ready,
            Action<Dictionary<string, object>> input, Action<string> ended)
        {
            var firstLine = Json.Message("pcScreen", "pcId", trust.PcId, "token", Phone.Token);
            foreach (var parameter in parameters) firstLine[parameter.Key] = parameter.Value;
            OpenOutgoing(stream, "pcScreen", firstLine, ready, input, ended);
        }

        void OpenOutgoing(OutgoingVideoStream stream, string kind, Dictionary<string, object> firstLine, Action ready, Action<Dictionary<string, object>> input, Action<string> ended)
        {
            outgoing.Add(stream);
            stream.Start(firstLine, StreamOpener(kind), delivery == null ? null : (Action<string>)EndStream, ready, input, ended);
        }

        public void OpenOutgoingAudio(OutgoingVideoStream stream, Dictionary<string, object> parameters, Action ready, Action<string> ended)
        {
            var firstLine = Json.Message("pcAudio", "pcId", trust.PcId, "token", Phone.Token);
            foreach (var parameter in parameters) firstLine[parameter.Key] = parameter.Value;
            OpenOutgoing(stream, "pcAudio", firstLine, ready, null, ended);
        }

        public StreamChannel OpenStream(string kind, Dictionary<string, object> parameters, IStreamReceiver receiver)
        {
            var firstLine = Json.Message(kind, "pcId", trust.PcId, "token", Phone?.Token);
            foreach (var parameter in parameters) firstLine[parameter.Key] = parameter.Value;
            streams.RemoveAll(stream => stream.HasEnded);
            var opened = new StreamChannel(kind, firstLine, IsConnected ? Route : null, StreamOpener(kind), LimitsOver, delivery == null ? null : (Action<string>)EndStream, receiver);
            streams.Add(opened);
            return opened;
        }

        Func<CancellationToken, TlsChannel> ChannelOpener(PhoneSession source, string fingerprint, string kind, bool transfer)
        {
            return stop =>
            {
                var channel = source.Route.Kind == RouteKind.Away
                    ? OpenAwayPipe(source, kind, fingerprint, stop)
                    : TlsChannel.Open(source.Route, transfer ? Route.TransferService : Route.SessionService, fingerprint, transfer ? 10000 : 4000, stop);
                lock (running) running.Add(channel, new RunningChannel { Source = source, Transfer = transfer });
                channel.OnClosed(() => { lock (running) running.Remove(channel); });
                return channel;
            };
        }

        public TransferRoute TransferOpener(PairedPhone phone, string kind, CancellationToken stop = default(CancellationToken))
        {
            var conversation = Conversation;
            if (Phone != phone || !IsConnected || conversation == null || delivery == null && session.IsClosed) throw new IOException("The phone is not connected");
            return new TransferRoute(() =>
            {
                var channel = ChannelOpener(Carrying(conversation, stop), phone.Fingerprint, kind, true)(stop);
                channel.Stream.ReadTimeout = 30000;
                channel.Stream.WriteTimeout = 30000;
                return channel;
            }, delivery != null);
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
            started = true;
            ApplyAwaySettings();
            reconnect.Start();
        }

        void NetworkChanged(object sender, EventArgs args) => OnUi(RefreshAfterNetworkChange);

        void RefreshAfterNetworkChange()
        {
            if (!started) return;
            ResetBackoff();
            refreshMappingAt = DateTime.MinValue;
            ApplyAwaySettings();
            RefreshMapping();
            Relay.Refresh();
            Notify();
        }

        void Notify()
        {
            SyncAwayKey();
            Changed?.Invoke();
        }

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
            desktopStateChanged?.Invoke(locked, sleeping);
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
            Relay.ForgetPhone();
            trust.Forget(phoneId);
            SyncAwayKey();
            BankingSafe.ClearReport();
            CloseStreams("forgotten");
            Forgotten?.Invoke();
            DiskCache.Clear(phoneId);
        }

        public List<FoundPhone> NearbyPhones => found.Values
            .Select(f => new FoundPhone { WiFi = AllowsWiFi ? f.WiFi : null, Bluetooth = AllowsBluetooth ? f.Bluetooth : null })
            .Where(f => f.Preferred != null && (Phone == null || f.Preferred.Id != Phone.Id))
            .OrderBy(f => f.Preferred.Name)
            .ToList();

        void OnAnnounce(Announce announce)
        {
            if (announce.Route.Kind == RouteKind.Away || (announce.Route.Kind == RouteKind.Bluetooth ? !AllowsBluetooth : !AllowsWiFi)) return;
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
            else if (Seeking)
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
                if (entry.WiFi != null && now - entry.WiFi.Seen > discovery.Interval + TimeSpan.FromSeconds(7))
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
            (nextSession == null || kind == RouteKind.WiFi && nextSession.Route.Kind != RouteKind.WiFi)
            && (Held
                || delivery != null && kind == RouteKind.Away
                || OverAway && kind != RouteKind.Away && (State == LinkState.Connected || State == LinkState.Connecting)
                && (delivery != null && kind == RouteKind.WiFi || !AwayPipesRunning)
                || OverBluetooth && kind == RouteKind.WiFi && Settings.ConnectOver == ConnectOver.Auto
                && State == LinkState.Connected && (delivery != null || !RouteHeld) && DateTime.UtcNow >= noMoveBefore);

        bool ProbingFast => AddingPhone || DateTime.UtcNow < fastProbingUntil;

        void UpdateProbing()
        {
            discovery.Probing = AllowsWiFi && (session == null || AddingPhone || OverAway || (OverBluetooth && Settings.ConnectOver == ConnectOver.Auto));
            discovery.Interval = TimeSpan.FromSeconds(ProbingFast ? 3 : 25);
        }

        void TryDirectReconnect()
        {
            if (!AllowsWiFi || Phone == null || session != null || connecting || !Seeking || Phone.Host == null) return;
            if (DateTime.UtcNow - lastDirectAttempt < TimeSpan.FromSeconds(ProbingFast ? 10 : 30)) return;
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
            if (session != null || (!Seeking && State != LinkState.Connecting)) searchingSince = now;
            if (!AllowsBluetooth || bluetooth.State != BluetoothRadio.On) return;
            if (AddingPhone && now >= nextNearbyProbe) ProbeNearbyOverBluetooth();
            else if (Phone != null && now >= nextBluetoothAttempt)
            {
                if (!connecting && (session != null && CanMoveTo(RouteKind.Bluetooth) || (session == null && Seeking
                    && (Settings.ConnectOver == ConnectOver.Bluetooth || now - searchingSince >= TimeSpan.FromSeconds(6))))) ConnectOverBluetooth();
                else if (State == LinkState.Disconnected) PollOverBluetooth();
            }
        }

        public void ResetBackoff()
        {
            bluetoothBackoff = TimeSpan.Zero;
            nextBluetoothAttempt = DateTime.MinValue;
            fastProbingUntil = DateTime.UtcNow.AddMinutes(2);
            UpdateProbing();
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
            if (quiet || Held) return;
            State = LinkState.Connecting;
            Notify();
        }

        void OnOpened(Task<TlsChannel> opened, Route route, PairedPhone phone, int epoch, bool overBluetooth, bool phoneResumed)
        {
            if (!overBluetooth && route.Kind != RouteKind.Away) connecting = false;
            if (epoch != linkEpoch)
            {
                if (opened.IsFaulted) _ = opened.Exception;
                else opened.Result.Dispose();
                return;
            }
            if (opened.IsFaulted)
            {
                var error = opened.Exception.GetBaseException();
                var refusal = (error as SocketException ?? error.InnerException as SocketException)?.SocketErrorCode;
                if (route?.Kind == RouteKind.WiFi) LocalBlocked = refusal == SocketError.AccessDenied;
                var failure = "connect " + (route?.ToString() ?? "over Bluetooth") + ": " + Log.Describe(error);
                if (connectFailures.Add(failure)) Log.Write(failure);
                if (overBluetooth) BackOffBluetooth();
                else if (OverBluetooth) noMoveBefore = DateTime.UtcNow.AddSeconds(60);
                if (session == null && route != null && route.Equals(lastAnnounced))
                    Failure = error is AuthenticationException ? "wrong-pairing" : refusal == SocketError.ConnectionRefused ? "refused" : "no-answer";
                if (error is AuthenticationException && !identityWarned && route?.Kind == RouteKind.WiFi && route.Host.ToString() == phone.Host && route.Port == phone.Port)
                {
                    identityWarned = true;
                    SuspectReinstall(null);
                }
                if (session == null && State == LinkState.Connecting && !connecting) State = IdleState;
                Notify();
                return;
            }
            connectFailures.Clear();
            var channel = opened.Result;
            if (channel.Route.Kind == RouteKind.WiFi) LocalBlocked = false;
            if (((session != null || Held) && !CanMoveTo(channel.Route.Kind)) || Phone == null || Phone.Id != phone.Id || State == LinkState.Pairing
                || (Phone.Disconnected && !phoneResumed && !(channel.Route.Kind == RouteKind.Away && DisconnectedHere == false))
                || (channel.Route.Kind == RouteKind.Bluetooth && !AllowsBluetooth) || (channel.Route.Kind == RouteKind.WiFi && !AllowsWiFi))
            {
                channel.Dispose();
                if (session == null && State == LinkState.Connecting) State = IdleState;
                Notify();
                return;
            }
            var opening = new PhoneSession(channel);
            var openingAway = session == null && !Held && channel.Route.Kind == RouteKind.Away && !Phone.Disconnected;
            if (openingAway) State = LinkState.Connecting;
            Attach(opening);
            opening.Send(Hello(opening, phone, !phoneResumed && resumeRequested));
            if (openingAway) Notify();
        }

        internal void Attach(PhoneSession newSession)
        {
            if (session == null && !Held) session = newSession;
            else
            {
                nextSession?.Close("preferred Wi-Fi");
                nextSession = newSession;
            }
            UpdateProbing();
            newSession.Received += message => OnUi(() =>
            {
                var type = message.Str("t");
                if (newSession == nextSession)
                {
                    if (type == "welcome") Promote(newSession, message);
                    else if (Held && type == "rejected" && message.Str("reason") is string reason && (reason == "unknown-pc" || reason == "bad-token" || reason == "disconnected"))
                        EndSession(null, "rejected: " + reason);
                }
                if (session != newSession) return;
                if (newSession.Delivery != null && Delivery.Counts(type))
                {
                    if (!newSession.Delivery.Accept()) return;
                    newSession.Acknowledge(32);
                }
                Handle(newSession, message);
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
            if (delivery != null) lastMessage = lastMessage ?? Json.Message("ending");
            var moving = nextSession;
            nextSession = null;
            if (lastMessage == null) moving?.Close(reason);
            else moving?.Finish(lastMessage, reason);
            if (Held) EndSession(null, reason);
            var attached = session;
            if (attached == null) return;
            EndSession(attached, reason);
            if (lastMessage == null) attached.CloseAfterFlush(reason, 300);
            else attached.Finish(lastMessage, reason);
        }

        void OnClosed(PhoneSession closedSession, string reason)
        {
            if (session != closedSession) return;
            var appClosed = reason == PhoneSession.ClosedByPhone && closedSession.Route.Kind == RouteKind.WiFi && nextSession == null;
            if (delivery != null && State == LinkState.Connected && Phone?.Disconnected == false && !appClosed) Hold(closedSession, reason);
            else EndSession(closedSession, reason);
        }

        void EndSession(PhoneSession ended, string reason)
        {
            if (State == LinkState.Connected) searchingSince = DateTime.UtcNow;
            Log.Write("session closed: " + reason);
            CloseStreams("session-ended");
            if (ended != null) CloseAwayPipes(ended);
            session = nextSession;
            nextSession = null;
            delivery = null;
            ForgetHold();
            var wasPairing = State == LinkState.Pairing;
            State = session == null ? IdleState : LinkState.Connecting;
            PairingCode = null;
            PairingWith = null;
            fastProbingUntil = DateTime.UtcNow.AddMinutes(2);
            UpdateProbing();
            Grants = null;
            PcScreenSessionEnded?.Invoke();
            sessionClosed.Run(owner => true);
            if (wasPairing) Warn("Pairing stopped", "The phone did not finish pairing.");
            Notify();
        }

        void Handle(PhoneSession from, Dictionary<string, object> message)
        {
            var type = message.Str("t");
            if (State == LinkState.Pairing && type != "pairNonce" && type != "paired" && type != "rejected") return;
            if (from.Route.Kind == RouteKind.Away && (type == "pair" || type == "discover")) return;
            if (type == null || !handlers.TryGetValue(type, out var handler)) return;
            try
            {
                handler(message);
            }
            catch (Exception error) when (error is FormatException || error is InvalidCastException || error is OverflowException || error is ArgumentOutOfRangeException || error is ArgumentNullException)
            {
                delivery = null;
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
            else if (!OverAway)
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
            ResetBackoff();
            if (session.Delivery != null)
            {
                Log.Write("session continued over " + session.Route);
                LimitsChanged?.Invoke();
                Notify();
                return;
            }
            State = LinkState.Connected;
            ConnectionProblem = null;
            saver = false;
            if (message.Str("session") is string id) session.Delivery = delivery = new Delivery(id, session);
            PublishAwayEndpoints();
            connected.Run(owner => owner == null || Includes(owner));
            PublishSettings();
            SendFeatures();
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
            sessionEnding.Run(owner => true);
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
            ResetBackoff();
            SetDisconnected(false);
            if (AllowsWiFi) discovery.ProbeNow();
            TryDirectReconnect();
        }

        void OnPhoneDisconnected()
        {
            DisconnectedHere = false;
            sessionEnding.Run(owner => true);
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
            var name = Phone?.Name;
            ForgetPhone(Phone.Id);
            Warn("Pair again", name + " no longer knows this PC. Pair it again from Duet.");
        }

        public void StartPairing(FoundPhone nearby)
        {
            var announce = nearby.Preferred;
            if (announce.Route.Kind == RouteKind.Away) return;
            sessionEnding.Run(owner => true);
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
                session.Send(Json.Message("pair", "v", 1, "pcId", trust.PcId, "pcName", Environment.MachineName, "commit", Convert.ToBase64String(TlsChannel.SHA256Hash(pairingNonce)), "handover", true));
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
            sessionEnding.Run(owner => true);
            linkEpoch++;
            ForgetPhone(Phone.Id);
            Detach("forgotten", Json.Message("unpair"));
            PhoneBluetooth = null;
            State = LinkState.NotPaired;
            Notify();
        }

        public void ApplyConnectOver()
        {
            ResetBackoff();
            UpdateProbing();
            if (nextSession != null && (nextSession.Route.Kind == RouteKind.WiFi ? !AllowsWiFi : !AllowsBluetooth))
            {
                nextSession?.Close("connect over changed to " + Settings.ConnectOver);
                nextSession = null;
            }
            if (session != null && (OverBluetooth && !AllowsBluetooth || Route.Kind == RouteKind.WiFi && !AllowsWiFi))
            {
                sessionEnding.Run(owner => true);
                Detach("connect over changed to " + Settings.ConnectOver);
            }
            ApplyAwaySettings();
            Notify();
        }

        public void Shutdown()
        {
            if (shutDown) return;
            shutDown = true;
            started = false;
            reconnect.Stop();
            StopAway();
            NetworkChange.NetworkAddressChanged -= NetworkChanged;
            foreach (var feature in features) feature.Shutdown();
            CloseStreams("Duet quit");
            var ending = session;
            CloseAwayPipes(ending);
            delivery?.Send(Json.Message("ending"));
            ending?.CloseAfterFlush("Duet quit", 500);
            nextSession?.Close("Duet quit");
            ending?.WaitClosed(600);
            discovery.Dispose();
            Adb.StopServer();
            mapWork.Wait(TimeSpan.FromSeconds(5));
        }
    }
}
