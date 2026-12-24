using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        const string ControlComponent = Phone.Package + "/com.projectgraphite.duet.feature.control.ControlService";
        const string ScreenRequestTitle = "Your PC wants to show your screen";

        static Dictionary<string, object> ScreenParameters() => new Dictionary<string, object> { ["maxSize"] = 1920, ["fps"] = 60, ["bitrate"] = 8000000, ["control"] = true };

        async Task PhoneGrantsDefault()
        {
            var killed = link.Grants?.SecureSettings != false;
            await phone.ShellAsync("pm revoke " + Phone.Package + " android.permission.WRITE_SECURE_SETTINGS");
            await phone.ShellAsync("appops set " + Phone.Package + " PROJECT_MEDIA default");
            await phone.ShellAsync("appops set " + Phone.Package + " SYSTEM_ALERT_WINDOW default");
            if (killed)
            {
                await Task.Delay(4000);
                await phone.LaunchAsync();
                await Until("the PC to be connected after revoking WRITE_SECURE_SETTINGS", () => link.State == LinkState.Connected, 45);
            }
            link.Send(Json.Message("checkGrants"));
            await Until("the phone to report no one-time grants", () => link.Grants != null && !link.Grants.ProjectMedia && !link.Grants.Overlay && !link.Grants.SecureSettings, 10);
        }

        async Task RunSetupGrants()
        {
            foreach (var command in new[] { "appops set " + Phone.Package + " PROJECT_MEDIA allow", "appops set " + Phone.Package + " SYSTEM_ALERT_WINDOW allow", "pm grant " + Phone.Package + " android.permission.WRITE_SECURE_SETTINGS" })
                Expect(await phone.ShellAsync(command) == "", "no output from " + command);
            link.Send(Json.Message("checkGrants"));
            await Until("the phone to report all three grants", () => link.Grants?.Complete == true, 10);
        }

        async Task<string> Focus() => Regex.Match(await phone.ShellAsync("dumpsys window displays"), @"mCurrentFocus=Window\{[^ ]+ [^ ]+ ([^}]+)\}").Groups[1].Value;

        async Task<bool> AppAlive() => (await phone.ShellAsync("pidof " + Phone.Package)).Trim().Length > 0;

        async Task AllowCaptureUnless(Func<bool> started)
        {
            var deadline = DateTime.UtcNow.AddSeconds(20);
            while (!started())
            {
                var button = (await phone.ScreenAsync()).FirstOrDefault(n => n.Text == "Share screen" || n.Text == "Start now" || n.Text == "Start");
                if (button != null)
                {
                    await phone.ShellAsync("input tap " + button.X + " " + button.Y);
                    return;
                }
                if (DateTime.UtcNow > deadline) throw new TimeoutException("waited 20 s for Android's screen-sharing dialog or the stream to start; the phone shows: " + string.Join(" | ", (await phone.ScreenAsync()).Select(n => n.Text)));
                await Task.Delay(500);
            }
        }

        async Task DismissReceivedFileNotifications()
        {
            await phone.ShellAsync("cmd statusbar expand-notifications");
            try
            {
                await Task.Delay(1500);
                for (var attempt = 0; attempt < 5; attempt++)
                {
                    var received = (await phone.ScreenAsync()).FirstOrDefault(n => n.Text.StartsWith("Received duet-e2e-"));
                    if (received == null) break;
                    await phone.ShellAsync("input swipe 150 " + received.Y + " 1050 " + received.Y + " 200");
                    await Task.Delay(1000);
                }
            }
            finally
            {
                await phone.ShellAsync("cmd statusbar collapse");
            }
        }

        async Task PhoneBaseline()
        {
            Of<ScreenFeature>().Stop();
            Of<AudioFeature>().Stop();
            await DismissReceivedFileNotifications();
            await phone.ShellAsync("cmd statusbar collapse");
            await phone.ShellAsync("am force-stop com.android.settings");
            if (link.State == LinkState.Disconnected) link.Reconnect();
            await phone.LaunchAsync();
            await Until("the PC to be connected before the scenario", () => link.State == LinkState.Connected, 45);
            await Until("no mirror window before the scenario", () => MirrorWindows().Length == 0, 5);
        }

        async Task ToBackground()
        {
            await phone.ShellAsync("input keyevent KEYCODE_HOME");
            await Task.Delay(1500);
            for (var wait = 0; wait < 20 && (await phone.ShellAsync("dumpsys activity processes " + Phone.Package)).Contains("cur=TOP"); wait++) await Task.Delay(250);
        }

        async Task WithStream(StreamRecorder recorder, StreamChannel channel, Func<Task> body)
        {
            try
            {
                await body();
            }
            finally
            {
                channel.Close("stopped-on-pc");
                await Until("the stream to end", () => recorder.EndReason != null, 5);
            }
        }

        async Task WithScreen(Func<Task> body)
        {
            var screen = Of<ScreenFeature>();
            try
            {
                await body();
            }
            finally
            {
                screen.Stop();
                await Until("the mirror window to close", () => MirrorWindows().Length == 0 && screen.State == StreamState.Idle, 5);
            }
        }

        bool disclosureAgreed;

        async Task AgreeToDisclosure()
        {
            if (disclosureAgreed) return;
            await phone.ShellAsync("pm grant " + Phone.Package + " android.permission.CAMERA");
            var recorder = new StreamRecorder(dispatcher);
            var channel = link.OpenStream("camera", CameraParameters(), recorder);
            await WithStream(recorder, channel, async () =>
            {
                await Until("the phone to ask for the one-time disclosure or start the stream", () => recorder.PendingReasons.Contains("permission") || recorder.ReadyParameters != null || recorder.EndReason != null, 15);
                if (recorder.PendingReasons.Contains("permission"))
                {
                    await PhoneHome();
                    await phone.TapAsync("Read and agree");
                    await phone.TapAsync("I agree");
                }
                Expect(recorder.EndReason == null, "the stream that asks for the disclosure to stay open, it ended: " + recorder.EndReason);
            });
            disclosureAgreed = true;
        }

        async Task<bool> PhoneDisplayWakeLock() => (await phone.ShellAsync("dumpsys power")).Split('\n')
            .Any(line => line.TrimStart().StartsWith("SCREEN_DIM_WAKE_LOCK") && line.Contains("duet:screen-mirror"));

        async Task PhoneScreenTier0()
        {
            await PhoneGrantsDefault();
            await AgreeToDisclosure();
            await ToBackground();
            var recorder = new StreamRecorder(dispatcher);
            var channel = link.OpenStream("screen", ScreenParameters(), recorder);
            await WithStream(recorder, channel, async () =>
            {
                await Until("the phone to ask for a tap", () => recorder.PendingReasons.Contains("tap") || recorder.EndReason != null, 15);
                await TapNotification(n => n.Text == ScreenRequestTitle, "the screen request notification");
                await Until("the phone to wait for consent", () => recorder.PendingReasons.Contains("consent") || recorder.EndReason != null, 15);
                await AllowCaptureUnless(() => false);
                await Until("the screen stream to be ready", () => recorder.ReadyParameters != null || recorder.EndReason != null, 20);
                Expect(recorder.EndReason == null, "the screen stream to start, it ended: " + recorder.EndReason);
                var ready = recorder.ReadyParameters;
                Expect(recorder.PendingReasons.SequenceEqual(new[] { "tap", "consent" }), "pending tap, then consent, got " + string.Join(", ", recorder.PendingReasons));
                Expect(ready.Str("codec") == "h264" && Math.Max(ready.Int("width") ?? 0, ready.Int("height") ?? 0) <= 1920 && ready.Int("width") > 0 && !ready.Bool("control"), "h264 no larger than 1920 without control, got " + Json.Write(ready));
                await Until("the first key frame", () => Frames(recorder.Packets).Length > 0, 10);
                var first = recorder.Packets;
                Expect(first[0].Flags.HasFlag(PacketFlags.Config) && IsIdr(Frames(first)[0]), "a config packet, then a flagged IDR");
                var size = SpsSize(first[0].Payload);
                Console.WriteLine("  tier 0 screen: " + Json.Write(ready) + ", SPS " + size);
                Expect(size.StartsWith(ready.Int("width") + "x" + ready.Int("height") + " "), "the SPS to encode the ready size");
                var rotation = (await phone.ShellAsync("wm user-rotation")).Trim();
                Expect(Regex.IsMatch(rotation, @"^(free|lock [0-3])$"), "the emulator's rotation mode, got " + rotation);
                try
                {
                    await phone.ShellAsync("am start -W -a android.settings.SETTINGS");
                    await phone.ShellAsync("wm user-rotation lock 1");
                    var rotated = ready.Int("height") + "x" + ready.Int("width") + " ";
                    await Until("a new H.264 configuration and key frame after rotation", () =>
                    {
                        var packets = recorder.Packets;
                        var config = Array.FindIndex(packets, packet => packet.Flags.HasFlag(PacketFlags.Config) && SpsSize(packet.Payload).StartsWith(rotated));
                        return config >= 0 && packets.Skip(config + 1).Any(IsIdr);
                    }, 15);
                }
                finally
                {
                    await phone.ShellAsync("wm user-rotation " + rotation);
                }
            });

            var screen = Of<ScreenFeature>();
            await ToBackground();
            await WithScreen(async () =>
            {
                screen.Start();
                await Until("the screen feature to wait on the phone", () => screen.Waiting != null, 15);
                if (screen.Waiting == "tap") await TapNotification(n => n.Text == ScreenRequestTitle, "the screen request notification");
                await AllowCaptureUnless(() => screen.State == StreamState.On);
                await Until("the screen feature to show the screen", () => screen.State == StreamState.On, 20);
                await Until("frames in the native decoder", () => screen.Latency?.Count >= 10, 10);
                Expect(!screen.Control && MirrorWindows().Length == 1 && !IsWindowVisible(MirrorWindows()[0]), "a hidden mirror window without control");
                Expect(await PhoneDisplayWakeLock(), "the phone to hold a display wake lock while mirroring");
            });
            await WaitForPhoneLog("the phone to release its capture", log => log.Split('\n').Count(line => line.Contains("Screen stream torn down")) >= 2, 10);
            Expect(!await PhoneDisplayWakeLock(), "the phone to release its display wake lock after mirroring");
        }

        async Task PhoneSetup()
        {
            await PhoneGrantsDefault();
            var setup = Of<SetupFeature>();
            var window = new MainWindow(link, features);
            try
            {
                Navigate(window, "Phone");
                await Until("Duet's own adb to see the emulator as the phone on the cable", () => setup.Usb == UsbState.Ready || setup.Usb == UsbState.ToolMissing, 30);
                Expect(setup.Usb == UsbState.Ready, "the emulator to be detected as ready, got " + setup.Usb);
                Click(OnPage<Button>(window, "RunButton"));
                await Until("the setup to finish", () => !setup.Running, 40);
                Expect(setup.Problem == null && link.Grants.Complete, "the setup to finish with all three grants, got " + setup.Problem);
                Snapshot(window, "61-phone-setup-done");
            }
            finally
            {
                window.Close();
            }
        }

        static IntPtr Normalized(NativeRect client, double x, double y) => At((int)(x * client.Right), (int)(y * client.Bottom));

        async Task PhoneScreenTier1()
        {
            if (link.Grants?.Complete != true) await RunSetupGrants();
            await AgreeToDisclosure();
            var screen = Of<ScreenFeature>();
            var frames = new List<long>();
            for (var round = 0; round < 3; round++)
            {
                await ToBackground();
                var waits = new List<string>();
                Action seen = () => { if (screen.Waiting != null) waits.Add(screen.Waiting); };
                screen.Changed += seen;
                var clock = Stopwatch.StartNew();
                await WithScreen(async () =>
                {
                    screen.Start();
                    await Until("the first presented frame", () => screen.Latency?.Count >= 1 || (screen.State == StreamState.Idle && clock.ElapsedMilliseconds > 500), 10);
                    frames.Add(clock.ElapsedMilliseconds);
                    Expect(screen.State == StreamState.On && screen.Control && waits.Count == 0, "a tier 1 screen with control and no pending, got " + screen.State + " " + screen.Error + " control " + screen.Control + " pending [" + string.Join(", ", waits) + "]");
                });
                screen.Changed -= seen;
            }
            Console.WriteLine("  tier 1 (emulator, software encoder): Show screen to the first presented frame " + string.Join(", ", frames) + " ms");
            var deadline = link.BankingSafe.Value as bool? == true ? 10000 : 2000;
            Expect(frames.Max() <= deadline, "the first frame within " + deadline / 1000 + " s of Show screen" + (deadline > 2000 ? " (Safe for banking apps is on: the phone may first unhide its control service, which is documented to take up to 10 s)" : ""));

            for (var round = 1; round <= 2; round++)
            {
                var backToBack = new StreamRecorder(dispatcher);
                var opened = link.OpenStream("screen", ScreenParameters(), backToBack);
                await WithStream(backToBack, opened, () => Until("back-to-back stream " + round + " to be ready", () => backToBack.ReadyParameters != null || backToBack.EndReason != null, 10));
                Expect(backToBack.ReadyParameters?.Bool("control") == true, "back-to-back stream " + round + " to report control:true, got " + (backToBack.ReadyParameters == null ? backToBack.EndReason : Json.Write(backToBack.ReadyParameters)));
            }

            await phone.ShellAsync("am force-stop com.android.settings");
            await phone.ShellAsync("am start -W -f 0x10008000 -a android.settings.SETTINGS");
            await Task.Delay(1500);
            await WithScreen(async () =>
            {
                screen.Start();
                await Until("the screen with control", () => screen.State == StreamState.On && screen.Control, 10);
                await Until("the phone to report its control service on", () => link.Grants?.Accessibility == true, 5);
                await Until("frames in the native decoder", () => screen.Latency?.Count >= 5, 10);
                var window = MirrorWindows().Single();
                var client = Client(window);
                var entry = await phone.WaitForAsync("a Settings entry", n => n.Text == "Network & internet" || n.Text == "Display" || n.Text == "Sound & vibration", 10);
                var size = Regex.Match(await phone.ShellAsync("wm size"), @"(\d+)x(\d+)");
                var tapAt = Normalized(client, entry.X / double.Parse(size.Groups[1].Value), entry.Y / double.Parse(size.Groups[2].Value));
                Post(window, WindowMessage.LeftDown, 1, tapAt);
                Post(window, WindowMessage.LeftUp, 0, tapAt);
                var deadline = DateTime.UtcNow.AddSeconds(10);
                while ((await phone.ScreenAsync()).Any(n => n.Text == entry.Text && Math.Abs(n.Y - entry.Y) < 20))
                {
                    if (DateTime.UtcNow > deadline) throw new ScenarioFailure("expected a click on \"" + entry.Text + "\" in the mirror window to open its page");
                    await Task.Delay(500);
                }
                Console.WriteLine("  control: a click on \"" + entry.Text + "\" opened its page");

                Post(window, WindowMessage.MiddleDown, 0x10, Normalized(client, 0.5, 0.5));
                Post(window, WindowMessage.MiddleUp, 0, Normalized(client, 0.5, 0.5));
                var homeBy = DateTime.UtcNow.AddSeconds(10);
                while (!(await Focus()).Contains("Launcher"))
                {
                    if (DateTime.UtcNow > homeBy) throw new ScenarioFailure("expected a middle-click in the mirror window to go Home, focus " + await Focus());
                    await Task.Delay(300);
                }
                Console.WriteLine("  control: middle-click went Home");

                await phone.ShellAsync("am force-stop com.android.settings");
                await phone.ShellAsync("am start -W -f 0x10008000 -a android.settings.SETTINGS");
                await Task.Delay(1500);
                var search = await phone.WaitForAsync("the Settings search bar", n => n.Text == "Search Settings" || n.Text == "Search settings", 10);
                var searchAt = Normalized(client, search.X / double.Parse(size.Groups[1].Value), search.Y / double.Parse(size.Groups[2].Value));
                Post(window, WindowMessage.LeftDown, 1, searchAt);
                Post(window, WindowMessage.LeftUp, 0, searchAt);
                await Task.Delay(2500);
                for (var wait = 0; wait < 20 && !(await phone.ShellAsync("dumpsys input_method")).Contains("packageName=com.google.android.settings.intelligence"); wait++) await Task.Delay(250);
                foreach (var character in "duet") Post(window, WindowMessage.Char, character, (IntPtr)1);
                await Task.Delay(800);
                Post(window, WindowMessage.KeyDown, 0x08, (IntPtr)1);
                Post(window, WindowMessage.KeyUp, 0x08, (IntPtr)1);
                await phone.WaitForAsync("the search field to read \"due\"", n => n.Text == "due", 10);
                Console.WriteLine("  control: typed \"duet\" then Backspace, the field reads \"due\"");
                await phone.ShellAsync("input keyevent KEYCODE_HOME");
            });
            Expect(!(await phone.ShellAsync("settings get secure enabled_accessibility_services")).Contains(ControlComponent), "Duet's control service switched off after the stream");

            screen.Start();
            await Until("the screen with control before the force-stop", () => screen.State == StreamState.On && screen.Control, 10);
            Expect((await phone.ShellAsync("settings get secure enabled_accessibility_services")).Contains(ControlComponent), "Duet's control service on during the stream");
            await phone.ShellAsync("am force-stop " + Phone.Package);
            await Until("the force-stop to end the screen", () => screen.State == StreamState.Idle && MirrorWindows().Length == 0, 15);
            var afterKill = await phone.ShellAsync("settings get secure enabled_accessibility_services");
            await phone.LaunchAsync();
            await Until("the PC to reconnect after the relaunch", () => link.State == LinkState.Connected, 45);
            await Task.Delay(2000);
            var afterRelaunch = await phone.ShellAsync("settings get secure enabled_accessibility_services");
            Console.WriteLine("  force-stop during a controlled stream: enabled services [" + afterKill.Trim() + "] after the stop, [" + afterRelaunch.Trim() + "] after the relaunch");
            Expect(!afterRelaunch.Contains(ControlComponent), "Duet's control service no longer enabled after a force-stop and relaunch");

            await phone.ShellAsync("logcat -c -b crash");
            var recorder = new StreamRecorder(dispatcher);
            var channel = link.OpenStream("screen", ScreenParameters(), recorder);
            await WithStream(recorder, channel, async () =>
            {
                await Until("the screen stream to be ready", () => recorder.ReadyParameters != null || recorder.EndReason != null, 10);
                Expect(recorder.ReadyParameters?.Bool("control") == true, "a raw stream with control, got " + recorder.EndReason);
                var before = await Focus();
                channel.Send(Json.Message("scroll", "x", 0.5, "y", 0.5, "dx", 0, "dy", -1));
                channel.Send(Json.Message("pointer", "action", "move", "x", 0.5, "y", 0.7));
                channel.Send(Json.Message("pointer", "action", "up", "x", 0.5, "y", 0.7));
                await Task.Delay(5000);
                var crash = (await phone.ShellAsync("logcat -d -b crash")).Split('\n').FirstOrDefault(l => l.Contains("Exception"));
                var packets = recorder.Packets;
                var gaps = packets.Zip(packets.Skip(1), (a, b) => b.ReceivedMs - a.ReceivedMs).DefaultIfEmpty(0).Max();
                Console.WriteLine("  scroll, then move and up with no down: crash " + (crash?.Trim() ?? "none") + ", focus " + before + " -> " + await Focus() + ", stream " + (recorder.EndReason ?? "still open") + ", largest packet gap " + gaps.ToString("0") + " ms over 5 s of a mostly still screen");
                Expect(crash == null && await AppAlive() && recorder.EndReason == null, "a move and up without a down to be ignored without a crash");
                Expect(gaps <= 2000, "no gap above 2 s on a still screen");
            });
        }

        async Task PhoneAudio()
        {
            if (link.Grants?.Complete != true) await RunSetupGrants();
            await AgreeToDisclosure();
            await phone.ShellAsync("pm grant " + Phone.Package + " android.permission.RECORD_AUDIO");
            var recorder = new StreamRecorder(dispatcher);
            var channel = link.OpenStream("audio", new Dictionary<string, object>(), recorder);
            await WithStream(recorder, channel, async () =>
            {
                await Until("the audio stream to be ready", () => recorder.ReadyParameters != null || recorder.EndReason != null, 20);
                Expect(recorder.EndReason == null, "the audio stream to start, it ended: " + recorder.EndReason);
                var ready = recorder.ReadyParameters;
                Expect(ready.Str("codec") == "pcm" && ready.Int("sampleRate") == 48000 && ready.Int("channels") == 2, "pcm 48000/2, got " + Json.Write(ready));
                await Task.Delay(3000);
                var packets = recorder.Packets;
                Console.WriteLine("  phone audio (emulator started with -no-audio): " + packets.Length + " packets in 3 s, sizes " + string.Join("/", packets.Select(p => p.Payload.Length).Distinct()));
                Expect(packets.Length >= 50 && packets.All(p => p.Payload.Length == 1920), "a steady flow of 1,920-byte PCM packets");
            });

            var audio = Of<AudioFeature>();
            var played = new List<long>();
            for (var round = 0; round < 3; round++)
            {
                var clock = Stopwatch.StartNew();
                audio.Start();
                try
                {
                    await Until("the first packet played", () => audio.Latency?.Count >= 1 || audio.Error != null, 15);
                    played.Add(clock.ElapsedMilliseconds);
                    Expect(audio.State == StreamState.On && audio.Via == "wifi", "audio on over Wi-Fi, got " + audio.State + " " + audio.Error);
                    if (round == 0)
                    {
                        await PhoneSharing();
                        await phone.TapScrolledAsync("Phone audio", restore: false);
                        await phone.TapScrolledAsync("Wi-Fi playback volume", restore: false);
                        var controls = (await phone.ScreenAsync()).Where(node => node.Text == "Wi-Fi playback volume").ToArray();
                        Expect(controls.Length == 2, "an accessible slider below the Wi-Fi playback volume label");
                        await phone.ShellAsync("input tap " + controls[1].X + " " + controls[1].Y);
                        await Until("the phone slider to set the PC volume", () => link.Settings.AudioPlaybackVolume >= 45 && link.Settings.AudioPlaybackVolume <= 55, 10);
                        audio.PlaybackVolume.Set(65);
                        await phone.WaitForAsync("the volume set on the PC", node => node.Text == "65%", 10);
                        await phone.ShellAsync("cmd statusbar expand-notifications");
                        try
                        {
                            var notice = await phone.WaitForAsync("Duet's audio notification", node => node.Text.Contains("Playing phone audio on"), 10);
                            if (!(await phone.ScreenAsync()).Any(node => node.Text == "Volume −"))
                                await phone.ShellAsync("input swipe " + notice.X + " " + notice.Y + " " + notice.X + " " + (notice.Y + 280) + " 300");
                            await phone.TapAsync("Volume −");
                            await Until("the notification to lower the PC volume", () => link.Settings.AudioPlaybackVolume == 55, 10);
                            await phone.TapAsync("Volume +");
                            await Until("the notification to raise the PC volume", () => link.Settings.AudioPlaybackVolume == 65, 10);
                        }
                        finally
                        {
                            await phone.ShellAsync("cmd statusbar collapse");
                        }
                        audio.PlaybackVolume.Set(100);
                    }
                    await Task.Delay(2000);
                    Expect(audio.Latency.Value.Count >= 30, "packets reaching the muted player, got " + audio.Latency.Value.Count);
                }
                finally
                {
                    audio.Stop();
                    await Until("the audio to stop", () => audio.State == StreamState.Idle, 5);
                }
                await Task.Delay(1500);
                if (round == 0)
                    Expect(!(await phone.ShellAsync("dumpsys notification --noredact")).Contains("LOWER_PLAYBACK_VOLUME"), "volume controls disappear after playback stops");
            }
            Console.WriteLine("  tier 1 (emulator): Play audio to the first packet played " + string.Join(", ", played) + " ms");

            try
            {
                if (!(await phone.ScreenAsync()).Any(node => node.Text == "Play audio over"))
                    await phone.TapScrolledAsync("More options", restore: false, maxY: 2300);
                if (!(await phone.ScreenAsync()).Any(node => node.Text == "Wi-Fi (scrcpy)"))
                    await phone.TapScrolledAsync("Play audio over", restore: false, maxY: 2300);
                await phone.TapAsync("Wi-Fi (scrcpy)");
                await Until("the Android audio picker to select scrcpy", () => link.Settings.AudioOver == AudioOver.Scrcpy, 10);
                await phone.WaitForAsync("the scrcpy audio setup hint", node => node.Text.StartsWith("Plays without screen sharing."), 10);
                Expect(!(await phone.ScreenAsync()).Any(node => node.Text == "Silence the phone during Wi-Fi playback"), "the capture-only option is hidden with scrcpy");
            }
            finally
            {
                audio.Over.Set("auto");
            }
        }

        async Task PhoneStop()
        {
            if (link.Grants?.Complete != true) await RunSetupGrants();
            await AgreeToDisclosure();
            var screen = Of<ScreenFeature>();
            screen.Start();
            await Until("the screen on", () => screen.State == StreamState.On, 10);
            await phone.LaunchAsync();
            const string TornDown = "Screen stream torn down";
            var tornDown = Regex.Matches(await PhoneLog(), TornDown).Count;
            await PhoneHome();
            await phone.TapScrolledAsync("Stop phone screen");
            await Until("the phone's stop to end the stream", () => screen.State == StreamState.Idle && MirrorWindows().Length == 0, 10);
            await WaitForPhoneLog("the phone to finish tearing the screen stream down", log => Regex.Matches(log, TornDown).Count > tornDown, 10);
            var ended = System.IO.File.ReadAllLines(System.IO.Path.Combine(Log.LogsDir, "duet.log")).Last(line => line.Contains("stream screen ended"));
            Console.WriteLine("  Stop screen on the phone: the PC ended the stream (" + ended.Substring(ended.IndexOf("stream screen ended")) + ")");

            var recorder = new StreamRecorder(dispatcher);
            link.OpenStream("screen", ScreenParameters(), recorder);
            await Until("the screen stream to be ready", () => recorder.ReadyParameters != null || recorder.EndReason != null, 10);
            typeof(PhoneLink).GetMethod("Detach", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(link, new object[] { "harness: session dropped without a disconnect", null });
            var noSession = await RawFirstLine(Json.Write(Json.Message("screen", "pcId", link.PcId, "token", link.Phone.Token, "maxSize", 1920, "fps", 60, "bitrate", 8000000, "control", true)), link.Phone);
            await Until("the session close to end the stream", () => recorder.EndReason != null, 10);
            Console.WriteLine("  session dropped by the PC: the stream ended " + recorder.EndReason + "; a screen first line right after: " + noSession);
            Expect(recorder.EndReason == "session-ended" || recorder.EndReason == "stopped-on-phone", "the stream to end with the session, got " + recorder.EndReason);
            Expect(noSession.Contains("\"no-session\""), "a stream with no session to be rejected as no-session, got " + noSession);
            await Until("the PC to reconnect", () => link.State == LinkState.Connected, 30);

            await PhoneGrantsDefault();
            await phone.ShellAsync("locksettings set-pin 1234");
            try
            {
                await phone.LaunchAsync();
                await Task.Delay(1500);
                recorder = new StreamRecorder(dispatcher);
                var channel = link.OpenStream("screen", ScreenParameters(), recorder);
                await WithStream(recorder, channel, async () =>
                {
                    await AllowCaptureUnless(() => recorder.ReadyParameters != null);
                    await Until("the screen stream to be ready", () => recorder.ReadyParameters != null || recorder.EndReason != null, 20);
                    await phone.ShellAsync("input keyevent KEYCODE_SLEEP");
                    await Until("the lock to end the capture", () => recorder.EndReason != null, 15);
                    Console.WriteLine("  secure lock without the grant: " + recorder.EndReason);
                    Expect(recorder.EndReason == "capture-lost", "capture-lost when the phone locks, got " + recorder.EndReason);
                });
            }
            finally
            {
                await phone.ShellAsync("input keyevent KEYCODE_WAKEUP");
                await phone.ShellAsync("locksettings clear --old 1234");
                await phone.ShellAsync("wm dismiss-keyguard");
            }
        }

        async Task PhoneGrantsScenario()
        {
            Expect(link.Grants != null, "grants after welcome");
            await PhoneGrantsDefault();
            var window = new MainWindow(link, features);
            try
            {
                Navigate(window, "Phone");
                Func<string, string> badge = name => (string)OnPage<ContentControl>(window, name).Content;
                await phone.ShellAsync("appops set " + Phone.Package + " PROJECT_MEDIA allow");
                await Until("a live grants change after PROJECT_MEDIA", () => link.Grants.ProjectMedia && badge("ProjectMediaBadge") == "On", 10);
                await phone.ShellAsync("appops set " + Phone.Package + " SYSTEM_ALERT_WINDOW allow");
                await Until("a live grants change after SYSTEM_ALERT_WINDOW", () => link.Grants.Overlay && badge("OverlayBadge") == "On", 10);
                await phone.ShellAsync("pm grant " + Phone.Package + " android.permission.WRITE_SECURE_SETTINGS");
                link.Send(Json.Message("checkGrants"));
                await Until("secureSettings after checkGrants", () => link.Grants.SecureSettings && badge("SecureSettingsBadge") == "On", 10);
                await Until("the phone to be remembered as set up", () => link.Settings.HandsFreePhones.Contains(link.Phone.Id), 5);
                Snapshot(window, "62-phone-grants-complete");
                PopupsOn(PopupKind.Phone);
                var mark = toasts.Count;
                await phone.ShellAsync("appops set " + Phone.Package + " SYSTEM_ALERT_WINDOW default");
                var reset = await Toasted("An update reset", mark, 10);
                await phone.ShellAsync("appops set " + Phone.Package + " PROJECT_MEDIA default");
                await Task.Delay(2000);
                Expect(toasts.Skip(mark).Count(t => t.Item1.StartsWith("An update reset")) == 1 && reset.Item1.Contains("starting from the background"), "one reset notice naming the overlay grant, got " + string.Join(" | ", toasts.Skip(mark).Select(t => t.Item1)));
                Expect(badge("OverlayBadge") == "Off", "the Setup page to show the reset grant as off");
                Snapshot(window, "63-phone-grants-reset");
            }
            finally
            {
                window.Close();
            }
            await PhoneGrantsDefault();
        }

        async Task PhoneRequests()
        {
            await PhoneGrantsDefault();
            await AgreeToDisclosure();
            var screen = Of<ScreenFeature>();
            var audio = Of<AudioFeature>();
            await phone.ShellAsync("pm grant " + Phone.Package + " android.permission.RECORD_AUDIO");
            try
            {
                await PhoneButtons(screen, audio);
            }
            finally
            {
                screen.Stop();
                audio.Stop();
            }
        }

        async Task PhoneButtons(ScreenFeature screen, AudioFeature audio)
        {
            await PhoneSharing();
            await phone.TapScrolledAsync("Phone screen");
            await phone.TapScrolledAsync("Show phone screen", restore: false);
            await Until("the PC to start the screen for the phone's request", () => screen.State != StreamState.Idle, 10);
            await AllowCaptureUnless(() => screen.State == StreamState.On);
            await Until("the screen on", () => screen.State == StreamState.On, 15);
            await PhoneHome();
            await phone.WaitForAsync("the running row to say the phone screen shows on the PC", n => n.Text.StartsWith("Showing phone screen on "), 10);
            Expect((await phone.ShellAsync("dumpsys notification --noredact")).Contains("Showing phone screen on"), "the connection notification to say the screen shows on the PC");
            await phone.TapAsync("Stop");
            await Until("the PC to stop the screen", () => screen.State == StreamState.Idle, 10);
            await phone.WaitUntilGoneAsync("the running row for the phone screen", n => n.Text.StartsWith("Showing phone screen on "), 10);

            await PhoneSharing();
            await phone.TapScrolledAsync("Phone audio");
            await phone.TapScrolledAsync("Play phone audio", restore: false);
            await Until("the PC to start audio for the phone's request", () => audio.State != StreamState.Idle, 10);
            await AllowCaptureUnless(() => audio.State == StreamState.On);
            await Until("the audio on", () => audio.State == StreamState.On, 15);
            await PhoneHome();
            await phone.WaitForAsync("the running row to say the phone audio plays on the PC", n => n.Text.StartsWith("Playing phone audio on "), 10);
            await phone.TapAsync("Stop");
            await Until("the PC to stop the audio", () => audio.State == StreamState.Idle, 10);
        }
    }
}
