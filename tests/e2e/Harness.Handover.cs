using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Text;
using System.Threading.Tasks;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        byte[] FetchBytes(Dictionary<string, object> first, long cap)
        {
            using (var memory = new MemoryStream())
            {
                PhoneTransfer.Fetch(link, first, memory, cap);
                return memory.ToArray();
            }
        }

        const string Kept = "kept-conversation";

        readonly List<Dictionary<string, object>> heardFromPc = new List<Dictionary<string, object>>();

        static Dictionary<string, object> KeepingWelcome(long? received = null)
        {
            var welcome = FakePhone.Welcome;
            welcome["session"] = Kept;
            if (received == null) return welcome;
            welcome["resumed"] = true;
            welcome["received"] = received;
            return welcome;
        }

        async Task<Dictionary<string, object>> Hear(string what, Func<Dictionary<string, object>, bool> matches)
        {
            while (true)
            {
                var message = await fakeSession.ReadAsync(10);
                if (Delivery.Counts(message.Str("t"))) heardFromPc.Add(message);
                if (matches(message)) return message;
            }
        }

        int[] Heard(string type) => heardFromPc.Where(message => message.Str("t") == type).Select(message => message.Int("n").Value).ToArray();

        void Say(string type, int from, int to)
        {
            for (var n = from; n < to; n++) fakeSession.Write(Json.Message(type, "n", n));
        }

        void Tell(string type, int from, int to)
        {
            for (var n = from; n < to; n++) Expect(link.Send(Json.Message(type, "n", n)), "the PC to accept message " + n + " for the phone");
        }

        async Task FakeHandover()
        {
            if (fake == null) await FakePair();
            var told = new List<int>();
            var ended = 0;
            var limits = new List<StreamLimits>();
            link.On("e2eNote", message => told.Add(message.Int("n").Value));
            link.PcScreenSessionEnded += () => ended++;
            link.LimitsChanged += () => limits.Add(link.Limits);
            var previousConnectOver = link.Settings.ConnectOver;
            link.Settings.ConnectOver = ConnectOver.Auto;
            link.ApplyConnectOver();
            var paused = false;
            try
            {
                Expect(link.Away.Set(true), "Away on for a second route");
                var away = link.AwayListenEndpoint;
                fakeSession.Dispose();
                Dictionary<string, object> hello;
                (fakeSession, hello) = await fake.AcceptHelloAsync(25);
                Expect(hello.Bool("handover") && !hello.ContainsKey("session"), "a first hello that offers to keep the conversation, got " + Json.Write(hello));
                fakeSession.Write(KeepingWelcome());
                await Until("the PC to connect", () => link.State == LinkState.Connected, 10);
                heardFromPc.Clear();
                ended = 0;
                PopupsOn(PopupKind.Connection);
                var popups = toasts.Count;

                Say("e2eNote", 0, 10);
                await Until("ten notes from the phone", () => told.Count == 10, 5);
                Tell("e2eBurst", 0, 300);
                await Hear("the first part of a burst", message => message.Str("t") == "e2eBurst" && message.Int("n") == 120);
                fake.PauseWiFi();
                paused = true;
                LoseRoute();
                Tell("e2eBurst", 300, 400);
                await Until("the PC to look for another route", () => link.Switching, 10);
                Expect(link.State == LinkState.Connected && link.IsConnected && LinkText.State(link) == "Switching networks…" && ended == 0, "features to stay connected while the PC looks for another route");
                Tell("e2eBurst", 400, 500);

                fakeSession = await JoinAwayWithin(away, 8);
                hello = await fakeSession.ReadAsync(5);
                Expect(hello.Str("session") == Kept && hello.Long("received") == 10, "the hello to continue the conversation after ten notes, got session " + hello.Str("session") + " after " + hello.Long("received"));
                fakeSession.Write(KeepingWelcome(heardFromPc.Count));
                Say("e2eNote", 10, 20);
                await Hear("the rest of the burst", message => message.Str("t") == "e2eBurst" && message.Int("n") == 499);
                Expect(Heard("e2eBurst").SequenceEqual(Enumerable.Range(0, 500)), "every message of the burst once and in order, got " + Heard("e2eBurst").Length);
                await Until("the notes sent over the new route", () => told.Count == 20, 5);
                Expect(link.OverAway && !link.Switching && LinkText.State(link) == "Connected · Away" && ended == 0 && limits.SequenceEqual(new[] { StreamLimits.Away }) && toasts.Count == popups,
                    "one quiet move to Away, got " + LinkText.State(link) + ", " + ended + " ends and " + limits.Count + " moves");

                await HandoverStreams(away, () => { fake.ResumeWiFi(); paused = false; }, told);
                Expect(link.Route.Kind == RouteKind.WiFi && ended == 0 && limits.SequenceEqual(new[] { StreamLimits.Away, StreamLimits.Saving, StreamLimits.Local }) && !link.SavingData && toasts.Count == popups,
                    "one quiet move back to Wi-Fi that ends saving, got " + ended + " ends and " + limits.Count + " moves");
                Expect(told.SequenceEqual(Enumerable.Range(0, 40)), "every note once and in order, got " + string.Join(" ", told));

                fakeSession.Write(Json.Message("ending"));
                await Until("a deliberate end to be told at once", () => ended == 1 && !link.IsConnected && !link.Switching, 3);
                fakeSession.Dispose();
                (fakeSession, hello) = await fake.AcceptHelloAsync(25);
                Expect(!hello.ContainsKey("session"), "a new conversation after a deliberate end");
                fakeSession.Write(KeepingWelcome());
                await Until("the PC to connect again", () => link.State == LinkState.Connected, 10);

                ended = 0;
                fakeSession.Dispose();
                await Until("a stopped phone app to end the session at once", () => ended == 1 && !link.IsConnected && !link.Switching, 3);
                (fakeSession, hello) = await fake.AcceptHelloAsync(25);
                Expect(!hello.ContainsKey("session"), "a new conversation after the phone app stopped");
                fakeSession.Write(KeepingWelcome());
                await Until("the PC to connect after the phone app started again", () => link.State == LinkState.Connected, 10);

                ended = 0;
                fakeSession.Write(Json.Message("moving"));
                fakeSession.Dispose();
                (fakeSession, hello) = await fake.AcceptHelloAsync(25);
                Expect(hello.Str("session") == Kept && ended == 0, "a phone that lost its Wi-Fi to continue the conversation, got session " + hello.Str("session") + " after " + ended + " ends");
                fakeSession.Write(KeepingWelcome(0));
                Say("e2eNote", 40, 41);
                await Until("a note over the new connection", () => told.Count == 41, 5);

                fake.PauseWiFi();
                paused = true;
                ended = 0;
                LoseRoute();
                await Until("the PC to give up when no route returns", () => ended == 1 && link.State != LinkState.Connected && !link.Switching, 40);
                fake.ResumeWiFi();
                paused = false;
                (fakeSession, hello) = await fake.AcceptHelloAsync(40);
                Expect(!hello.ContainsKey("session"), "a new conversation after giving up");
                fakeSession.Write(FakePhone.Welcome);
                await Until("the PC to connect to an older phone", () => link.State == LinkState.Connected, 10);
            }
            finally
            {
                if (paused) fake.ResumeWiFi();
                link.Away.Set(false);
                link.Settings.ConnectOver = previousConnectOver;
                link.ApplyConnectOver();
            }
        }

        async Task<FakeSession> JoinAwayWithin(IPEndPoint endpoint, int attempts)
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    return await fake.JoinAway(endpoint, fake.AwayOpening());
                }
                catch (IOException) when (attempt < attempts)
                {
                    await Task.Delay(1000);
                }
            }
        }

        async Task<(IDisposable, SslStream, Dictionary<string, object>)> AwayPipe(IPEndPoint endpoint, string kind)
        {
            var request = await Hear("an Away pipe for " + kind, message => message.Str("t") == "awayPipe" && message.Str("for") == kind);
            var (transport, pipe) = await fake.JoinAwayRaw(endpoint, fake.AwayOpening(1, request.Str("id")));
            pipe.ReadTimeout = 8000;
            return (transport, pipe, await ReadPcOpening(pipe));
        }

        async Task HandoverStreams(IPEndPoint away, Action resumeWiFi, List<int> told)
        {
            var screen = new StreamRecorder(dispatcher);
            var channel = link.OpenStream("screen", new Dictionary<string, object> { ["maxSize"] = 1920, ["fps"] = 60, ["bitrate"] = 8000000 }, screen);
            var (screenTransport, screenPipe, screenOpening) = await AwayPipe(away, "screen");
            var id = screenOpening.Str("stream");
            Expect(id?.Length == 32 && !screenOpening.ContainsKey("rejoin") && screenOpening.Int("fps") == StreamLimits.Away.Fps, "a new stream with an id and Away's limits, got " + Json.Write(screenOpening));
            WritePcFrame(screenPipe, ScreenReady(1280, 720, true));
            WritePcFrame(screenPipe, StreamRecorder.Encode(PacketFlags.KeyFrame, 1, new byte[] { 1 }));

            var outgoing = new OutgoingVideoStream();
            var controls = new List<string>();
            string outgoingEnd = null;
            link.OpenOutgoingVideo(outgoing, new Dictionary<string, object>(), () => { }, message => { lock (controls) controls.Add(message.Str("t") + " " + message.Str("action")); }, reason => outgoingEnd = reason);
            var (pcTransport, pcPipe, pcOpening) = await AwayPipe(away, "pcScreen");
            Expect(pcOpening.Str("stream")?.Length == 32 && !pcOpening.ContainsKey("rejoin"), "a new outgoing stream with an id");
            WritePcFrame(pcPipe, Line(Json.Message("streamReady")));
            outgoing.Push(PacketFlags.Config, 0, new byte[] { 9 });
            await Until("the first PC frame to be accepted", () => !outgoing.Push(PacketFlags.KeyFrame, 1, new byte[] { 1 }), 5);
            Expect((await ReadPcPacket(pcPipe)).Flags == PacketFlags.Config && (await ReadPcPacket(pcPipe)).Payload.Single() == 1, "PC frames over the first route");
            await Until("the first phone frame", () => screen.Packets.Length == 1, 5);

            fakeSession.Write(Json.Message("saver", "on", true));
            var saving = await ReadPcOpening(screenPipe);
            Expect(saving.Str("t") == "bitrate" && saving.Int("value") == StreamLimits.Saving.Bitrate, "a running stream to use less mobile data, got " + Json.Write(saving));
            await Until("the PC to save mobile data", () => link.SavingData && LinkText.Detail(link) == "Directly over the internet. Saving mobile data.", 5);

            var picture = Enumerable.Range(0, 200000).Select(value => (byte)(value * 7)).ToArray();
            var fetching = Task.Run(() => FetchBytes(Json.Message("mediaGet", "id", "handover", "variant", "full"), 1 << 20));
            var (getTransport, getPipe, getOpening) = await AwayPipe(away, "mediaGet");
            Expect(!getOpening.ContainsKey("from"), "a download to start at the beginning");
            WritePcFrame(getPipe, Line(new Dictionary<string, object> { ["size"] = picture.Length, ["mime"] = "image/png" }));
            WritePcFrame(getPipe, picture.Take(70000).ToArray());
            var sending = Task.Run(() => PhoneTransfer.Put(link, Json.Message("fsPut", "path", "/handover.bin", "size", picture.Length), new MemoryStream(picture)));
            var (putTransport, putPipe, putOpening) = await AwayPipe(away, "fsPut");
            var transfer = putOpening.Str("transfer");
            Expect(transfer?.Length == 32 && !putOpening.ContainsKey("rejoin"), "an upload with an id");
            Expect((await Task.Run(() => ReadPcBytes(putPipe, 50000))).SequenceEqual(picture.Take(50000)), "the first part of the upload");

            var old = fakeSession;
            resumeWiFi();
            Tell("e2eMove", 0, 5);
            await Hear("messages before the move", message => message.Str("t") == "e2eMove" && message.Int("n") == 4);
            var accepting = fake.AcceptHelloAsync(10);
            old.Write(Json.Message("reachable", "host", "127.0.0.1", "port", fake.Nearby.WiFi.Route.Port));
            var (local, hello) = await accepting;
            Expect(hello.Str("session") == Kept && old.EndReason == null, "the PC to come over Wi-Fi while Away still carries the conversation");
            var notesCounted = (int)hello.Long("received") - new[] { "saver", "reachable" }.Length;
            Say("e2eNote", 20, 30);
            await Until("the notes that still came over Away", () => told.Count == 30, 5);
            Tell("e2eMove", 5, 10);
            fakeSession = local;
            local.Write(KeepingWelcome(heardFromPc.Count));
            Say("e2eNote", notesCounted, 40);
            await Hear("messages after the move", message => message.Str("t") == "e2eMove" && message.Int("n") == 9);
            Expect(Heard("e2eMove").SequenceEqual(Enumerable.Range(0, 10)), "every message around the move once and in order, got " + string.Join(" ", Heard("e2eMove")));
            await Until("the repeated notes to be left out", () => told.Count >= 40, 5);
            await Until("the Away session to close", () => old.EndReason != null, 5);
            foreach (var transport in new[] { screenTransport, pcTransport, getTransport, putTransport }) transport.Dispose();
            await RejoinOverWiFi(screen, channel, id, outgoing, pcOpening.Str("stream"), picture, transfer);
            await RejoinWhileWaiting();
            Expect((await fetching).SequenceEqual(picture), "the download to be complete and unchanged");
            Expect((await sending).Str("t") == "fsSaved", "the upload to end with the phone's answer");
            Expect(outgoingEnd == "stopped-on-pc" && controls.SequenceEqual(new[] { "pointer cancel", "keyframe " }), "the outgoing stream to end once, with held buttons let go at the move, got " + outgoingEnd + " and " + string.Join(", ", controls));
        }

        async Task RejoinWhileWaiting()
        {
            var camera = new StreamRecorder(dispatcher);
            var channel = link.OpenStream("camera", new Dictionary<string, object> { ["bitrate"] = 8000000 }, camera);
            var (transport, pipe) = await fake.AcceptRawAsync(10);
            var opening = await ReadPcOpening(pipe);
            WritePcFrame(pipe, Line(Json.Message("streamPending", "reason", "permission")));
            await Until("the phone's question", () => camera.PendingReasons.SequenceEqual(new[] { "permission" }), 5);
            transport.Dispose();
            (transport, pipe) = await fake.AcceptRawAsync(10);
            var again = await ReadPcOpening(pipe);
            Expect(again.Bool("rejoin") && again.Str("stream") == opening.Str("stream"), "a stream that waits for the phone to come back, got " + Json.Write(again));
            WritePcFrame(pipe, Line(Json.Message("streamPending", "reason", "tap")));
            WritePcFrame(pipe, Line(Json.Message("streamReady")));
            WritePcFrame(pipe, StreamRecorder.Encode(PacketFlags.KeyFrame, 1, new byte[] { 1 }));
            await Until("the stream to start on the second route", () => camera.Packets.Length == 1, 5);
            Expect(camera.EndReason == null && camera.PendingReasons.SequenceEqual(new[] { "permission", "tap" }), "the same stream to start, asked for " + string.Join(", ", camera.PendingReasons));
            channel.Close("stopped-on-pc");
            await Hear("the end of the camera stream", message => message.Str("t") == "streamEnd" && message.Str("stream") == opening.Str("stream"));
            transport.Dispose();
        }

        async Task RejoinOverWiFi(StreamRecorder screen, StreamChannel channel, string screenId, OutgoingVideoStream outgoing, string outgoingId, byte[] picture, string transfer)
        {
            var refused = false;
            var rejoined = new HashSet<string>();
            while (rejoined.Count < 4)
            {
                var (transport, pipe) = await fake.AcceptRawAsync(10);
                pipe.ReadTimeout = 8000;
                var opening = await ReadPcOpening(pipe);
                var kind = opening.Str("t");
                Expect(opening.Str("token") == fake.Token && (kind == "mediaGet" ? opening.Long("from") > 0 : opening.Bool("rejoin") && (kind == "fsPut" ? opening.Str("transfer") == transfer : opening.Str("stream") == (kind == "screen" ? screenId : outgoingId))),
                    kind + " to continue where it was, got " + Json.Write(opening));
                if (!refused)
                {
                    refused = true;
                    WritePcFrame(pipe, Line(Json.Message("rejected", "reason", "needs-stream-route")));
                    pipe.Dispose();
                    transport.Dispose();
                    continue;
                }
                rejoined.Add(kind);
                if (kind == "mediaGet")
                {
                    var from = (int)opening.Long("from");
                    Expect(from == 70000, "the download to continue from the last byte, got " + from);
                    WritePcFrame(pipe, Line(new Dictionary<string, object> { ["size"] = picture.Length, ["mime"] = "image/png" }));
                    WritePcFrame(pipe, picture.Skip(from).ToArray());
                }
                else if (kind == "fsPut")
                {
                    WritePcFrame(pipe, Line(Json.Message("continue", "received", 50000)));
                    Expect((await Task.Run(() => ReadPcBytes(pipe, picture.Length - 50000))).SequenceEqual(picture.Skip(50000)), "the upload to continue from the last byte the phone kept");
                    WritePcFrame(pipe, Line(Json.Message("fsSaved")));
                }
                else if (kind == "screen")
                {
                    WritePcFrame(pipe, ScreenReady(1280, 720, true));
                    var bitrate = await ReadPcOpening(pipe);
                    var keyframe = await ReadPcOpening(pipe);
                    Expect(bitrate.Str("t") == "bitrate" && bitrate.Int("value") == 8000000 && keyframe.Str("t") == "keyframe", "Wi-Fi's bitrate and a fresh frame to be asked for, got " + Json.Write(bitrate) + " then " + Json.Write(keyframe));
                    WritePcFrame(pipe, StreamRecorder.Encode(PacketFlags.KeyFrame, 2, new byte[] { 2 }));
                    await Until("phone frames over the second route", () => screen.Packets.Length == 2, 5);
                    Expect(screen.EndReason == null && screen.Packets.Last().Payload.Single() == 2, "the same viewer to keep showing the phone");
                    channel.Close("stopped-on-pc");
                    await Hear("the end of the screen stream", message => message.Str("t") == "streamEnd" && message.Str("stream") == screenId);
                }
                else
                {
                    WritePcFrame(pipe, Line(Json.Message("streamReady")));
                    WritePcFrame(pipe, Line(Json.Message("keyframe")));
                    await Until("a PC frame to be accepted again", () => !outgoing.Push(PacketFlags.KeyFrame, 2, new byte[] { 2 }), 5);
                    Expect((await ReadPcPacket(pipe)).Flags == PacketFlags.Config && (await ReadPcPacket(pipe)).Payload.Single() == 2, "PC frames over the second route, starting with a complete one");
                    outgoing.Close("stopped-on-pc");
                    await Hear("the end of the PC screen stream", message => message.Str("t") == "streamEnd" && message.Str("stream") == outgoingId);
                }
            }
        }
    }
}
