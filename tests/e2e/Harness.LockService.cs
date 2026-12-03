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
        const string ElevatedWarning = "While this is on, another program running under your Windows account, or anyone who controls your paired phone, could use Duet to get administrator rights on this PC. Turn it on only on a PC you trust.";
        string lockPrefix;
        IntPtr lockHost;
        volatile bool lockEnabled;
        volatile int lockApprovals;
        volatile bool lockRunning = true, lockConsole = true;

        IPcScreenHost LockServiceHost()
        {
            lockPrefix = ServicePcScreenHost.TestPrefix + Guid.NewGuid().ToString("N") + ".";
            return ServicePcScreenHost.Headless(pcScreenHost, lockPrefix, () => lockEnabled, on =>
            {
                lockApprovals++;
                lockEnabled = on;
                HostTest.Set(lockHost, on, 0);
                return true;
            }, () => lockRunning, () => lockConsole);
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
            [DllImport("DuetHostTest.dll", CharSet = CharSet.Unicode)]
            public static extern void DuetHostTestDesktop(IntPtr host, string name, int noticeShown);
            [DllImport("DuetHostTest.dll")]
            public static extern int DuetHostTestPointers(IntPtr host);
            [DllImport("DuetHostTest.dll")]
            public static extern void DuetHostTestSwitch(IntPtr host);
            [DllImport("DuetHostTest.dll")]
            public static extern void DuetHostTestHold(IntPtr host, int holding);
            [DllImport("DuetHostTest.dll")]
            public static extern void DuetHostTestClear(IntPtr host);
            [DllImport("DuetHostTest.dll")]
            public static extern int DuetHostTestLaunched(IntPtr host);
            [DllImport("DuetHostTest.dll", CharSet = CharSet.Unicode)]
            static extern int DuetHostTestRecord(IntPtr host, StringBuilder buffer, int capacity);
            [DllImport("DuetHostTest.dll", CharSet = CharSet.Unicode)]
            public static extern int DuetHostCallerAllowed(string image, string installed, uint session, uint console, uint integrity, int appContainer, string userSid, string consoleUserSid);
            [DllImport("DuetHostTest.dll", CharSet = CharSet.Unicode)]
            public static extern int DuetHostDesktopAllowed(string inputDesktop, int noticeShown);
            [DllImport("DuetHostTest.dll", CharSet = CharSet.Unicode)]
            static extern int DuetHostPrintable(string text, StringBuilder buffer, int capacity);
            [DllImport("DuetHostTest.dll")]
            public static extern int DuetHostSasMarkersClear(int touch, int restoreWritten);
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

            public static string Printable(string text)
            {
                var result = new StringBuilder(256);
                DuetHostPrintable(text, result, result.Capacity);
                return result.ToString();
            }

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
            const string user = "S-1-5-21-1-2-3-1001", other = "S-1-5-21-1-2-3-1002";
            bool Caller(string path, string installed, uint session, uint console, uint integrity, bool container, string caller = user, string owner = user) =>
                HostTest.DuetHostCallerAllowed(path, installed, session, console, integrity, container ? 1 : 0, caller, owner) != 0;
            Expect(Caller(image, image, 2, 2, medium, false) && Caller(image.ToLowerInvariant(), image, 2, 2, high, false, user.ToLowerInvariant()),
                "the installed Duet.exe in the console session at medium or high integrity to be allowed");
            Expect(!Caller(@"C:\Users\x\Duet.exe", image, 2, 2, medium, false) && !Caller(@"C:\Program Files\Duet\Other.exe", image, 2, 2, medium, false) &&
                !Caller(@"C:\Program Files\Duet\Duet.exe.exe", image, 2, 2, medium, false) && !Caller("", image, 2, 2, medium, false) &&
                !Caller(null, image, 2, 2, medium, false), "any other image path to be refused");
            Expect(!Caller(image, image, 3, 2, medium, false) && !Caller(image, image, 0, 0, medium, false) &&
                !Caller(image, image, uint.MaxValue, uint.MaxValue, medium, false), "a caller outside the console session, or with no console, to be refused");
            Expect(!Caller(image, image, 2, 2, low, false) && !Caller(image, image, 2, 2, 0, false) && !Caller(image, image, 2, 2, medium, true),
                "low integrity and an app container to be refused");
            Expect(!Caller(image, image, 2, 2, medium, false, other, user) && !Caller(image, image, 2, 2, medium, false, "", user) &&
                !Caller(image, image, 2, 2, medium, false, null, user) && !Caller(image, image, 2, 2, medium, false, user, "") &&
                !Caller(image, image, 2, 2, medium, false, user, null) && !Caller(image, image, 2, 2, medium, false, "", ""),
                "the installed Duet.exe run by any account but the console session's user to be refused");
            Expect(HostTest.DuetHostDesktopAllowed("Default", 0) != 0 && HostTest.DuetHostDesktopAllowed("default", 0) != 0 &&
                HostTest.DuetHostDesktopAllowed("Winlogon", 1) != 0 && HostTest.DuetHostDesktopAllowed("Winlogon", 0) == 0 &&
                HostTest.DuetHostDesktopAllowed("", 0) == 0 && HostTest.DuetHostDesktopAllowed(null, 0) == 0,
                "a desktop other than the normal one to be used only while its notice is shown");
            Expect(HostTest.Printable("Pixel 7") == "Pixel 7" && HostTest.Printable("a\u202Eb") == "a b" && HostTest.Printable("x\u200By\u2066z\u00ADw") == "x y z w" &&
                HostTest.Printable("a\u0007b\u0085c") == "a b c" && HostTest.Printable("Pixel \U0001F4F1") == "Pixel \U0001F4F1" &&
                HostTest.Printable("a\U000E0041b") == "a  b" && HostTest.Printable("\uFEFFname") == " name",
                "the notice to draw a phone name without control, bidirectional and other invisible format characters and keep emoji");
            Expect(HostTest.DuetHostSasMarkersClear(0, 0) != 0 && HostTest.DuetHostSasMarkersClear(1, 1) != 0 && HostTest.DuetHostSasMarkersClear(0, 1) != 0 &&
                HostTest.DuetHostSasMarkersClear(1, 0) == 0, "--disable to keep its records unless the policy was restored or needed no restore");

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

        async Task<SslStream> OpenLockCapture(long request, string[] displays = null)
        {
            HostTest.DuetHostTestClear(lockHost);
            fakeSession.Write(PcRequest(request, true, TestDisplay, displays));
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

        async Task ExpectLockEnd(PcPump pump, long request, string reason, string what, PcPump sound = null, long soundRequest = 0)
        {
            await Until("the end of " + what, () => pump.EndReason != null, 8);
            Expect(pump.EndReason == reason, what + " to end the stream with " + reason + ", got " + pump.EndReason);
            System.Collections.Generic.Dictionary<string, object> state, soundState = null;
            if (sound == null) state = await PcState(request);
            else
            {
                await Until("the end of the sound at " + what, () => sound.EndReason != null, 8);
                (state, soundState) = await BothPcStates(request, soundRequest, "idle");
            }
            Expect(state.Str("error") == reason && !pcScreenHost.IndicatorVisible, what + " to report " + reason + " and remove the indicator");
            Expect(sound == null || sound.EndReason == reason && soundState.Str("error") == reason && pcAudioHost.Capture.Disposed,
                what + " to end the PC sound with " + reason + " and close its capture, got " + sound?.EndReason + " and " + soundState?.Str("error"));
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

        sealed class RawLockSession : IDisposable
        {
            public NamedPipeClientStream Control, Commands, Video;

            public void Dispose()
            {
                Video?.Dispose();
                Commands?.Dispose();
                Control?.Dispose();
            }
        }

        static NamedPipeClientStream RawPipe(string name, PipeAccessRights rights) => new NamedPipeClientStream(".", name, rights,
            PipeOptions.Asynchronous, System.Security.Principal.TokenImpersonationLevel.Identification, HandleInheritability.None);

        static async Task<byte[]> ReadExactly(Stream stream, int size, int seconds)
        {
            var data = new byte[size];
            var reading = Task.Run(async () =>
            {
                for (var read = 0; read < size;)
                {
                    var count = await stream.ReadAsync(data, read, size - read);
                    if (count == 0) throw new EndOfStreamException();
                    read += count;
                }
            });
            if (await Task.WhenAny(reading, Task.Delay(seconds * 1000)) != reading) throw new ScenarioFailure("timed out reading " + size + " bytes from the service");
            await reading;
            return data;
        }

        async Task<RawLockSession> OpenRawLockSession()
        {
            var session = new RawLockSession { Control = RawPipe(lockPrefix + "Host", PipeAccessRights.ReadData | PipeAccessRights.WriteData) };
            try
            {
                session.Control.Connect(2000);
                await session.Control.WriteAsync(new byte[] { 1 }, 0, 1);
                var opened = await ReadExactly(session.Control, 36, 5);
                var name = lockPrefix + "Desktop." + System.Diagnostics.Process.GetCurrentProcess().SessionId + "." + Encoding.ASCII.GetString(opened, 4, 32);
                session.Commands = RawPipe(name, PipeAccessRights.ReadData | PipeAccessRights.WriteData);
                session.Commands.Connect(2000);
                session.Video = RawPipe(name + ".Video", PipeAccessRights.ReadData);
                session.Video.Connect(2000);
                return session;
            }
            catch
            {
                session.Dispose();
                throw;
            }
        }

        static byte[] RawCommand(byte type, Action<BinaryWriter> payload)
        {
            using (var data = new MemoryStream())
            using (var writer = new BinaryWriter(data))
            {
                writer.Write(type);
                writer.Write((ushort)0);
                payload(writer);
                writer.Flush();
                var bytes = data.ToArray();
                BitConverter.GetBytes((ushort)(bytes.Length - 3)).CopyTo(bytes, 1);
                return bytes;
            }
        }

        static void RawFixed(BinaryWriter writer, string value, int length)
        {
            for (var i = 0; i < length; i++) writer.Write(i < value.Length && i < length - 1 ? (ushort)value[i] : (ushort)0);
        }

        byte[] RawStart() => RawCommand(1, writer =>
        {
            writer.Write(1280);
            writer.Write(720);
            writer.Write(45);
            writer.Write(4000000);
            RawFixed(writer, TestDisplay, 32);
            RawFixed(writer, "Raw phone", 64);
        });

        static byte[] RawPointer() => RawCommand(2, writer =>
        {
            writer.Write(0.5);
            writer.Write(0.5);
            writer.Write(0);
            writer.Write(-1);
            writer.Write(0);
            writer.Write(0);
        });

        static Task Flood(Stream pipe, byte[] unit)
        {
            var data = Enumerable.Range(0, 64).SelectMany(_ => unit).ToArray();
            return Task.Run(async () =>
            {
                try { while (true) await pipe.WriteAsync(data, 0, data.Length); }
                catch (Exception error) when (error is IOException || error is ObjectDisposedException || error is OperationCanceledException) { }
            });
        }

        async Task StartRaw(RawLockSession session, int count)
        {
            var start = RawStart();
            await session.Commands.WriteAsync(start, 0, start.Length);
            await Until("the helper to start", () => HostTest.Record(lockHost).Split('\n').Count(line => line.StartsWith("start ")) == count, 5);
            await Task.Delay(150);
        }

        Task Send(Stream pipe, byte value) => pipe.WriteAsync(new[] { value }, 0, 1);

        async Task CheckRawLockSessions()
        {
            HostTest.DuetHostTestClear(lockHost);
            var first = await OpenRawLockSession();
            await Send(first.Control, 2);
            await Task.Delay(300);
            Expect(Occurrences(HostTest.Record(lockHost), "sas") == 0, "Ctrl+Alt+Del before the helper streams to do nothing");
            HostTest.DuetHostTestHold(lockHost, 1);
            await StartRaw(first, 1);
            await Send(first.Control, 2);
            await Task.Delay(300);
            Expect(Occurrences(HostTest.Record(lockHost), "sas") == 0, "Ctrl+Alt+Del before the first picture has been delivered to do nothing");
            HostTest.DuetHostTestHold(lockHost, 0);
            await Task.Delay(300);
            HostTest.DuetHostTestHold(lockHost, 1);
            await Task.Delay(300);
            await Send(first.Control, 2);
            await Task.Delay(300);
            Expect(Occurrences(HostTest.Record(lockHost), "sas") == 0, "Ctrl+Alt+Del to do nothing while the picture is withheld again");
            HostTest.DuetHostTestHold(lockHost, 0);
            await Task.Delay(300);
            await Send(first.Control, 2);
            await Until("Ctrl+Alt+Del once the helper streams", () => Occurrences(HostTest.Record(lockHost), "sas") == 1, 5);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            first.Dispose();
            await WaitRecord("stop\n");
            using (var second = await OpenRawLockSession())
            {
                await StartRaw(second, 2);
                await Send(second.Control, 2);
                var sent = clock.ElapsedMilliseconds;
                await Task.Delay(300);
                Expect(sent < 900 && Occurrences(HostTest.Record(lockHost), "sas") == 1,
                    "the Ctrl+Alt+Del rate limit to survive a reconnect (second request after " + sent + " ms)");
                await Task.Delay((int)Math.Max(0, 1100 - clock.ElapsedMilliseconds));
                await Send(second.Control, 2);
                await Until("Ctrl+Alt+Del a second after the last one", () => Occurrences(HostTest.Record(lockHost), "sas") == 2, 5);
            }
            await Until("the second helper to stop", () => Occurrences(HostTest.Record(lockHost), "stop") == 2, 5);

            HostTest.DuetHostTestClear(lockHost);
            using (var idle = await OpenRawLockSession())
            {
                var waited = System.Diagnostics.Stopwatch.StartNew();
                var closed = Task.Run(async () =>
                {
                    try { await idle.Commands.ReadAsync(new byte[1], 0, 1); }
                    catch (IOException) { }
                });
                await Until("the helper to give up waiting for a start command", () => closed.IsCompleted, 9);
                Expect(waited.ElapsedMilliseconds >= 3000 && !HostTest.Record(lockHost).Contains("start "),
                    "the helper to wait for the start command only for the rest of its five second deadline, took " + waited.ElapsedMilliseconds + " ms");
            }

            HostTest.DuetHostTestClear(lockHost);
            using (var busy = await OpenRawLockSession())
            {
                await StartRaw(busy, 1);
                var flood = Flood(busy.Commands, RawPointer());
                await Until("the flood to be applied", () => HostTest.DuetHostTestPointers(lockHost) > 200, 5);
                HostTest.Set(lockHost, true, 0x7FFF);
                await Until("the session to end under a flood of buffered commands", () => HostTest.Record(lockHost).Contains("stop\n"), 8);
                var applied = HostTest.DuetHostTestPointers(lockHost);
                await Task.Delay(300);
                Expect(HostTest.DuetHostTestPointers(lockHost) == applied, "no command to be applied after the session ended");
                HostTest.Set(lockHost, true, 0);
                await Until("the flooded commands pipe to be dropped", () => flood.IsCompleted, 5);
            }

            HostTest.DuetHostTestClear(lockHost);
            using (var busy = await OpenRawLockSession())
            {
                await StartRaw(busy, 1);
                var flood = Flood(busy.Control, new byte[] { 2 });
                await Until("Ctrl+Alt+Del to reach the service", () => Occurrences(HostTest.Record(lockHost), "sas") >= 1, 5);
                HostTest.Set(lockHost, false, 0);
                await Until("the helper to stop while the control pipe is flooded and the switch goes off", () => HostTest.Record(lockHost).Contains("stop\n"), 8);
                await Until("the flooded control pipe to be dropped", () => flood.IsCompleted, 5);
                HostTest.Set(lockHost, true, 0);
            }
        }

        async Task FakeLockService()
        {
            var screen = Of<PcScreenFeature>();
            HostTest.Load(nativeTools);
            CheckLockServicePolicy();
            Expect(HostTest.DuetHostTestStart(ProductPipePrefix) == IntPtr.Zero && HostTest.DuetHostTestStart(ServicePcScreenHost.TestPrefix + "a\\b.") == IntPtr.Zero,
                "the test host to refuse a production or malformed pipe name");
            try { ServicePcScreenHost.Windows(pcScreenHost); Expect(false, "the real desktop service to be unreachable under the harness"); }
            catch (InvalidOperationException) { }
            try { ServicePcScreenHost.Headless(pcScreenHost, ProductPipePrefix, () => true, _ => true, () => true, () => true); Expect(false, "a headless host to refuse the production pipe namespace"); }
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

                Navigate(window, "Screens");
                await Task.Yield();
                var toggle = OnPage<ToggleButton>(window, "Elevated");
                var warning = OnPage<FrameworkElement>(window, "ElevatedWarning");
                Expect(toggle.IsEnabled && toggle.IsChecked != true && OnPage<FrameworkElement>(window, "ElevatedRows").Visibility == Visibility.Visible &&
                    warning.Visibility != Visibility.Visible, "the lock screen switch to show off, with no warning");
                await RenderPages("pcscreen-elevated-off", "Screens");
                toggle.IsChecked = true;
                Click(toggle);
                await Until("the one administrator approval", () => lockApprovals == 1 && !screen.ChangingElevated, 5);
                Expect(screen.Elevated && (await LatestPcState()).Bool("elevated"), "turning the switch on to take one approval and advertise elevated");
                await Until("the always-visible warning", () => warning.Visibility == Visibility.Visible, 5);
                Expect(((System.Windows.Controls.TextBlock)warning).Text == ElevatedWarning, "the warning to carry the agreed words");
                await RenderPages("pcscreen-elevated", "Screens");
                await RenderStates("pcscreen-elevated", "Screens");

                var launched = HostTest.DuetHostTestLaunched(lockHost);
                using (var stream = await OpenLockCapture(20))
                using (var sound = await OpenPcAudio(100))
                {
                    var pump = new PcPump(stream);
                    var soundPump = new PcPump(sound);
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

                    HostTest.DuetHostTestDesktop(lockHost, "Winlogon", 0);
                    WritePcFrame(stream, Line(Json.Message("pointer", "action", "move", "x", 0.1, "y", 0.1)));
                    WritePcFrame(stream, Line(Json.Message("key", "key", "b", "modifiers", new string[0])));
                    WritePcFrame(stream, Line(Json.Message("text", "value", "zz")));
                    await WaitRecord("refused text\n");
                    recorded = HostTest.Record(lockHost);
                    Expect(recorded.Contains("refused pointer\n") && recorded.Contains("refused key\n") && !recorded.Contains("pointer 0.1000") &&
                        !recorded.Contains("key 66\n") && !recorded.Contains("text zz\n"),
                        "input on a secure desktop to be refused while its notice is not shown");
                    HostTest.DuetHostTestDesktop(lockHost, "Winlogon", 1);
                    await Task.Delay(30);
                    WritePcFrame(stream, Line(Json.Message("pointer", "action", "move", "x", 0.3, "y", 0.3)));
                    await WaitRecord("pointer 0.3000 0.3000 0 -1 0 0\n");
                    HostTest.DuetHostTestDesktop(lockHost, "Winlogon", 0);
                    await Task.Delay(30);
                    WritePcFrame(stream, Line(Json.Message("pointer", "action", "move", "x", 0.4, "y", 0.4)));
                    await Until("the input after the notice was lost to be refused", () => Occurrences(HostTest.Record(lockHost), "refused pointer") == 2, 5);
                    Expect(!HostTest.Record(lockHost).Contains("pointer 0.4000"), "input to stop as soon as the notice is lost");
                    HostTest.DuetHostTestDesktop(lockHost, "Default", 0);
                    await Task.Delay(30);
                    WritePcFrame(stream, Line(Json.Message("pointer", "action", "move", "x", 0.6, "y", 0.6)));
                    await WaitRecord("pointer 0.6000 0.6000 0 -1 0 0\n");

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
                    var soundMark = soundPump.Count;
                    await Task.Delay(500);
                    Expect(screen.AudioState == StreamState.On && soundPump.EndReason == null && soundPump.After(soundMark).Count(p => p.Flags == PacketFlags.None) >= 20,
                        "PC sound to keep flowing while the PC is locked in an elevated session");
                    link.SetDesktopState(false, true);
                    await ExpectLockEnd(pump, 20, "locked", "sleep", soundPump, 100);
                    Expect(HostTest.Record(lockHost).Contains("release\n"), "the end of the session to release held input");
                    link.SetDesktopState(false, false);
                }

                using (var stream = await OpenLockCapture(21))
                using (var sound = await OpenPcAudio(101))
                {
                    var pump = new PcPump(stream);
                    var soundPump = new PcPump(sound);
                    await Until("the second session's picture", () => pump.After(0).Any(p => p.Flags == PacketFlags.KeyFrame), 5);
                    HostTest.Set(lockHost, true, 0x7FFF);
                    await ExpectLockEnd(pump, 21, "locked", "a console session change", soundPump, 101);
                    HostTest.Set(lockHost, true, 0);
                }

                await CheckRawLockSessions();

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

                var rows = OnPage<FrameworkElement>(window, "ElevatedRows");
                screen.SetEnabled(false);
                await Until("the switch and its warning to stay visible with the permission off", () => rows.Visibility == Visibility.Visible &&
                    warning.Visibility == Visibility.Visible && toggle.IsEnabled && toggle.IsChecked == true, 5);
                link.SetDesktopState(true, false);
                screen.SetEnabled(true);
                Expect(((object[])(await LatestPcState())["monitors"]).Length > 0, "the monitor list to be read when the PC was locked before the list was ever filled");
                link.SetDesktopState(false, false);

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
                using (var stream = await OpenPcCapture(26))
                using (var sound = await OpenPcAudio(102))
                {
                    link.SetDesktopState(true, false);
                    await ExpectPcScreenAndAudioEnd(stream, sound, 26, 102, "locked", "locked");
                    link.SetDesktopState(false, false);
                }
                Expect(HostTest.DuetHostTestLaunched(lockHost) == launched, "with the switch off, PC screen to behave as before and never start a helper");

                toggle.IsChecked = true;
                Click(toggle);
                await Until("the third administrator approval", () => lockApprovals == 3 && !screen.ChangingElevated && screen.Elevated, 5);
                launched = HostTest.DuetHostTestLaunched(lockHost);
                var fallbackRequest = 27;
                foreach (var outside in new[] { true, false })
                {
                    lockConsole = !outside;
                    lockRunning = outside;
                    link.SetDesktopState(false, false);
                    var state = await LatestPcState();
                    Expect(screen.Elevated && !state.ContainsKey("elevated"), (outside ? "a Duet.exe outside the console session" : "a service that is not running") +
                        " to behave as with the switch off and not advertise elevated");
                    using (var stream = await OpenPcCapture(fallbackRequest))
                    {
                        link.SetDesktopState(true, false);
                        await ExpectPcEnd(stream, fallbackRequest, "locked");
                        link.SetDesktopState(false, false);
                    }
                    fallbackRequest++;
                }
                lockConsole = lockRunning = true;
                link.SetDesktopState(false, false);
                Expect(HostTest.DuetHostTestLaunched(lockHost) == launched, "a session that cannot use the service to start no helper");

                pcScreenHost.Layout = ThreeDisplays;
                link.SetDesktopState(false, false);
                using (var stream = await OpenLockCapture(29, ThreeDisplays.Take(2).Select(monitor => monitor.Id).ToArray()))
                {
                    var pump = new PcPump(stream);
                    await Until("the picture of two displays", () => pump.After(0).Any(p => p.Flags == PacketFlags.KeyFrame), 5);
                    Expect(System.Text.RegularExpressions.Regex.IsMatch(HostTest.Record(lockHost), "^start 1280 674 45 [0-9]+ " +
                        System.Text.RegularExpressions.Regex.Escape(ThreeDisplays[0].Id + "+" + ThreeDisplays[1].Id) + " Fake phone$", System.Text.RegularExpressions.RegexOptions.Multiline),
                        "the helper to start one capture covering both displays, got " + HostTest.Record(lockHost));
                    fakeSession.Write(PcRequest(29, false));
                    await PcState(29);
                    await WaitRecord("stop\n");
                }
                pcScreenHost.Layout = null;
                link.SetDesktopState(false, false);

                screen.SetEnabled(false);
                await Until("the switch to stay visible with the permission off", () => rows.Visibility == Visibility.Visible && toggle.IsEnabled, 5);
                toggle.IsChecked = false;
                Click(toggle);
                await Until("the fourth administrator approval, with the permission off", () => lockApprovals == 4 && !screen.ChangingElevated, 5);
                Expect(!screen.Elevated && !screen.Enabled, "the switch to turn off while the permission is off");
                await Until("the switch to go away once nothing is enabled", () => rows.Visibility != Visibility.Visible && warning.Visibility != Visibility.Visible, 5);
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
