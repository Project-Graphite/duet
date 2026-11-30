using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Net.Security;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls.Primitives;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        const string ElevatedWarning = "While this is on, another program running under your Windows account could misuse Duet to act on administrator prompts. Turn it on only on a PC you trust.";
        string lockPrefix;
        IntPtr lockHost;
        volatile bool lockEnabled;
        volatile int lockApprovals;

        IPcScreenHost LockServiceHost()
        {
            lockPrefix = ServicePcScreenHost.TestPrefix + Guid.NewGuid().ToString("N") + ".";
            return ServicePcScreenHost.Headless(pcScreenHost, lockPrefix, () => lockEnabled, on =>
            {
                lockApprovals++;
                lockEnabled = on;
                HostTest.Set(lockHost, on, 0);
                return true;
            });
        }

        static class HostTest
        {
            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            static extern IntPtr LoadLibraryW(string path);

            public static void Load(string directory)
            {
                if (LoadLibraryW(Path.Combine(directory, "DuetHostTest.dll")) == IntPtr.Zero)
                    throw new ScenarioFailure("expected DuetHostTest.dll in " + directory + ": run windows\\native\\build.ps1");
            }

            [DllImport("DuetHostTest.dll", CharSet = CharSet.Unicode)]
            public static extern IntPtr DuetHostTestStart(string prefix);
            [DllImport("DuetHostTest.dll")]
            public static extern void DuetHostTestStop(IntPtr host);
            [DllImport("DuetHostTest.dll")]
            static extern void DuetHostTestSet(IntPtr host, int enabled, uint console);
            [DllImport("DuetHostTest.dll")]
            public static extern void DuetHostTestSwitch(IntPtr host);
            [DllImport("DuetHostTest.dll")]
            public static extern void DuetHostTestClear(IntPtr host);
            [DllImport("DuetHostTest.dll")]
            public static extern int DuetHostTestLaunched(IntPtr host);
            [DllImport("DuetHostTest.dll", CharSet = CharSet.Unicode)]
            static extern int DuetHostTestRecord(IntPtr host, StringBuilder buffer, int capacity);
            [DllImport("DuetHostTest.dll", CharSet = CharSet.Unicode)]
            public static extern int DuetHostCallerAllowed(string image, string installed, uint session, uint console, uint integrity, int appContainer, int sameFile);
            [DllImport("DuetHostTest.dll", CharSet = CharSet.Unicode)]
            public static extern int DuetHostServiceMayRun(int enabled, string directory, string installedDirectory);
            [DllImport("DuetHostTest.dll")]
            public static extern int DuetHostSasAllowed(int viewing, ulong now, ulong last);
            [DllImport("DuetHostTest.dll", CharSet = CharSet.Unicode)]
            public static extern int DuetHostValidNonce(string nonce);
            [DllImport("DuetHostTest.dll")]
            public static extern int DuetHostValidStart(int width, int height, int fps, int bitrate);
            [DllImport("DuetHostTest.dll")]
            public static extern int DuetHostValidPointer(double x, double y, int button, int down, int dx, int dy);
            [DllImport("DuetHostTest.dll")]
            public static extern int DuetHostValidKey(ushort key, ushort[] modifiers, int count);
            [DllImport("DuetHostTest.dll", CharSet = CharSet.Unicode)]
            public static extern int DuetHostValidText(string text, int length);
            [DllImport("DuetHostTest.dll")]
            public static extern long DuetHostSasToSet(int hasCurrent, uint current);
            [DllImport("DuetHostTest.dll")]
            public static extern long DuetHostSasRestore(int hasCurrent, uint current, int hasSet, uint set, int hasPrevious, uint previous);

            public static void Set(IntPtr host, bool enabled, uint console) => DuetHostTestSet(host, enabled ? 1 : 0, console);

            public static string Record(IntPtr host)
            {
                var text = new StringBuilder(8192);
                DuetHostTestRecord(host, text, text.Capacity);
                return text.ToString();
            }
        }

        sealed class PcPump
        {
            readonly SslStream stream;
            readonly System.Collections.Generic.List<RecordedPacket> seen = new System.Collections.Generic.List<RecordedPacket>();

            public PcPump(SslStream stream)
            {
                this.stream = stream;
                Task.Run(Loop);
            }

            public volatile string EndReason;

            async Task Loop()
            {
                try
                {
                    while (true)
                    {
                        var packet = await ReadPcPacket(stream);
                        lock (seen) seen.Add(packet);
                        if (packet.Flags == PacketFlags.End)
                        {
                            EndReason = Encoding.UTF8.GetString(packet.Payload);
                            return;
                        }
                    }
                }
                catch (Exception error) when (error is IOException || error is ObjectDisposedException || error is System.Security.Authentication.AuthenticationException)
                {
                    EndReason = EndReason ?? "closed";
                }
            }

            public int Count
            {
                get { lock (seen) return seen.Count; }
            }

            public RecordedPacket[] After(int mark)
            {
                lock (seen) return seen.Skip(mark).ToArray();
            }
        }

        static void CheckLockServicePolicy()
        {
            const string image = @"C:\Program Files\Duet\Duet.exe";
            const uint medium = 0x2000, high = 0x3000, low = 0x1000;
            bool Caller(string path, string installed, uint session, uint console, uint integrity, bool container, bool same) =>
                HostTest.DuetHostCallerAllowed(path, installed, session, console, integrity, container ? 1 : 0, same ? 1 : 0) != 0;
            Expect(Caller(image, image, 2, 2, medium, false, true) && Caller(image.ToLowerInvariant(), image, 2, 2, high, false, true),
                "the installed Duet.exe in the console session at medium or high integrity to be allowed");
            Expect(!Caller(@"C:\Users\x\Duet.exe", image, 2, 2, medium, false, true) && !Caller(@"C:\Program Files\Duet\Other.exe", image, 2, 2, medium, false, true) &&
                !Caller(@"C:\Program Files\Duet\Duet.exe.exe", image, 2, 2, medium, false, true) && !Caller("", image, 2, 2, medium, false, true) &&
                !Caller(null, image, 2, 2, medium, false, true), "any other image path to be refused");
            Expect(!Caller(image, image, 3, 2, medium, false, true) && !Caller(image, image, 0, 0, medium, false, true) &&
                !Caller(image, image, uint.MaxValue, uint.MaxValue, medium, false, true), "a caller outside the console session, or with no console, to be refused");
            Expect(!Caller(image, image, 2, 2, low, false, true) && !Caller(image, image, 2, 2, 0, false, true) &&
                !Caller(image, image, 2, 2, medium, true, true) && !Caller(image, image, 2, 2, medium, false, false),
                "low integrity, an app container and a file that is not the installed one to be refused");

            Expect(HostTest.DuetHostServiceMayRun(1, @"C:\Program Files\Duet\", @"c:\program files\duet\") != 0 &&
                HostTest.DuetHostServiceMayRun(0, @"C:\Program Files\Duet\", @"C:\Program Files\Duet\") == 0 &&
                HostTest.DuetHostServiceMayRun(1, @"C:\Temp\Duet\", @"C:\Program Files\Duet\") == 0 &&
                HostTest.DuetHostServiceMayRun(1, "", @"C:\Program Files\Duet\") == 0 && HostTest.DuetHostServiceMayRun(1, null, null) == 0,
                "the service to run only when the switch is on and it is installed under Program Files");
            Expect(HostTest.DuetHostSasAllowed(1, 5000, 0) != 0 && HostTest.DuetHostSasAllowed(1, 6000, 5000) != 0 &&
                HostTest.DuetHostSasAllowed(1, 5999, 5000) == 0 && HostTest.DuetHostSasAllowed(0, 9000, 0) == 0 && HostTest.DuetHostSasAllowed(1, 4000, 5000) == 0,
                "Ctrl+Alt+Del only while a session is viewed and at most once a second");
            var nonce = new string('a', 32);
            Expect(HostTest.DuetHostValidNonce(nonce) != 0 && HostTest.DuetHostValidNonce("0123456789abcdef0123456789abcdef") != 0 &&
                HostTest.DuetHostValidNonce(nonce.Substring(1)) == 0 && HostTest.DuetHostValidNonce(nonce + "a") == 0 &&
                HostTest.DuetHostValidNonce(new string('A', 32)) == 0 && HostTest.DuetHostValidNonce(new string('g', 32)) == 0 &&
                HostTest.DuetHostValidNonce("") == 0 && HostTest.DuetHostValidNonce(nonce.Substring(1) + "\\") == 0, "the helper to accept only a 32 digit lowercase hex nonce");
            Expect(HostTest.DuetHostValidStart(1280, 720, 45, 4000000) != 0 && HostTest.DuetHostValidStart(1281, 720, 45, 4000000) == 0 &&
                HostTest.DuetHostValidStart(3842, 720, 45, 4000000) == 0 && HostTest.DuetHostValidStart(1280, 720, 0, 4000000) == 0 &&
                HostTest.DuetHostValidStart(1280, 720, 121, 4000000) == 0 && HostTest.DuetHostValidStart(1280, 720, 45, 99999) == 0 &&
                HostTest.DuetHostValidStart(1280, 720, 45, 50000001) == 0 && HostTest.DuetHostValidStart(0, 0, 30, 4000000) == 0, "the helper to bound the stream request");
            Expect(HostTest.DuetHostValidPointer(0, 1, 0, -1, 0, 0) != 0 && HostTest.DuetHostValidPointer(0.5, 0.5, 3, 1, 0, 0) != 0 &&
                HostTest.DuetHostValidPointer(0.5, 0.5, 0, -1, 1200, -1200) != 0 && HostTest.DuetHostValidPointer(-0.01, 0.5, 0, -1, 0, 0) == 0 &&
                HostTest.DuetHostValidPointer(0.5, 1.01, 0, -1, 0, 0) == 0 && HostTest.DuetHostValidPointer(double.NaN, 0.5, 0, -1, 0, 0) == 0 &&
                HostTest.DuetHostValidPointer(double.PositiveInfinity, 0.5, 0, -1, 0, 0) == 0 && HostTest.DuetHostValidPointer(0.5, 0.5, 4, 1, 0, 0) == 0 &&
                HostTest.DuetHostValidPointer(0.5, 0.5, 0, 1, 0, 0) == 0 && HostTest.DuetHostValidPointer(0.5, 0.5, 1, 2, 0, 0) == 0 &&
                HostTest.DuetHostValidPointer(0.5, 0.5, 1, 1, 5, 0) == 0 && HostTest.DuetHostValidPointer(0.5, 0.5, 0, 1, 0, 0) == 0 &&
                HostTest.DuetHostValidPointer(0.5, 0.5, 0, -1, 1201, 0) == 0 && HostTest.DuetHostValidPointer(0.5, 0.5, 0, -1, 0, -1201) == 0,
                "the helper to bound coordinates, buttons and wheel deltas");
            Expect(HostTest.DuetHostValidKey(0x41, new ushort[0], 0) != 0 && HostTest.DuetHostValidKey(0x2E, new ushort[] { 0xA2, 0xA4 }, 2) != 0 &&
                HostTest.DuetHostValidKey(0x70, new ushort[] { 0xA0 }, 1) != 0 && HostTest.DuetHostValidKey(0x5F, new ushort[0], 0) == 0 &&
                HostTest.DuetHostValidKey(0x41, new ushort[] { 0x41 }, 1) == 0 && HostTest.DuetHostValidKey(0x41, new ushort[] { 0xA2, 0xA2 }, 2) == 0 &&
                HostTest.DuetHostValidKey(0xA2, new ushort[] { 0xA2 }, 1) == 0 && HostTest.DuetHostValidKey(0x41, new ushort[] { 0xA0, 0xA2, 0xA4, 0x5B, 0xA0 }, 5) == 0 &&
                HostTest.DuetHostValidKey(0x41, new ushort[] { 0x42 }, 1) == 0 && HostTest.DuetHostValidKey(0x7C, new ushort[0], 0) == 0,
                "the helper to allow only the keys and modifiers Duet allows");
            Expect(HostTest.DuetHostValidText("ok", 2) != 0 && HostTest.DuetHostValidText(new string('a', 256), 256) != 0 && HostTest.DuetHostValidText(new string('a', 257), 257) == 0 &&
                HostTest.DuetHostValidText("", 0) == 0 && HostTest.DuetHostValidText("a\u0007b", 3) == 0 && HostTest.DuetHostValidText("a\u007Fb", 3) == 0,
                "the helper to bound typed text");

            Expect(HostTest.DuetHostSasToSet(0, 0) == 1 && HostTest.DuetHostSasToSet(1, 0) == 1 && HostTest.DuetHostSasToSet(1, 1) == -1 &&
                HostTest.DuetHostSasToSet(1, 2) == 3 && HostTest.DuetHostSasToSet(1, 3) == -1, "--enable to turn on only the Ctrl+Alt+Del policy bit it needs");
            Expect(HostTest.DuetHostSasRestore(1, 1, 1, 1, 0, 0) == -1 && HostTest.DuetHostSasRestore(1, 3, 1, 3, 1, 2) == 2 &&
                HostTest.DuetHostSasRestore(1, 0, 1, 1, 1, 0) == -2 && HostTest.DuetHostSasRestore(1, 1, 0, 0, 0, 0) == -2 && HostTest.DuetHostSasRestore(0, 0, 1, 1, 0, 0) == -2,
                "--disable to restore the policy only when Duet set it and nothing changed it since");
        }

        async Task<SslStream> OpenLockCapture(long request)
        {
            HostTest.DuetHostTestClear(lockHost);
            fakeSession.Write(PcRequest(request));
            var (client, stream) = await fake.AcceptRawAsync(5);
            try
            {
                stream.ReadTimeout = 5000;
                stream.WriteTimeout = 5000;
                var opening = await ReadPcOpening(stream);
                Expect(opening.Str("t") == "pcScreen" && opening.Long("request") == request && opening.Str("monitor") == TestDisplay,
                    "the opening line to name the request and display");
                WritePcFrame(stream, Line(Json.Message("streamReady")));
                var state = await PcState(request, "on");
                Expect(state.Bool("elevated") && pcScreenHost.IndicatorVisible, "an elevated session shows the indicator and reports elevated");
                return stream;
            }
            catch
            {
                client.Dispose();
                stream.Dispose();
                throw;
            }
        }

        async Task ExpectLockEnd(PcPump pump, long request, string reason, string what)
        {
            await Until("the end of " + what, () => pump.EndReason != null, 8);
            Expect(pump.EndReason == reason, what + " to end the stream with " + reason + ", got " + pump.EndReason);
            Expect((await PcState(request)).Str("error") == reason && !pcScreenHost.IndicatorVisible, what + " to report " + reason + " and remove the indicator");
            await Until("the helper session of " + what + " to stop", () => HostTest.Record(lockHost).Contains("stop\n"), 5);
        }

        async Task<System.Collections.Generic.Dictionary<string, object>> LatestPcState()
        {
            await Task.Delay(400);
            System.Collections.Generic.Dictionary<string, object> latest = null;
            while (true)
            {
                try
                {
                    var message = await fakeSession.ReadAsync(1);
                    if (message.Str("t") == "pcScreenState") latest = message;
                }
                catch (TimeoutException) { break; }
            }
            Expect(latest != null, "a PC screen state to have been published");
            return latest;
        }

        async Task WaitRecord(string line, int seconds = 5) =>
            await Until("the helper to record " + line, () => HostTest.Record(lockHost).Contains(line), seconds);

        NamedPipeClientStream RawServicePipe() => new NamedPipeClientStream(".", lockPrefix + "Host", PipeAccessRights.ReadData | PipeAccessRights.WriteData,
            PipeOptions.None, System.Security.Principal.TokenImpersonationLevel.Identification, HandleInheritability.None);

        static int Occurrences(string text, string line) => text.Split('\n').Count(candidate => candidate == line);

        async Task FakeLockService()
        {
            var screen = Of<PcScreenFeature>();
            HostTest.Load(nativeTools);
            CheckLockServicePolicy();
            Expect(HostTest.DuetHostTestStart(ProductPipePrefix) == IntPtr.Zero && HostTest.DuetHostTestStart(ServicePcScreenHost.TestPrefix + "a\\b.") == IntPtr.Zero,
                "the test host to refuse a production or malformed pipe name");
            try { ServicePcScreenHost.Windows(pcScreenHost); Expect(false, "the real desktop service to be unreachable under the harness"); }
            catch (InvalidOperationException) { }
            try { ServicePcScreenHost.Headless(pcScreenHost, ProductPipePrefix, () => true, _ => true); Expect(false, "a headless host to refuse the production pipe namespace"); }
            catch (InvalidOperationException) { }

            lockHost = HostTest.DuetHostTestStart(lockPrefix);
            Expect(lockHost != IntPtr.Zero, "the unprivileged test host to start");
            var stopOnLock = link.Settings.StopOnLock;
            link.Settings.StopOnLock = false;
            var window = new MainWindow(link, features);
            try
            {
                screen.SetEnabled(true);
                Expect(!(await LatestPcState()).ContainsKey("elevated") && !screen.Elevated, "the elevated switch to start off and not be advertised");

                Navigate(window, "PC screen");
                await Task.Yield();
                var toggle = OnPage<ToggleButton>(window, "Elevated");
                var warning = OnPage<FrameworkElement>(window, "ElevatedWarning");
                Expect(toggle.IsEnabled && toggle.IsChecked != true && OnPage<FrameworkElement>(window, "ElevatedRows").Visibility == Visibility.Visible &&
                    warning.Visibility != Visibility.Visible, "the lock screen switch to show off, with no warning");
                toggle.IsChecked = true;
                Click(toggle);
                await Until("the one administrator approval", () => lockApprovals == 1 && !screen.ChangingElevated, 5);
                Expect(screen.Elevated && (await LatestPcState()).Bool("elevated"), "turning the switch on to take one approval and advertise elevated");
                await Until("the always-visible warning", () => warning.Visibility == Visibility.Visible, 5);
                Expect(((System.Windows.Controls.TextBlock)warning).Text == ElevatedWarning, "the warning to carry the agreed words");
                await RenderPages("pcscreen-elevated", "PC screen");

                var launched = HostTest.DuetHostTestLaunched(lockHost);
                using (var stream = await OpenLockCapture(20))
                {
                    var pump = new PcPump(stream);
                    await Until("config, key frame and delta frames", () => pump.After(0).Any(p => p.Flags == PacketFlags.Config) &&
                        pump.After(0).Any(p => p.Flags == PacketFlags.KeyFrame) && pump.After(0).Any(p => p.Flags == PacketFlags.None), 5);
                    var first = pump.After(0);
                    Expect(first[0].Flags == PacketFlags.Config && first[1].Flags == PacketFlags.KeyFrame && first[0].Payload.SequenceEqual(PcConfig) &&
                        first[1].Payload.SequenceEqual(PcIdr), "the service host to open with config and a key frame");
                    Expect(HostTest.DuetHostTestLaunched(lockHost) == launched + 1 && System.Text.RegularExpressions.Regex.Matches(HostTest.Record(lockHost), "^start 1280 720 45 [0-9]+ " + System.Text.RegularExpressions.Regex.Escape(TestDisplay) + " Fake phone$", System.Text.RegularExpressions.RegexOptions.Multiline).Count == 1,
                        "one helper to start with the selected display, size and the phone's name");

                    WritePcFrame(stream, Line(Json.Message("pointer", "action", "down", "button", "left", "x", 2, "y", 0.75)));
                    WritePcFrame(stream, Line(Json.Message("key", "key", "power", "modifiers", new string[0])));
                    WritePcFrame(stream, Line(Json.Message("pointer", "action", "down", "button", "left", "x", 0.25, "y", 0.75)));
                    await WaitRecord("pointer 0.2500 0.7500 1 1 0 0\n");
                    WritePcFrame(stream, Line(Json.Message("key", "key", "a", "modifiers", new[] { "ctrl" })));
                    WritePcFrame(stream, Line(Json.Message("text", "value", "a\u0007b")));
                    WritePcFrame(stream, Line(Json.Message("text", "value", "ok")));
                    WritePcFrame(stream, Line(Json.Message("scroll", "x", 0.5, "y", 0.5, "dx", 0.25, "dy", -0.5)));
                    await WaitRecord("pointer 0.5000 0.5000 0 -1 30 -60\n");
                    var recorded = HostTest.Record(lockHost);
                    Expect(recorded.Contains("key 65 162\n") && recorded.Contains("text ok\n") && !recorded.Contains("2.0000") && !recorded.Contains("key 0") &&
                        !recorded.Contains("\u0007"), "forwarded input to keep Duet's bounds before it reaches the helper");

                    var mark = pump.Count;
                    WritePcFrame(stream, Line(Json.Message("keyframe")));
                    await Until("a config and key frame after a keyframe request", () => pump.After(mark).Any(p => p.Flags == PacketFlags.KeyFrame), 5);
                    WritePcFrame(stream, Line(Json.Message("cursor", "local", true)));
                    await Until("the cursor shape", () => pump.After(mark).Any(p => p.Flags == PacketFlags.CursorShape && p.Payload.SequenceEqual(PcCursor)), 5);
                    await WaitRecord("cursor 1\n");

                    WritePcFrame(stream, Line(Json.Message("sas")));
                    WritePcFrame(stream, Line(Json.Message("sas")));
                    await WaitRecord("sas\n");
                    await Task.Delay(400);
                    Expect(Occurrences(HostTest.Record(lockHost), "sas") == 1, "two Ctrl+Alt+Del requests in a second to reach the service once");
                    await Task.Delay(1000);
                    WritePcFrame(stream, Line(Json.Message("sas")));
                    await Until("a later Ctrl+Alt+Del", () => Occurrences(HostTest.Record(lockHost), "sas") == 2, 5);

                    mark = pump.Count;
                    HostTest.DuetHostTestSwitch(lockHost);
                    await Until("held input released and a new picture after the desktop switch", () => HostTest.Record(lockHost).Contains("release-on-switch\n") &&
                        pump.After(mark).Any(p => p.Flags == PacketFlags.Config && p.Payload[5] == 0x11) &&
                        pump.After(mark).Any(p => p.Flags == PacketFlags.KeyFrame), 5);
                    Expect(screen.Active && pump.EndReason == null, "a desktop switch to keep the session");

                    link.SetDesktopState(true, false);
                    await Task.Delay(800);
                    Expect(screen.Active && pump.EndReason == null && !HostTest.Record(lockHost).Contains("stop\n"), "locking the PC not to end an elevated session");
                    link.SetDesktopState(false, true);
                    await ExpectLockEnd(pump, 20, "locked", "sleep");
                    Expect(HostTest.Record(lockHost).Contains("release\n"), "the end of the session to release held input");
                    link.SetDesktopState(false, false);
                }

                using (var stream = await OpenLockCapture(21))
                {
                    var pump = new PcPump(stream);
                    await Until("the second session's picture", () => pump.After(0).Any(p => p.Flags == PacketFlags.KeyFrame), 5);
                    HostTest.Set(lockHost, true, 0x7FFF);
                    await ExpectLockEnd(pump, 21, "locked", "a console session change");
                    HostTest.Set(lockHost, true, 0);
                }

                launched = HostTest.DuetHostTestLaunched(lockHost);
                foreach (var refusal in new[] { "a caller outside the console session", "a service whose switch is off" })
                {
                    if (refusal.Contains("outside")) HostTest.Set(lockHost, true, 0x7FFF);
                    else HostTest.Set(lockHost, false, 0);
                    var request = refusal.Contains("outside") ? 22 : 23;
                    fakeSession.Write(PcRequest(request));
                    var (client, stream) = await fake.AcceptRawAsync(5);
                    using (client)
                    using (stream)
                    {
                        stream.ReadTimeout = 5000;
                        await ReadPcOpening(stream);
                        WritePcFrame(stream, Line(Json.Message("streamReady")));
                        var pump = new PcPump(stream);
                        await Until("the refusal of " + refusal, () => pump.EndReason != null, 8);
                        Expect(pump.EndReason == "unavailable" && (await PcState(request)).Str("error") == "unavailable" && !pcScreenHost.IndicatorVisible &&
                            HostTest.DuetHostTestLaunched(lockHost) == launched, refusal + " to get no helper and end as unavailable");
                    }
                    HostTest.Set(lockHost, true, 0);
                }

                var before = HostTest.Record(lockHost);
                using (var raw = RawServicePipe())
                {
                    raw.Connect(2000);
                    raw.Write(new byte[] { 2 }, 0, 1);
                    raw.Flush();
                    await Task.Delay(400);
                }
                using (var raw = RawServicePipe())
                {
                    raw.Connect(2000);
                    raw.Write(new byte[] { 9, 2 }, 0, 2);
                    raw.Flush();
                    await Task.Delay(400);
                }
                Expect(HostTest.Record(lockHost) == before && HostTest.DuetHostTestLaunched(lockHost) == launched,
                    "Ctrl+Alt+Del without a viewing session and an unknown request to do nothing");

                toggle.IsChecked = false;
                Click(toggle);
                await Until("the second administrator approval", () => lockApprovals == 2 && !screen.ChangingElevated, 5);
                Expect(!screen.Elevated && !(await LatestPcState()).ContainsKey("elevated"), "turning the switch off to take one approval and stop advertising elevated");
                await Until("the warning to go away", () => warning.Visibility != Visibility.Visible, 5);
                launched = HostTest.DuetHostTestLaunched(lockHost);
                using (var stream = await OpenPcCapture(24))
                {
                    link.SetDesktopState(true, false);
                    await ExpectPcEnd(stream, 24, "locked");
                    link.SetDesktopState(false, false);
                }
                using (var stream = await OpenPcCapture(25))
                {
                    pcScreenHost.SecureDesktop = true;
                    await ExpectPcEnd(stream, 25, "secure-desktop");
                    pcScreenHost.SecureDesktop = false;
                }
                Expect(HostTest.DuetHostTestLaunched(lockHost) == launched, "with the switch off, PC screen to behave as before and never start a helper");
            }
            finally
            {
                window.Close();
                link.Settings.StopOnLock = stopOnLock;
                link.SetDesktopState(false, false);
                screen.SetEnabled(false);
                HostTest.DuetHostTestStop(lockHost);
                lockHost = IntPtr.Zero;
            }
        }

        const string ProductPipePrefix = ServicePcScreenHost.Prefix;
    }
}
