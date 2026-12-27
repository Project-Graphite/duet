using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.Security;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        sealed class FakeAwayPortMapper : IAwayPortMapper
        {
            public volatile IPEndPoint Endpoint = new IPEndPoint(IPAddress.Parse("203.0.113.7"), 47825);
            public int MappedPort;
            public int Removals;

            public IPEndPoint Refresh(int port)
            {
                Volatile.Write(ref MappedPort, port);
                return Endpoint;
            }

            public void Remove()
            {
                Volatile.Write(ref MappedPort, 0);
                Interlocked.Increment(ref Removals);
            }
        }

        sealed class FakeRouter : IRouter
        {
            public readonly List<RouterMapping> Mappings = new List<RouterMapping>();
            public bool Fail;

            public T Open<T>(Func<IRouterTable, T> action) => action(new Table(this));

            public RouterMapping At(int port) => Mappings.SingleOrDefault(mapping => mapping.ExternalPort == port);

            sealed class Table : IRouterTable
            {
                readonly FakeRouter router;
                public Table(FakeRouter router) { this.router = router; }
                public List<RouterMapping> List() => router.Mappings.ToList();
                public void Enable(int externalPort) => router.At(externalPort).Enabled = true;

                public RouterMapping Add(int externalPort, int internalPort, string client)
                {
                    var mapping = new RouterMapping { Protocol = "TCP", Description = "Duet", InternalClient = client, InternalPort = internalPort,
                        ExternalPort = externalPort, Enabled = true, ExternalIPAddress = "203.0.113.7" };
                    router.Mappings.Add(mapping);
                    return mapping;
                }

                public void Remove(int externalPort)
                {
                    if (router.Fail) throw new IOException("router unreachable");
                    router.Mappings.RemoveAll(mapping => mapping.ExternalPort == externalPort);
                }
            }
        }

        static void CheckAwayMapper()
        {
            var record = Path.Combine(Log.DataDir, "away-mapping-test.json");
            File.Delete(record);
            var router = new FakeRouter();
            var address = "192.168.1.20";
            var local = new[] { "192.168.1.20" };
            Func<AwayPortMapper> open = () => new AwayPortMapper(router, () => address, () => local, record);
            var other = new RouterMapping { Protocol = "TCP", Description = "Duet", InternalClient = "192.168.1.99", InternalPort = 47824, ExternalPort = 47824, Enabled = true };
            router.Mappings.Add(other);
            var mapper = open();
            var endpoint = mapper.Refresh(47824);
            Expect(endpoint != null && endpoint.Port == 49152 && router.At(49152)?.InternalClient == address && File.Exists(record),
                "the mapper to create its own mapping next to another machine's and remember it");

            address = "192.168.1.21";
            local = new[] { "192.168.1.21" };
            endpoint = mapper.Refresh(47824);
            Expect(router.Mappings.All(mapping => mapping.InternalClient != "192.168.1.20") && router.At(49152)?.InternalClient == "192.168.1.21" && router.At(47824) == other && endpoint?.Port == 49152,
                "a new LAN address to remove the old forward and leave another machine's mapping alone");

            address = "192.168.1.22";
            local = new[] { "192.168.1.22" };
            router.Fail = true;
            Expect(open().Refresh(47824) == null && router.At(49152)?.InternalClient == "192.168.1.21", "a failed removal after a restart to create nothing new and keep the old forward");
            router.Fail = false;
            Expect(open().Refresh(47824) != null && router.Mappings.All(mapping => mapping.InternalClient != "192.168.1.21") && router.Mappings.Count(mapping => mapping.InternalClient == "192.168.1.22") == 1,
                "the next refresh after a restart to remove the remembered forward and map the new address");

            address = "192.168.1.23";
            local = new[] { "192.168.1.23" };
            router.Fail = true;
            mapper = open();
            mapper.Remove();
            Expect(File.Exists(record) && router.Mappings.Any(mapping => mapping.InternalClient == "192.168.1.22"), "a failed removal to keep the record");
            router.Fail = false;
            open().Remove();
            Expect(!File.Exists(record) && router.Mappings.Count == 1 && router.At(47824) == other,
                "Away off at start-up to remove the remembered forward even when that address is no longer this PC's, and nothing else");

            router.Mappings.Clear();
            router.Mappings.Add(other);
            File.WriteAllText(record, Json.Write(new AwayMappingRecord { Client = "192.168.1.30", ExternalPort = 49200, InternalPort = 47824 }));
            open().Remove();
            Expect(!File.Exists(record) && router.Mappings.Count == 1, "a record for a mapping the router no longer has to be dropped");
            File.Delete(record);
        }

        static void AwayPrefaceVector()
        {
            var nonce = Enumerable.Range(0x10, 16).Select(value => (byte)value).ToArray();
            var key = AwayPreface.Key(Convert.ToBase64String(Enumerable.Range(0, 32).Select(value => (byte)value).ToArray()));
            var bytes = AwayPreface.Create(0, 1700000000, nonce, FakePhone.HexBytes("e895355ee46d7dab38abb070dbcc0f64bc5c8d1e3589e35ce47491c01139a344"), key);
            Expect(TlsChannel.Hex(bytes) == "4455413100000000006553f100101112131415161718191a1b1c1d1e1fe895355ee46d7dab38abb070dbcc0f64bc5c8d1e3589e35ce47491c01139a344cc0facbf31baf14776be99b637c6fc618eebb1450629992c32ef20bd08840b25", "the shared 93-byte Away preface vector");
            Expect(AwayPreface.Read(bytes, 1700000120)?.Matches(key) == true && AwayPreface.Read(bytes, 1699999880) != null
                && AwayPreface.Read(bytes, 1700000121) == null && AwayPreface.Read(bytes, 1699999879) == null, "the inclusive 120-second clock window");
            Expect(AwayEndpoints.Normalize("home.example.net") == "home.example.net:47824"
                && AwayEndpoints.Normalize("203.0.113.7:1234") == "203.0.113.7:1234"
                && AwayEndpoints.Normalize("2001:db8::10") == "[2001:db8::10]:47824"
                && AwayEndpoints.Normalize("[2001:db8::10]:1234") == "[2001:db8::10]:1234"
                && AwayEndpoints.Normalize("https://home.example.net") == null
                && AwayEndpoints.Normalize("home.example.net:0") == null, "host names and IPv4/IPv6 addresses with optional ports");
            Expect(new[] { "10.0.0.1", "172.31.0.1", "192.168.0.1", "169.254.0.1", "100.64.0.1", "100.127.255.255" }
                .All(address => !AwayEndpoints.PublicIPv4(IPAddress.Parse(address)))
                && AwayEndpoints.PublicIPv4(IPAddress.Parse("100.128.0.1")), "private, link-local and shared IPv4 excluded");
        }

        static Task<int> PrefaceReply(IPEndPoint endpoint, byte[] bytes) => Task.Run(() =>
        {
            using (var client = new TcpClient(endpoint.AddressFamily) { ReceiveTimeout = 7000 })
            {
                try
                {
                    client.Connect(endpoint);
                    var stream = client.GetStream();
                    stream.Write(bytes, 0, bytes.Length);
                    return stream.ReadByte();
                }
                catch (SocketException error) when (error.SocketErrorCode == SocketError.ConnectionReset || error.SocketErrorCode == SocketError.ConnectionAborted || error.SocketErrorCode == SocketError.ConnectionRefused)
                {
                    return -1;
                }
                catch (IOException error) when ((error.InnerException as SocketException)?.SocketErrorCode == SocketError.ConnectionReset || (error.InnerException as SocketException)?.SocketErrorCode == SocketError.ConnectionAborted)
                {
                    return -1;
                }
            }
        });

        async Task CheckAwayLimits()
        {
            var good = fake.AwayOpening();
            var bad = fake.AwayOpening(key: new byte[32]);
            var key = AwayPreface.Key(fake.Token);
            Func<AwayListener> open = () => new AwayListener(new IPEndPoint(IPAddress.Loopback, 0), preface => preface.Matches(key),
                (_, preface) => transport => transport?.Dispose());
            using (var listener = open())
            {
                var pending = new List<TcpClient>();
                try
                {
                    for (var i = 0; i < 2; i++)
                    {
                        var client = new TcpClient();
                        pending.Add(client);
                        await client.ConnectAsync(listener.Endpoint.Address, listener.Endpoint.Port);
                        client.GetStream().WriteByte(good[0]);
                    }
                    Expect(await PrefaceReply(listener.Endpoint, good) == -1, "the third unfinished preface from one address to close silently");
                    foreach (var client in pending)
                    {
                        var transport = client.GetStream();
                        await transport.WriteAsync(good, 1, good.Length - 1);
                        var reply = new byte[1];
                        Expect(await transport.ReadAsync(reply, 0, 1) == 1 && reply[0] == 1, "each of the first two sockets to have a preface slot");
                    }
                }
                finally
                {
                    foreach (var client in pending) client.Dispose();
                }
            }
            using (var listener = open())
            {
                for (var i = 0; i < 20; i++)
                    Expect(await PrefaceReply(listener.Endpoint, bad) == -1, "a preface with a wrong tag to close silently");
                Expect(await PrefaceReply(listener.Endpoint, good) == -1, "an address with twenty failed prefaces in a minute to be closed even with a good preface");
            }
            using (var listener = open())
            {
                for (var i = 0; i < 25; i++)
                    Expect(await PrefaceReply(listener.Endpoint, good) == 1, "successful connections not to be charged against the per-minute budget");
                for (var i = 0; i < 25; i++)
                    Expect(await PrefaceReply(listener.Endpoint, bad) == -1, "a wrong tag to close silently from an address that authenticated");
                Expect(await PrefaceReply(listener.Endpoint, good) == 1, "an address that authenticated in the last ten minutes to be exempt from the budget");
            }
            var tail = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (var listener = new AwayListener(new IPEndPoint(IPAddress.Loopback, 0), preface => preface.Matches(key), (_, preface) => transport =>
            {
                using (transport) tail.TrySetResult(transport?.ReadByte() ?? -1);
            }))
            {
                Expect(await PrefaceReply(listener.Endpoint, good.Concat(new byte[] { 42 }).ToArray()) == 1,
                    "the supported preface to be acknowledged with exactly one byte");
                await Until("the following byte to reach the handed-off stream", () => tail.Task.IsCompleted, 5);
                Expect(await tail.Task == 42, "the listener to consume exactly 93 bytes before handing off the stream");
            }
        }
        async Task CheckAwayPrefaceRefusals(IPEndPoint endpoint)
        {
            var wrongMagic = fake.AwayOpening();
            wrongMagic[0] ^= 1;
            var wrongTag = fake.AwayOpening();
            wrongTag[92] ^= 1;
            var time = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            foreach (var sample in new[]
            {
                Tuple.Create("magic", wrongMagic),
                Tuple.Create("kind", fake.AwayOpening(2)),
                Tuple.Create("old timestamp", fake.AwayOpening(time: time - 125)),
                Tuple.Create("future timestamp", fake.AwayOpening(time: time + 125)),
                Tuple.Create("tag", wrongTag),
                Tuple.Create("unknown key", fake.AwayOpening(key: new byte[32])),
                Tuple.Create("unannounced pipe", fake.AwayOpening(1, new string('1', 64)))
            })
                Expect(await PrefaceReply(endpoint, sample.Item2) == -1, "the PC to close silently on " + sample.Item1);
            var timer = System.Diagnostics.Stopwatch.StartNew();
            Expect(await PrefaceReply(endpoint, fake.AwayOpening().Take(92).ToArray()) == -1 && timer.Elapsed.TotalSeconds >= 1.5
                && timer.Elapsed.TotalSeconds < 4, "an incomplete preface to close silently at two seconds");
            var log = File.ReadAllText(Path.Combine(Log.LogsDir, "duet.log"));
            Expect(Regex.Matches(log, "Away preface rejected: clock").Count == 1, "a wrong clock to leave exactly one rate-limited log line");
        }

        void FailWiFi(SocketError error)
        {
            const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            typeof(PhoneLink).GetMethod("OnOpened", hidden).Invoke(link, new object[]
            {
                Task.FromException<TlsChannel>(new IOException("harness: no Wi-Fi", new SocketException((int)error))), Route.WiFi(IPAddress.Parse("192.0.2.1"), 47821), link.Phone,
                typeof(PhoneLink).GetField("linkEpoch", hidden).GetValue(link), false, false
            });
        }

        async Task FakeAwayRoute()
        {
            AwayPrefaceVector();
            CheckAwayMapper();
            if (fake == null) await FakePair();
            await Until("the mapping cleanup at start-up", () => Volatile.Read(ref awayMapper.Removals) > 0, 5);
            var previousConnectOver = link.Settings.ConnectOver;
            link.Settings.ConnectOver = ConnectOver.Auto;
            link.ApplyConnectOver();
            await CheckAwayLimits();
            var paused = false;
            FakeSession away = null;
            Tuple<IDisposable, SslStream> pcScreenPipe = null;
            var previousPort = link.Phone.Port;
            var previousFps = link.Settings.PcScreenFps;
            try
            {
                await RenderAwaySettings("empty", null);
                await RenderAwaySettings("empty-open", null, true);
                await RenderAwaySettings("invalid", "https://example.invalid");
                Expect(link.Away.Set(true), "Away can be enabled without a custom address");
                var endpoint = link.AwayListenEndpoint;
                Expect(endpoint != null && link.AwayAddress.Set("home.example.net"), "an Away listener and custom address");
                var expected = new[] { "home.example.net:47824", awayMapper.Endpoint.ToString(), "[2001:db8::10]:" + endpoint.Port };
                var announcedEndpoints = false;
                var announcedSettings = false;
                await PcSent("the ordered Away endpoints and settings over Wi-Fi", message =>
                {
                    if (message.Str("t") == "awayEndpoints" && ((object[])message["endpoints"]).Cast<string>().SequenceEqual(expected))
                        announcedEndpoints = true;
                    if (message.Str("t") == "settings" && message["values"] is Dictionary<string, object> settings
                        && settings.Bool("link.away") && settings.Str("link.awayAddress") == expected[0])
                        announcedSettings = true;
                    return announcedEndpoints && announcedSettings;
                });
                Expect(Settings.Load().Away && Volatile.Read(ref awayMapper.MappedPort) == endpoint.Port
                    && link.AwayReachability == "Using your address " + expected[0] && !link.OverAway,
                    "no route change while Wi-Fi stays up, and the fake mapping to target the listening port");
                await RenderAwaySettings("valid", null);
                await RenderAwaySettings("valid-open", null, true);
                link.Settings.ConnectOver = ConnectOver.WiFi;
                link.ApplyConnectOver();
                Expect(link.AwayListenEndpoint == null && link.AwayReachability == "Away mode needs Connect over set to Auto" && await PrefaceReply(endpoint, fake.AwayOpening()) == -1,
                    "Away to stop listening and say so when Connect over is not Auto");
                link.Settings.ConnectOver = ConnectOver.Auto;
                link.ApplyConnectOver();
                Expect(link.AwayListenEndpoint != null, "Away to listen again once Connect over is Auto");
                await CheckPhoneCannotChangeAway(expected[0]);
                endpoint = link.AwayListenEndpoint;
                await Until("the mapping to refresh after re-enabling Away", () => Volatile.Read(ref awayMapper.MappedPort) == endpoint.Port, 5);

                var early = Guid.NewGuid().ToByteArray();
                Expect(await PrefaceReply(endpoint, fake.AwayOpening(nonce: early)) == -1, "an Away control preface to be refused while Wi-Fi is connected");
                Expect(Of<ScreenFeature>().ChooseMethod("usb") && Of<ScreenFeature>().UsingUsb && link.Settings.ScreenUsb, "scrcpy (USB) to be chosen on the local route before going Away");
                fake.PauseWiFi();
                paused = true;
                fakeSession.Dispose();
                await Until("the PC to lose Wi-Fi", () => !link.IsConnected, 8);
                await CheckAwayPrefaceRefusals(endpoint);
                byte[] nonce;
                for (var attempt = 0; ; attempt++)
                {
                    nonce = attempt == 0 ? early : Guid.NewGuid().ToByteArray();
                    try
                    {
                        away = await fake.JoinAway(endpoint, fake.AwayOpening(nonce: nonce));
                        break;
                    }
                    catch (IOException) when (attempt < 8)
                    {
                        await Task.Delay(1000);
                    }
                }
                fakeSession = away;
                var hello = await away.ReadAsync(5);
                Expect(hello.Str("t") == "hello" && hello.Str("pcId") == link.PcId && hello.Str("token") == fake.Token, "the pinned TLS session to open with the existing pairing");
                away.Write(FakePhone.Welcome);
                await Until("Connected · Away", () => LinkText.State(link) == "Connected · Away", 5);
                var announced = await PcSent("Away endpoints after welcome", message => message.Str("t") == "awayEndpoints");
                Expect(((object[])announced["endpoints"]).Cast<string>().SequenceEqual(new[] { expected[0], expected[1], "[2001:db8::10]:" + endpoint.Port })
                    && LinkText.Detail(link) == "Directly over the internet. May use mobile data." && link.Phone.Port == previousPort, "Away endpoints, status, and saved Wi-Fi address");
                FailWiFi(SocketError.AccessDenied);
                Expect(LinkText.State(link) == "Connected · Away" && LinkText.Detail(link) == LinkText.LocalBlocked, "a blocked home network to be named while Away, got " + LinkText.Detail(link));
                FailWiFi(SocketError.TimedOut);
                Expect(LinkText.Detail(link) == "Directly over the internet. May use mobile data.", "a phone that is really away not to be blamed on a VPN, got " + LinkText.Detail(link));
                await AwayControlFeatures();
                Expect(Of<SetupFeature>().Status == LinkText.NeedsLocal && Of<ScrcpyFeature>().Status == LinkText.NeedsLocal
                    && Of<FilesFeature>().Status == "Ready" && Of<AudioFeature>().Quick != null && Of<ScreenFeature>().Quick != null,
                    "only the local setup and scrcpy actions to be unavailable");
                Expect(!link.Send(Json.Message("pair")) && !link.Send(Json.Message("discover")), "pairing and discovery to be refused over Away");
                await RenderPages("away", "Home", "Settings", "Phone", "Photos", "Screens");
                await RenderStates("away", "Screens", "Audio", "Camera");
                var screenWindow = new MainWindow(link, features);
                try
                {
                    Navigate(screenWindow, "Screens");
                    await Task.Yield();
                    Expect(OnPage<UIElement>(screenWindow, "EmptyState").Visibility == Visibility.Collapsed && OnPage<UIElement>(screenWindow, "MainButton").Visibility == Visibility.Visible,
                        "the Screen page to stay usable on Away with only scrcpy unavailable");
                    var awayMethods = OnPage<Panel>(screenWindow, "MethodOptions").Children.Cast<RadioButton>().ToList();
                    Expect(!Of<ScreenFeature>().UsingUsb && Of<ScreenFeature>().Choice == "duet" && awayMethods[0].IsChecked == true && awayMethods[2].IsChecked != true && !awayMethods[2].IsEnabled
                        && OnPage<TextBlock>(screenWindow, "MethodNote").Visibility == Visibility.Visible && OnPage<TextBlock>(screenWindow, "MethodNote").Text.StartsWith(LinkText.NeedsLocal)
                        && OnPage<UIElement>(screenWindow, "MainButton").Visibility == Visibility.Visible && Of<ScreenFeature>().MainAction.Label == "Show phone screen"
                        && Descendants<ScrcpyView>(CurrentPage(screenWindow)).Single().Visibility == Visibility.Collapsed,
                        "USB chosen on Away to show the stored wireless method with USB disabled, its one-line reason and a working primary button, got choice " + Of<ScreenFeature>().Choice + ", checked " + string.Join("/", awayMethods.Select(method => method.IsChecked)) + ", usb enabled " + awayMethods[2].IsEnabled + ", note " + OnPage<TextBlock>(screenWindow, "MethodNote").Visibility + " '" + OnPage<TextBlock>(screenWindow, "MethodNote").Text + "', action " + Of<ScreenFeature>().MainAction?.Label + ", usb view " + Descendants<ScrcpyView>(CurrentPage(screenWindow)).Single().Visibility);
                    Expect(link.Settings.ScreenUsb && Settings.Load().ScreenUsb, "opening Screens on Away to keep the saved USB choice");
                }
                finally
                {
                    screenWindow.Close();
                }
                await AwayStream(endpoint, nonce);
                await AwayTransfer(endpoint);
                link.Settings.PcScreenFps = "60";
                pcScreenPipe = await AwayPcScreen(endpoint);

                fake.ResumeWiFi();
                paused = false;
                await Until("the PC to continue local discovery on Away", () => relay.LastHeard > DateTime.UtcNow.AddSeconds(-5), 8);
                relay.Announce(fake.AnnounceAs(FakePhone.Id, "Fake phone", "Fake"));
                await Task.Delay(2500);
                Expect(link.OverAway && link.IsConnected && away.EndReason == null && Of<PcScreenFeature>().Active,
                    "Away to keep running while a PC screen pipe is open even though Wi-Fi is back");
                fakeSession.Write(PcRequest(1, false));
                await ExpectPcEnd(pcScreenPipe.Item2, 1, "stopped-on-pc", false);
                pcScreenPipe.Item1.Dispose();
                pcScreenPipe = null;
                var accepting = fake.AcceptHelloAsync(15);
                while (await Task.WhenAny(accepting, Task.Delay(500)) != accepting) relay.Announce(fake.AnnounceAs(FakePhone.Id, "Fake phone", "Fake"));
                var (local, localHello) = await accepting;
                fakeSession = local;
                Expect(localHello.Str("pcId") == link.PcId && link.OverAway, "Away to stay active until the Wi-Fi welcome, once no pipe is running");
                local.Write(FakePhone.Welcome);
                await Until("Connected · Wi-Fi and the Away session closed", () => LinkText.State(link) == "Connected · Wi-Fi" && away.EndReason != null, 8);

                Expect(Of<ScreenFeature>().UsingUsb && Of<ScreenFeature>().Choice == "usb" && Of<ScreenFeature>().MainAction.Label == "Show phone screen", "the saved USB choice to apply again back on the local network");
                Of<ScreenFeature>().ChooseMethod("duet");
                var removals = Volatile.Read(ref awayMapper.Removals);
                Expect(link.Away.Set(false) && link.AwayListenEndpoint == null && await PrefaceReply(endpoint, fake.AwayOpening()) == -1, "Away off to close the listener");
                await PcSent("the endpoints to be cleared with Away off", message => message.Str("t") == "awayEndpoints"
                    && ((object[])message["endpoints"]).Length == 0);
                await Until("the fake mapping to be removed", () => Volatile.Read(ref awayMapper.Removals) > removals, 5);
                await CheckPhoneUnpairs();
            }
            finally
            {
                pcScreenPipe?.Item1.Dispose();
                away?.Dispose();
                Of<PcScreenFeature>().SetEnabled(false);
                pcScreenHost.Capture = null;
                link.Settings.PcScreenFps = previousFps;
                link.Settings.PcScreenQuality = "balanced";
                if (paused) fake.ResumeWiFi();
                link.Away.Set(false);
                link.AwayAddress.Set("");
                link.Settings.ConnectOver = previousConnectOver;
                link.ApplyConnectOver();
            }
        }

        async Task CheckPhoneCannotChangeAway(string address)
        {
            fakeSession.Write(Json.Message("setSetting", "id", "link.away", "value", false));
            await Until("the phone can turn Away off", () => !link.Settings.Away && !Settings.Load().Away && link.AwayListenEndpoint == null, 5);
            var stopOnLock = link.Settings.StopOnLock;
            fakeSession.Write(Json.Message("setSetting", "id", "link.away", "value", true));
            fakeSession.Write(Json.Message("setSetting", "id", "link.awayAddress", "value", "other.example"));
            fakeSession.Write(Json.Message("setSetting", "id", "link.stopOnLock", "value", !stopOnLock));
            await Until("the lines after the Away requests to be handled", () => link.Settings.StopOnLock == !stopOnLock, 5);
            Expect(!link.Settings.Away && !Settings.Load().Away && link.AwayListenEndpoint == null, "the phone to be unable to turn Away on");
            Expect(link.Settings.AwayAddress == address && Settings.Load().AwayAddress == address, "the phone to be unable to change the PC's Away address");
            link.StopOnLock.Set(stopOnLock);
            Expect(link.Away.Set(true) && link.AwayListenEndpoint != null, "the PC to turn Away on");
        }
        async Task CheckPhoneUnpairs()
        {
            var mark = toasts.Count;
            PopupsOn(PopupKind.Connection);
            Expect(link.Away.Set(true), "Away on before the phone forgets the PC");
            fakeSession.Write(Json.Message("unpaired"));
            await Until("the PC to forget the phone", () => link.Phone == null && link.State == LinkState.NotPaired, 5);
            await Toasted("Pair again", mark, 5);
            Expect(await PrefaceReply(link.AwayListenEndpoint, fake.AwayOpening()) == -1, "the old phone to be refused after it forgets the PC");
            await FakePair();
        }

        async Task AwayControlFeatures()
        {
            var clipboard = Of<ClipboardFeature>();
            var place = clipboard.Place;
            var image = clipboard.PlaceImage;
            var text = "";
            var pictures = 0;
            clipboard.Place = (value, _) => { text = value; return true; };
            clipboard.PlaceImage = value => { pictures++; return true; };
            try
            {
                var largeClip = new string('x', 96 * 1024);
                clipboard.Pasted(largeClip);
                Expect((await PcSent("Away clipboard text", message => message.Str("t") == "clipboard" && message.Str("text") == largeClip)).Bool("manual"), "large clipboard text over Away");
                fakeSession.Write(Json.Message("clipboardImage", "manual", true, "png", Convert.ToBase64String(PicturePng())));
                fakeSession.Write(Json.Message("clipboard", "text", "Text from Away", "manual", true));
                await Until("the incoming clipboard text over Away", () => text == "Text from Away", 5);
                clipboard.SendImage(ClipboardImage.Decode(PicturePng()));
                await PcSent("an outgoing clipboard picture on Away", message => message.Str("t") == "clipboardImage" && message.Bool("manual"));
                await Until("an incoming clipboard picture on Away", () => pictures == 1, 5);
                clipboard.ClearResult();
            }
            finally
            {
                clipboard.Place = place;
                clipboard.PlaceImage = image;
            }

            fakeSession.Write(Json.Message("notification", "key", "away", "app", "E2E", "title", "Away notification", "time", UnixMs(DateTime.Now)));
            fakeSession.Write(Json.Message("smsNew", "threadId", "away", "message", SmsItem("away", "+15550173", "Away SMS", DateTime.Now, false)));
            fakeSession.Write(Json.Message("callState", "state", "ringing", "number", "+15550173", "name", "Away caller"));
            fakeSession.Write(Json.Message("nowPlaying", "app", "Tunes", "title", "Away music", "playing", true));
            fakeSession.Write(Json.Message("settings", "values", new Dictionary<string, object> { ["phone.dnd"] = "priority" }));
            fakeSession.Write(Json.Message("phoneStatus", "battery", 79, "network", "cellular"));
            fakeSession.Write(Json.Message("phoneInfo", "model", "Away phone"));
            fakeSession.Write(Json.Message("ringPc"));
            var log = Path.Combine(Log.LogsDir, "duet.log");
            var logLength = File.ReadAllText(log).Length;
            fakeSession.Write(Json.Message("lockPc"));
            await Until("Away notifications, messages, calls, playback, DND, status, info and ring", () =>
                Of<NotificationsFeature>().Items.Any(item => item.Key == "away")
                && Of<MessagesFeature>().Threads.Any(item => item.Snippet == "Away SMS")
                && Of<CallsFeature>().Caller == "Away caller"
                && Of<MediaFeature>().Track == "Away music"
                && Equals(Of<StatusFeature>().Dnd.Value, "priority")
                && Of<StatusFeature>().Network == "cellular"
                && Of<InfoFeature>().Phone?.Str("model") == "Away phone"
                && Of<RingFeature>().PcRinging, 5);
            await Until("the Away lock request", () => File.ReadAllText(log).Substring(logLength).Contains("lock PC asked by the phone (not locking under the test harness)"), 5);
            fakeSession.Write(Json.Message("stopRingPc"));
            fakeSession.Write(Json.Message("notificationRemoved", "key", "away"));
            fakeSession.Write(Json.Message("callState", "state", "idle"));
            fakeSession.Write(Json.Message("nowPlaying"));
            await PcSent("ring stopped", message => message.Str("t") == "pcRingState" && !message.Bool("ringing"));

            using (var beacon = new BeaconServer(Environment.GetEnvironmentVariable("BEACON_HOME")))
            {
                beacon.Publish(BeaconState(true));
                var extension = Of<BeaconFeature>();
                var enabled = extension.Enabled;
                try
                {
                    extension.SetEnabled(true);
                    fakeSession.Write(Json.Message("beaconWatch", "on", true));
                    await PcSent("Beacon agents over Away", message => message.Str("t") == "beacon" && message.Bool("available") && message.ContainsKey("pending") && List(message, "pending").Count == 2 && List(message, "sessions").Count == 1);
                }
                finally
                {
                    fakeSession.Write(Json.Message("beaconWatch", "on", false));
                    extension.SetEnabled(enabled);
                }
            }
        }

        async Task<Tuple<IDisposable, SslStream>> AwayPcScreen(IPEndPoint endpoint)
        {
            var screen = Of<PcScreenFeature>();
            Expect(link.OverAway && screen.Status != LinkText.NeedsLocal, "PC screen not to report that it needs the same network on Away");
            screen.SetEnabled(true);
            await PcState();
            link.Settings.PcScreenQuality = "high";
            fakeSession.Write(Json.Message("pcScreenRequest", "request", 1, "on", true, "monitor", TestDisplay, "maxSize", 2560, "maxFps", 60));
            var request = await PcSent("a PC screen Away pipe request", message => message.Str("t") == "awayPipe");
            Expect(request.Str("for") == "pcScreen" && Regex.IsMatch(request.Str("id"), "^[0-9a-f]{64}$"), "PC screen to ask the phone for a fresh Away pipe");
            var (transport, pipe) = await fake.JoinAwayRaw(endpoint, fake.AwayOpening(1, request.Str("id")));
            try
            {
                pipe.ReadTimeout = 5000;
                var opening = await ReadPcOpening(pipe);
                Expect(opening.Str("t") == "pcScreen" && opening.Str("pcId") == link.PcId && opening.Str("token") == fake.Token && opening.Long("request") == 1,
                    "the PC screen opening line to use the normal authenticated opening over the Away pipe");
                Expect(opening.Int("width") == 1280 && opening.Int("height") == 720 && opening.Int("fps") == 30 && opening.Int("bitrate") == 3000000,
                    "Away to cap PC screen at 1280, 30 fps and 3 Mbit/s whatever the quality says");
                WritePcFrame(pipe, Line(Json.Message("streamReady")));
                await PcState(1, "on");
                var config = await ReadPcPacket(pipe);
                var key = await ReadPcPacket(pipe);
                Expect(config.Flags == PacketFlags.Config && key.Flags == PacketFlags.KeyFrame, "frames to flow over the Away pipe");
                WritePcFrame(pipe, Line(Json.Message("pointer", "action", "down", "button", "left", "x", 0.25, "y", 0.75)));
                await Until("input over the Away pipe to reach the recording sink", () => pcScreenHost.Sink.Held, 5);
                Expect(link.OverAway && link.IsConnected, "the control session to stay on Away while PC screen runs");
                return Tuple.Create(transport, pipe);
            }
            catch
            {
                pipe.Dispose();
                transport.Dispose();
                throw;
            }
        }

        async Task AwayStream(IPEndPoint endpoint, byte[] controlNonce)
        {
            var refused = new StreamRecorder(dispatcher);
            link.OpenStream("screen", ScreenParameters(), refused);
            var request = await PcSent("an Away screen pipe request", message => message.Str("t") == "awayPipe");
            var oldId = request.Str("id");
            Expect(request.Str("for") == "screen" && Regex.IsMatch(oldId, "^[0-9a-f]{64}$"), "the screen stream to announce a 32-byte pipe id");
            fakeSession.Write(Json.Message("awayPipeRefused", "id", oldId, "reason", "unavailable"));
            await Until("the refused pipe to stop waiting", () => refused.EndReason == "unavailable", 5);
            Expect(await PrefaceReply(endpoint, fake.AwayOpening(1, oldId)) == -1, "the refused pipe id to close silently");

            var stream = new StreamRecorder(dispatcher);
            link.OpenStream("screen", new Dictionary<string, object> { ["maxSize"] = 2560, ["fps"] = 120, ["bitrate"] = 10000000 }, stream);
            request = await PcSent("a fresh Away screen pipe request", message => message.Str("t") == "awayPipe");
            var id = request.Str("id");
            Expect(id != oldId, "a new id on each pipe request");
            Expect(await PrefaceReply(endpoint, fake.AwayOpening(1, id, nonce: controlNonce)) == -1, "a signed replay of the control nonce to close silently");
            using (var pipe = await fake.JoinAway(endpoint, fake.AwayOpening(1, id)))
            {
                Expect(await PrefaceReply(endpoint, fake.AwayOpening(1, id)) == -1, "a claimed pipe id to close silently even with a fresh nonce");
                var first = await pipe.ReadAsync(5);
                Expect(first.Str("t") == "screen" && first.Str("token") == fake.Token && first.Str("pcId") == link.PcId
                    && first.Int("maxSize") == 1280 && first.Int("fps") == 30 && first.Int("bitrate") == 3000000, "the normal authenticated screen opening with Away video caps");
                pipe.Write(Json.Message("streamReady"));
                var packet = Enumerable.Range(0, 96 * 1024).Select(value => (byte)value).ToArray();
                pipe.WriteBytes(StreamRecorder.Encode(PacketFlags.KeyFrame, 123, packet));
                pipe.WriteBytes(StreamRecorder.Encode(PacketFlags.End, 0, Encoding.UTF8.GetBytes("stopped-on-phone")));
                await Until("the Away stream to complete", () => stream.EndReason == "stopped-on-phone", 5);
                Expect(stream.ReadyParameters != null && stream.Packets.Single().Payload.SequenceEqual(packet) && link.IsConnected, "the pipe to carry the stream packet while control stays connected");
            }
        }

        async Task AwayTransfer(IPEndPoint endpoint)
        {
            var received = Task.Run(() => FetchBytes(Json.Message("mediaGet", "id", "away-picture", "variant", "mms"), 1024));
            var request = await PcSent("an Away transfer pipe request", message => message.Str("t") == "awayPipe");
            Expect(request.Str("for") == "mediaGet" && Regex.IsMatch(request.Str("id"), "^[0-9a-f]{64}$"), "the transfer to announce its normal opening type and a fresh id");
            using (var pipe = await fake.JoinAway(endpoint, fake.AwayOpening(1, request.Str("id"))))
            {
                var first = await pipe.ReadAsync(5);
                Expect(first.Str("t") == "mediaGet" && first.Str("id") == "away-picture" && first.Str("token") == fake.Token
                    && first.Str("pcId") == link.PcId, "the normal authenticated transfer opening");
                pipe.Write(new Dictionary<string, object> { ["size"] = 4, ["mime"] = "image/png" });
                pipe.WriteBytes(new byte[] { 1, 2, 3, 4 });
                Expect((await received).SequenceEqual(new byte[] { 1, 2, 3, 4 }) && link.IsConnected, "the transfer bytes to arrive while control stays connected");
            }
        }
    }
}
