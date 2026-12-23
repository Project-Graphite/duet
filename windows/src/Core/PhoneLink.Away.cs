using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Duet
{
    sealed partial class PhoneLink
    {
        sealed class AwayPipe
        {
            public readonly PhoneSession Source;
            public readonly TaskCompletionSource<Stream> Transport = new TaskCompletionSource<Stream>(TaskCreationOptions.RunContinuationsAsynchronously);
            public long Deadline;
            public bool Claimed;

            public AwayPipe(PhoneSession source) => Source = source;
        }

        readonly IAwayPortMapper portMapper;
        readonly IPEndPoint awayBind;
        readonly Func<int, string[]> ipv6Endpoints;
        readonly Dictionary<string, AwayPipe> awayPipes = new Dictionary<string, AwayPipe>();
        readonly Dictionary<TlsChannel, RunningChannel> running = new Dictionary<TlsChannel, RunningChannel>();
        readonly HashSet<string> awayNonces = new HashSet<string>();
        readonly Queue<KeyValuePair<string, long>> awayNonceOrder = new Queue<KeyValuePair<string, long>>();
        readonly AwayDoor relayDoor;
        bool AwayWanted => Settings.Away && Settings.ConnectOver == ConnectOver.Auto;
        bool DirectWanted => AwayWanted && (Settings.AwayDirect || !Relay.Joined);
        volatile AwayListener awayListener;
        object awayOpening;
        volatile byte[] awayKey;
        string awayKeyToken;
        bool mappingCleaned;
        IPEndPoint mappedEndpoint;
        string[] awayEndpoints = new string[0];
        string relayAnnounced;
        Task<IPEndPoint> mapWork = Task.FromResult<IPEndPoint>(null);
        DateTime refreshMappingAt;
        bool started, checkingMapping;

        public SharedSetting AwayAddress { get; }
        public Relay Relay { get; }
        internal IPEndPoint AwayListenEndpoint => awayListener?.Endpoint;
        public string AwayReachability { get; private set; }

        void ApplyAwaySettings()
        {
            if (!started) return;
            if (AwayWanted)
            {
                Relay.Listen();
                if (!DirectWanted) StopDirect();
                else if (awayListener == null)
                {
                    SyncAwayKey();
                    mappingCleaned = false;
                    try
                    {
                        awayListener = new AwayListener(awayBind, AwayAuthentic,
                            (listener, preface) => dispatcher.Invoke(() => listener == awayListener ? AdmitAway(preface, Route.Away) : null), listener => OnUi(() => AwayListenerFailed(listener)));
                    }
                    catch (SocketException error)
                    {
                        Log.Write("Away listener: " + Log.Describe(error));
                        refreshMappingAt = DateTime.UtcNow.AddMinutes(1);
                        UpdateAwayEndpoints();
                        Notify();
                        return;
                    }
                    refreshMappingAt = DateTime.MinValue;
                    RefreshMapping();
                }
                UpdateAwayEndpoints();
            }
            else
            {
                var previous = OverAway ? session : null;
                var announced = awayEndpoints.Length != 0 || relayAnnounced != null;
                if (previous != null) PublishSettings();
                StopAway();
                UpdateAwayEndpoints();
                if (previous != null)
                {
                    EndSession(previous, "Away turned off");
                    previous.Finish(AwayEndpointsMessage(), "Away turned off");
                }
                else if (announced && IsConnected) PublishAwayEndpoints();
            }
        }

        void StopAway()
        {
            Relay.Stop();
            StopDirect();
            awayOpening = null;
            awayEndpoints = new string[0];
            relayAnnounced = null;
            AwayReachability = null;
        }

        void StopDirect()
        {
            if (awayListener != null)
            {
                awayListener.Dispose();
                awayListener = null;
                RemoveMapping();
            }
            else if (!mappingCleaned) RemoveMapping();
            mappedEndpoint = null;
            checkingMapping = false;
        }

        bool AwayAuthentic(AwayPreface preface) => awayKey is byte[] key && preface.Matches(key);

        public async Task JoinRelay(RelayInvite invite)
        {
            await Relay.Join(invite);
            if (Settings.Away) ApplyAwaySettings();
            else
            {
                Settings.AwayDirect = false;
                Away.Set(true);
            }
            Notify();
        }

        public async Task LeaveRelay()
        {
            await Relay.Leave();
            if (!Settings.AwayDirect)
            {
                Settings.AwayDirect = true;
                Away.Set(false);
            }
            else ApplyAwaySettings();
            Notify();
        }

        public void ConnectDirectly(bool on)
        {
            Settings.AwayDirect = on;
            Settings.Save();
            ApplyAwaySettings();
            Notify();
        }

        void RemoveMapping()
        {
            mappingCleaned = true;
            mapWork = mapWork.ContinueWith(previous =>
            {
                portMapper.Remove();
                return (IPEndPoint)null;
            }, TaskScheduler.Default);
        }

        void AwayListenerFailed(AwayListener failed)
        {
            if (awayListener != failed) return;
            failed.Dispose();
            awayListener = null;
            awayOpening = null;
            mappedEndpoint = null;
            checkingMapping = false;
            refreshMappingAt = DateTime.UtcNow.AddMinutes(1);
            UpdateAwayEndpoints();
            Notify();
        }

        void SyncAwayKey()
        {
            var phone = Phone;
            var token = phone != null && phone.TokenReadable ? phone.Token : null;
            if (token == awayKeyToken) return;
            awayKeyToken = token;
            awayKey = token == null ? null : AwayPreface.Key(token);
        }

        void RefreshMapping()
        {
            if (awayListener == null || checkingMapping || DateTime.UtcNow < refreshMappingAt) return;
            var listener = awayListener;
            checkingMapping = true;
            mapWork = mapWork.ContinueWith(previous =>
            {
                _ = previous.GetAwaiter().GetResult();
                return awayListener == listener ? portMapper.Refresh(listener.Endpoint.Port) : null;
            }, TaskScheduler.Default);
            _ = mapWork.ContinueWith(work => OnUi(() =>
            {
                if (awayListener != listener) return;
                checkingMapping = false;
                refreshMappingAt = DateTime.UtcNow.AddMinutes(1);
                mappedEndpoint = work.GetAwaiter().GetResult();
                UpdateAwayEndpoints();
                Notify();
            }), TaskScheduler.Default);
        }

        void UpdateAwayEndpoints()
        {
            var custom = AwayEndpoints.Normalize(Settings.AwayAddress);
            var mapped = mappedEndpoint != null && AwayEndpoints.PublicIPv4(mappedEndpoint.Address) ? mappedEndpoint.ToString() : null;
            var ipv6 = awayListener == null ? new string[0] : ipv6Endpoints(awayListener.Endpoint.Port);
            var endpoints = awayListener == null ? new string[0]
                : new[] { custom, mapped }.Concat(ipv6).Where(address => !string.IsNullOrEmpty(address)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            AwayReachability = !Settings.Away ? null
                : Settings.ConnectOver != ConnectOver.Auto ? "Away mode needs Connect over set to Auto"
                : !DirectWanted ? null
                : awayListener == null ? "Duet could not listen on TCP port 47824."
                : !string.IsNullOrEmpty(custom) ? "Using your address " + custom
                : mapped != null || ipv6.Length != 0 ? "Reachable at " + (mapped ?? ipv6[0])
                : mappedEndpoint != null ? "Your internet provider gives this network no public address, so Away mode cannot work here."
                : checkingMapping ? "Checking your network…"
                : "Your router did not open a port. Forward TCP port 47824 to this PC.";
            var relay = AwayWanted && Relay.State != RelayState.Removed ? Relay.Device : null;
            if (awayEndpoints.SequenceEqual(endpoints) && relayAnnounced == relay) return;
            awayEndpoints = endpoints;
            relayAnnounced = relay;
            if (IsConnected) PublishAwayEndpoints();
        }

        Dictionary<string, object> AwayEndpointsMessage() => Json.Message("awayEndpoints", "endpoints", awayEndpoints,
            "relay", relayAnnounced == null ? null : new Dictionary<string, object> { ["host"] = Relay.Host, ["device"] = relayAnnounced });

        void PublishAwayEndpoints() => Send(AwayEndpointsMessage());

        Action<Stream> AdmitAway(AwayPreface preface, Route route)
        {
            var phone = Phone;
            SyncAwayKey();
            if (!AwayWanted || phone == null || string.IsNullOrEmpty(phone.Fingerprint) || State == LinkState.Pairing
                || !(awayKey is byte[] key) || !preface.Matches(key)) return null;
            var now = Stopwatch.GetTimestamp();
            if (preface.Kind == 1)
            {
                if (!IsConnected || !OverAway || !awayPipes.TryGetValue(preface.Id, out var pipe) || pipe.Claimed
                    || pipe.Source != session || pipe.Source.IsClosed || pipe.Transport.Task.IsCompleted || now >= pipe.Deadline
                    || !RememberAwayNonce(preface.Nonce, now)) return null;
                pipe.Claimed = true;
                return transport =>
                {
                    if (transport == null) pipe.Transport.TrySetException(new IOException("The phone closed the Away pipe"));
                    else if (!pipe.Transport.TrySetResult(transport)) transport.Dispose();
                };
            }
            if (delivery == null && (session != null || connecting) || awayOpening != null
                || phone.Disconnected && DisconnectedHere != false || !RememberAwayNonce(preface.Nonce, now)) return null;
            var attempt = awayOpening = new object();
            var epoch = linkEpoch;
            return transport => OpenAwayControl(transport, route, phone, epoch, attempt);
        }

        bool RememberAwayNonce(string nonce, long now)
        {
            while (awayNonceOrder.Count > 0 && awayNonceOrder.Peek().Value <= now - 300 * Stopwatch.Frequency)
                awayNonces.Remove(awayNonceOrder.Dequeue().Key);
            if (awayNonces.Count >= 4096 || !awayNonces.Add(nonce)) return false;
            awayNonceOrder.Enqueue(new KeyValuePair<string, long>(nonce, now));
            return true;
        }

        void OpenAwayControl(Stream transport, Route route, PairedPhone phone, int epoch, object attempt)
        {
            TlsChannel opened = null;
            try
            {
                if (transport != null)
                    opened = AuthenticateAway(transport, route, phone.Fingerprint);
            }
            catch (Exception error) when (error is IOException || error is SocketException || error is AuthenticationException || error is ObjectDisposedException)
            {
                Log.Write("Away TLS: " + Log.Describe(error));
            }
            finally
            {
                OnUi(() =>
                {
                    if (awayOpening != attempt)
                    {
                        opened?.Dispose();
                        return;
                    }
                    awayOpening = null;
                    if (opened != null) OnOpened(Task.FromResult(opened), route, phone, epoch, false, false);
                });
            }
        }

        static TlsChannel AuthenticateAway(Stream transport, Route route, string fingerprint)
        {
            using (new Timer(state => transport.Dispose(), null, 10000, Timeout.Infinite))
                return TlsChannel.Authenticate(transport, route, fingerprint, 4000);
        }

        TlsChannel OpenAwayPipe(PhoneSession source, string kind, string fingerprint, CancellationToken stop)
        {
            var bytes = new byte[32];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
            var id = TlsChannel.Hex(bytes);
            var pipe = new AwayPipe(source);
            using (var wait = CancellationTokenSource.CreateLinkedTokenSource(stop))
            using (wait.Token.Register(() => pipe.Transport.TrySetException(new TransferRefused(stop.IsCancellationRequested ? "disconnected" : "timeout"))))
            {
                try
                {
                    dispatcher.Invoke(() =>
                    {
                        if (session != source || !IsConnected || source.IsClosed || !AwayWanted)
                            throw new TransferRefused("disconnected");
                        if (pipe.Transport.Task.IsCompleted) return;
                        awayPipes.Add(id, pipe);
                        pipe.Deadline = Stopwatch.GetTimestamp() + 30 * Stopwatch.Frequency;
                        wait.CancelAfter(TimeSpan.FromSeconds(30));
                        if (!source.Send(Json.Message("awayPipe", "id", id, "for", kind)))
                            pipe.Transport.TrySetException(new TransferRefused("disconnected"));
                    });
                }
                catch (OperationCanceledException)
                {
                    throw new TransferRefused("disconnected");
                }
                try
                {
                    var transport = pipe.Transport.Task.GetAwaiter().GetResult();
                    using (stop.Register(transport.Dispose))
                    {
                        var channel = AuthenticateAway(transport, source.Route, fingerprint);
                        if (session == source && !source.IsClosed) return channel;
                        channel.Dispose();
                        throw new TransferRefused("disconnected");
                    }
                }
                finally { OnUi(() => awayPipes.Remove(id)); }
            }
        }

        void RefuseAwayPipe(Dictionary<string, object> message)
        {
            var id = message.Str("id");
            if (OverAway && id != null && awayPipes.TryGetValue(id, out var pipe) && pipe.Source == session)
            {
                var reason = message.Str("reason");
                pipe.Transport.TrySetException(new TransferRefused(reason == "needs-stream-route" || reason == "no-session"
                    ? reason : StreamErrors.Rejection(reason)));
            }
        }

        bool AwayPipesRunning
        {
            get { lock (running) return running.Values.Any(channel => channel.Source.Route.Kind == RouteKind.Away); }
        }

        void CloseAwayPipes(PhoneSession source)
        {
            lock (running)
                foreach (var channel in running.Where(entry => entry.Value.Source == source).Select(entry => entry.Key).ToArray()) running.Remove(channel);
            foreach (var pipe in awayPipes.Values.Where(pipe => pipe.Source == source))
                pipe.Transport.TrySetException(new TransferRefused("disconnected"));
        }
    }
}
