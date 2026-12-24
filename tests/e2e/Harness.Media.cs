using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        enum WindowMessage : uint
        {
            Close = 0x10,
            KeyDown = 0x100,
            KeyUp = 0x101,
            Char = 0x102,
            MouseMove = 0x200,
            LeftDown = 0x201,
            LeftUp = 0x202,
            RightDown = 0x204,
            RightUp = 0x205,
            MiddleDown = 0x207,
            MiddleUp = 0x208,
            Wheel = 0x20A,
            HorizontalWheel = 0x20E
        }

        struct NativeRect
        {
            public int Left, Top, Right, Bottom;
        }

        struct NativePoint
        {
            public int X, Y;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string title);

        [DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);

        [DllImport("user32.dll")]
        static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetWindowText(IntPtr window, StringBuilder text, int capacity);

        [DllImport("user32.dll")]
        static extern bool GetClientRect(IntPtr window, out NativeRect rect);

        [DllImport("user32.dll")]
        static extern bool ClientToScreen(IntPtr window, ref NativePoint point);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

        static IntPtr[] MirrorWindows()
        {
            var windows = new List<IntPtr>();
            for (var window = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "ProjectGraphite.Duet.Video", null); window != IntPtr.Zero; window = FindWindowEx(IntPtr.Zero, window, "ProjectGraphite.Duet.Video", null))
            {
                GetWindowThreadProcessId(window, out var owner);
                if (owner == (uint)Process.GetCurrentProcess().Id) windows.Add(window);
            }
            return windows.ToArray();
        }

        static string WindowTitle(IntPtr window)
        {
            var title = new StringBuilder(1024);
            GetWindowText(window, title, title.Capacity);
            return title.ToString();
        }

        static NativeRect Client(IntPtr window)
        {
            GetClientRect(window, out var client);
            return client;
        }

        static IntPtr At(int x, int y) => (IntPtr)((y << 16) | (x & 0xFFFF));

        static void Post(IntPtr window, WindowMessage message, long wParam, IntPtr lParam) =>
            Expect(PostMessage(window, (uint)message, (IntPtr)wParam, lParam), "to post " + message + " to the mirror window");

        static double Number(Dictionary<string, object> message, string key) => Convert.ToDouble(message[key]);

        static bool Near(Dictionary<string, object> message, string key, double expected) => Math.Abs(Number(message, key) - expected) < 0.02;

        static byte[] ScreenReady(int width, int height, bool control) => Line(Json.Message("streamReady", "codec", "h264", "width", width, "height", height, "control", control));

        static readonly byte[] AudioReady = Line(Json.Message("streamReady", "codec", "pcm", "sampleRate", 48000, "channels", 2));

        static Dictionary<string, object> Grants(bool projectMedia, bool overlay, bool secureSettings, bool accessibility, bool legacyWireless) =>
            Json.Message("grants", "projectMedia", projectMedia, "overlay", overlay, "secureSettings", secureSettings, "accessibility", accessibility, "legacyWireless", legacyWireless);

        async Task<(FakeSession, Dictionary<string, object>)> AcceptFirstLine(string kind)
        {
            var phoneSide = await fake.AcceptAsync(10);
            var first = await phoneSide.ReadAsync(10);
            Expect(first.Str("t") == kind && first.Str("pcId") == link.PcId && first.Str("token") == fake.Token, "a " + kind + " first line with pcId and token, got " + Json.Write(first));
            return (phoneSide, first);
        }

        async Task<Dictionary<string, object>> PcSent(string what, Func<Dictionary<string, object>, bool> matches)
        {
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (DateTime.UtcNow < deadline)
            {
                var message = await fakeSession.ReadAsync(10);
                if (matches(message)) return message;
            }
            throw new TimeoutException("waited 10 s for the PC to send " + what);
        }

        Task<Dictionary<string, object>> PcState(string type, string state, string error = null) =>
            PcSent(type + " " + state + (error == null ? "" : " with error " + error), m => m.Str("t") == type && m.Str("state") == state && m.Str("error") == error);

        async Task PcSendsNo(string type, int milliseconds)
        {
            var until = DateTime.UtcNow.AddMilliseconds(milliseconds);
            while (DateTime.UtcNow < until)
            {
                Dictionary<string, object> message;
                try
                {
                    message = await fakeSession.ReadAsync(1);
                }
                catch (TimeoutException)
                {
                    continue;
                }
                Expect(message.Str("t") != type, "no " + type + " from the PC, got " + Json.Write(message));
            }
        }

        static async Task<Dictionary<string, object>> NextControl(FakeSession phoneSide)
        {
            while (true)
            {
                var line = await phoneSide.ReadAsync(5);
                if (line.Str("t") != "keyframe") return line;
            }
        }

        static async Task ExpectControl(FakeSession phoneSide, string what, Func<Dictionary<string, object>, bool> matches)
        {
            var line = await NextControl(phoneSide);
            Expect(matches(line), what + ", got " + Json.Write(line));
        }

        void PcLocks() => typeof(PhoneLink).GetMethod("LeaveForSystem", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(link, new object[] { "PC locked (harness)" });

        static async Task SendSilence(FakeSession phoneSide, int packets)
        {
            for (var packet = 0; packet < packets; packet++)
            {
                phoneSide.WriteBytes(StreamRecorder.Encode(PacketFlags.None, packet * 10000L, new byte[1920]));
                await Task.Delay(10);
            }
        }

        static async Task SendAac(FakeSession phoneSide, int chunks)
        {
            Expect(NativeMedia.DuetAacEncoderOpen(48000, 2, 128000, out var encoder) >= 0, "the native AAC encoder to open for the fake phone");
            var encoded = new List<RecordedPacket>();
            NativeMedia.AudioPacketCallback collect = (flags, pts, data, size) =>
            {
                var payload = new byte[size];
                Marshal.Copy(data, payload, 0, size);
                encoded.Add(new RecordedPacket { Flags = (PacketFlags)flags, Pts = pts, Payload = payload });
                return 0;
            };
            try
            {
                for (var chunk = 0; chunk < chunks; chunk++)
                {
                    encoded.Clear();
                    Expect(NativeMedia.DuetAacEncoderEncode(encoder, new byte[1920], 1920, chunk * 10000L, collect) >= 0, "the fake phone to encode chunk " + chunk);
                    foreach (var packet in encoded) phoneSide.WriteBytes(StreamRecorder.Encode(packet.Flags, packet.Pts, packet.Payload));
                    await Task.Delay(10);
                }
                GC.KeepAlive(collect);
            }
            finally
            {
                NativeMedia.DuetAacEncoderClose(encoder);
            }
        }

        Task<Tuple<int, string>> RunTool(string tool, string arguments, int seconds) => Task.Run(() =>
        {
            using (var process = Process.Start(new ProcessStartInfo(Path.Combine(nativeTools, tool), arguments)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            }))
            {
                var output = process.StandardOutput.ReadToEndAsync();
                var errors = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(seconds * 1000))
                {
                    process.Kill();
                    throw new TimeoutException(tool + " did not finish in " + seconds + " s");
                }
                return Tuple.Create(process.ExitCode, (output.Result + errors.Result).Trim().Replace("\r", "").Replace("\n", " | "));
            }
        });

        static Task ServeFile(FakeSession phoneSide, byte[] file, byte[] ready) => Task.Run(async () =>
        {
            var clock = Stopwatch.StartNew();
            var frames = 0;
            try
            {
                if (ready != null) phoneSide.WriteBytes(ready);
                for (var offset = 0; offset < file.Length && phoneSide.EndReason == null;)
                {
                    var packet = new byte[13 + (int)(((uint)file[offset + 9] << 24) | ((uint)file[offset + 10] << 16) | ((uint)file[offset + 11] << 8) | file[offset + 12])];
                    Buffer.BlockCopy(file, offset, packet, 0, packet.Length);
                    offset += packet.Length;
                    phoneSide.WriteBytes(packet);
                    if ((packet[0] & 1) == 1) continue;
                    var due = ++frames * 1000 / 30 - clock.ElapsedMilliseconds;
                    if (due > 0) await Task.Delay((int)due);
                }
            }
            catch (Exception error) when (error is IOException || error is ObjectDisposedException)
            {
                return;
            }
        });

        async Task<byte[]> EncodedPattern(int width, int height, int seconds)
        {
            var file = Path.Combine(Log.DataDir, "pattern-" + width + "x" + height + "-" + seconds + "s.bin");
            var encoded = await RunTool("DuetFeed.exe", "encode --width " + width + " --height " + height + " --fps 30 --seconds " + seconds + " --out \"" + file + "\"", 180);
            Expect(encoded.Item1 == 0 && File.Exists(file), "DuetFeed to encode the " + width + "x" + height + " pattern, got " + encoded.Item2);
            return File.ReadAllBytes(file);
        }

        async Task FakeScreen()
        {
            var screen = Of<ScreenFeature>();
            var shell = new MainWindow(link, features);
            Navigate(shell, "Screens");
            var landscape = await EncodedPattern(1280, 720, 4);
            var portrait = await EncodedPattern(720, 1280, 2);
            var mark = toasts.Count;
            screen.Fps.Set(60);
            screen.Start();
            var (phoneSide, first) = await AcceptFirstLine("screen");
            Expect(first.Int("maxSize") == 1920 && first.Int("fps") == 60 && first.Int("bitrate") == 8000000 && first.Bool("control"), "the screen parameters, got " + Json.Write(first));
            Expect(first.Bool("keepAlive"), "the viewer to opt into idle screen packets");
            await PcState("screenState", "connecting");
            phoneSide.Write(Json.Message("streamPending", "reason", "tap"));
            phoneSide.Write(Json.Message("streamPending", "reason", "tap"));
            await Until("the screen to wait on a tap", () => screen.Waiting == "tap", 5);
            Expect(toasts.Count == mark, "no tap pop-up while pop-ups are off");
            PopupsOn(PopupKind.Errors);
            phoneSide.Write(Json.Message("streamPending", "reason", "consent"));
            await Until("the screen to wait on consent", () => screen.Waiting == "consent", 5);
            Expect(toasts.Skip(mark).Count(t => t.Item1.StartsWith("Allow screen sharing on")) == 1, "one consent pop-up once Errors and transfers is on");
            phoneSide.Write(Json.Message("streamPending", "reason", "tap"));
            phoneSide.Write(Json.Message("streamPending", "reason", "tap"));
            await Until("the screen to wait on a tap again", () => screen.Waiting == "tap", 5);
            await Task.Delay(500);
            Expect(toasts.Skip(mark).Count(t => t.Item1.StartsWith("Tap Duet on")) == 1, "one tap toast for repeated pending lines");
            Snapshot(shell, "40-screen-waiting");
            await RenderStates("screen-waiting", "Screens");
            var serving = ServeFile(phoneSide, landscape, ScreenReady(1280, 720, true));
            await PcState("screenState", "on");
            Expect(screen.State == StreamState.On && screen.Control, "the screen on with control");
            await Until("decoded frames in the mirror window", () => screen.Latency?.Count >= 30, 10);
            var window = MirrorWindows().Single();
            Expect(!IsWindowVisible(window), "the mirror window to stay hidden under the harness");
            Expect(WindowTitle(window).Contains(ScreenFeature.Shortcuts), "the window title to list the shortcuts, got " + WindowTitle(window));
            Snapshot(shell, "41-screen-on");
            await RenderStates("screen-on", "Screens");
            Navigate(shell, "Home");
            Snapshot(shell, "42-overview-screen-on");
            Navigate(shell, "Screens");
            var client = Client(window);
            Expect(client.Right > client.Bottom, "a landscape window for the landscape stream, got " + client.Right + "x" + client.Bottom);
            var centre = At(client.Right / 2, client.Bottom / 2);
            var onScreen = new NativePoint { X = client.Right / 2, Y = client.Bottom / 2 };
            ClientToScreen(window, ref onScreen);

            Post(window, WindowMessage.LeftDown, 1, centre);
            Post(window, WindowMessage.MouseMove, 1, At(client.Right * 3 / 4, client.Bottom / 2));
            Post(window, WindowMessage.LeftUp, 0, At(client.Right * 3 / 4, client.Bottom / 2));
            Post(window, WindowMessage.Wheel, 120L << 16, At(onScreen.X, onScreen.Y));
            Post(window, WindowMessage.HorizontalWheel, (long)unchecked((ushort)-120) << 16, At(onScreen.X, onScreen.Y));
            Post(window, WindowMessage.RightDown, 2, centre);
            Post(window, WindowMessage.RightUp, 0, centre);
            Post(window, WindowMessage.MiddleDown, 0x10, centre);
            Post(window, WindowMessage.MiddleUp, 0, centre);
            Post(window, WindowMessage.KeyDown, 0x0D, (IntPtr)1);
            Post(window, WindowMessage.KeyUp, 0x0D, (IntPtr)1);
            Post(window, WindowMessage.Char, 0x01, (IntPtr)1);
            Post(window, WindowMessage.Char, 'é', (IntPtr)1);
            Post(window, WindowMessage.Char, 0xD83D, (IntPtr)1);
            Post(window, WindowMessage.Char, 0xDE00, (IntPtr)1);
            await ExpectControl(phoneSide, "a pointer down at the centre", m => m.Str("t") == "pointer" && m.Str("action") == "down" && Near(m, "x", 0.5) && Near(m, "y", 0.5));
            await ExpectControl(phoneSide, "a pointer move to three quarters across", m => m.Str("t") == "pointer" && m.Str("action") == "move" && Near(m, "x", 0.75) && Near(m, "y", 0.5));
            await ExpectControl(phoneSide, "a pointer up where the move ended", m => m.Str("t") == "pointer" && m.Str("action") == "up" && Near(m, "x", 0.75) && Near(m, "y", 0.5));
            await ExpectControl(phoneSide, "one notch of upward scroll at the centre", m => m.Str("t") == "scroll" && Near(m, "x", 0.5) && Near(m, "y", 0.5) && Number(m, "dx") == 0 && Number(m, "dy") == 1);
            await ExpectControl(phoneSide, "one notch of leftward scroll", m => m.Str("t") == "scroll" && Number(m, "dx") == -1 && Number(m, "dy") == 0);
            await ExpectControl(phoneSide, "Back from the right button", m => m.Str("t") == "key" && m.Str("key") == "back");
            await ExpectControl(phoneSide, "Home from the middle button", m => m.Str("t") == "key" && m.Str("key") == "home");
            await ExpectControl(phoneSide, "enter from the Enter key", m => m.Str("t") == "key" && m.Str("key") == "enter");
            await ExpectControl(phoneSide, "the typed é, with the control character dropped", m => m.Str("t") == "text" && m.Str("value") == "é");
            await ExpectControl(phoneSide, "the emoji joined from its surrogate pair", m => m.Str("t") == "text" && m.Str("value") == "\U0001F600");

            Post(window, WindowMessage.LeftDown, 1, centre);
            Expect(PostMessage(window, 0x001F, IntPtr.Zero, IntPtr.Zero), "to post WM_CANCELMODE while dragging");
            Post(window, WindowMessage.LeftUp, 0, centre);
            Post(window, WindowMessage.Char, 'z', (IntPtr)1);
            await ExpectControl(phoneSide, "the drag to start", m => m.Str("t") == "pointer" && m.Str("action") == "down");
            await ExpectControl(phoneSide, "Windows cancellation to cancel the drag", m => m.Str("t") == "pointer" && m.Str("action") == "cancel");
            await ExpectControl(phoneSide, "text after cancellation with no pointer up", m => m.Str("t") == "text" && m.Str("value") == "z");

            fakeSession.Write(Grants(false, false, false, false, false));
            await Until("the window title to say control is off", () => WindowTitle(window).Contains("Control is off"), 5);
            Expect(!screen.Control, "control off after the phone lost its accessibility grant");
            Snapshot(shell, "43-screen-control-off");
            Post(window, WindowMessage.LeftDown, 1, centre);
            Post(window, WindowMessage.LeftUp, 0, centre);
            Post(window, WindowMessage.Char, 'x', (IntPtr)1);
            await Task.Delay(500);
            fakeSession.Write(Grants(false, false, false, true, false));
            await Until("the window title to list the shortcuts again", () => WindowTitle(window).Contains(ScreenFeature.Shortcuts), 5);
            Post(window, WindowMessage.Char, 'y', (IntPtr)1);
            await ExpectControl(phoneSide, "no input while control was off, then the text typed after it came back", m => m.Str("t") == "text" && m.Str("value") == "y");

            await serving;
            for (var i = 0; i < 4; i++)
            {
                phoneSide.WriteBytes(StreamRecorder.Encode(PacketFlags.KeepAlive, 0, Array.Empty<byte>()));
                await Task.Delay(4000);
            }
            Expect(screen.State == StreamState.On && MirrorWindows().Contains(window), "an idle stream to survive a pause longer than the packet timeout");
            var decoded = screen.Latency.Value.Count;
            await ServeFile(phoneSide, portrait, null);
            await Until("the window to follow the rotation to portrait", () => Client(window).Bottom > Client(window).Right, 5);
            await Until("portrait frames decoded after the rotation", () => screen.Latency?.Count >= decoded + 30, 5);
            Console.WriteLine("  mirror window: " + screen.Latency.Value.Count + " frames decoded, " + screen.Latency.Value.Dropped + " dropped, portrait client " + Client(window).Right + "x" + Client(window).Bottom);

            var dropped = new List<string[]>();
            Action<string[]> record = dropped.Add;
            link.FilesDropped += record;
            var droppedPaths = new[] { @"C:\duet-e2e\missing one.txt", @"C:\duet-e2e\two.png" };
            Expect(PostMessage(window, 0x0233, DropHandle(droppedPaths), IntPtr.Zero), "to post WM_DROPFILES to the mirror window");
            await Until("the files dropped on the mirror window to reach the link", () => dropped.Count == 1, 5);
            link.FilesDropped -= record;
            Expect(dropped[0].SequenceEqual(droppedPaths), "the dropped paths as given, got " + string.Join(" | ", dropped[0]));

            Post(window, WindowMessage.Close, 0, IntPtr.Zero);
            await Until("closing the window to stop the stream", () => screen.State == StreamState.Idle && phoneSide.EndReason != null, 5);
            await PcState("screenState", "idle");
            await Until("the mirror window to be destroyed", () => MirrorWindows().Length == 0, 5);
            phoneSide.Dispose();

            mark = toasts.Count;
            fakeSession.Write(Json.Message("screenRequest", "on", true));
            (phoneSide, _) = await AcceptFirstLine("screen");
            phoneSide.Write(Json.Message("rejected", "reason", "declined"));
            await PcState("screenState", "idle", "declined");
            await Toasted("Showing the screen stopped", mark, 5);
            Expect(screen.ResultLine == "Showing the screen stopped. Sharing was declined on the phone." && screen.ResultFailed && screen.Attention == 1 && Badge(shell, "Screens") == "1", "the stop reason kept as a line in the view and counted on the rail item, got " + screen.ResultLine);
            Snapshot(shell, "44-screen-declined");
            await RenderStates("screen-declined", "Screens");
            phoneSide.Dispose();
            await AcceptFakeReconnect();
            await PcState("screenState", "idle");
            Expect(screen.Error == null, "the declined error to clear with a new session, got " + screen.Error);

            fakeSession.Write(Json.Message("screenRequest", "on", true));
            (phoneSide, _) = await AcceptFirstLine("screen");
            phoneSide.WriteBytes(ScreenReady(1280, 720, false));
            await PcState("screenState", "on");
            window = MirrorWindows().Single();
            Expect(!screen.Control && WindowTitle(window).Contains("Control is off"), "control off when the phone's ready line says so, got title " + WindowTitle(window));
            fakeSession.Write(Json.Message("screenRequest", "on", false));
            await Until("the phone's request to stop the stream", () => screen.State == StreamState.Idle && phoneSide.EndReason != null, 5);
            await PcState("screenState", "idle");
            phoneSide.Dispose();

            mark = toasts.Count;
            screen.Start();
            (phoneSide, _) = await AcceptFirstLine("screen");
            phoneSide.WriteBytes(ScreenReady(1280, 720, true));
            await PcState("screenState", "on");
            phoneSide.WriteBytes(StreamRecorder.Encode(PacketFlags.End, 0, Encoding.UTF8.GetBytes("capture-lost")));
            Expect((await Toasted("Showing the screen stopped", mark, 5)).Item2 == "The phone stopped sharing its screen.", "the capture-lost explanation");
            await PcState("screenState", "idle");
            phoneSide.Dispose();

            screen.Start();
            (phoneSide, _) = await AcceptFirstLine("screen");
            phoneSide.WriteBytes(ScreenReady(1280, 720, true));
            await PcState("screenState", "on");
            link.Settings.StopOnLock = false;
            PcLocks();
            await Task.Delay(700);
            Expect(screen.State == StreamState.On && phoneSide.EndReason == null, "the screen to keep going on lock when stopping on lock is off");
            link.Settings.StopOnLock = true;
            PcLocks();
            await Until("the lock to stop the screen", () => screen.State == StreamState.Idle && phoneSide.EndReason != null, 5);
            await PcState("screenState", "idle");
            await Until("no mirror window left", () => MirrorWindows().Length == 0, 5);
            phoneSide.Dispose();
            shell.Close();
        }

        async Task FakeAudio()
        {
            var audio = Of<AudioFeature>();
            var shell = new MainWindow(link, features);
            Navigate(shell, "Audio");
            await RenderStates("audio-idle", "Audio");
            var mark = toasts.Count;
            audio.Start();
            var (phoneSide, first) = await AcceptFirstLine("audio");
            Expect(first.TryGetValue("codecs", out var codecs) && codecs is object[] offered && offered.SequenceEqual(new object[] { "aac", "pcm" }),
                "the PC to offer AAC before PCM for phone audio, got " + Json.Write(first));
            await PcState("audioState", "connecting");
            phoneSide.Write(Json.Message("streamPending", "reason", "tap"));
            await Until("the audio to wait on a tap", () => audio.Waiting == "tap", 5);
            await Task.Delay(300);
            Expect(toasts.Count == mark, "no tap pop-up while pop-ups are off");
            PopupsOn(PopupKind.Errors);
            phoneSide.Write(Json.Message("streamPending", "reason", "consent"));
            phoneSide.Write(Json.Message("streamPending", "reason", "consent"));
            await Until("the audio to wait on consent", () => audio.Waiting == "consent", 5);
            await Task.Delay(500);
            Expect(toasts.Skip(mark).Count(t => t.Item1.StartsWith("Allow audio sharing on")) == 1, "one consent toast for repeated pending lines");
            Snapshot(shell, "45-audio-waiting");
            await RenderStates("audio-waiting", "Audio");
            phoneSide.WriteBytes(AudioReady);
            Expect((await PcState("audioState", "on")).Str("via") == "wifi", "audio on via wifi");
            var samples = new byte[] { 0, 128, 254, 127 };
            AudioFeature.ApplyPlaybackVolume(samples, 100);
            Expect(samples.SequenceEqual(new byte[] { 0, 128, 254, 127 }), "100 percent leaves the PCM samples unchanged");
            AudioFeature.ApplyPlaybackVolume(samples, 50);
            Expect(samples.SequenceEqual(new byte[] { 0, 192, 255, 63 }), "volume scales positive and negative PCM samples");
            AudioFeature.ApplyPlaybackVolume(samples, 0);
            Expect(samples.All(sample => sample == 0), "zero volume mutes the PCM samples");
            fakeSession.Write(Json.Message("setSetting", "id", "audio.playbackVolume", "value", 25));
            await Until("the phone volume control to set the Windows playback level", () => link.Settings.AudioPlaybackVolume == 25, 5);
            Expect(OnPage<Slider>(shell, "PlaybackVolume").Value == 25, "the Windows slider to reflect the level set by the phone");
            OnPage<Slider>(shell, "PlaybackVolume").Value = 70;
            await Until("the Windows slider to set the playback level", () => link.Settings.AudioPlaybackVolume == 70, 5);
            Expect(audio.State == StreamState.On, "changing volume leaves the Wi-Fi stream running");
            audio.PlaybackVolume.Set(100);
            Snapshot(shell, "46-audio-on");
            await RenderStates("audio-on", "Audio");
            await SendSilence(phoneSide, 100);
            await Until("100 packets to reach the muted audio player", () => audio.Latency?.Count >= 100, 5);
            Console.WriteLine("  audio player: " + audio.Latency.Value.Count + " packets, " + audio.Latency.Value.AverageMilliseconds.ToString("0.0") + " ms queued on average");
            fakeSession.Write(Json.Message("audioRequest", "on", false));
            await Until("the phone's request to stop the audio", () => audio.State == StreamState.Idle && phoneSide.EndReason != null, 5);
            await PcState("audioState", "idle");
            phoneSide.Dispose();

            mark = toasts.Count;
            fakeSession.Write(Json.Message("audioRequest", "on", true));
            (phoneSide, _) = await AcceptFirstLine("audio");
            phoneSide.WriteBytes(AudioReady);
            await PcState("audioState", "on");
            await SendSilence(phoneSide, 20);
            phoneSide.WriteBytes(StreamRecorder.Encode(PacketFlags.End, 0, Encoding.UTF8.GetBytes("capture-lost")));
            Expect((await Toasted("Phone audio stopped", mark, 5)).Item2 == "The phone stopped sharing its audio.", "the capture-lost explanation");
            await PcState("audioState", "idle");
            phoneSide.Dispose();

            mark = toasts.Count;
            fakeSession.Write(Json.Message("audioRequest", "on", true));
            (phoneSide, _) = await AcceptFirstLine("audio");
            phoneSide.WriteBytes(Line(Json.Message("streamReady", "codec", "aac", "sampleRate", 48000, "channels", 2)));
            await PcState("audioState", "on");
            await SendAac(phoneSide, 50);
            await Until("decoded AAC to reach the muted audio player", () => audio.Latency?.Count >= 10, 5);
            Expect(audio.State == StreamState.On, "AAC from the phone to keep the audio playing");
            phoneSide.WriteBytes(StreamRecorder.Encode(PacketFlags.End, 0, Encoding.UTF8.GetBytes("silent")));
            Expect((await Toasted("Phone audio stopped", mark, 5)).Item2 == "Nothing played on the phone for 5 minutes.", "the silent explanation");
            await PcState("audioState", "idle");
            phoneSide.Dispose();

            foreach (var rejection in new[] { Tuple.Create("needs-wifi", "needs-wifi"), Tuple.Create("busy", "unavailable"), Tuple.Create("timeout", "timeout") })
            {
                audio.Start();
                (phoneSide, _) = await AcceptFirstLine("audio");
                phoneSide.Write(Json.Message("rejected", "reason", rejection.Item1));
                await PcState("audioState", "idle", rejection.Item2);
                phoneSide.Dispose();
            }
            await AcceptFakeReconnect();
            await PcState("audioState", "idle");
            Expect(audio.Error == null, "the timeout error to clear with a new session, got " + audio.Error);

            mark = toasts.Count;
            audio.Start();
            (phoneSide, _) = await AcceptFirstLine("audio");
            phoneSide.WriteBytes(AudioReady);
            await PcState("audioState", "on");
            phoneSide.WriteBytes(StreamRecorder.Encode(PacketFlags.None, 0, new byte[3]));
            await PcState("audioState", "idle", "unavailable");
            Expect((await Toasted("Phone audio stopped", mark, 5)).Item2.StartsWith("The phone sent audio Duet can't play"), "a packet the player refuses to end the stream with an explanation");
            await Until("the refused packet to close the phone stream", () => phoneSide.EndReason != null, 5);
            phoneSide.Dispose();

            audio.Start();
            (phoneSide, _) = await AcceptFirstLine("audio");
            phoneSide.WriteBytes(AudioReady);
            await PcState("audioState", "on");
            link.Settings.StopOnLock = false;
            PcLocks();
            await Task.Delay(700);
            Expect(audio.State == StreamState.On && phoneSide.EndReason == null, "the audio to keep going on lock when stopping on lock is off");
            link.Settings.StopOnLock = true;
            PcLocks();
            await Until("the lock to stop the audio", () => audio.State == StreamState.Idle && phoneSide.EndReason != null, 5);
            await PcState("audioState", "idle");
            phoneSide.Dispose();
            shell.Close();
        }

        async Task FakeGrants()
        {
            var settings = link.Settings;
            var mark = toasts.Count;
            fakeSession.Write(Grants(true, true, true, false, false));
            await Until("the phone remembered as set up", () => settings.HandsFreePhones.Contains(FakePhone.Id), 5);
            fakeSession.Write(Grants(true, false, true, true, false));
            await Until("the phone forgotten after the reset", () => !settings.HandsFreePhones.Contains(FakePhone.Id), 5);
            await Task.Delay(300);
            Expect(toasts.Count == mark, "no hands-free pop-ups while pop-ups are off");
            PopupsOn(PopupKind.Phone);
            fakeSession.Write(Grants(true, true, true, false, false));
            await Toasted("Hands-free extras are on", mark, 5);
            Expect(link.Grants.Complete && settings.HandsFreePhones.Contains(FakePhone.Id) && Settings.Load().HandsFreePhones.Contains(FakePhone.Id), "the phone remembered as set up, in memory and in settings.json");
            fakeSession.Write(Grants(true, true, true, true, false));
            fakeSession.Write(Grants(true, false, true, true, false));
            Expect((await Toasted("An update reset", mark, 5)).Item1 == "An update reset starting from the background on Fake phone", "the reset notice to name the missing grant");
            fakeSession.Write(Grants(true, false, true, true, false));
            await Task.Delay(700);
            Expect(toasts.Skip(mark).Count(t => t.Item1 == "Hands-free extras are on") == 1 && toasts.Skip(mark).Count(t => t.Item1.StartsWith("An update reset")) == 1, "one notice each for set up and reset, however often the phone repeats its grants");
            Expect(!settings.HandsFreePhones.Contains(FakePhone.Id) && !Settings.Load().HandsFreePhones.Contains(FakePhone.Id), "the phone forgotten as set up after the reset");

            var window = new MainWindow(link, features);
            try
            {
                Navigate(window, "Phone");
                Func<string, string> badge = name => (string)OnPage<ContentControl>(window, name).Content;
                Expect(badge("ProjectMediaBadge") == "On" && badge("OverlayBadge") == "Off" && badge("SecureSettingsBadge") == "On", "the page to show the reset grant as off and the others as on, got " + badge("ProjectMediaBadge") + " / " + badge("OverlayBadge") + " / " + badge("SecureSettingsBadge"));
                Expect(OnPage<DockPanel>(window, "DndAccessRow").Visibility == Visibility.Collapsed && OnPage<DockPanel>(window, "AllFilesRow").Visibility == Visibility.Collapsed, "the Do Not Disturb and files rows to stay hidden while the phone does not report them");
                var extras = Grants(true, true, true, true, false);
                extras["dndAccess"] = true;
                extras["allFiles"] = false;
                fakeSession.Write(extras);
                await Until("the two optional rows", () => OnPage<DockPanel>(window, "DndAccessRow").Visibility == Visibility.Visible && badge("DndAccessBadge") == "On" && badge("AllFilesBadge") == "Optional" && OnPage<DockPanel>(window, "AllFilesRow").Visibility == Visibility.Visible, 5);
                fakeSession.Write(Grants(true, false, true, true, false));
                await Until("the optional rows to hide again", () => OnPage<DockPanel>(window, "DndAccessRow").Visibility == Visibility.Collapsed, 5);
                await Until("the USB check to report the missing setup tool", () => Of<SetupFeature>().Usb == UsbState.ToolMissing, 5);
                Snapshot(window, "30-hands-free-partial");
                Expect(OnPage<TextBlock>(window, "Step1Text").Text == "Duet's setup tool is missing. Reinstall Duet." && !OnPage<Button>(window, "RunButton").IsEnabled, "the missing adb to be reported in the first step, with Set up waiting for the steps, got " + OnPage<TextBlock>(window, "Step1Text").Text);
                Of<SetupFeature>().Run();
                await Until("the setup run to finish", () => !Of<SetupFeature>().Running, 15);
                var problem = OnPage<TextBlock>(window, "ProblemText");
                Expect(problem.Text == "Duet's setup tool is missing. Reinstall Duet." && problem.Visibility == Visibility.Visible, "the missing adb to be reported on the page, got " + problem.Text);
                fakeSession.Write(Grants(true, true, true, true, false));
                await Until("all three grants on the page", () => badge("OverlayBadge") == "On", 5);
                Snapshot(window, "32-hands-free-complete");
            }
            finally
            {
                window.Close();
            }

            fakeSession.Write(Grants(false, false, false, false, true));
            await PcSent("enableWirelessDebugging", m => m.Str("t") == "enableWirelessDebugging");
            fakeSession.Write(Json.Message("adb", "tlsPort", null));
            await PcSent("disableWirelessDebugging", m => m.Str("t") == "disableWirelessDebugging");
            await PcSent("checkGrants", m => m.Str("t") == "checkGrants");
            fakeSession.Write(Grants(false, false, false, false, true));
            await PcSendsNo("enableWirelessDebugging", 1500);

            await AcceptFakeReconnect();
            fakeSession.Write(Grants(false, false, false, false, true));
            await PcSent("enableWirelessDebugging after a reconnect", m => m.Str("t") == "enableWirelessDebugging");
            fakeSession.Write(Json.Message("adb", "tlsPort", 37099));
            await PcSent("disableWirelessDebugging", m => m.Str("t") == "disableWirelessDebugging");
            await PcSent("checkGrants", m => m.Str("t") == "checkGrants");
            var migrations = File.ReadAllLines(Path.Combine(Log.LogsDir, "duet.log")).Where(line => line.Contains("legacy migration: ")).ToArray();
            Expect(migrations.Length == 2 && migrations[0].Contains("the phone found no wireless debugging port") && new[] { 2, 267 }.Any(code => migrations[1].EndsWith("Win32Exception error " + code)), "one logged migration without a port, then one that found no adb in the harness, got " + string.Join(" | ", migrations));
        }

        Task SettingsCompat()
        {
            var file = Path.Combine(Log.DataDir, "settings.json");
            var current = File.ReadAllText(file);
            try
            {
                File.WriteAllText(file, "{\"ConnectOver\":1,\"StopOnLock\":false,\"MirrorNotifications\":false,\"CameraEnabled\":false,\"CameraFacing\":1,\"VideoBitrateMbps\":24,\"FrameRateLimit\":120,\"MaxSize\":1280,\"TurnScreenOff\":false,\"AudioDelayMs\":200,\"AudioOver\":1}");
                var old = Settings.Load();
                Expect(old.ConnectOver == ConnectOver.WiFi && !old.StopOnLock && !old.MirrorNotifications && !old.CameraEnabled && old.CameraFacing == CameraFacing.Front
                    && old.VideoBitrateMbps == 24 && old.FrameRateLimit == 120 && old.MaxSize == 1280 && !old.TurnScreenOff && old.AudioDelayMs == 200 && old.AudioOver == AudioOver.Bluetooth
                    && old.HandsFreePhones != null && old.HandsFreePhones.Count == 0, "every setting of a settings.json from before the split to load unchanged, with no phone set up");
                File.WriteAllText(file, "{\"AudioOver\":0}");
                Expect(Settings.Load().AudioOver == AudioOver.WiFi, "the old Wi-Fi or USB audio value to mean the Wi-Fi stream");
                File.WriteAllText(file, "{\"Away\":true,\"RelayUrl\":\"wss://retired.example\"}");
                Expect(!Settings.Load().Away && Settings.Load().AwayAddress == "" && !File.ReadAllText(file).Contains("RelayUrl"), "an upgrade from the relay version to turn Away off once and drop the old field");
                File.WriteAllText(file, "{\"Away\":true}");
                Expect(Settings.Load().Away, "Away to keep its value once the old field is gone");
                Expect(Settings.Load().StagehandEnabled == StagehandFeature.Installed, "an upgrade to keep Stagehand on only where it is installed");
                File.WriteAllText(file, "{\"StagehandEnabled\":false}");
                Expect(!Settings.Load().StagehandEnabled, "a switched off Stagehand to stay off");
            }
            finally
            {
                File.WriteAllText(file, current);
            }
            return Task.CompletedTask;
        }
    }
}
