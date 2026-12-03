using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        const string NoScreenLock = "Set a phone screen lock";
        const string Pin = "1234";

        async Task<string> PhoneLog() => await phone.ShellAsync("logcat -d -s Duet");

        async Task OpenPcScreenViewer()
        {
            await phone.LaunchAsync();
            await phone.TapAsync("PC screen");
        }

        async Task EnterPin()
        {
            await phone.WaitForAsync("the device credential prompt", n => n.Text == "Unlock PC screen" || n.Text == "Confirm your identity", 15);
            await Task.Delay(1500);
            await phone.ShellAsync("input text " + Pin);
            await phone.ShellAsync("input keyevent KEYCODE_ENTER");
        }

        async Task OpenSessionMenu()
        {
            await phone.TapAsync("Open session menu");
            await phone.WaitForAsync("the session menu", n => n.Text == "Input mode", 10);
        }

        async Task DisconnectFromSessionMenu(PcScreenFeature screen)
        {
            await OpenSessionMenu();
            await phone.TapAsync("Disconnect");
            await Until("the PC to be idle after Disconnect", () => screen.State == StreamState.Idle && !pcScreenHost.IndicatorVisible && !pcScreenHost.Sink.Held, 15);
        }

        async Task UseSessionMenu(PcScreenFeature screen)
        {
            await OpenSessionMenu();
            await phone.TapAsync("Display");
            await phone.WaitForAsync("the portrait display in the list", n => n.Text == "1080 × 1920 · Portrait", 10);
            await phone.WaitForAsync("the landscape display in the list", n => n.Text == "2560 × 1440", 10);
            Expect(pcScreenHost.LastStart[0] > pcScreenHost.LastStart[1] * 3 / 2, "one picture to cover both displays side by side, got " + pcScreenHost.LastStart[0] + "x" + pcScreenHost.LastStart[1]);
            var before = pcScreenHost.Encoded;
            await phone.TapAsync("1080 × 1920 · Portrait");
            await phone.WaitUntilGoneAsync("the session menu after going to a display", n => n.Text == "Input mode", 10);
            var taps = pcScreenHost.Sink.Presses;
            await phone.ShellAsync("input tap 540 1200");
            await Until("a tap after going to the portrait display to reach the PC", () => pcScreenHost.Sink.Presses > taps, 10);
            Expect(pcScreenHost.Encoded == before && screen.State == StreamState.On, "going to a display to move the view without restarting the stream");
            Expect(pcScreenHost.Sink.LastX < 1080.0 / 3640 && pcScreenHost.Sink.LastY >= 0.3 && pcScreenHost.Sink.LastY <= 0.7,
                "the tap to land inside the portrait display of the combined picture, got " + pcScreenHost.Sink.LastX.ToString("0.00") + ", " + pcScreenHost.Sink.LastY.ToString("0.00"));

            await OpenSessionMenu();
            await phone.TapAsync("Display");
            var firstFrame = new TaskCompletionSource<bool>();
            pcScreenHost.FirstFrame = firstFrame.Task;
            try
            {
                await phone.TapAsync("Hide Display 1");
                await Until("the PC to stream the portrait display alone", () => pcScreenHost.Encoded != before && pcScreenHost.LastStart[1] > pcScreenHost.LastStart[0] && screen.State == StreamState.On, 30);
                await phone.WaitForAsync("the display switch status", n => n.Text == "Switching display…", 10);
                Expect(!(await phone.ScreenAsync()).Any(n => n.Text.StartsWith("Connecting to ")), "the switch keeps the viewer instead of showing the initial connection card");
            }
            finally
            {
                pcScreenHost.FirstFrame = null;
                firstFrame.SetResult(true);
            }
            await WaitForPhoneLog("a decoded frame of the portrait display", l => System.Text.RegularExpressions.Regex.Matches(l, "PC screen: first frame decoded").Count >= 2, 20);

            await phone.WaitForAsync("the viewer to show the picture with its handle", n => n.Text == "Open session menu", 10);
            var presses = pcScreenHost.Sink.Presses;
            await phone.ShellAsync("input tap 540 1200");
            await Until("a tap on the portrait display to reach the PC", () => pcScreenHost.Sink.Presses > presses, 10);
            Expect(pcScreenHost.Sink.LastX >= 0.3 && pcScreenHost.Sink.LastX <= 0.7 && pcScreenHost.Sink.LastY >= 0.3 && pcScreenHost.Sink.LastY <= 0.7, "the tap on the portrait display to land near its middle");

            var desktop = await phone.WaitForAsync("the desktop viewport", n => n.Text == "Remote desktop", 10);
            await OpenSessionMenu();
            await phone.TapAsync("Fill view");
            await OpenSessionMenu();
            await phone.TapAsync("Fit to screen");
            var bitrate = pcScreenHost.LastStart[3];
            before = pcScreenHost.Encoded;
            await OpenSessionMenu();
            await phone.TapAsync("Quality");
            await phone.TapAsync("Saver");
            await Until("the PC to restart at the Saver bitrate", () => pcScreenHost.Encoded != before && pcScreenHost.LastStart[3] < bitrate && screen.State == StreamState.On, 30);

            await OpenSessionMenu();
            await phone.TapAsync("PC sound");
            await Until("PC sound to stop", () => screen.AudioState != StreamState.On, 15);
            await phone.TapAsync("PC sound");
            await Until("PC sound to start again", () => screen.AudioState == StreamState.On, 15);
            await phone.TapAsync("Keyboard");
            await phone.WaitForAsync("the key strip", n => n.Text == "Esc", 10);
            var withKeyboard = await phone.WaitForAsync("the desktop viewport with the keyboard open", n => n.Text == "Remote desktop", 10);
            Expect(withKeyboard.X == desktop.X && withKeyboard.Y == desktop.Y, "the keyboard leaves the desktop viewport in place");
            var events = pcScreenHost.Sink.Events;
            await phone.TapAsync("Esc");
            await Until("Esc to reach the PC", () => pcScreenHost.Sink.Events > events && pcScreenHost.Sink.LastKey == 0x1B, 10);
            await phone.TapAsync("Hide keyboard");
            await phone.WaitUntilGoneAsync("the key strip", n => n.Text == "Esc", 10);

            await phone.ShellAsync("input keyevent KEYCODE_BACK");
            await phone.WaitForAsync("the session menu opened by Back with nothing open", n => n.Text == "Input mode", 10);
            await phone.ShellAsync("input keyevent KEYCODE_BACK");
            await phone.WaitUntilGoneAsync("the session menu closed by Back", n => n.Text == "Input mode", 10);
            Expect(screen.State == StreamState.On, "Back to leave the viewer running");

            before = pcScreenHost.Encoded;
            await OpenSessionMenu();
            await phone.TapAsync("Display");
            await phone.TapAsync("Show Display 1");
            await Until("the PC to stream both displays again", () => pcScreenHost.Encoded != before && pcScreenHost.LastStart[0] > pcScreenHost.LastStart[1] && screen.State == StreamState.On, 30);
            await phone.WaitUntilGoneAsync("the session menu after showing a display again", n => n.Text == "Input mode", 15);
        }

        async Task<string> WaitForPhoneLog(string what, Func<string, bool> found, int seconds)
        {
            var deadline = DateTime.UtcNow.AddSeconds(seconds);
            while (true)
            {
                var log = await PhoneLog();
                if (found(log)) return log;
                if (DateTime.UtcNow > deadline) throw new TimeoutException("waited " + seconds + " s for the phone log to show " + what);
                await Task.Delay(500);
            }
        }

        async Task ViewPcScreen(PcScreenFeature screen, bool checkInput)
        {
            await phone.ShellAsync("logcat -c");
            await OpenPcScreenViewer();
            await EnterPin();
            await Until("the PC to stream its screen to the phone", () => screen.State == StreamState.On && pcScreenHost.IndicatorVisible, 30);
            var log = await WaitForPhoneLog("the decoder configured and the first decoded frame", l => l.Contains("Video decoder configured: ") && l.Contains("PC screen: first frame decoded"), 20);
            Console.WriteLine("  phone log: " + string.Join(" | ", log.Split('\n').Where(l => l.Contains("Video decoder configured") || l.Contains("first frame decoded")).Select(l => l.Substring(l.IndexOf("Duet")).Trim())));
            await Until("synthetic frames from the native encoder", () => pcScreenHost.Encoded.Frames >= 10, 10);
            Expect(pcScreenHost.Encoded.Result >= 0, "the native encoder to accept every frame, got 0x" + pcScreenHost.Encoded.Result.ToString("X8"));
            await Until("PC sound to run from the synthetic source", () => screen.AudioState == StreamState.On, 15);
            await WaitForPhoneLog("the phone to accept the PC sound stream", l => l.Contains("PC audio started (" + (link.OverAway ? "aac" : "pcm") + ", 48000 Hz, 2 ch)"), 10);
            if (!checkInput) return;
            await phone.ShellAsync("input tap 540 1200");
            await Until("the tap to reach the recording input sink", () => pcScreenHost.Sink.Presses >= 1, 10);
            Console.WriteLine("  tap on the phone at the middle of its screen reached the PC at " + pcScreenHost.Sink.LastX.ToString("0.00") + ", " + pcScreenHost.Sink.LastY.ToString("0.00"));
            Expect(pcScreenHost.Sink.LastX >= 0.3 && pcScreenHost.Sink.LastX <= 0.7 && pcScreenHost.Sink.LastY >= 0.3 && pcScreenHost.Sink.LastY <= 0.7, "the tap to land near the middle of the monitor");
        }

        async Task StopPcScreenOnPc(PcScreenFeature screen)
        {
            screen.StopAction.Run();
            await phone.WaitForAsync("the line saying the PC stopped", n => n.Text == "PC screen stopped on your PC.", 15);
            await Until("the PC to be idle with its input released", () => screen.State == StreamState.Idle && !pcScreenHost.IndicatorVisible && !pcScreenHost.Sink.Held, 10);
            await phone.TapAsync("Close");
        }

        async Task RecoverPcScreen(PcScreenFeature screen)
        {
            var interrupted = pcScreenHost.Encoded;
            var framesBefore = Regex.Matches(await PhoneLog(), "PC screen: first frame decoded").Count;
            interrupted.DropConnection();
            await Until("a fresh synthetic capture without another unlock", () =>
                pcScreenHost.Encoded != interrupted && screen.State == StreamState.On, 20);
            await WaitForPhoneLog("a decoded frame after reconnecting",
                log => Regex.Matches(log, "PC screen: first frame decoded").Count > framesBefore, 15);
        }

        static readonly PcScreenMonitor[] TwoDisplays =
        {
            new PcScreenMonitor { Native = new NativeMedia.DesktopMonitor { Device = TestDisplay, Right = 2560, Bottom = 1440, Refresh = 60, Primary = 1 } },
            new PcScreenMonitor { Native = new NativeMedia.DesktopMonitor { Device = @"\\.\DISPLAY2", Left = -1080, Right = 0, Bottom = 1920, Refresh = 60 } }
        };

        async Task PhonePcScreen()
        {
            var screen = Of<PcScreenFeature>();
            pcScreenHost.Synthetic = true;
            pcScreenHost.PhoneName = link.Phone.Name;
            var locked = false;
            try
            {
                pcScreenHost.Layout = TwoDisplays;
                screen.SetEnabled(true);
                await Until("the PC to allow PC screen", () => screen.Enabled, 5);
                await Task.Delay(3000);

                await OpenPcScreenViewer();
                await phone.WaitForAsync("the screen lock refusal", n => n.Text == NoScreenLock, 15);
                Expect(screen.State == StreamState.Idle && !pcScreenHost.IndicatorVisible, "no session on the PC for a phone without a screen lock");
                await phone.TapAsync("Close");

                Expect((await phone.ShellAsync("locksettings set-pin " + Pin)).Contains("Pin set"), "the emulator to take a PIN");
                locked = true;
                await ViewPcScreen(screen, true);
                var local = pcScreenHost.LastStart;
                Console.WriteLine("  PC capture over Wi-Fi: " + string.Join("x", local.Take(2)) + " at " + local[2] + " fps, " + local[3] + " bit/s");
                await UseSessionMenu(screen);
                await RecoverPcScreen(screen);
                await StopPcScreenOnPc(screen);

                var port = StartPhoneAway();
                try
                {
                    await EnterAway();
                    await ViewPcScreen(screen, true);
                    var away = pcScreenHost.LastStart;
                    Console.WriteLine("  PC capture over Away: " + away[0] + "x" + away[1] + " at " + away[2] + " fps, " + away[3] + " bit/s");
                    Expect(Math.Max(away[0], away[1]) <= 1280 && away[2] <= 30 && away[3] <= 3000000, "the Away caps of 1280, 30 fps and 3 Mbit/s on the PC capture");
                    var decoded = Regex.Match(await PhoneLog(), @"Video decoder configured: \S+ (\d+)x(\d+)");
                    Expect(decoded.Success && Math.Max(int.Parse(decoded.Groups[1].Value), int.Parse(decoded.Groups[2].Value)) <= 1280, "the phone's decoder to be configured for at most 1280 over Away, got " + decoded.Value);
                    await RecoverPcScreen(screen);
                    await DisconnectFromSessionMenu(screen);
                    await ViewPcScreen(screen, false);
                    await StopPcScreenOnPc(screen);
                    await LeaveAway();
                }
                finally
                {
                    StopPhoneAway();
                    await RestoreLocalRoute();
                }
            }
            finally
            {
                screen.SetEnabled(false);
                pcScreenHost.Synthetic = false;
                pcScreenHost.Layout = null;
                pcScreenHost.PhoneName = "Fake phone";
                pcScreenHost.Encoded = null;
                if (locked) await phone.ShellAsync("locksettings clear --old " + Pin);
            }
            await Until("the PC to reconnect over Wi-Fi", () => link.State == LinkState.Connected, 60);
        }
    }
}
