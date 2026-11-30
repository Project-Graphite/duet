using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        const string NoScreenLock = "Set a screen lock on your phone to use PC screen.";
        const string Pin = "1234";

        async Task<string> PhoneLog() => await phone.ShellAsync("logcat -d -s Duet");

        async Task OpenPcScreenViewer()
        {
            await phone.LaunchAsync();
            await phone.TapAsync("PC screen");
        }

        async Task EnterPin()
        {
            await phone.WaitForAsync("the device credential prompt", n => n.Text == "Unlock PC screen" || n.Text == "Confirm your identity.", 15);
            await Task.Delay(1500);
            await phone.ShellAsync("input text " + Pin);
            await phone.ShellAsync("input keyevent KEYCODE_ENTER");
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
            interrupted.DropConnection();
            await Until("a fresh synthetic capture without another unlock", () =>
                pcScreenHost.Encoded != interrupted && screen.State == StreamState.On, 20);
            await WaitForPhoneLog("a decoded frame after reconnecting",
                log => Regex.Matches(log, "PC screen: first frame decoded").Count >= 2, 15);
        }

        async Task PhonePcScreen()
        {
            var screen = Of<PcScreenFeature>();
            pcScreenHost.Synthetic = true;
            pcScreenHost.PhoneName = link.Phone.Name;
            var locked = false;
            try
            {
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
                await RecoverPcScreen(screen);
                await StopPcScreenOnPc(screen);

                var repository = System.IO.Path.GetFullPath(System.IO.Path.Combine(nativeTools, "..", "..", ".."));
                var room = RelayRoom.Control(link.Phone.Token);
                using (var server = new LocalRelay(repository))
                {
                    await phone.RunAsync("reverse tcp:" + server.Port + " tcp:" + server.Port);
                    try
                    {
                        await EnterAway(server, room);
                        await ViewPcScreen(screen, true);
                        var away = pcScreenHost.LastStart;
                        Console.WriteLine("  PC capture over Away: " + away[0] + "x" + away[1] + " at " + away[2] + " fps, " + away[3] + " bit/s");
                        Expect(Math.Max(away[0], away[1]) <= 1280 && away[2] <= 15 && away[3] <= 1500000, "the Away caps of 1280, 15 fps and 1.5 Mbit/s on the PC capture");
                        var decoded = Regex.Match(await PhoneLog(), @"Video decoder configured: \S+ (\d+)x(\d+)");
                        Expect(decoded.Success && Math.Max(int.Parse(decoded.Groups[1].Value), int.Parse(decoded.Groups[2].Value)) <= 1280, "the phone's decoder to be configured for at most 1280 over Away, got " + decoded.Value);
                        await RecoverPcScreen(screen);
                        await StopPcScreenOnPc(screen);
                        await LeaveAway();
                    }
                    finally
                    {
                        link.Away.Set(false);
                        link.RelayAddress.Set(Settings.DefaultRelayUrl);
                        await RestoreLocalRoute();
                        await phone.RunAsync("reverse --remove tcp:" + server.Port);
                    }
                }
            }
            finally
            {
                screen.SetEnabled(false);
                pcScreenHost.Synthetic = false;
                pcScreenHost.PhoneName = "Fake phone";
                pcScreenHost.Encoded = null;
                if (locked) await phone.ShellAsync("locksettings clear --old " + Pin);
            }
            await Until("the PC to reconnect over Wi-Fi", () => link.State == LinkState.Connected, 60);
        }
    }
}
