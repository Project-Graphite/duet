using System;
using System.CodeDom.Compiler;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.CSharp;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        sealed class FakeEngine : IDisposable
        {
            const string AdbSource = @"
using System;
using System.IO;
static class Program
{
    static int Main(string[] args)
    {
        string dir = AppDomain.CurrentDomain.BaseDirectory;
        string modeFile = Path.Combine(dir, ""adb-mode.txt"");
        string logFile = Path.Combine(dir, ""adb-log.txt"");
        string connectedFile = Path.Combine(dir, ""adb-connected.txt"");
        string mode = File.Exists(modeFile) ? File.ReadAllText(modeFile).Trim() : ""ok"";
        string port = Environment.GetEnvironmentVariable(""ANDROID_ADB_SERVER_PORT"") ?? """";
        string joined = string.Join("" "", args);
        File.AppendAllText(logFile, port + ""|"" + joined + Environment.NewLine);
        File.AppendAllText(Path.Combine(dir, ""adb-env.txt""), (Environment.GetEnvironmentVariable(""ADB_SERVER_SOCKET"") ?? """") + ""|"" + (Environment.GetEnvironmentVariable(""ADB_MDNS_AUTO_CONNECT"") ?? """") + Environment.NewLine);
        if (args.Length >= 2 && args[0] == ""connect"")
        {
            if (mode == ""unauthorized-connect"")
            {
                Console.WriteLine(""failed to authenticate to "" + args[1]);
                return 0;
            }
            if (mode == ""refused"")
            {
                Console.WriteLine(""cannot connect to "" + args[1]);
                return 1;
            }
            File.WriteAllText(connectedFile, args[1]);
            Console.WriteLine(""connected to "" + args[1]);
            return 0;
        }
        if (args.Length >= 1 && args[0] == ""devices"")
        {
            Console.WriteLine(""List of devices attached"");
            if (File.Exists(connectedFile))
            {
                string serial = File.ReadAllText(connectedFile).Trim();
                if (serial.Length > 0)
                    Console.WriteLine(serial + (mode == ""unauthorized-device"" ? "" unauthorized"" : "" device product:fake model:Fake""));
            }
            return 0;
        }
        if (args.Length >= 2 && args[0] == ""disconnect"")
        {
            if (File.Exists(connectedFile)) File.Delete(connectedFile);
            Console.WriteLine(""disconnected "" + args[1]);
            return 0;
        }
        return 0;
    }
}";

            const string ScrcpySource = @"
using System;
using System.IO;
using System.Threading;
static class Program
{
    static int Main(string[] args)
    {
        string dir = AppDomain.CurrentDomain.BaseDirectory;
        string logFile = Path.Combine(dir, ""scrcpy-log.txt"");
        string runningFile = Path.Combine(dir, ""scrcpy-running.txt"");
        string exitFile = Path.Combine(dir, ""scrcpy-exit.txt"");
        string port = Environment.GetEnvironmentVariable(""ANDROID_ADB_SERVER_PORT"") ?? """";
        File.AppendAllText(logFile, port + ""|"" + string.Join("" "", args) + Environment.NewLine);
        File.WriteAllText(runningFile, ""running"");
        File.WriteAllText(Path.Combine(dir, ""scrcpy-env.txt""), (Environment.GetEnvironmentVariable(""ADB"") ?? """") + ""|"" + (Environment.GetEnvironmentVariable(""ADB_SERVER_SOCKET"") ?? """") + ""|"" + (Environment.GetEnvironmentVariable(""ANDROID_ADB_SERVER_PORT"") ?? """"));
        string app = Array.Find(args, argument => argument.StartsWith(""--start-app=""));
        string ownExitFile = app == null ? exitFile : Path.Combine(dir, ""scrcpy-exit-"" + app.Substring(12) + "".txt"");
        while (!File.Exists(exitFile) && !File.Exists(ownExitFile)) Thread.Sleep(30);
        if (File.Exists(ownExitFile)) exitFile = ownExitFile;
        Thread.Sleep(30);
        string[] lines = File.ReadAllLines(exitFile);
        if (File.Exists(runningFile)) File.Delete(runningFile);
        for (int i = 1; i < lines.Length; i++) Console.Error.WriteLine(lines[i]);
        int code = 0;
        if (lines.Length > 0) int.TryParse(lines[0].Trim(), out code);
        return code;
    }
}";

            readonly string previousDir;
            public readonly string Dir;

            public FakeEngine(string dir)
            {
                Dir = dir;
                Directory.CreateDirectory(dir);
                Compile(AdbSource, Path.Combine(dir, "adb.exe"));
                Compile(ScrcpySource, Path.Combine(dir, "scrcpy.exe"));
                previousDir = Adb.EngineDir;
                Adb.EngineDir = dir;
            }

            public void SetAdbMode(string mode) => File.WriteAllText(Path.Combine(Dir, "adb-mode.txt"), mode);

            public void RequestScrcpyExit(int code = 0, string error = null) =>
                File.WriteAllText(Path.Combine(Dir, "scrcpy-exit.txt"), error == null ? code.ToString() : code + Environment.NewLine + error);

            public void CloseApp(string package, int code = 0, string error = null) =>
                File.WriteAllText(Path.Combine(Dir, "scrcpy-exit-" + package + ".txt"), error == null ? code.ToString() : code + Environment.NewLine + error);

            public void ResetExitSignal()
            {
                var path = Path.Combine(Dir, "scrcpy-exit.txt");
                if (File.Exists(path)) File.Delete(path);
            }

            public string[] AdbCalls()
            {
                var path = Path.Combine(Dir, "adb-log.txt");
                return File.Exists(path) ? File.ReadAllLines(path) : new string[0];
            }

            public string[] ScrcpyCalls()
            {
                var path = Path.Combine(Dir, "scrcpy-log.txt");
                return File.Exists(path) ? File.ReadAllLines(path) : new string[0];
            }

            static void Compile(string source, string output)
            {
                using (var provider = new CSharpCodeProvider())
                {
                    var parameters = new CompilerParameters
                    {
                        GenerateExecutable = true,
                        OutputAssembly = output,
                        CompilerOptions = "/target:exe"
                    };
                    parameters.ReferencedAssemblies.Add("System.dll");
                    var result = provider.CompileAssemblyFromSource(parameters, source);
                    if (result.Errors.HasErrors)
                        throw new InvalidOperationException("fake tool compile failed: " + string.Join("; ", result.Errors.Cast<CompilerError>().Select(error => error.ToString())));
                }
            }

            public void Dispose()
            {
                Adb.EngineDir = previousDir;
                for (var attempt = 0; attempt < 20; attempt++)
                {
                    try
                    {
                        Directory.Delete(Dir, true);
                        return;
                    }
                    catch (IOException)
                    {
                        System.Threading.Thread.Sleep(50);
                    }
                    catch (UnauthorizedAccessException)
                    {
                        System.Threading.Thread.Sleep(50);
                    }
                }
                Directory.Delete(Dir, true);
            }
        }

        async Task FakeWirelessScrcpy()
        {
            var screen = Of<ScreenFeature>();
            var audio = Of<AudioFeature>();
            var window = new MainWindow(link, features);
            using (var engine = new FakeEngine(Path.Combine(Log.DataDir, "fake-engine")))
            {
                try
                {
                    Environment.SetEnvironmentVariable("ADB_SERVER_SOCKET", "tcp:127.0.0.1:1");
                    Environment.SetEnvironmentVariable("ADB", Path.Combine(Log.DataDir, "not-the-bundled-adb.exe"));
                    Navigate(window, "Screens");
                    fakeSession.Write(Grants(false, false, false, false, false));
                    await Until("grants without secureSettings", () => link.Grants != null && !link.Grants.SecureSettings, 5);
                    Expect(!screen.CanUseScrcpy && screen.ScrcpyUnavailableReason == "Needs Hands-free extras.", "scrcpy unavailable without Hands-free extras, got " + screen.ScrcpyUnavailableReason);
                    var methodPanel = OnPage<Panel>(window, "MethodOptions");
                    Expect(!((UIElement)methodPanel.Children[1]).IsEnabled && OnPage<TextBlock>(window, "MethodNote").Visibility == Visibility.Collapsed && Equals(((FrameworkElement)methodPanel.Children[1]).ToolTip, "Needs Hands-free extras."), "scrcpy option disabled with its reason on the option, and no reason line while Duet is chosen and usable");
                    Expect(!screen.Method.Set("scrcpy"), "Method.Set refuses scrcpy without Hands-free extras");
                    fakeSession.Write(Json.Message("setSetting", "id", "screen.method", "value", "scrcpy"));
                    await PcSettings("screen.method still duet after refused setSetting", values => values.Str("screen.method") == "duet");

                    fakeSession.Write(Grants(true, true, true, false, false));
                    fakeSession.Write(Json.Message("settings", "values", new System.Collections.Generic.Dictionary<string, object> { ["phone.bankingSafe"] = true }));
                    await Until("grants with secureSettings", () => screen.CanUseScrcpy, 5);
                    Expect(((UIElement)methodPanel.Children[1]).IsEnabled && OnPage<TextBlock>(window, "MethodNote").Visibility == Visibility.Collapsed, "scrcpy option enabled on Wi-Fi with Hands-free extras");
                    Expect(screen.Method.Set("scrcpy"), "Method.Set accepts scrcpy");
                    Expect(OnPage<UIElement>(window, "DisplayPowerSettings").Visibility == Visibility.Visible, "wireless scrcpy to expose the display toggle");
                    await PcSettings("screen.method scrcpy", values => values.Str("screen.method") == "scrcpy");
                    Expect(Settings.Load().ScreenMethod == "scrcpy", "screen.method persisted to settings.json");
                    Expect(OnPage<TextBlock>(window, "ControlText").Visibility == Visibility.Visible && OnPage<TextBlock>(window, "ControlText").Text == "scrcpy controls the phone without Duet control.", "Control section explains scrcpy without Duet control even when Safe for banking apps is on");

                    string id;
                    screen.Size.Set(1280);
                    screen.Fps.Set(60);
                    screen.Quality.Set("high");
                    engine.SetAdbMode("ok");
                    var adbMark = engine.AdbCalls().Length;
                    var scrcpyMark = engine.ScrcpyCalls().Length;

                    screen.Start();
                    await PcState("screenState", "connecting");
                    id = (await PcSent("wirelessDebugging on", m => m.Str("t") == "wirelessDebugging" && m.Bool("on"))).Str("id");
                    fakeSession.Write(Json.Message("wirelessDebuggingState", "id", id, "on", true, "port", 37123));
                    var onState = await PcState("screenState", "on");
                    Expect(onState.Str("via") == "scrcpy" && screen.Status == "Showing with scrcpy", "Showing with scrcpy status and via:scrcpy, got " + screen.Status + " / " + onState.Str("via"));
                    Expect(engine.AdbCalls().Skip(adbMark).Any(line => line == Adb.ServerPort + "|connect 127.0.0.1:37123"), "adb connect to the phone address and port, got " + string.Join(" ; ", engine.AdbCalls().Skip(adbMark)));
                    await Until("fake scrcpy to log its arguments", () => engine.ScrcpyCalls().Length > scrcpyMark, 5);
                    var scrcpyCall = engine.ScrcpyCalls().Skip(scrcpyMark).Single();
                    Expect(scrcpyCall.StartsWith(Adb.ServerPort + "|") && scrcpyCall.Contains("-s 127.0.0.1:37123") && scrcpyCall.Contains("--video-bit-rate=8000000") && scrcpyCall.Contains("--max-fps=60") && scrcpyCall.Contains("--max-size=1280") && scrcpyCall.Contains("--audio-codec=raw"),
                        "scrcpy launched with serial, mapped screen settings and USB options, got " + scrcpyCall);
                    Expect(scrcpyCall.Contains("--turn-screen-off") && scrcpyCall.Contains("--screen-off-timeout=86400"), "wireless scrcpy to keep the display dark and extend its idle timeout");

                    engine.RequestScrcpyExit(0);
                    await PcSent("wirelessDebugging off after scrcpy window closes", m => m.Str("t") == "wirelessDebugging" && !m.Bool("on"));
                    await PcState("screenState", "idle");
                    await Until("adb disconnect after scrcpy window closes", () => engine.AdbCalls().Skip(adbMark).Any(line => line == Adb.ServerPort + "|disconnect 127.0.0.1:37123"), 5);
                    engine.ResetExitSignal();

                    adbMark = engine.AdbCalls().Length;
                    fakeSession.Write(Json.Message("screenRequest", "on", true));
                    await PcState("screenState", "connecting");
                    id = (await PcSent("wirelessDebugging on from phone request", m => m.Str("t") == "wirelessDebugging" && m.Bool("on"))).Str("id");
                    fakeSession.Write(Json.Message("wirelessDebuggingState", "id", id, "on", true, "port", 37124));
                    await PcState("screenState", "on");
                    link.Settings.StopOnLock = false;
                    PcLocks();
                    await Task.Delay(400);
                    Expect(screen.State == StreamState.On && screen.Via == "scrcpy", "wireless scrcpy keeps running on lock when StopOnLock is off");
                    link.Settings.StopOnLock = true;
                    PcLocks();
                    await PcSent("wirelessDebugging off on PC lock", m => m.Str("t") == "wirelessDebugging" && !m.Bool("on"));
                    await PcState("screenState", "idle");
                    await Until("adb disconnect on PC lock", () => engine.AdbCalls().Skip(adbMark).Any(line => line == Adb.ServerPort + "|disconnect 127.0.0.1:37124"), 5);

                    adbMark = engine.AdbCalls().Length;
                    screen.Start();
                    await PcState("screenState", "connecting");
                    id = (await PcSent("wirelessDebugging on for stop", m => m.Str("t") == "wirelessDebugging" && m.Bool("on"))).Str("id");
                    fakeSession.Write(Json.Message("wirelessDebuggingState", "id", "stale-request", "on", true, "port", 37999));
                    await Task.Delay(300);
                    Expect(screen.State == StreamState.Connecting && !engine.AdbCalls().Any(line => line.Contains("37999")), "a reply with another request id is ignored");
                    fakeSession.Write(Json.Message("wirelessDebuggingState", "id", id, "on", true, "port", 37126));
                    await PcState("screenState", "on");
                    screen.Stop();
                    await PcSent("wirelessDebugging off on Stop", m => m.Str("t") == "wirelessDebugging" && !m.Bool("on"));
                    await PcState("screenState", "idle");
                    await Until("adb disconnect on Stop", () => engine.AdbCalls().Skip(adbMark).Any(line => line == Adb.ServerPort + "|disconnect 127.0.0.1:37126"), 5);

                    screen.Start();
                    await PcState("screenState", "connecting");
                    id = (await PcSent("wirelessDebugging on for network-not-allowed", m => m.Str("t") == "wirelessDebugging" && m.Bool("on"))).Str("id");
                    fakeSession.Write(Json.Message("wirelessDebuggingState", "id", id, "on", false, "error", "network-not-allowed"));
                    await PcState("screenState", "idle", "network-not-allowed");

                    screen.Start();
                    await PcState("screenState", "connecting");
                    id = (await PcSent("wirelessDebugging on for a low port", m => m.Str("t") == "wirelessDebugging" && m.Bool("on"))).Str("id");
                    fakeSession.Write(Json.Message("wirelessDebuggingState", "id", id, "on", true, "port", 80));
                    await PcSent("wirelessDebugging off after a port below 1024", m => m.Str("t") == "wirelessDebugging" && !m.Bool("on"));
                    await PcState("screenState", "idle", "unavailable");
                    Expect(!engine.AdbCalls().Any(line => line.Contains("127.0.0.1:80")), "no adb connect to a port below 1024");

                    screen.Start();
                    await PcState("screenState", "connecting");
                    id = (await PcSent("wirelessDebugging on for needs-extras", m => m.Str("t") == "wirelessDebugging" && m.Bool("on"))).Str("id");
                    fakeSession.Write(Json.Message("wirelessDebuggingState", "id", id, "on", false, "error", "needs-extras"));
                    await PcState("screenState", "idle", "needs-extras");

                    foreach (var mode in new[] { "unauthorized-connect", "unauthorized-device" })
                    {
                        adbMark = engine.AdbCalls().Length;
                        engine.SetAdbMode(mode);
                        screen.Start();
                        await PcState("screenState", "connecting");
                        id = (await PcSent("wirelessDebugging on for " + mode, m => m.Str("t") == "wirelessDebugging" && m.Bool("on"))).Str("id");
                        fakeSession.Write(Json.Message("wirelessDebuggingState", "id", id, "on", true, "port", 37125));
                        await PcSent("wirelessDebugging off after " + mode, m => m.Str("t") == "wirelessDebugging" && !m.Bool("on"));
                        await PcState("screenState", "idle", "not-authorised");
                        Expect(screen.ResultLine != null && screen.ResultLine.Contains("Connect the USB cable once to allow this PC"), "unauthorized message for " + mode + ", got " + screen.ResultLine);
                        await Until("adb disconnect after " + mode, () => engine.AdbCalls().Skip(adbMark).Any(line => line == Adb.ServerPort + "|disconnect 127.0.0.1:37125"), 5);
                    }

                    var stale = (string)null;
                    engine.SetAdbMode("ok");
                    adbMark = engine.AdbCalls().Length;
                    screen.Start();
                    await PcState("screenState", "connecting");
                    stale = (await PcSent("wirelessDebugging on before a cancel", m => m.Str("t") == "wirelessDebugging" && m.Bool("on"))).Str("id");
                    screen.Stop();
                    var off = await PcSent("wirelessDebugging off for the cancelled request", m => m.Str("t") == "wirelessDebugging" && !m.Bool("on"));
                    Expect(off.Str("id") == stale, "the off message carries the id of the request it cancels");
                    await PcState("screenState", "idle");
                    screen.Start();
                    await PcState("screenState", "connecting");
                    id = (await PcSent("wirelessDebugging on for the retry", m => m.Str("t") == "wirelessDebugging" && m.Bool("on"))).Str("id");
                    Expect(id != stale, "a retry gets a new request id");
                    fakeSession.Write(Json.Message("wirelessDebuggingState", "id", stale, "on", true, "port", 37200));
                    await Task.Delay(300);
                    Expect(screen.State == StreamState.Connecting, "the late reply to the cancelled request does not satisfy the retry");
                    fakeSession.Write(Json.Message("wirelessDebuggingState", "id", id, "on", true, "port", 37201));
                    await PcState("screenState", "on");
                    Expect(!engine.AdbCalls().Skip(adbMark).Any(line => line.Contains("37200")) && engine.AdbCalls().Skip(adbMark).Any(line => line == Adb.ServerPort + "|connect 127.0.0.1:37201"), "adb connected only to the retry's port");
                    var adbEnvironment = File.ReadAllLines(Path.Combine(engine.Dir, "adb-env.txt"));
                    Expect(adbEnvironment.Length > 0 && adbEnvironment.All(line => line == "|none"), "adb ran without ADB_SERVER_SOCKET and with mDNS auto-connect off, got " + string.Join(" ; ", adbEnvironment));
                    var scrcpyEnvironment = File.ReadAllText(Path.Combine(engine.Dir, "scrcpy-env.txt")).Trim();
                    Expect(scrcpyEnvironment == Path.Combine(engine.Dir, "adb.exe") + "||" + Adb.ServerPort, "scrcpy was pinned to the bundled adb and Duet's server port, got " + scrcpyEnvironment);
                    screen.Stop();
                    await PcSent("wirelessDebugging off after the retry", m => m.Str("t") == "wirelessDebugging" && !m.Bool("on") && m.Str("id") == id);
                    await PcState("screenState", "idle");
                    engine.ResetExitSignal();

                    screen.Start();
                    await PcState("screenState", "connecting");
                    await PcSent("wirelessDebugging on before the method changes", m => m.Str("t") == "wirelessDebugging" && m.Bool("on"));
                    screen.Method.Set("duet");
                    await PcSent("wirelessDebugging off when the method changes while connecting", m => m.Str("t") == "wirelessDebugging" && !m.Bool("on"));
                    using (await fake.AcceptAsync(10)) { }
                    screen.Stop();
                    await PcState("screenState", "idle");
                    screen.Method.Set("scrcpy");

                    File.WriteAllText(Path.Combine(engine.Dir, "adb-connected.txt"), "USBFAKE01");
                    var usb = Of<ScrcpyFeature>();
                    Expect(screen.ChooseMethod("usb") && screen.UsingUsb && screen.Choice == "usb", "scrcpy (USB) chosen");
                    Expect(screen.MainAction.Label == "Show phone screen" && screen.TrayItems().Single().Label == "Show phone screen" && screen.Quick.Label == "Show phone screen" && usb.MainAction == null && !usb.TrayItems().Any(), "one Show phone screen action while USB is chosen, and none of its own on the USB feature");
                    var usbMark = engine.ScrcpyCalls().Length;
                    screen.MainAction.Run();
                    await Until("scrcpy to run over the USB serial", () => usb.Running && engine.ScrcpyCalls().Skip(usbMark).Any(line => line.Contains("-s USBFAKE01")), 5);
                    Expect(screen.State == StreamState.Idle && screen.Status == "Showing with scrcpy" && screen.MainAction.Label == "Stop phone screen" && ((TextBlock)((ComposedPage)CurrentPage(window)).Hosted<ScreenView>().Resolve("StatusText")).Text == "Showing with scrcpy", "the page status and action to follow the USB mirror");
                    screen.MainAction.Run();
                    await Until("the USB mirror to stop with the page action", () => !usb.Running, 5);
                    Expect(screen.MainAction.Label == "Show phone screen", "Show phone screen again after stopping");
                    engine.ResetExitSignal();

                    File.WriteAllText(Path.Combine(engine.Dir, "adb-connected.txt"), "");
                    usb.RecordPath = Path.Combine(engine.Dir, "never.mp4");
                    usb.Start();
                    await Until("the USB mirror to give up without a cable", () => !usb.Starting, 5);
                    Expect(usb.RecordPath == null, "a recording that never started to be forgotten");
                    File.WriteAllText(Path.Combine(engine.Dir, "adb-connected.txt"), "USBFAKE01");

                    screen.MainAction.Run();
                    await Until("the USB mirror to start again", () => usb.Running, 5);
                    adbMark = engine.AdbCalls().Length;
                    fakeSession.Write(Json.Message("screenRequest", "on", true));
                    await PcState("screenState", "connecting");
                    id = (await PcSent("wirelessDebugging on from the phone's request while USB was chosen", m => m.Str("t") == "wirelessDebugging" && m.Bool("on"))).Str("id");
                    Expect(!screen.UsingUsb && screen.Choice == "scrcpy" && !link.Settings.ScreenUsb && !usb.Running, "a request from the phone to switch the PC off USB to the stored wireless method and stop the USB mirror");
                    engine.ResetExitSignal();
                    fakeSession.Write(Json.Message("wirelessDebuggingState", "id", id, "on", true, "port", 37300));
                    await PcState("screenState", "on");
                    screen.MainAction.Run();
                    await PcSent("wirelessDebugging off after the page action stops the wireless show", m => m.Str("t") == "wirelessDebugging" && !m.Bool("on"));
                    await PcState("screenState", "idle");
                    engine.ResetExitSignal();

                    Expect(audio.Over.Set("scrcpy"), "the audio setting accepts scrcpy");
                    scrcpyMark = engine.ScrcpyCalls().Length;
                    fakeSession.Write(Json.Message("audioRequest", "on", true));
                    await PcState("audioState", "connecting");
                    id = (await PcSent("wirelessDebugging on for audio", m => m.Str("t") == "wirelessDebugging" && m.Bool("on"))).Str("id");
                    fakeSession.Write(Json.Message("wirelessDebuggingState", "id", id, "on", true, "port", 37400));
                    Expect((await PcState("audioState", "on")).Str("via") == "scrcpy", "audio is playing through scrcpy");
                    await Until("fake scrcpy to log audio-only arguments", () => engine.ScrcpyCalls().Length > scrcpyMark, 5);
                    var audioCall = engine.ScrcpyCalls().Skip(scrcpyMark).Single();
                    Expect(audioCall.EndsWith("-s 127.0.0.1:37400 --no-window --no-video --no-control --require-audio --audio-source=output --audio-codec=raw --audio-buffer=50"), "scrcpy started in audio-only mode, got " + audioCall);
                    screen.Start();
                    await PcState("screenState", "idle", "busy");
                    Expect(audio.State == StreamState.On, "the other scrcpy request leaves audio playing");
                    fakeSession.Write(Json.Message("audioRequest", "on", false));
                    await PcSent("wirelessDebugging off after the phone stops audio", m => m.Str("t") == "wirelessDebugging" && !m.Bool("on") && m.Str("id") == id);
                    await PcState("audioState", "idle");
                    await Until("adb disconnect after audio stops", () => engine.AdbCalls().Any(line => line == Adb.ServerPort + "|disconnect 127.0.0.1:37400"), 5);
                }
                finally
                {
                    Environment.SetEnvironmentVariable("ADB_SERVER_SOCKET", null);
                    Environment.SetEnvironmentVariable("ADB", null);
                    audio.Stop();
                    audio.Over.Set("auto");
                    screen.Stop();
                    screen.Method.Set("duet");
                    screen.Size.Set(1920);
                    screen.Quality.Set("balanced");
                    screen.Fps.Set("auto");
                    link.Settings.StopOnLock = true;
                    link.Settings.HandsFreePhones.Remove(FakePhone.Id);
                    link.Settings.Save();
                    screen.ClearResult();
                    fakeSession.Write(Json.Message("settings", "values", new System.Collections.Generic.Dictionary<string, object> { ["phone.bankingSafe"] = false }));
                    await Until("Safe for banking apps back off", () => !(link.BankingSafe.Value as bool? == true), 5);
                    window.Close();
                }
            }
        }
    }
}
