using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Security;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        readonly FakePcAudioHost pcAudioHost = new FakePcAudioHost();

        static Dictionary<string, object> PcAudioRequest(long request, bool on = true) =>
            Json.Message("pcAudioRequest", "request", request, "on", on);

        async Task<Dictionary<string, object>> PcAudioState(long? request = null, string state = "idle")
        {
            while (true)
            {
                var message = await fakeSession.ReadAsync(10);
                if (message.Str("t") == "pcAudioState" && message.Str("state") == state &&
                    message.Number("request", 1, long.MaxValue) == request)
                    return message;
            }
        }

        async Task<(Dictionary<string, object>, Dictionary<string, object>)> BothPcStates(long? screenRequest, long? audioRequest, string state = "idle")
        {
            Dictionary<string, object> screen = null;
            Dictionary<string, object> audio = null;
            while (screen == null || audio == null)
            {
                var message = await fakeSession.ReadAsync(10);
                if (screen == null && message.Str("t") == "pcScreenState" && message.Str("state") == state &&
                    message.Number("request", 1, long.MaxValue) == screenRequest)
                    screen = message;
                else if (audio == null && message.Str("t") == "pcAudioState" && message.Str("state") == state &&
                    message.Number("request", 1, long.MaxValue) == audioRequest)
                    audio = message;
            }
            return (screen, audio);
        }

        static void CheckHeadlessAudioGuard()
        {
            Expect(NativeMedia.Headless, "the harness to run in headless mode");
            var blocked = false;
            try
            {
                new WindowsPcAudioHost().Start(PcAudioController.WiFiBitrate, (_, __, ___) => { }, _ => { });
            }
            catch (InvalidOperationException)
            {
                blocked = true;
            }
            Expect(blocked, "real WASAPI capture to be unreachable in headless mode");
        }

        static void CheckNativeAacEncoder()
        {
            Expect(NativeMedia.DuetAacEncoderOpen(48000, 2, 96000, out var encoder) >= 0 && encoder != IntPtr.Zero,
                "native AAC encoder to open for 48 kHz stereo at 96 kbit/s");
            var packets = new List<RecordedPacket>();
            NativeMedia.AudioPacketCallback receive = (flags, pts, data, size) =>
            {
                var payload = new byte[size];
                Marshal.Copy(data, payload, 0, size);
                packets.Add(new RecordedPacket { Flags = (PacketFlags)flags, Pts = pts, Payload = payload });
                return 0;
            };
            try
            {
                var chunk = new byte[1920];
                var phase = 0.0;
                const double step = 2.0 * Math.PI * 440.0 / 48000.0;
                for (var index = 0; index < 10; index++)
                {
                    for (var frame = 0; frame < 480; frame++)
                    {
                        var sample = (short)Math.Round(Math.Sin(phase) * 8000.0);
                        chunk[frame * 4] = (byte)(sample & 0xFF);
                        chunk[frame * 4 + 1] = (byte)((sample >> 8) & 0xFF);
                        chunk[frame * 4 + 2] = chunk[frame * 4];
                        chunk[frame * 4 + 3] = chunk[frame * 4 + 1];
                        phase += step;
                    }
                    Expect(NativeMedia.DuetAacEncoderEncode(encoder, chunk, chunk.Length, index * 10000L, receive) >= 0,
                        "native AAC encoder to accept 10 ms PCM chunk " + index);
                }
                GC.KeepAlive(receive);
            }
            finally
            {
                NativeMedia.DuetAacEncoderClose(encoder);
            }
            Expect(packets.Count >= 3 && packets[0].Flags == PacketFlags.Config &&
                packets[0].Payload.SequenceEqual(new byte[] { 0x11, 0x90 }),
                "AAC encoder to emit the 2-byte AudioSpecificConfig before raw frames");
            var previousPts = long.MinValue;
            foreach (var packet in packets.Skip(1))
            {
                Expect(packet.Flags == PacketFlags.None && packet.Payload.Length > 0 && packet.Pts > previousPts,
                    "encoded AAC frames to have non-empty payloads and increasing PTS");
                previousPts = packet.Pts;
            }
        }

        async Task FakePcAudio()
        {
            CheckHeadlessAudioGuard();
            CheckNativeAacEncoder();
            if (fake == null) await FakePair();

            var screen = Of<PcScreenFeature>();
            var phoneAudio = Of<AudioFeature>();
            Expect(!screen.Enabled && screen.AudioState == StreamState.Idle, "PC audio starts idle with PC screen off");

            fakeSession.Write(PcAudioRequest(1, true));
            var disabled = await PcAudioState(1, "idle");
            Expect(!disabled.Bool("enabled") && disabled.Str("error") == "disabled" && !fake.Knocking && pcAudioHost.StartCount == 0,
                "PC audio is refused when PC screen is not allowed");

            screen.SetEnabled(true);
            var (_, enabledAudio) = await BothPcStates(null, null, "idle");
            Expect(enabledAudio.Bool("enabled") && !enabledAudio.ContainsKey("error"), "enabling PC screen advertises PC audio enabled");

            fakeSession.Write(PcAudioRequest(2, true));
            var noSession = await PcAudioState(2, "idle");
            Expect(noSession.Str("error") == "no-session" && !fake.Knocking,
                "PC audio is refused when no PC screen session is running");

            using (var video = await OpenPcCapture(10))
            {
                using (var audio = await OpenPcAudio(3))
                {
                    var config = await ReadPcPacket(audio);
                    Expect(config.Flags == PacketFlags.Config && config.Payload.SequenceEqual(new byte[] { 0x11, 0x90 }),
                        "Wi-Fi AAC stream starts with the 2-byte AudioSpecificConfig packet");
                    var previousPts = 0L;
                    for (var i = 0; i < 5; i++)
                    {
                        var packet = await ReadPcPacket(audio);
                        Expect(packet.Flags == PacketFlags.None && packet.Payload.Length > 0 && packet.Pts > previousPts,
                            "Wi-Fi PC audio streams AAC frames with increasing QPC timestamps");
                        previousPts = packet.Pts;
                    }
                    fakeSession.Write(PcAudioRequest(2, false));
                    await Task.Delay(100);
                    Expect(screen.AudioState == StreamState.On && screen.Active, "an old stop request cannot end active PC audio");

                    fakeSession.Write(PcAudioRequest(3, false));
                    await ExpectPcAudioEnd(audio, 3, "stopped-on-pc", null);
                    Expect(screen.Active && screen.State == StreamState.On, "stopping PC audio leaves the PC screen running");
                }

                using (var audio = await OpenPcAudio(4))
                {
                    await ReadPcPacket(audio);
                    pcAudioHost.Capture.LoseCapture();
                    await ExpectPcAudioEnd(audio, 4, "capture-lost", "capture-lost");
                    Expect(screen.Active && screen.State == StreamState.On, "capture-lost on PC audio never ends the picture");
                }

                var nextRefusal = 5L;
                foreach (var refusal in new[] { "declined", "needs-stream-route", "no-session", "busy" })
                {
                    var req = nextRefusal++;
                    var before = pcAudioHost.StartCount;
                    fakeSession.Write(PcAudioRequest(req, true));
                    var (client, stream) = await fake.AcceptRawAsync(5);
                    using (client)
                    using (stream)
                    {
                        await ReadPcOpening(stream);
                        WritePcFrame(stream, Line(Json.Message("rejected", "reason", refusal)));
                        Expect((await PcAudioState(req, "idle")).Str("error") == refusal &&
                            pcAudioHost.StartCount == before && screen.Active,
                            "a phone refusal of " + refusal + " reports in pcAudioState without starting capture or ending video");
                    }
                }

                fakeSession.Write(Json.Message("audioRequest", "on", true));
                var (incomingAudio, _) = await AcceptFirstLine("audio");
                try
                {
                    await PcState("audioState", "connecting");
                    fakeSession.Write(PcAudioRequest(10, true));
                    Expect((await PcAudioState(10, "idle")).Str("error") == "busy" && !fake.Knocking && screen.Active,
                        "echo rule refuses PC audio while phone-to-PC audio is active");
                }
                finally
                {
                    fakeSession.Write(Json.Message("audioRequest", "on", false));
                    await Until("phone-to-PC audio to stop", () => phoneAudio.State == StreamState.Idle && incomingAudio.EndReason != null, 5);
                    await PcState("audioState", "idle");
                    incomingAudio.Dispose();
                }

                using (var audio = await OpenPcAudio(11))
                {
                    await ReadPcPacket(audio);
                    fakeSession.Write(Json.Message("audioRequest", "on", true));
                    var (echoAudio, _) = await AcceptFirstLine("audio");
                    try
                    {
                        await ExpectPcAudioEnd(audio, 11, "busy", "busy");
                        Expect(screen.Active, "echo-triggered PC audio stop leaves PC screen running");
                    }
                    finally
                    {
                        fakeSession.Write(Json.Message("audioRequest", "on", false));
                        await Until("phone-to-PC audio to stop after echo check", () => phoneAudio.State == StreamState.Idle && echoAudio.EndReason != null, 5);
                        await PcState("audioState", "idle");
                        echoAudio.Dispose();
                    }
                }

                using (var audio = await OpenPcAudio(12))
                {
                    await ReadPcPacket(audio);
                    screen.StopAction.Run();
                    await ExpectPcScreenAndAudioEnd(video, audio, 10, 12, "stopped-on-pc", null);
                }
            }

            using (var video = await OpenPcCapture(20))
            using (var audio = await OpenPcAudio(20))
            {
                await ReadPcPacket(audio);
                fakeSession.Write(PcRequest(20, false));
                await ExpectPcScreenAndAudioEnd(video, audio, 20, 20, "stopped-on-pc", null);
            }

            using (var video = await OpenPcCapture(21))
            using (var audio = await OpenPcAudio(21))
            {
                var stopOnLock = link.Settings.StopOnLock;
                try
                {
                    link.Settings.StopOnLock = false;
                    link.SetDesktopState(true, false);
                    await ExpectPcScreenAndAudioEnd(video, audio, 21, 21, "locked", "locked");
                }
                finally
                {
                    link.Settings.StopOnLock = stopOnLock;
                    link.SetDesktopState(false, false);
                }
            }

            using (var video = await OpenPcCapture(22))
            using (var audio = await OpenPcAudio(22))
            {
                try
                {
                    link.SetDesktopState(false, true);
                    await ExpectPcScreenAndAudioEnd(video, audio, 22, 22, "locked", "locked");
                }
                finally
                {
                    link.SetDesktopState(false, false);
                }
            }

            using (var video = await OpenPcCapture(23))
            using (var audio = await OpenPcAudio(23))
            {
                try
                {
                    pcScreenHost.SecureDesktop = true;
                    await ExpectPcScreenAndAudioEnd(video, audio, 23, 23, "secure-desktop", "secure-desktop");
                }
                finally
                {
                    pcScreenHost.SecureDesktop = false;
                }
            }

            using (var video = await OpenPcCapture(24))
            using (var audio = await OpenPcAudio(24))
            {
                pcScreenHost.Capture.LoseMonitor();
                await ExpectPcScreenAndAudioEnd(video, audio, 24, 24, "monitor-lost", "monitor-lost");
            }

            using (var video = await OpenPcCapture(25))
            using (var audio = await OpenPcAudio(25))
            {
                screen.SetEnabled(false);
                await ExpectPcScreenAndAudioEnd(video, audio, 25, 25, "disabled", "disabled");
            }

            screen.SetEnabled(true);
            await BothPcStates(null, null, "idle");
            using (var video = await OpenPcCapture(26))
            using (var audio = await OpenPcAudio(26))
            {
                var opening = Task.Run(() => TlsChannel.Open(link.Route, Route.SessionService, link.Phone.Fingerprint, 4000));
                var replacement = await fake.AcceptAsync(5);
                link.Attach(new PhoneSession(await opening));
                replacement.Write(FakePhone.Welcome);
                await ExpectPcScreenAndAudioEnd(video, audio, 26, 26, "connection-lost", "connection-lost", announced: false);
                fakeSession.Dispose();
                fakeSession = replacement;
                var (_, replacementAudio) = await BothPcStates(null, null, "idle");
                Expect(replacementAudio.Bool("enabled"), "replacement session announces PC audio enabled");
            }

            using (var video = await OpenPcCapture(27))
            using (var audio = await OpenPcAudio(27))
            {
                link.Forget();
                var ends = await Task.WhenAll(ReadUntilEnd(video), ReadUntilEnd(audio));
                Expect((ends[0] == "disabled" || ends[0] == "connection-lost") &&
                    (ends[1] == "disabled" || ends[1] == "connection-lost") &&
                    !screen.Enabled && screen.AudioState == StreamState.Idle && pcAudioHost.Capture.Disposed,
                    "unpair ends both PC screen and PC audio and disposes audio capture");
            }
            await FakePair();

            screen.SetEnabled(true);
            await BothPcStates(null, null, "idle");
            var beforeConnecting = pcAudioHost.StartCount;
            fakeSession.Write(PcRequest(40));
            var (connectingClient, connectingStream) = await fake.AcceptRawAsync(5);
            using (connectingClient)
            using (connectingStream)
            {
                await ReadPcOpening(connectingStream);
                Expect(screen.State == StreamState.Connecting && !pcScreenHost.IndicatorVisible, "PC screen is still connecting with no indicator");
                fakeSession.Write(PcAudioRequest(1, true));
                Expect((await PcAudioState(1, "idle")).Str("error") == "no-session" && !fake.Knocking && pcAudioHost.StartCount == beforeConnecting,
                    "PC audio is refused until the PC screen is on and its indicator is showing");
                fakeSession.Write(PcRequest(40, false));
                await PcState(40, "idle");
            }
            screen.SetEnabled(false);

            screen.SetEnabled(true);
            await BothPcStates(null, null, "idle");
            using (var video = await OpenPcCapture(50))
            using (var audio = await OpenPcAudio(50))
            {
                var sink = pcScreenHost.Sink;
                var before = sink.Events;
                var gate = pcAudioHost.BlockDispose();
                var probe = Task.Run(() =>
                {
                    Expect(gate.Entered.Wait(5000), "the audio capture stop to start");
                    var ending = ReadUntilEnd(video);
                    if (Task.WhenAny(ending, Task.Delay(1000)).GetAwaiter().GetResult() == ending) return Tuple.Create(ending.Result, false);
                    WritePcFrame(video, Line(Json.Message("pointer", "action", "down", "button", "left", "x", 0.25, "y", 0.75)));
                    Thread.Sleep(500);
                    return Tuple.Create("not-ended", sink.Events != before);
                }).ContinueWith(task =>
                {
                    gate.Release.Set();
                    return task.Result;
                });
                screen.SetEnabled(false);
                var (videoEnd, applied) = await probe;
                Expect(videoEnd == "disabled" && !applied && !sink.Held,
                    "the PC screen to end and refuse input before the PC audio capture has finished stopping (got end=" + videoEnd + ", input applied=" + applied + ")");
                Expect(await ReadUntilEnd(audio) == "disabled", "PC audio to end with disabled");
                var (screenStopped, audioStopped) = await BothPcStates(50, 50, "idle");
                Expect(screenStopped.Str("error") == "disabled" && audioStopped.Str("error") == "disabled" && !pcScreenHost.IndicatorVisible && pcScreenHost.Capture.Disposed && pcAudioHost.Capture.Disposed,
                    "both stops to be reported and both captures closed");
            }

            await CheckPcAudioAway();
        }

        async Task CheckPcAudioAway()
        {
            var screen = Of<PcScreenFeature>();
            var previousConnectOver = link.Settings.ConnectOver;
            var previousFps = link.Settings.PcScreenFps;
            var previousQuality = link.Settings.PcScreenQuality;
            var paused = false;
            FakeSession away = null;
            Tuple<IDisposable, SslStream> pcScreenPipe = null;
            IDisposable audioTransport = null;
            SslStream audioPipe = null;
            try
            {
                link.Settings.ConnectOver = ConnectOver.Auto;
                link.ApplyConnectOver();
                Expect(link.Away.Set(true) && link.AwayListenEndpoint != null, "Away listener ready for PC audio");
                var endpoint = link.AwayListenEndpoint;

                fake.PauseWiFi();
                paused = true;
                fakeSession.Dispose();
                await Until("the PC to lose Wi-Fi before Away PC audio", () => !link.IsConnected, 8);
                for (var attempt = 0; ; attempt++)
                {
                    try
                    {
                        away = await fake.JoinAway(endpoint, fake.AwayOpening());
                        break;
                    }
                    catch (IOException) when (attempt < 8)
                    {
                        await Task.Delay(1000);
                    }
                }
                fakeSession = away;
                var hello = await away.ReadAsync(5);
                Expect(hello.Str("t") == "hello", "Away session opens with hello");
                away.Write(FakePhone.Welcome);
                await Until("Connected · Away for PC audio", () => link.OverAway && link.IsConnected, 5);

                pcScreenPipe = await AwayPcScreen(endpoint);

                var beforeRefused = pcAudioHost.StartCount;
                fakeSession.Write(PcAudioRequest(1, true));
                var refusedPipe = await PcSent("an Away pcAudio pipe request", message => message.Str("t") == "awayPipe");
                Expect(refusedPipe.Str("for") == "pcAudio" && Regex.IsMatch(refusedPipe.Str("id"), "^[0-9a-f]{64}$"),
                    "PC audio requests an Away pipe with for=pcAudio");
                fakeSession.Write(Json.Message("awayPipeRefused", "id", refusedPipe.Str("id"), "reason", "unavailable"));
                Expect((await PcAudioState(1, "idle")).Str("error") == "unavailable" &&
                    pcAudioHost.StartCount == beforeRefused && screen.Active,
                    "a refused Away pcAudio pipe leaves PC screen running");

                fakeSession.Write(PcAudioRequest(2, true));
                var pipeRequest = await PcSent("a fresh Away pcAudio pipe request", message => message.Str("t") == "awayPipe");
                Expect(pipeRequest.Str("for") == "pcAudio" && pipeRequest.Str("id") != refusedPipe.Str("id"),
                    "a fresh 32-byte Away pipe id for pcAudio");
                var joined = await fake.JoinAwayRaw(endpoint, fake.AwayOpening(1, pipeRequest.Str("id")));
                audioTransport = joined.Item1;
                audioPipe = joined.Item2;
                audioPipe.ReadTimeout = 5000;
                audioPipe.WriteTimeout = 5000;

                var opening = await ReadPcOpening(audioPipe);
                Expect(opening.Str("t") == "pcAudio" && opening.Str("pcId") == link.PcId && opening.Str("token") == fake.Token &&
                    opening.Long("request") == 2 && opening.Str("codec") == "aac" && opening.Int("sampleRate") == 48000 &&
                    opening.Int("channels") == 2 && opening.Int("bitrate") == 96000,
                    "Away pcAudio opening negotiates 48 kHz stereo AAC-LC at 96 kbit/s");
                WritePcFrame(audioPipe, Line(Json.Message("streamReady")));
                await PcAudioState(2, "on");
                Expect(pcAudioHost.LastBitrate == 96000 && screen.AudioState == StreamState.On,
                    "Away PC audio starts synthetic AAC capture at 96 kbit/s");

                var config = await ReadPcPacket(audioPipe);
                Expect(config.Flags == PacketFlags.Config && config.Payload.SequenceEqual(new byte[] { 0x11, 0x90 }),
                    "Away AAC stream starts with the 2-byte AudioSpecificConfig packet");
                var previousPts = 0L;
                for (var i = 0; i < 3; i++)
                {
                    var frame = await ReadPcPacket(audioPipe);
                    Expect(frame.Flags == PacketFlags.None && frame.Payload.Length > 0 && frame.Pts > previousPts,
                        "Away AAC frames flow with non-empty payloads and increasing QPC timestamps");
                    previousPts = frame.Pts;
                }

                fake.ResumeWiFi();
                paused = false;
                await Until("the PC to resume discovery on Away", () => relay.LastHeard > DateTime.UtcNow.AddSeconds(-5), 8);
                relay.Announce(fake.AnnounceAs(FakePhone.Id, "Fake phone", "Fake"));
                await Task.Delay(2500);
                Expect(link.OverAway && link.IsConnected && away.EndReason == null && screen.Active && screen.AudioState == StreamState.On,
                    "Away to keep PC screen and PC audio running while their pipes are open even though Wi-Fi is back");
                fakeSession.Write(PcAudioRequest(2, false));
                fakeSession.Write(PcRequest(1, false));
                var awayEnds = await Task.WhenAll(ReadUntilEnd(pcScreenPipe.Item2), ReadUntilEnd(audioPipe));
                var accepting = fake.AcceptHelloAsync(15);
                while (await Task.WhenAny(accepting, Task.Delay(500)) != accepting) relay.Announce(fake.AnnounceAs(FakePhone.Id, "Fake phone", "Fake"));
                var (local, _) = await accepting;
                fakeSession = local;
                local.Write(FakePhone.Welcome);
                await Until("move back to Wi-Fi closes Away session", () => link.IsConnected && !link.OverAway && away.EndReason != null, 8);
                Expect(awayEnds[0] == "stopped-on-pc" && awayEnds[1] == "stopped-on-pc" &&
                    pcAudioHost.Capture.Disposed && screen.AudioState == StreamState.Idle && screen.State == StreamState.Idle,
                    "moving from Away back to Wi-Fi waits until PC screen and PC audio have been stopped");
            }
            finally
            {
                audioPipe?.Dispose();
                audioTransport?.Dispose();
                pcScreenPipe?.Item2.Dispose();
                pcScreenPipe?.Item1.Dispose();
                away?.Dispose();
                screen.SetEnabled(false);
                pcScreenHost.Capture = null;
                link.Settings.PcScreenFps = previousFps;
                link.Settings.PcScreenQuality = previousQuality;
                if (paused) fake.ResumeWiFi();
                link.Away.Set(false);
                link.AwayAddress.Set("");
                link.Settings.ConnectOver = previousConnectOver;
                link.ApplyConnectOver();
            }
        }

        async Task<SslStream> OpenPcAudio(long request)
        {
            var beforeStarts = pcAudioHost.StartCount;
            fakeSession.Write(PcAudioRequest(request, true));
            var (client, stream) = await fake.AcceptRawAsync(5);
            try
            {
                stream.ReadTimeout = 5000;
                stream.WriteTimeout = 5000;
                var opening = await ReadPcOpening(stream);
                Expect(opening.Str("t") == "pcAudio" && opening.Str("pcId") == link.PcId && opening.Str("token") == fake.Token &&
                    opening.Long("request") == request && opening.Str("codec") == "aac" &&
                    opening.Int("sampleRate") == 48000 && opening.Int("channels") == 2 && opening.Int("bitrate") == 128000,
                    "Wi-Fi pcAudio opening negotiates 48 kHz stereo AAC-LC at 128 kbit/s");
                Expect(pcAudioHost.StartCount == beforeStarts, "no audio capture starts before streamReady");
                WritePcFrame(stream, Line(Json.Message("streamReady")));
                await PcAudioState(request, "on");
                Expect(pcAudioHost.StartCount == beforeStarts + 1 && pcAudioHost.LastBitrate == 128000 && pcAudioHost.Capture != null,
                    "synthetic AAC capture starts on streamReady at 128 kbit/s");
                return stream;
            }
            catch
            {
                client.Dispose();
                stream.Dispose();
                throw;
            }
        }

        static async Task<string> ReadUntilEnd(SslStream stream)
        {
            RecordedPacket packet;
            do { packet = await ReadPcPacket(stream); }
            while (packet.Flags != PacketFlags.End);
            return Encoding.UTF8.GetString(packet.Payload);
        }

        async Task ExpectPcAudioEnd(SslStream audio, long request, string endReason, string stateError)
        {
            var wireReason = await ReadUntilEnd(audio);
            var state = await PcAudioState(request, "idle");
            Expect(wireReason == endReason && state.Str("error") == stateError && pcAudioHost.Capture.Disposed,
                "PC audio ends with " + endReason + " and disposes capture (got wire=" + wireReason + ", error=" + state.Str("error") + ")");
        }

        async Task ExpectPcScreenAndAudioEnd(SslStream video, SslStream audio, long screenRequest, long audioRequest,
            string endReason, string stateError, bool announced = true)
        {
            var ends = await Task.WhenAll(ReadUntilEnd(video), ReadUntilEnd(audio));
            Expect(ends[0] == endReason && ends[1] == endReason,
                "both streams send End " + endReason + " (got video=" + ends[0] + ", audio=" + ends[1] + ")");
            if (announced)
            {
                var (screenState, audioState) = await BothPcStates(screenRequest, audioRequest, "idle");
                Expect(screenState.Str("error") == stateError && audioState.Str("error") == stateError,
                    "both state messages report error=" + (stateError ?? "null"));
            }
            Expect(!pcScreenHost.Sink.Held && !pcScreenHost.IndicatorVisible && pcScreenHost.Capture.Disposed && pcAudioHost.Capture.Disposed,
                "teardown closes both screen and audio captures and releases input");
        }

        sealed class FakePcAudioHost : IPcAudioHost
        {
            readonly WindowsPcAudioHost synthetic = new WindowsPcAudioHost(synthetic: true);
            public int StartCount;
            public int LastBitrate;
            public FakeAudioCapture Capture;
            public volatile DisposeGate Gate;

            public DisposeGate BlockDispose() => Gate = new DisposeGate();

            public IDisposable Start(int bitrate, Action<PacketFlags, long, byte[]> packet, Action<string> ended)
            {
                Interlocked.Increment(ref StartCount);
                LastBitrate = bitrate;
                var inner = synthetic.Start(bitrate, packet, ended);
                if (inner == null) return null;
                return Capture = new FakeAudioCapture(inner, ended, () => Gate);
            }
        }

        sealed class FakeAudioCapture : IDisposable
        {
            readonly IDisposable inner;
            readonly Action<string> ended;
            readonly Func<DisposeGate> gate;
            public volatile bool Disposed;

            public FakeAudioCapture(IDisposable inner, Action<string> ended, Func<DisposeGate> gate)
            {
                this.inner = inner;
                this.ended = ended;
                this.gate = gate;
            }

            public void LoseCapture() => ended("capture-lost");

            public void Dispose()
            {
                var blocking = gate();
                if (blocking != null)
                {
                    blocking.Entered.Set();
                    blocking.Release.Wait(10000);
                }
                Disposed = true;
                inner.Dispose();
            }
        }

        sealed class DisposeGate
        {
            public readonly ManualResetEventSlim Entered = new ManualResetEventSlim();
            public readonly ManualResetEventSlim Release = new ManualResetEventSlim();
        }
    }
}
