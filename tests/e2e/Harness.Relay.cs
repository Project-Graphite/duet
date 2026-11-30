using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Security;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        const string AwayStream = "harnessAway";

        static void RelayRoomVector()
        {
            var token = Enumerable.Range(0, 32).Select(value => (byte)value).ToArray();
            Expect(Convert.ToBase64String(TlsChannel.SHA256Hash(token)) == "Yw3NKWbEM2aRElRIu7JbT/QSpJxzLbLIq8G4WBvXEN0=", "the shared relay key test vector");
            Expect(RelayRoom.Control(Convert.ToBase64String(token)) == "1660a02cdfcd9a41465338065b4b6f29068e74bc380b720fc06f87e460106572", "the shared control room test vector");
            Expect(RelayRoom.Streams.SetEquals(new[] { "pcScreen" }), "pcScreen to be the only stream allowed away");
            Expect(RelayRoom.TryUrl("wss://example.invalid", out _) && RelayRoom.TryUrl("ws://127.0.0.1:8000", out _)
                && !RelayRoom.TryUrl("ws://10.0.2.2:8000", out _) && !RelayRoom.TryUrl("ws://example.invalid", out _), "Windows relay address validation");
        }

        async Task FakeRelayRoute()
        {
            RelayRoomVector();
            if (fake == null) await FakePair();
            using (var server = new FakeRelay())
            {
                await RenderRelaySettings("empty", null);
                await RenderRelaySettings("empty-open", null, true);
                await RenderRelaySettings("invalid", "example.invalid");
                Expect(!link.Away.Set(true), "Away mode disabled without a relay address");
                Expect(link.RelayAddress.Set(server.Url.AbsoluteUri) && link.Away.Set(true), "Away enabled with a loopback relay address");
                await RenderRelaySettings("valid", null);
                await RenderRelaySettings("valid-open", null, true);
                await PcSettings("relay address and Away mode over Wi-Fi", settings => settings.Bool("link.away") && settings.Str("link.relayUrl") == server.Url.GetLeftPart(UriPartial.Authority));
                Expect(Settings.Load().Away && server.Joins == 0, "Away persisted without dialling while Wi-Fi is active");
                await CheckPhoneCannotRedirectRelay();
                fake.PauseWiFi();
                var paused = true;
                FakeSession away = null;
                Tuple<IDisposable, SslStream> pcScreenPipe = null;
                try
                {
                    var oldPort = link.Phone.Port;
                    fakeSession.Dispose();
                    away = await fake.JoinRelay(server.Url, RelayRoom.Control(fake.Token), 25000);
                    fakeSession = away;
                    var hello = await away.ReadAsync(5);
                    Expect(hello.Str("t") == "hello" && hello.Str("pcId") == link.PcId && hello.Str("token") == fake.Token, "the pinned relay TLS session to open with the existing pairing");
                    away.Write(FakePhone.Welcome);
                    await Until("Connected · Away", () => LinkText.State(link) == "Connected · Away", 5);
                    Expect(LinkText.Detail(link) == "Over the internet. Audio, phone screen, camera and files need the same network." && link.Phone.Port == oldPort, "the Away detail and saved Wi-Fi address");
                    await RelayControlFeatures();
                    await RelayRefusals(server);
                    await RenderPages("away", "Overview", "Settings", "Clipboard", "Photos", "Screen", "PC screen");
                    RelayRoom.Streams.Add(AwayStream);
                    try { await RelayStream(server); }
                    finally { RelayRoom.Streams.Remove(AwayStream); }
                    pcScreenPipe = await RelayPcScreen(server);

                    fake.ResumeWiFi();
                    paused = false;
                    await Until("the PC to continue local discovery on Away", () => relay.LastHeard > DateTime.UtcNow.AddSeconds(-5), 8);
                    relay.Announce(fake.AnnounceAs(FakePhone.Id, "Fake phone", "Fake"));
                    var (local, localHello) = await fake.AcceptHelloAsync(10);
                    fakeSession = local;
                    Expect(localHello.Str("pcId") == link.PcId && link.OverRelay, "the relay to stay active until local welcome");
                    local.Write(FakePhone.Welcome);
                    await Until("Connected · Wi-Fi and the Away pipe closed", () => LinkText.State(link) == "Connected · Wi-Fi" && away.EndReason != null, 8);
                    await ExpectPcEnd(pcScreenPipe.Item2, 1, "connection-lost", false);
                    pcScreenPipe.Item1.Dispose();
                    pcScreenPipe = null;
                    Expect(Of<FilesFeature>().Status == "Ready" && Of<AudioFeature>().Quick != null, "local actions restored on Wi-Fi");
                    var joins = server.Joins;
                    link.Away.Set(false);
                    fake.PauseWiFi();
                    paused = true;
                    fakeSession.Dispose();
                    await Until("the link to lose the phone", () => !link.IsConnected, 8);
                    await Task.Delay(14000);
                    Expect(server.Joins == joins && !link.OverRelay, "no relay socket while Away mode is off");
                    fake.ResumeWiFi();
                    paused = false;
                    (fakeSession, _) = await fake.AcceptHelloAsync(30);
                    fakeSession.Write(FakePhone.Welcome);
                    await Until("Connected · Wi-Fi again", () => LinkText.State(link) == "Connected · Wi-Fi", 8);
                    await CheckPhoneUnpairs(server);
                }
                finally
                {
                    pcScreenPipe?.Item1.Dispose();
                    away?.Dispose();
                    Of<PcScreenFeature>().SetEnabled(false);
                    pcScreenHost.Capture = null;
                    link.Settings.PcScreenQuality = "balanced";
                    if (paused) fake.ResumeWiFi();
                    link.Away.Set(false);
                    link.RelayAddress.Set(Settings.DefaultRelayUrl);
                }
            }
        }

        async Task CheckPhoneCannotRedirectRelay()
        {
            var address = link.Settings.RelayUrl;
            fakeSession.Write(Json.Message("setSetting", "id", "link.away", "value", false));
            await Until("the phone to turn Away off", () => !link.Settings.Away && !Settings.Load().Away, 5);
            fakeSession.Write(Json.Message("setSetting", "id", "link.away", "value", true));
            await Until("the phone to turn Away on", () => link.Settings.Away && Settings.Load().Away, 5);
            var stopOnLock = link.Settings.StopOnLock;
            fakeSession.Write(Json.Message("setSetting", "id", "link.relayUrl", "value", "wss://other.example"));
            fakeSession.Write(Json.Message("setSetting", "id", "link.stopOnLock", "value", !stopOnLock));
            await Until("the line after the address change to be handled", () => link.Settings.StopOnLock == !stopOnLock, 5);
            Expect(link.Settings.RelayUrl == address && Settings.Load().RelayUrl == address, "a phone setSetting for link.relayUrl is ignored and the saved address unchanged");
            link.StopOnLock.Set(stopOnLock);
        }

        async Task CheckPhoneUnpairs(FakeRelay server)
        {
            var mark = toasts.Count;
            var joins = server.Joins;
            PopupsOn(PopupKind.Connection);
            Expect(link.Away.Set(true), "Away on before the phone forgets the PC");
            fakeSession.Write(Json.Message("unpaired"));
            await Until("the PC to forget the phone", () => link.Phone == null && link.State == LinkState.NotPaired, 5);
            await Toasted("Pair again", mark, 5);
            await Task.Delay(1500);
            Expect(server.Joins == joins && link.State == LinkState.NotPaired, "no retry, relay included, after the phone forgot the PC");
            await FakePair();
        }

        async Task RelayControlFeatures()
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
                Expect((await PcSent("Away clipboard text", message => message.Str("t") == "clipboard" && message.Str("text") == largeClip)).Bool("manual"), "clipboard text spanning multiple relay frames");
                fakeSession.Write(Json.Message("clipboardImage", "manual", true, "png", Convert.ToBase64String(PicturePng())));
                fakeSession.Write(Json.Message("clipboard", "text", "Text from Away", "manual", true));
                await Until("the incoming clipboard text over Away", () => text == "Text from Away", 5);
                using (var input = new MemoryStream(PicturePng()))
                {
                    clipboard.SendImage(BitmapFrame.Create(input, BitmapCreateOptions.None, BitmapCacheOption.OnLoad));
                    Expect(clipboard.ResultLine?.Contains(LinkText.NeedsLocal) == true, "picture clipboard reports that it needs the same network");
                    await PcSendsNo("clipboardImage", 500);
                }
                Expect(pictures == 0, "incoming picture clipboard disabled on Away");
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

        async Task RelayRefusals(FakeRelay server)
        {
            Expect(Of<AudioFeature>().Status == LinkText.NeedsLocal && Of<ScreenFeature>().Status == LinkText.NeedsLocal
                && Of<CameraFeature>().Status == LinkText.NeedsLocal && Of<FilesFeature>().Status == LinkText.NeedsLocal
                && Of<PhotosFeature>().Status == LinkText.NeedsLocal && Of<SetupFeature>().Status == LinkText.NeedsLocal
                && Of<UpdateFeature>().Summary != LinkText.NeedsLocal, "local-only features to show the same status, and the PC's own update check to stay usable");
            Expect(Of<AudioFeature>().Quick == null && Of<ScreenFeature>().Quick == null && !Of<FilesFeature>().TrayItems().Any(), "local-only actions disabled");
            var opens = server.Joins;
            foreach (var kind in new[] { "screen", "audio", "camera", AwayStream })
            {
                var refused = new StreamRecorder(dispatcher);
                link.OpenStream(kind, new Dictionary<string, object>(), refused);
                await Until(kind + " to be refused", () => refused.EndReason == "needs-wifi", 5);
            }
            try
            {
                PhoneTransfer.FetchBytes(link, Json.Message("mediaGet", "id", "blocked", "variant", "mms"), 1024);
                throw new ScenarioFailure("a transfer over Away should be refused");
            }
            catch (TransferRefused refusal)
            {
                Expect(refusal.Reason == "needs-local", "the transfer refusal reason");
            }
            Expect(!link.Send(Json.Message("pair")) && !link.Send(Json.Message("discover")) && server.Joins == opens, "refused traffic to open no relay sockets");
            await PcSendsNo("relayPipe", 500);
        }

        async Task<Tuple<IDisposable, SslStream>> RelayPcScreen(FakeRelay server)
        {
            var screen = Of<PcScreenFeature>();
            Expect(link.OverRelay && screen.Status != LinkText.NeedsLocal, "PC screen not to report that it needs the same network on Away");
            screen.SetEnabled(true);
            await PcState();
            link.Settings.PcScreenQuality = "high";
            fakeSession.Write(Json.Message("pcScreenRequest", "request", 1, "on", true, "monitor", TestDisplay, "maxSize", 2560, "maxFps", 60));
            var request = await PcSent("a PC screen relay pipe request", message => message.Str("t") == "relayPipe");
            Expect(request.Str("stream") == "pcScreen" && Regex.IsMatch(request.Str("room"), "^[0-9a-f]{64}$"), "PC screen to ask the phone for a fresh relay pipe");
            var (transport, pipe) = await fake.JoinRelayRaw(server.Url, request.Str("room"), 8000);
            try
            {
                pipe.ReadTimeout = 5000;
                var opening = await ReadPcOpening(pipe);
                Expect(opening.Str("t") == "pcScreen" && opening.Str("pcId") == link.PcId && opening.Str("token") == fake.Token && opening.Long("request") == 1,
                    "the PC screen opening line to use the normal authenticated opening over the relay pipe");
                Expect(opening.Int("width") == 1280 && opening.Int("height") == 720 && opening.Int("fps") == 15 && opening.Int("bitrate") == 1500000,
                    "Away to cap PC screen at 1280, 15 fps and 1.5 Mbit/s whatever the quality says");
                WritePcFrame(pipe, Line(Json.Message("streamReady")));
                await PcState(1, "on");
                var config = await ReadPcPacket(pipe);
                var key = await ReadPcPacket(pipe);
                Expect(config.Flags == PacketFlags.Config && key.Flags == PacketFlags.KeyFrame, "frames to flow over the relay pipe");
                WritePcFrame(pipe, Line(Json.Message("pointer", "action", "down", "button", "left", "x", 0.25, "y", 0.75)));
                await Until("input over the relay pipe to reach the recording sink", () => pcScreenHost.Sink.Held, 5);
                Expect(link.OverRelay && link.IsConnected, "the control session to stay on the relay while PC screen runs");
                return Tuple.Create(transport, pipe);
            }
            catch
            {
                pipe.Dispose();
                transport.Dispose();
                throw;
            }
        }

        async Task RelayStream(FakeRelay server)
        {
            var refused = new StreamRecorder(dispatcher);
            link.OpenStream(AwayStream, new Dictionary<string, object>(), refused);
            var request = await PcSent("relay pipe request", message => message.Str("t") == "relayPipe");
            var oldRoom = request.Str("room");
            Expect(request.Str("stream") == AwayStream && Regex.IsMatch(oldRoom, "^[0-9a-f]{64}$"), "the allowed stream to ask for a 32-byte room");
            fakeSession.Write(Json.Message("relayPipeRefused", "room", oldRoom, "reason", "needs-local"));
            await Until("refused extra pipe to stop waiting", () => refused.EndReason == "needs-wifi", 5);

            var stream = new StreamRecorder(dispatcher);
            link.OpenStream(AwayStream, new Dictionary<string, object>(), stream);
            request = await PcSent("a fresh relay pipe request", message => message.Str("t") == "relayPipe");
            Expect(request.Str("room") != oldRoom, "each extra pipe to have a fresh room");
            using (var pipe = await fake.JoinRelay(server.Url, request.Str("room"), 8000))
            {
                var first = await pipe.ReadAsync(5);
                Expect(first.Str("t") == AwayStream && first.Str("token") == fake.Token && first.Str("pcId") == link.PcId, "the harness stream to use the normal authenticated opening");
                pipe.Write(Json.Message("streamReady"));
                var packet = Enumerable.Range(0, 96 * 1024).Select(value => (byte)value).ToArray();
                pipe.WriteBytes(StreamRecorder.Encode(PacketFlags.KeyFrame, 123, packet));
                pipe.WriteBytes(StreamRecorder.Encode(PacketFlags.End, 0, Encoding.UTF8.GetBytes("stopped-on-phone")));
                await Until("the Away stream to complete", () => stream.EndReason == "stopped-on-phone", 5);
                Expect(stream.ReadyParameters != null && stream.Packets.Single().Payload.SequenceEqual(packet) && link.IsConnected, "the extra pipe to carry a multi-frame stream packet while control stays connected");
            }
        }
    }
}
