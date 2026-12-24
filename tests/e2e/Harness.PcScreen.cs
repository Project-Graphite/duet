using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Security;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        readonly FakePcScreenHost pcScreenHost = new FakePcScreenHost();
        const string TestDisplay = @"\\.\DISPLAY1";
        static readonly byte[] PcConfig = { 0, 0, 0, 1, 0x67, 0x10, 0, 0, 0, 1, 0x68, 0x20 };
        static readonly byte[] PcIdr = { 0, 0, 0, 1, 0x65, 0x30 };
        static readonly byte[] PcDelta = { 0, 0, 0, 1, 0x41, 0x40 };
        internal static readonly byte[] PcCursor = { 0, 1, 0, 1, 0, 0, 0, 0, 10, 20, 30, 255 };

        static Dictionary<string, object> PcRequest(long request, bool on = true, string monitor = TestDisplay, string[] monitors = null)
        {
            if (!on) return Json.Message("pcScreenRequest", "request", request, "on", false);
            var message = Json.Message("pcScreenRequest", "request", request, "on", true, "monitor", monitor, "maxSize", 1280, "maxFps", 45);
            if (monitors != null) message["monitors"] = monitors;
            return message;
        }

        async Task<Dictionary<string, object>> PcState(long? request = null, string state = "idle")
        {
            while (true)
            {
                var message = await fakeSession.ReadAsync(10);
                if (message.Str("t") == "pcScreenState" && message.Str("state") == state && message.Number("request", 1, long.MaxValue) == request)
                    return message;
            }
        }

        async Task CheckScreensSectionsIndependent(PcScreenFeature screen)
        {
            var window = new MainWindow(link, features);
            var previous = screen.Fps.Value;
            try
            {
                Navigate(window, "Screens");
                await Task.Yield();
                var composed = (ComposedPage)CurrentPage(window);
                var groups = new[] { "FpsOptions", "SizeOptions", "QualityOptions" };
                List<RadioButton> Radios(Page section, string name) => ((Panel)section.Resolve(name)).Children.OfType<RadioButton>().ToList();
                int Selected(Page section, string name) => Radios(section, name).FindIndex(radio => radio.IsChecked == true);
                var phoneSection = composed.Hosted<ScreenView>();
                var pcSection = composed.Hosted<PcScreenView>();
                Expect(groups.All(name => Radios(phoneSection, name).Count(radio => radio.IsChecked == true) == 1 && Radios(pcSection, name).Count(radio => radio.IsChecked == true) == 1),
                    "the Phone screen and PC screen sections to each show one selected value for Smoothness, Sharpness and Quality");
                var phoneBefore = groups.Select(name => Selected(phoneSection, name)).ToArray();
                var pcBefore = Selected(pcSection, "FpsOptions");
                var other = Radios(pcSection, "FpsOptions").First(radio => radio.IsChecked != true && radio.IsEnabled);
                other.IsChecked = true;
                await Task.Yield();
                Expect(Selected(pcSection, "FpsOptions") != pcBefore && Radios(pcSection, "FpsOptions").Count(radio => radio.IsChecked == true) == 1 && groups.Select(name => Selected(phoneSection, name)).SequenceEqual(phoneBefore),
                    "changing the PC screen Smoothness to leave the Phone screen choices unchanged");
            }
            finally
            {
                screen.Fps.Set(previous);
                window.Close();
            }
        }

        async Task CheckPcPictures(PcScreenFeature screen)
        {
            async Task<Dictionary<string, object>> Look()
            {
                fakeSession.Write(Json.Message("pcScreenLook"));
                return await PcSent("a small picture of the display", message => message.Str("t") == "pcScreenPicture");
            }

            Expect(!screen.Pictures, "small pictures of the displays to be off until the PC turns them on");
            fakeSession.Write(Json.Message("setSetting", "id", "pcScreen.pictures", "value", true));
            fakeSession.Write(Json.Message("pcScreenLook"));
            await PcSendsNo("pcScreenPicture", 700);
            Expect(!screen.Pictures && pcScreenHost.PicturesTaken == 0, "the phone unable to turn the pictures on or have one taken");

            screen.SetPictures(true);
            Expect((await PcState()).Bool("pictures"), "the phone to learn that pictures are on");
            var picture = await Look();
            Expect(picture.Str("monitor") == TestDisplay && picture.Str("data") == "AQID", "the display's picture, got " + Json.Write(picture));
            fakeSession.Write(Json.Message("pcScreenLook"));
            await PcSendsNo("pcScreenPicture", 700);
            Expect(pcScreenHost.PicturesTaken == 2, "an unchanged picture to be taken but not sent again, taken " + pcScreenHost.PicturesTaken);
            pcScreenHost.Pictured = monitor => new byte[] { 4, 5, 6 };
            Expect((await Look()).Str("data") == "BAUG", "a changed picture to be sent");

            link.SetDesktopState(true, false);
            fakeSession.Write(Json.Message("pcScreenLook"));
            await PcSendsNo("pcScreenPicture", 700);
            link.SetDesktopState(false, false);
            pcScreenHost.SecureDesktop = true;
            fakeSession.Write(Json.Message("pcScreenLook"));
            await PcSendsNo("pcScreenPicture", 700);
            pcScreenHost.SecureDesktop = false;
            Expect(pcScreenHost.PicturesTaken == 3, "no picture taken of a locked PC or a secure desktop, taken " + pcScreenHost.PicturesTaken);
            await Look();

            screen.SetPictures(false);
            Expect(!(await PcState()).ContainsKey("pictures"), "the phone to learn that pictures are off");
            fakeSession.Write(Json.Message("pcScreenLook"));
            await PcSendsNo("pcScreenPicture", 700);
        }

        async Task FakePcScreen()
        {
            var screen = Of<PcScreenFeature>();
            Expect(!screen.Enabled && pcScreenHost.Capture == null, "PC screen permission defaults to off");
            screen.Fps.Set("auto");
            screen.Quality.Set("balanced");
            await RenderPages("pcscreen-off", "Screens");
            await RenderStates("pcscreen-off", "Screens");
            fakeSession.Write(Json.Message("setSetting", "id", "pcScreen.enabled", "value", true));
            fakeSession.Write(PcRequest(1));
            var disabled = await PcState(1);
            Expect(disabled.Str("error") == "disabled" && !disabled.ContainsKey("monitors") && !fake.Knocking,
                "remote setting cannot enable capture and disabled state omits displays");

            screen.SetEnabled(true);
            var enabled = await PcState();
            Expect(enabled.Bool("enabled") && enabled.TryGetValue("monitors", out var reported) && reported is object[] monitors && monitors.Length == 1,
                "local permission advertises the fake display");
            await RenderPages("pcscreen-idle", "Screens");
            await CheckScreensSectionsIndependent(screen);
            await CheckPcPictures(screen);
            fakeSession.Write(PcRequest(1));
            await CheckPcBackpressure();
            await CheckPcTeardown();
            CheckPcInputRelease();

            using (var stream = await OpenPcCapture(2))
            {
                await RenderPages("pcscreen-viewed", "Screens", "Home");
                await RenderStates("pcscreen-viewed", "Screens");
                var config = await ReadPcPacket(stream);
                var key = await ReadPcPacket(stream);
                Expect(config.Flags == PacketFlags.Config && key.Flags == PacketFlags.KeyFrame && config.Pts == key.Pts &&
                    config.Payload.SequenceEqual(PcConfig) && key.Payload.SequenceEqual(PcIdr),
                    "config and an IDR precede dependent frames");
                WritePcFrame(stream, Encoding.UTF8.GetBytes("{\"t\":\n"));
                WritePcFrame(stream, Line(Json.Message("key", "key", "power", "modifiers", new string[0])));
                WritePcFrame(stream, Line(Json.Message("pointer", "action", "down", "button", "left", "x", 2, "y", 0.75)));
                WritePcFrame(stream, Line(Json.Message("pointer", "action", "down", "button", "left", "x", 0.25, "y", 0.75)));
                await Until("a valid left press", () => pcScreenHost.Sink.Held, 5);
                Expect(pcScreenHost.Sink.Events == 1, "malformed lines, out-of-range coordinates and non-allowlisted keys are ignored");
                WritePcFrame(stream, Line(Json.Message("scroll", "x", 0.25, "y", 0.75, "dx", 100, "dy", -100)));
                await Until("wheel deltas bounded by the PC", () => pcScreenHost.Sink.Events == 2, 5);
                Expect(pcScreenHost.Sink.Wheel == 1200, "wheel input is clamped to ten detents");
                WritePcFrame(stream, Line(Json.Message("key", "key", "tab", "modifiers", new[] { "alt" })));
                await Until("a modifier chord", () => pcScreenHost.Sink.Events == 3, 5);
                Expect(pcScreenHost.Sink.Chord.SequenceEqual(new ushort[] { 0xA4 }), "a chord carries only its own modifiers");
                WritePcFrame(stream, Line(Json.Message("text", "value", new string('a', 257))));
                WritePcFrame(stream, Line(Json.Message("text", "value", "a\u0007b")));
                WritePcFrame(stream, Line(Json.Message("text", "value", "ok")));
                await Until("bounded text", () => pcScreenHost.Sink.Events == 4, 5);
                Expect(pcScreenHost.Sink.LastText == "ok", "over-long text and control characters are ignored");
                WritePcFrame(stream, Line(Json.Message("keyframe")));
                var recovery = await ReadPcPacket(stream);
                var idr = await ReadPcPacket(stream);
                Expect(recovery.Flags == PacketFlags.Config && idr.Flags == PacketFlags.KeyFrame && idr.Pts > key.Pts,
                    "a keyframe request restarts with config and a newer IDR");
                fakeSession.Write(PcRequest(1, false));
                await Task.Delay(100);
                Expect(screen.Active && pcScreenHost.Sink.Held, "an old stop cannot end the active request");
                await CheckPcViewerControls(stream);

                var stopOnLock = link.Settings.StopOnLock;
                try
                {
                    link.Settings.StopOnLock = false;
                    link.SetDesktopState(true, false);
                    await ExpectPcEnd(stream, 2, "locked");
                }
                finally
                {
                    link.Settings.StopOnLock = stopOnLock;
                    link.SetDesktopState(false, false);
                }
            }

            using (var stream = await OpenPcCapture(3))
            {
                WritePcFrame(stream, Line(Json.Message("pointer", "action", "down", "button", "right", "x", 0, "y", 1)));
                await Until("the old session to hold a button", () => pcScreenHost.Sink.Held, 5);
                var opening = Task.Run(() => TlsChannel.Open(link.Route, Route.SessionService, link.Phone.Fingerprint, 4000));
                var replacement = await fake.AcceptAsync(5);
                link.Attach(new PhoneSession(await opening));
                replacement.Write(FakePhone.Welcome);
                await ExpectPcEnd(stream, 3, "connection-lost", false);
                fakeSession.Dispose();
                fakeSession = replacement;
                Expect((await PcState()).Bool("enabled"), "replacement keeps the current pairing permission");
            }

            using (var stream = await OpenPcCapture(9))
            {
                pcScreenHost.Capture.LoseMonitor();
                await ExpectPcEnd(stream, 9, "monitor-lost");
            }

            foreach (var refusal in new[] { "needs-stream-route", "no-session" })
            {
                var refused = refusal == "no-session" ? 11 : 10;
                fakeSession.Write(PcRequest(refused));
                var (refusedClient, refusedStream) = await fake.AcceptRawAsync(5);
                using (refusedClient)
                using (refusedStream)
                {
                    await ReadPcOpening(refusedStream);
                    WritePcFrame(refusedStream, Line(Json.Message("rejected", "reason", refusal)));
                    Expect((await PcState(refused)).Str("error") == refusal && !pcScreenHost.IndicatorVisible,
                        "a phone refusal of " + refusal + " reaches the state and shows no indicator");
                }
            }

            using (var stream = await OpenPcCapture(13))
            {
                link.SetDesktopState(false, true);
                await ExpectPcEnd(stream, 13, "locked");
                link.SetDesktopState(false, false);
            }

            using (var stream = await OpenPcCapture(14))
            {
                pcScreenHost.SecureDesktop = true;
                await ExpectPcEnd(stream, 14, "secure-desktop");
                pcScreenHost.SecureDesktop = false;
            }

            using (var stream = await OpenPcCapture(15))
            {
                screen.SetEnabled(false);
                await ExpectPcEnd(stream, 15, "disabled");
            }

            screen.SetEnabled(true);
            await PcState();
            using (var stream = await OpenPcCapture(16))
            {
                var burst = Line(Json.Message("keyframe"));
                WritePcFrame(stream, Enumerable.Range(0, 400).SelectMany(_ => burst).ToArray());
                await ExpectPcEnd(stream, 16, "connection-lost");
            }

            using (var stream = await OpenPcCapture(17))
            {
                link.Forget();
                RecordedPacket end;
                do { end = await ReadPcPacket(stream); }
                while (end.Flags != PacketFlags.End);
                var reason = Encoding.UTF8.GetString(end.Payload);
                Expect((reason == "disabled" || reason == "connection-lost") && !screen.Enabled && !pcScreenHost.Sink.Held &&
                    !pcScreenHost.IndicatorVisible && pcScreenHost.Capture.Disposed, "unpair ends the session and clears the permission, got " + reason);
            }
            await FakePair();
            await CheckPcDisplays();
        }

        static readonly PcScreenMonitor[] ThreeDisplays =
        {
            new PcScreenMonitor { Native = new NativeMedia.DesktopMonitor { Device = TestDisplay, Right = 2560, Bottom = 1440, Refresh = 240, Primary = 1, Rotation = 1 } },
            new PcScreenMonitor { Native = new NativeMedia.DesktopMonitor { Device = @"\\.\DISPLAY2", Left = -1080, Right = 0, Bottom = 1920, Refresh = 180, Rotation = 2 } },
            new PcScreenMonitor { Native = new NativeMedia.DesktopMonitor { Device = @"\\.\DISPLAY9", Left = -3000, Right = -1080, Bottom = 464, Refresh = 60, Rotation = 1 } }
        };

        async Task CheckPcDisplays()
        {
            var screen = Of<PcScreenFeature>();
            pcScreenHost.Layout = ThreeDisplays;
            screen.SetEnabled(true);
            Dictionary<string, object> listed;
            do { listed = await PcState(); }
            while (!listed.ContainsKey("monitors"));
            Expect(listed.TryGetValue("monitors", out var advertised) && advertised is object[] items && items.Length == 3 &&
                items.Cast<Dictionary<string, object>>().Select(item => item.Str("id")).SequenceEqual(ThreeDisplays.Select(monitor => monitor.Id)),
                "all three displays, including a portrait one and a wide strip at negative coordinates, are advertised");
            Expect(listed.Bool("multi") && ((object[])advertised).Cast<Dictionary<string, object>>().Select(item => item.Int("x")).SequenceEqual(new int?[] { 0, -1080, -3000 }) &&
                ((object[])advertised).Cast<Dictionary<string, object>>().All(item => item.Int("y") == 0),
                "each display is advertised with its place on the desktop, and several can be viewed together");

            var request = 1L;
            foreach (var (monitor, width, height) in new[] { (ThreeDisplays[1], 720, 1280), (ThreeDisplays[2], 1280, 308), (ThreeDisplays[0], 1280, 720), (ThreeDisplays[2], 1280, 308) })
            {
                using (var stream = await OpenPcCapture(request++, monitor.Id, width, height))
                {
                    var left = monitor.Native.Left;
                    var top = monitor.Native.Top;
                    var virtualWidth = 5560;
                    var virtualHeight = 1920;
                    foreach (var corner in new[] { (0.0, 0.0), (1.0, 0.0), (0.0, 1.0), (1.0, 1.0), (0.5, 0.5) })
                    {
                        var absoluteX = WindowsPcScreenInput.Absolute(corner.Item1, left, monitor.Width, -3000, virtualWidth);
                        var absoluteY = WindowsPcScreenInput.Absolute(corner.Item2, top, monitor.Height, 0, virtualHeight);
                        var pixelX = absoluteX * (long)virtualWidth / 65536 - 3000;
                        var pixelY = absoluteY * (long)virtualHeight / 65536;
                        Expect(pixelX >= left && pixelX < monitor.Native.Right && pixelY >= top && pixelY < monitor.Native.Bottom,
                            "pointer " + corner + " on " + monitor.Id + " lands at " + pixelX + "," + pixelY + " inside the display");
                    }
                    WritePcFrame(stream, Line(Json.Message("pointer", "action", "down", "button", "left", "x", 0.25, "y", 0.75)));
                    await Until("a press on " + monitor.Id, () => pcScreenHost.Sink.Held, 5);
                    Expect(pcScreenHost.Capture.Monitor == monitor.Id && pcScreenHost.Sink.LastX == 0.25 && pcScreenHost.Sink.LastY == 0.75,
                        "the capture and the pointer follow the selected display " + monitor.Id);
                    fakeSession.Write(PcRequest(request - 1, false));
                    await PcState(request - 1);
                    Expect(!pcScreenHost.Sink.Held && pcScreenHost.Capture.Disposed && !pcScreenHost.IndicatorVisible,
                        "stopping the session on " + monitor.Id + " releases the pointer and closes the capture");
                }
            }

            var together = ThreeDisplays.Select(monitor => monitor.Id).ToArray();
            using (var stream = await OpenPcCapture(request++, TestDisplay, 1280, 442, together))
            {
                Expect(pcScreenHost.Capture.Monitor == string.Join("+", together) && pcScreenHost.LastStart[3] > 6000000 && pcScreenHost.LastStart[3] <= 12000000,
                    "one capture covers all three displays, with a bitrate for their combined area, got " + pcScreenHost.LastStart[3]);
                foreach (var monitor in ThreeDisplays)
                {
                    var x = (monitor.Native.Left + monitor.Width / 2 + 3000) / 5560.0;
                    var y = (monitor.Native.Top + monitor.Height / 2) / 1920.0;
                    var pixelX = WindowsPcScreenInput.Absolute(x, -3000, 5560, -3000, 5560) * 5560L / 65536 - 3000;
                    var pixelY = WindowsPcScreenInput.Absolute(y, 0, 1920, 0, 1920) * 1920L / 65536;
                    Expect(pixelX >= monitor.Native.Left && pixelX < monitor.Native.Right && pixelY >= monitor.Native.Top && pixelY < monitor.Native.Bottom,
                        "a pointer at the middle of " + monitor.Id + " in the combined picture lands at " + pixelX + "," + pixelY + " inside that display");
                }
                WritePcFrame(stream, Line(Json.Message("pointer", "action", "down", "button", "left", "x", 0.9, "y", 0.1)));
                await Until("a press on the combined picture", () => pcScreenHost.Sink.Held, 5);
                Expect(pcScreenHost.Sink.LastX == 0.9 && pcScreenHost.Sink.LastY == 0.1, "the pointer keeps its place in the combined picture");
                fakeSession.Write(PcRequest(request - 1, false));
                await PcState(request - 1);
                Expect(!pcScreenHost.Sink.Held && pcScreenHost.Capture.Disposed, "stopping the combined session releases the pointer and closes the capture");
            }
            fakeSession.Write(PcRequest(request++, true, TestDisplay, new[] { TestDisplay, @"\\.\DISPLAY7" }));
            Expect((await PcState(request - 1)).Str("error") == "monitor-lost", "a combined request naming a display that is not attached is refused as monitor-lost");

            using (var stream = await OpenPcCapture(request++, ThreeDisplays[2].Id, 1280, 308))
            {
                pcScreenHost.Layout = ThreeDisplays.Take(2).ToArray();
                pcScreenHost.Capture.LoseMonitor();
                await ExpectPcEnd(stream, request - 1, "monitor-lost");
            }
            fakeSession.Write(PcRequest(request++, true, ThreeDisplays[2].Id));
            Expect((await PcState(request - 1)).Str("error") == "monitor-lost", "a display that disappeared is refused as monitor-lost");
            pcScreenHost.Layout = null;
            screen.SetEnabled(false);
            await PcState();
        }

        async Task<SslStream> OpenPcCapture(long request, string display = TestDisplay, int width = 1280, int height = 720, string[] displays = null)
        {
            fakeSession.Write(PcRequest(request, true, display, displays));
            var (client, stream) = await fake.AcceptRawAsync(5);
            try
            {
                stream.ReadTimeout = 5000;
                stream.WriteTimeout = 5000;
                var opening = await ReadPcOpening(stream);
                Expect(opening.Str("t") == "pcScreen" && opening.Str("pcId") == link.PcId && opening.Str("token") == fake.Token &&
                    opening.Long("request") == request && opening.Str("monitor") == display &&
                    opening.Int("width") == width && opening.Int("height") == height && opening.Int("fps") == 45,
                    "the opening line binds the selected display, request, pairing and decoder ceilings");
                Expect(displays == null ? !opening.ContainsKey("monitors") : opening["monitors"] is object[] named && named.Cast<string>().SequenceEqual(displays),
                    "the opening line names every display of a combined picture, and none for a single display");
                Expect(!pcScreenHost.IndicatorVisible, "no indicator before a viewer accepts the stream");
                WritePcFrame(stream, Line(Json.Message("streamReady")));
                await PcState(request, "on");
                Expect(pcScreenHost.IndicatorVisible && pcScreenHost.Capture != null, "the indicator is visible before the fake source starts");
                return stream;
            }
            catch
            {
                client.Dispose();
                stream.Dispose();
                throw;
            }
        }

        async Task ExpectPcEnd(SslStream stream, long request, string reason, bool announced = true)
        {
            RecordedPacket end;
            do { end = await ReadPcPacket(stream); }
            while (end.Flags != PacketFlags.End);
            Expect(Encoding.UTF8.GetString(end.Payload) == reason && (!announced || (await PcState(request)).Str("error") == reason),
                "the media and session both report " + reason);
            Expect(!pcScreenHost.Sink.Held && !pcScreenHost.IndicatorVisible && pcScreenHost.Capture.Disposed,
                "teardown releases buttons and closes the fake capture and indicator");
        }

        async Task CheckPcTeardown()
        {
            for (var round = 0; round < 4; round++)
            {
                var stream = new OutgoingVideoStream();
                link.OpenOutgoingVideo(stream, new Dictionary<string, object>(), () => { }, _ => { }, _ => { });
                var (client, channel) = await fake.AcceptRawAsync(5);
                using (client)
                using (channel)
                {
                    channel.ReadTimeout = 2500;
                    await ReadPcOpening(channel);
                    if (round % 2 == 0)
                    {
                        var stopped = System.Diagnostics.Stopwatch.StartNew();
                        stream.Close("stopped-on-pc");
                        await Task.Run(() =>
                        {
                            try { channel.ReadByte(); }
                            catch (IOException) { }
                        });
                        Expect(stopped.ElapsedMilliseconds < 2000, "stopping before the phone answers ends the transport at once");
                    }
                    else
                    {
                        WritePcFrame(channel, Line(Json.Message("streamReady")));
                        await Task.Delay(50);
                        stream.Close("stopped-on-pc");
                        Expect((await ReadPcPacket(channel)).Flags == PacketFlags.End, "stopping an active stream still flushes the end packet");
                    }
                }
            }
            await Task.Delay(300);
        }
        static void CheckPcInputRelease()
        {
            var wire = new List<string>();
            var budget = int.MaxValue;
            var interactive = true;
            var input = new WindowsPcScreenInput(events =>
            {
                var accepted = Math.Min(budget, events.Length);
                foreach (var sent in events.Take(accepted))
                    wire.Add(sent.Type == 1 ? ((sent.Data.Key.Flags & 2) != 0 ? "key-up" : "key-down") : sent.Data.Mouse.Flags == 4 ? "left-up" : sent.Data.Mouse.Flags == 2 ? "left-down" : "mouse");
                budget -= accepted;
                return (uint)accepted;
            }, () => interactive)
            {
                monitors = new[] { new PcScreenMonitor { Native = new NativeMedia.DesktopMonitor { Device = TestDisplay, Right = 1920, Bottom = 1080 } } }
            };
            input.Pointer(0.5, 0.5, 1, true, 0, 0);
            Expect(wire.Contains("left-down"), "the fake wire to take the press");
            budget = 1;
            input.Key(0x41, new ushort[] { 0xA2 });
            Expect(wire.Last() == "key-down", "a chord cut short after its first key");
            interactive = false;
            budget = int.MaxValue;
            var before = wire.Count;
            input.Release();
            input.Pointer(0.5, 0.5, 0, null, 0, 0);
            input.Key(0x42, new ushort[0]);
            Expect(wire.Count == before, "nothing is sent, and no new input accepted, while the interactive desktop is away");
            interactive = true;
            budget = 1;
            input.Release();
            Expect(wire.Skip(before).SequenceEqual(new[] { "key-up" }), "a partial release keeps what it could not send");
            input.Pointer(0.5, 0.5, 0, null, 0, 0);
            Expect(wire.Count == before + 1, "new input waits until the held inputs are released");
            budget = int.MaxValue;
            input.Key(0x43, new ushort[0]);
            Expect(wire.Skip(before + 1).Take(1).SequenceEqual(new[] { "left-up" }) && wire.Count == before + 4,
                "the held button is released when the desktop returns, before the new key");
            input.Release();
            Expect(wire.Count == before + 4, "nothing is left to release");
        }

        async Task CheckPcViewerControls(SslStream stream)
        {
            WritePcFrame(stream, Line(Json.Message("cursor", "local", true)));
            var shape = await ReadPcPacket(stream);
            Expect(pcScreenHost.Capture.DrawLocalCursor && shape.Flags == PacketFlags.CursorShape &&
                shape.Payload.SequenceEqual(PcCursor), "local mode sends the current cursor separately");
            WritePcFrame(stream, Line(Json.Message("cursor", "local", false)));
            await Until("the fake capture to composite the cursor again", () => !pcScreenHost.Capture.DrawLocalCursor, 5);

            var sink = pcScreenHost.Sink;
            WritePcFrame(stream, Line(Json.Message("pointer", "action", "up", "button", "left", "x", 0.25, "y", 0.75)));
            await Until("the initial left button to be released", () => !sink.Held, 5);
            WritePcFrame(stream, Line(Json.Message("pointer", "action", "down", "button", "middle", "x", 0.5, "y", 0.5)));
            await Until("a middle press in the input sink", () => sink.LastButton == 3, 5);
            WritePcFrame(stream, Line(Json.Message("pointer", "action", "up", "button", "middle", "x", 0.5, "y", 0.5)));
            await Until("a middle release in the input sink", () => !sink.Held, 5);
            var before = sink.Events;
            for (var i = 0; i < 3; i++)
                WritePcFrame(stream, Line(Json.Message("scroll", "x", 0.5, "y", 0.5, "dx", 0.003, "dy", -0.003)));
            WritePcFrame(stream, Line(Json.Message("key", "key", "power")));
            WritePcFrame(stream, Line(Json.Message("key", "key", "printscreen")));
            await Until("Print Screen in the input sink", () => sink.LastKey == 0x2C, 5);
            Expect(sink.Events == before + 2 && sink.TotalWheelX == 1201 && sink.TotalWheelY == -1201,
                "sub-unit deltas accumulate on both axes and unknown keys are ignored");
            foreach (var pair in new Dictionary<string, ushort>
            {
                ["home"] = 0x24, ["end"] = 0x23, ["pageup"] = 0x21, ["pagedown"] = 0x22, ["insert"] = 0x2D
            }.Concat(Enumerable.Range(1, 12).Select(index => new KeyValuePair<string, ushort>("f" + index, (ushort)(0x6F + index)))))
            {
                WritePcFrame(stream, Line(Json.Message("key", "key", pair.Key)));
                await Until(pair.Key + " in the input sink", () => sink.LastKey == pair.Value, 5);
            }
            WritePcFrame(stream, Line(Json.Message("pointer", "action", "down", "button", "left", "x", 0.25, "y", 0.75)));
            await Until("a held button for the lock cleanup", () => sink.Held, 5);
        }

        async Task CheckPcBackpressure()
        {
            var stream = new OutgoingVideoStream();
            stream.Push(PacketFlags.Config, 0, PcConfig);
            stream.Push(PacketFlags.KeyFrame, 1, PcIdr);
            for (var i = 2; i <= 5; i++)
                Expect(!stream.Push(PacketFlags.None, i, PcDelta), "dependent frame fits in the queue");
            Expect(stream.Push(PacketFlags.None, 6, PcDelta) && stream.Push(PacketFlags.None, 7, PcDelta),
                "overflow drops pending frames and waits for an IDR");
            Expect(!stream.Push(PacketFlags.KeyFrame, 8, PcIdr), "an IDR resumes the stream");
            link.OpenOutgoingVideo(stream, new Dictionary<string, object>(), () => { }, _ => { }, _ => { });
            var (client, channel) = await fake.AcceptRawAsync(5);
            using (client)
            using (channel)
            {
                channel.ReadTimeout = 5000;
                Expect((await ReadPcOpening(channel)).Str("t") == "pcScreen", "the buffered video opens on the stream route");
                WritePcFrame(channel, Line(Json.Message("streamReady")));
                var config = await ReadPcPacket(channel);
                var key = await ReadPcPacket(channel);
                Expect(config.Flags == PacketFlags.Config && key.Flags == PacketFlags.KeyFrame && config.Pts == 8 && key.Pts == 8,
                    "no stale dependent frames precede the recovery config and IDR");
                stream.Close("stopped-on-pc");
                Expect((await ReadPcPacket(channel)).Flags == PacketFlags.End, "graceful local stop writes an end packet");
            }
        }

        static void WritePcFrame(SslStream stream, byte[] bytes)
        {
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush();
        }

        static Task<Dictionary<string, object>> ReadPcOpening(SslStream stream) => Task.Run(() =>
        {
            using (var line = new MemoryStream())
            {
                int b;
                while ((b = stream.ReadByte()) >= 0 && b != '\n')
                {
                    if (line.Length >= 4096) throw new IOException("PC screen opening line is oversized");
                    line.WriteByte((byte)b);
                }
                if (b < 0) throw new EndOfStreamException();
                return Json.Read(Encoding.UTF8.GetString(line.ToArray()));
            }
        });

        static Task<RecordedPacket> ReadPcPacket(SslStream stream) => Task.Run(() =>
        {
            var header = ReadPcBytes(stream, 13);
            long pts = 0;
            for (var i = 1; i < 9; i++) pts = (pts << 8) | header[i];
            var length = (header[9] << 24) | (header[10] << 16) | (header[11] << 8) | header[12];
            if (length < 0 || length > StreamChannel.MaxPacket) throw new IOException("PC screen packet is oversized");
            return new RecordedPacket { Flags = (PacketFlags)header[0], Pts = pts, Payload = ReadPcBytes(stream, length) };
        });

        static byte[] ReadPcBytes(Stream stream, int length)
        {
            var buffer = new byte[length];
            for (var offset = 0; offset < length;)
            {
                var read = stream.Read(buffer, offset, length - offset);
                if (read == 0) throw new EndOfStreamException();
                offset += read;
            }
            return buffer;
        }

        sealed class FakePcScreenHost : IPcScreenHost
        {
            public bool IndicatorVisible;
            public bool Synthetic;
            public string PhoneName = "Fake phone";
            public EncodedCaptureSource Encoded;
            public Task FirstFrame;
            public int[] LastStart;
            public FakeCaptureSource Capture;
            public RecordingInputSink Sink;

            public PcScreenMonitor[] Layout;
            public Action Starting;

            public PcScreenMonitor[] Monitors() => Layout ?? new[] { new PcScreenMonitor { Native = new NativeMedia.DesktopMonitor
            {
                Device = TestDisplay, Left = -1920, Right = 0, Bottom = 1080, Refresh = 60, Primary = 1
            } } };

            public IPcScreenInputSink Input() => Sink = new RecordingInputSink();
            public volatile bool SecureDesktop;
            public string DesktopError() => SecureDesktop ? "secure-desktop" : null;

            public volatile Func<PcScreenMonitor, byte[]> Pictured = monitor => new byte[] { 1, 2, 3 };
            public volatile int PicturesTaken;
            public byte[] Picture(PcScreenMonitor monitor, int side)
            {
                PicturesTaken++;
                return Pictured(monitor);
            }

            public IDisposable ShowIndicator(string phone, Action stop)
            {
                Expect(phone == PhoneName, "the indicator names the paired phone");
                IndicatorVisible = true;
                return new FakeIndicator(this);
            }

            public IPcScreenCapture Start(IPcScreenInputSink input, PcScreenMonitor[] monitors, int width, int height, int fps, int bitrate,
                Func<PacketFlags, long, byte[], bool> packet, Action<string> ended)
            {
                Expect(IndicatorVisible, "the indicator is visible before the first packet");
                Starting?.Invoke();
                LastStart = new[] { width, height, fps, bitrate };
                if (Synthetic) return Encoded = new EncodedCaptureSource(width, height, fps, bitrate, packet, ended, FirstFrame);
                var source = new FakeCaptureSource(packet, ended) { Monitor = string.Join("+", monitors.Select(monitor => monitor.Id)) };
                Capture = source;
                packet(PacketFlags.Config, 0, PcConfig);
                source.KeyFrame();
                return source;
            }

            sealed class FakeIndicator : IDisposable
            {
                readonly FakePcScreenHost host;
                public FakeIndicator(FakePcScreenHost host) { this.host = host; }
                public void Dispose() => host.IndicatorVisible = false;
            }
        }

        sealed class FakeCaptureSource : IPcScreenCapture
        {
            readonly Func<PacketFlags, long, byte[], bool> send;
            readonly Action<string> ended;
            long time;

            public bool Disposed { get; private set; }
            public string Monitor;
            public volatile bool DrawLocalCursor;

            public FakeCaptureSource(Func<PacketFlags, long, byte[], bool> send, Action<string> ended)
            {
                this.send = send;
                this.ended = ended;
            }

            public void KeyFrame() => send(PacketFlags.KeyFrame, Interlocked.Add(ref time, 33333), PcIdr);
            public void LocalCursor(bool local)
            {
                DrawLocalCursor = local;
                if (local) send(PacketFlags.CursorShape, 0, PcCursor);
            }
            public void LoseMonitor() => ended("monitor-lost");
            public void Dispose() => Disposed = true;
        }

        sealed class RecordingInputSink : IPcScreenInputSink
        {
            public volatile bool Held;
            public volatile int Events;
            public int Wheel;
            public int TotalWheelX, TotalWheelY;
            public volatile int LastButton;
            public volatile ushort LastKey;
            public ushort[] Chord;
            public string LastText;
            public volatile int Presses;
            public double LastX = -1;
            public double LastY = -1;

            public string Check(PcScreenMonitor[] monitors) => null;
            public void Pointer(double x, double y, int button, bool? down, int dx, int dy)
            {
                if (down == true) Presses++;
                LastX = x;
                LastY = y;
                Wheel = dx;
                TotalWheelX += dx;
                TotalWheelY += dy;
                Events++;
                LastButton = button;
                if (down.HasValue) Held = down.Value;
            }
            public void Key(ushort key, ushort[] modifiers) { Chord = modifiers; Events++; LastKey = key; }
            public void Text(string text) { Events++; LastText = text; }
            public void Release() => Held = false;
        }
    }
}
