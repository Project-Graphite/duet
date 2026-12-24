using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        static async Task Step(string name, Func<Task<string>> body)
        {
            try
            {
                Console.WriteLine("  STEP " + name + ": " + await body());
            }
            catch (Exception error)
            {
                Console.WriteLine("  STEP " + name + ": FAILED " + (error is ScenarioFailure || error is TimeoutException ? error.Message : error.ToString()));
            }
        }

        static bool IsHome(System.Collections.Generic.List<UiNode> screen) => screen.Any(node => node.Text == "Home") && screen.Any(node => node.Text == "Settings");

        async Task PhoneHome()
        {
            await phone.LaunchAsync();
            for (var back = 0; back < 4 && !IsHome(await phone.ScreenAsync()); back++)
            {
                await phone.ShellAsync("input keyevent KEYCODE_BACK");
                await Task.Delay(700);
                await phone.LaunchAsync();
            }
            await phone.TapAsync("Home");
        }

        async Task PhoneSharing()
        {
            await PhoneHome();
            await phone.TapAsync("Settings");
            await phone.WaitForAsync("the Settings page", node => node.Text == "Permissions", 10);
            await SnapshotPhone("phone-settings");
            await phone.TapAsync("Sharing");
            await SnapshotPhone("phone-sharing");
        }

        async Task PhoneConnection()
        {
            await PhoneHome();
            await phone.TapAsync(Environment.MachineName);
        }

        async Task PhoneCrossCheck()
        {
            await Step("1 connected", async () =>
            {
                await Until("Connected", () => link.State == LinkState.Connected, 20);
                return "agreed: PC state " + LinkText.State(link);
            });

            await Step("2 shared settings", async () =>
            {
                var audio = Of<AudioFeature>();
                await Until("the phone's audio.silencePhone on the PC", () => audio.SilencePhone.Value is bool, 15);
                var silence = (bool)audio.SilencePhone.Value;
                await PhoneSharing();
                const string Mirror = "Show the phone's notifications on the PC";
                const string Silence = "Silence the phone while the PC plays";
                await phone.TapScrolledAsync("Notifications");
                var mirrorOnPhone = await phone.ToggleAsync(Mirror);
                Expect(mirrorOnPhone == link.Settings.MirrorNotifications, "the phone's " + Mirror + " (" + mirrorOnPhone + ") to equal the PC's notifications.mirror (" + link.Settings.MirrorNotifications + ")");
                var mirror = !link.Settings.MirrorNotifications;
                await phone.ToggleAsync(Mirror, mirror);
                await Until("the PC to apply notifications.mirror " + mirror + " from the phone's switch", () => link.Settings.MirrorNotifications == mirror, 10);
                audio.SilencePhone.Set(!silence);
                await Until("the phone to report audio.silencePhone " + !silence, () => audio.SilencePhone.Value as bool? == !silence, 10);
                await phone.ShellAsync("input keyevent KEYCODE_BACK");
                await phone.TapScrolledAsync("Phone audio");
                var silenceOnPhone = await phone.ToggleAsync(Silence);
                Expect(silenceOnPhone == !silence, "the phone's switch to show audio.silencePhone " + !silence + ", shows " + silenceOnPhone);
                Of<NotificationsFeature>().Mirror.Set(!mirror);
                audio.SilencePhone.Set(silence);
                await Until("both back", () => audio.SilencePhone.Value as bool? == silence && link.Settings.MirrorNotifications == !mirror, 10);
                return "agreed: phone showed notifications.mirror " + mirrorOnPhone + " as on the PC; phone switch set it to " + mirror + " on the PC; PC set audio.silencePhone " + !silence + ", phone switch showed " + silenceOnPhone + " and the phone reported it back; both restored";
            });

            await Step("3 phoneInfo and pcInfo", async () =>
            {
                await Until("phoneInfo", () => Of<InfoFeature>().Phone != null, 70);
                var window = new MainWindow(link, features);
                string shown;
                try
                {
                    Navigate(window, "Phone");
                    shown = string.Join(" | ", Descendants<TextBlock>(CurrentPage(window)).Select(text => text.Text));
                }
                finally
                {
                    window.Close();
                }
                var missing = new[] { "Device", "Battery and storage", "Display and network" }.Where(group => !shown.Contains(group)).ToList();
                await PhoneHome();
                await phone.ShellAsync("input swipe 540 1800 540 700 300");
                var facts = await phone.WaitForAsync("whether the PC is in use", node => node.Text == "In use" || node.Text == "Locked" || node.Text.StartsWith("Unlocked, idle "), 15);
                await phone.ShellAsync("input tap " + facts.X + " " + facts.Y);
                await phone.WaitForAsync("the PC page's Name", node => node.Text == "Name", 15);
                await phone.WaitForAsync("the PC page's Windows", node => node.Text == "Windows", 5);
                var pcPage = string.Join(" | ", (await phone.ScreenAsync()).Select(node => node.Text));
                return (missing.Count == 0 ? "agreed" : "mismatch: groups missing " + string.Join(", ", missing)) + "; PC Phone page: " + shown + "; phone PC page: " + pcPage + "; raw phoneInfo: " + Json.Write(Of<InfoFeature>().Phone);
            });

            await Step("6 ring PC from the phone", async () =>
            {
                var ring = Of<RingFeature>();
                await PhoneHome();
                await phone.TapScrolledAsync("Ring PC");
                await Until("the PC to ring", () => ring.PcRinging, 10);
                await Task.Delay(1000);
                await phone.TapScrolledAsync("Stop ringing PC");
                await Until("the PC to stop ringing", () => !ring.PcRinging, 10);
                await Task.Delay(1000);
                await phone.ShellAsync("input swipe 540 1800 540 700 300");
                await phone.WaitForAsync("Ring PC again on the phone", node => node.Text == "Ring PC", 10);
                return "agreed: phone ringPc rang the PC (headless), pcRingState showed Stop ringing PC, stopRingPc stopped it and the phone went back to Ring PC";
            });

            await Step("7 Beacon, with 4 clipboard", async () =>
            {
                var beacon = Of<BeaconFeature>();
                using (var server = new BeaconServer(Environment.GetEnvironmentVariable("BEACON_HOME")))
                {
                    var clipboardResult = "not driven";
                    try
                    {
                        server.Publish(BeaconState(true));
                        beacon.SetEnabled(true);
                        await OpenPhoneAgents();
                        await Until("the phone to watch", () => beacon.Watching, 10);
                        await phone.WaitForAsync("the pending tool request", node => node.Text == "echo ***", 15);
                        var page = string.Join(" | ", (await phone.ScreenAsync()).Select(node => node.Text));

                        var test = "duet-crosscheck-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                        var clipboard = Of<ClipboardFeature>();
                        clipboard.Mode.Set("both");
                        try
                        {
                            await Task.Delay(1500);
                            clipboard.Copied(test);
                            await Task.Delay(1500);
                        }
                        finally
                        {
                            clipboard.Mode.Set("off");
                        }
                        await phone.ShellAsync("input swipe 540 1800 540 900 300");
                        var field = System.Text.RegularExpressions.Regex.Match(await phone.RunAsync("exec-out uiautomator dump /dev/tty"), @"class=""android.widget.EditText""[^>]*bounds=""\[(\d+),(\d+)\]\[(\d+),(\d+)\]""");
                        if (field.Success)
                        {
                            await phone.ShellAsync("input tap " + (int.Parse(field.Groups[1].Value) + int.Parse(field.Groups[3].Value)) / 2 + " " + (int.Parse(field.Groups[2].Value) + int.Parse(field.Groups[4].Value)) / 2);
                            await Task.Delay(700);
                            await phone.ShellAsync("input keyevent 279");
                            await Task.Delay(700);
                            clipboardResult = (await phone.ScreenAsync()).Any(node => node.Text == test) ? "agreed: pasting on the phone gave the PC's test text" : "mismatch: the phone's paste did not show " + test + "; it shows " + string.Join(" | ", (await phone.ScreenAsync()).Select(node => node.Text));
                            await phone.ShellAsync("input keyevent KEYCODE_BACK");
                        }

                        await phone.ShellAsync("input swipe 540 700 540 1800 300");
                        await phone.TapScrolledAsync("Allow");
                        await Until("decide at the fake pipe", () => server.Requests.Any(request => request.Str("op") == "decide"), 10);
                        var decide = server.Requests.First(request => request.Str("op") == "decide");
                        Console.WriteLine("  STEP 4 clipboard: " + clipboardResult);
                        return (Json.Write(decide) == "{\"op\":\"decide\",\"id\":3,\"decision\":{\"type\":\"allow\"}}" ? "agreed" : "mismatch") + ": pipe got " + Json.Write(decide) + "; phone page showed " + page;
                    }
                    finally
                    {
                        beacon.SetEnabled(false);
                    }
                }
            });

            await Step("5 screen", async () =>
            {
                var screen = Of<ScreenFeature>();
                await RunSetupGrants();
                try
                {
                    await PhoneHome();
                    screen.Start();
                    var deadline = DateTime.UtcNow.AddSeconds(30);
                    while (screen.State != StreamState.On && DateTime.UtcNow < deadline)
                    {
                        var agree = (await phone.ScreenAsync()).Where(node => node.Text == "I agree" || node.Text == "Read and agree" || node.Text == "Share screen" || node.Text == "Start now" || node.Text == "Allow").OrderBy(node => node.Y).FirstOrDefault();
                        if (agree != null) await phone.ShellAsync("input tap " + agree.X + " " + agree.Y);
                        await Task.Delay(700);
                    }
                    Expect(screen.State == StreamState.On, "the screen on, state " + screen.State + " " + screen.Error + " waiting " + screen.Waiting + "; the phone shows " + string.Join(" | ", (await phone.ScreenAsync()).Select(node => node.Text)));
                    await Until("frames decoded", () => screen.Latency?.Count > 0, 10);
                    return (screen.DisplayRefresh != null ? "agreed" : "mismatch: streamReady had no displayRefresh") + ": displayRefresh " + screen.DisplayRefresh + ", fps " + screen.ActualFps + ", " + screen.Latency?.Count + " frames decoded; key copy not driven (needs selected text)";
                }
                finally
                {
                    screen.Stop();
                    await PhoneGrantsDefault();
                }
            });
        }
    }
}
