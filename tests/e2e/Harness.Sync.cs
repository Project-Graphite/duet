using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        static Dictionary<string, object> Values(Dictionary<string, object> settings) => (Dictionary<string, object>)settings["values"];

        static List<Dictionary<string, object>> List(Dictionary<string, object> message, string key) =>
            (message.TryGetValue(key, out var list) ? (object[])list : throw new KeyNotFoundException("no " + key + " in " + Json.Write(message))).Cast<Dictionary<string, object>>().ToList();

        Task<Dictionary<string, object>> PcSettings(string what, Func<Dictionary<string, object>, bool> matches) =>
            PcSent("settings with " + what, message => message.Str("t") == "settings" && matches(Values(message)));

        async Task ClipboardModes()
        {
            var file = Path.Combine(Log.DataDir, "settings.json");
            foreach (var old in new[] { true, false })
            {
                File.WriteAllText(file, "{\"ClipboardSync\":" + (old ? "true" : "false") + "}");
                var loaded = Settings.Load();
                ClipboardFeature.Migrate(loaded);
                Expect(loaded.ClipboardMode == (old ? "both" : "off") && loaded.ClipboardSync == null && Settings.Load().ClipboardMode == loaded.ClipboardMode, "ClipboardSync " + old + " migrated to clipboard.mode " + (old ? "both" : "off") + ", got " + loaded.ClipboardMode);
            }
            link.Settings.Save();

            var clipboard = Of<ClipboardFeature>();
            var placed = new List<(string text, bool isPrivate)>();
            var place = clipboard.Place;
            clipboard.Place = (text, isPrivate) =>
            {
                placed.Add((text, isPrivate));
                return true;
            };
            try
            {
                foreach (var mode in new[] { "off", "pcToPhone", "phoneToPc", "both" })
                {
                    var privateAutomatic = mode == "both";
                    var privateManual = !privateAutomatic;
                    fakeSession.Write(Json.Message("setSetting", "id", "clipboard.mode", "value", mode));
                    await PcSettings("clipboard.mode " + mode, changed => changed.Str("clipboard.mode") == mode);
                    clipboard.Copied("auto-" + mode, privateAutomatic);
                    clipboard.Pasted("paste-" + mode, privateManual);
                    var first = await PcSent("a clipboard message in " + mode, message => message.Str("t") == "clipboard");
                    if (mode == "pcToPhone" || mode == "both")
                    {
                        Expect(first.Str("text") == "auto-" + mode && !first.ContainsKey("manual"), "a copy on the PC sent automatically in " + mode + ", got " + Json.Write(first));
                        Expect(first.ContainsKey("private") == privateAutomatic && first.Bool("private") == privateAutomatic, "automatic text carries privacy only when marked, in " + mode);
                        first = await PcSent("the paste clip in " + mode, message => message.Str("t") == "clipboard");
                    }
                    Expect(first.Str("text") == "paste-" + mode && first.Bool("manual"), "only the manual paste clip in " + mode + ", got " + Json.Write(first));
                    Expect(first.ContainsKey("private") == privateManual && first.Bool("private") == privateManual, "manual text carries privacy only when marked, in " + mode);
                    var automatic = Json.Message("clipboard", "text", "phone-auto-" + mode);
                    if (privateAutomatic) automatic["private"] = true;
                    var manual = Json.Message("clipboard", "text", "phone-manual-" + mode, "manual", true);
                    if (privateManual) manual["private"] = true;
                    fakeSession.Write(automatic);
                    fakeSession.Write(manual);
                    await Until("the phone's manual clip in " + mode, () => placed.Contains(("phone-manual-" + mode, privateManual)), 5);
                    if (privateManual && (mode == "off" || mode == "pcToPhone"))
                        Expect(clipboard.ResultLine.EndsWith("Copied to the clipboard."), "private text reports only that it was copied");
                    Expect(placed.Any(clip => clip.text == "phone-auto-" + mode) == (mode == "phoneToPc" || mode == "both"), "an automatic clip from the phone set only when the mode includes phone to PC, in " + mode);
                    Expect(placed.Where(clip => clip.text == "phone-auto-" + mode).All(clip => clip.isPrivate == privateAutomatic), "automatic text is placed with its privacy flag, in " + mode);
                    Expect(clipboard.Status == (mode == "both" ? "Both ways" : mode == "pcToPhone" ? "PC to phone" : mode == "phoneToPc" ? "Phone to PC" : "Off"), "the card status for " + mode + ", got " + clipboard.Status);
                }
                Expect(clipboard.Recent.Select(clip => clip.Text).SequenceEqual(new[] { "phone-manual-both", "paste-both", "phone-auto-phoneToPc", "auto-pcToPhone" }), "the text that crossed, newest first and without private text, got " + string.Join(", ", clipboard.Recent.Select(clip => clip.Text)));
                var window = new MainWindow(link, features);
                try
                {
                    window.Show();
                    Navigate(window, "Phone");
                    Click(Descendants<Button>(OnPage<Panel>(window, "RecentRows")).Last());
                    Expect(placed.Last() == ("auto-pcToPhone", false), "a click on recent text copies it again");
                    SnapshotThemes(window, "clipboard");
                    Click(OnPage<Button>(window, "ClearRecentButton"));
                    Expect(clipboard.Recent.Count == 0 && clipboard.Latest == null && OnPage<Panel>(window, "RecentRows").Children.Count == 0, "Clear empties the list");
                }
                finally
                {
                    Design.Use("system");
                    window.Close();
                }
                fakeSession.Write(Json.Message("setSetting", "id", "clipboard.mode", "value", "sometimes"));
                await PcSettings("clipboard.mode unchanged after bad requests", changed => changed.Str("clipboard.mode") == "both");
            }
            finally
            {
                clipboard.Place = place;
                clipboard.Mode.Set("off");
            }
        }

        async Task FakeSync()
        {
            link.Disconnect();
            link.Reconnect();
            await AcceptFakeReconnect();
            var seen = new Dictionary<string, Dictionary<string, object>>();
            var initialTypes = new[] { "pcInfo", "settings", "pcRingState", "pcStatus" };
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (DateTime.UtcNow < deadline && !initialTypes.All(seen.ContainsKey))
            {
                var message = await fakeSession.ReadAsync(10);
                seen[message.Str("t")] = message;
            }
            Expect(initialTypes.All(seen.ContainsKey), "pcInfo, settings, pcRingState and pcStatus after the welcome");
            var info = seen["pcInfo"];
            Expect(info.Str("name") == Environment.MachineName && info.Str("windows").StartsWith("Windows") && info.Long("uptimeSeconds") > 0 && info.Str("app") == AppInfo.Version, "pcInfo with name, Windows version, uptime and app version, got " + Json.Write(info));
            var status = seen["pcStatus"];
            Expect(status["locked"] is bool && status.Number("idleSeconds", 0, uint.MaxValue).HasValue && status.Int("cpu", 0, 100).HasValue &&
                status.Long("memoryTotal") > 0 && status.Number("memoryUsed", 0, status.Long("memoryTotal")).HasValue &&
                status.Long("diskTotal") > 0 && status.Number("diskFree", 0, status.Long("diskTotal")).HasValue &&
                new[] { "ethernet", "wifi", "none" }.Contains(status.Str("network")), "pcStatus with state and machine statistics after the welcome");
            if (status.TryGetValue("battery", out var battery))
                Expect(battery is Dictionary<string, object> power && power.Int("level", 0, 100).HasValue && power["charging"] is bool, "pcStatus battery with level and charging state");
            var locked = link.DesktopLocked;
            link.SetDesktopState(!locked, false);
            try
            {
                await PcSent("pcStatus after the desktop lock state changes", message => message.Str("t") == "pcStatus" && message.Bool("locked") != locked);
            }
            finally
            {
                link.SetDesktopState(locked, false);
            }
            var values = Values(seen["settings"]);
            Expect(new[] { "link.stopOnLock", "audio.over", "camera.enabled", "camera.facing", "camera.orientation", "camera.quality", "camera.fps", "clipboard.mode", "notifications.mirror", "screen.method", "screen.fps", "screen.quality", "screen.size" }.All(values.ContainsKey) && !values.ContainsKey("audio.silencePhone") && !values.ContainsKey("phone.bankingSafe"),
                "every PC-owned setting and no phone-owned one in settings, got " + Json.Write(values));
            Expect(!seen["pcRingState"].Bool("ringing"), "pcRingState not ringing after the welcome");

            var stopOnLock = link.Settings.StopOnLock;
            var audio = Of<AudioFeature>();
            Expect(audio.SilencePhone.Value == null && !audio.SilencePhone.Changeable, "a phone-owned setting unknown before the phone reports it");
            fakeSession.Write(Json.Message("settings", "values", new Dictionary<string, object> { ["audio.silencePhone"] = true, ["screen.quality"] = "high" }));
            await Until("the phone's value to be kept", () => audio.SilencePhone.Value as bool? == true && audio.SilencePhone.Changeable, 5);
            Expect(link.Settings.ScreenQuality == "balanced", "a PC-owned value in the phone's settings not to change the PC");
            audio.SilencePhone.Set(false);
            await PcSent("setSetting for the phone-owned setting", message => message.Str("t") == "setSetting" && message.Str("id") == "audio.silencePhone" && message["value"] as bool? == false);

            fakeSession.Write(Json.Message("setSetting", "id", "screen.quality", "value", "high"));
            await PcSettings("screen.quality high", changed => changed.Str("screen.quality") == "high");
            Expect(link.Settings.ScreenQuality == "high" && Settings.Load().ScreenQuality == "high", "screen.quality changed from the phone and saved");
            fakeSession.Write(Json.Message("setSetting", "id", "screen.quality", "value", "ultra"));
            fakeSession.Write(Json.Message("setSetting", "id", "screen.fps", "value", 45));
            fakeSession.Write(Json.Message("setSetting", "id", "link.stopOnLock", "value", "yes"));
            fakeSession.Write(Json.Message("setSetting", "id", "audio.silencePhone", "value", true));
            fakeSession.Write(Json.Message("setSetting", "id", "no.such.setting", "value", true));
            fakeSession.Write(Json.Message("setSetting", "id", "screen.fps", "value", 120));
            await PcSettings("screen.fps 120", changed => changed["screen.fps"] as int? == 120);
            Expect(link.Settings.ScreenQuality == "high" && Of<ScreenFeature>().RequestedFps == 120 && link.Settings.StopOnLock == stopOnLock, "invalid, unknown and phone-owned setSetting values ignored, got quality " + link.Settings.ScreenQuality + ", fps " + link.Settings.ScreenFps);
            Of<ScreenFeature>().Quality.Set("balanced");
            await PcSettings("screen.quality balanced after a change on the PC", changed => changed.Str("screen.quality") == "balanced");
            Of<ScreenFeature>().Fps.Set("auto");

            var camera = Of<CameraFeature>();
            fakeSession.Write(Json.Message("setSetting", "id", "camera.facing", "value", "front"));
            await PcSettings("camera.facing front", changed => changed.Str("camera.facing") == "front");
            Expect(link.Settings.CameraFacing == CameraFacing.Front, "the camera facing changed from the phone");
            fakeSession.Write(Json.Message("setSetting", "id", "camera.orientation", "value", "portrait"));
            await PcSettings("camera.orientation portrait", changed => changed.Str("camera.orientation") == "portrait");
            camera.Facing.Set("back");
            camera.Orientation.Set("auto");
            await PcSettings("camera back and auto again", changed => changed.Str("camera.facing") == "back" && changed.Str("camera.orientation") == "auto");

            var ring = Of<RingFeature>();
            await ClipboardModes();
            fakeSession.Write(Json.Message("ringPc"));
            await PcSent("pcRingState ringing", message => message.Str("t") == "pcRingState" && message.Bool("ringing"));
            Expect(ring.PcRinging && ring.Status == "This PC is ringing" && ring.TrayItems().First().Label == "Stop ringing this PC", "the PC ringing with a way to stop it");
            Snapshot((System.Windows.FrameworkElement)new RingWindow("Fake phone", () => { }).Content, "85-ring-window", 320);
            fakeSession.Write(Json.Message("stopRingPc"));
            await PcSent("pcRingState stopped", message => message.Str("t") == "pcRingState" && !message.Bool("ringing"));
            Expect(!ring.PcRinging, "the PC to stop ringing");

            var logFile = Path.Combine(Log.LogsDir, "duet.log");
            fakeSession.Write(Json.Message("lockPc"));
            await Until("the lock request in the log", () => File.ReadAllText(logFile).Contains("lock PC asked by the phone (not locking under the test harness)"), 5);

            fakeSession.Write(Json.Message("phoneInfo", "model", "Fake 9", "manufacturer", "Duet E2E", "android", "16", "securityPatch", "2026-11-01", "app", "1.3.0", "uptimeSeconds", 93784L, "name", "Fake phone",
                "battery", new Dictionary<string, object> { ["level"] = 81, ["charging"] = true, ["temperature"] = 31.5, ["health"] = "unknown" },
                "storage", new Dictionary<string, object> { ["free"] = 64000000000L, ["total"] = 256000000000L },
                "display", new Dictionary<string, object> { ["width"] = 1080, ["height"] = 2400, ["refresh"] = 120 },
                "network", new Dictionary<string, object> { ["type"] = "wifi", ["linkMbps"] = 866 }));
            await Until("the phone info", () => Of<InfoFeature>().Phone?.Str("model") == "Fake 9", 5);
            var window = new MainWindow(link, features);
            try
            {
                Navigate(window, "Phone");
                var shown = Descendants<TextBlock>(CurrentPage(window)).Select(text => text.Text).ToList();
                Expect(new[] { "Device", "Battery and storage", "Display and network", "Fake 9", "81%", "31.5 °C", "64.0 GB free of 256.0 GB", "1080 × 2400", "120 Hz", "866 Mbps", "1 d 2 h", "Wi-Fi" }.All(shown.Contains) && !shown.Contains("Memory") && !shown.Contains("Address") && !shown.Contains("Health"),
                    "the Phone page grouped with unknown fields left out, got " + string.Join(" | ", shown));
                Snapshot(window, "80-phone");
                OpenAbout(window);
                Expect(CurrentPage(window) is SettingsPage && OnPage<TextBlock>(window, "VersionText").Text.StartsWith("Duet "), "the About section inside Settings");
                Snapshot(window, "81-about");
                foreach (var page in new[] { "Screens", "Camera", "Phone" })
                {
                    link.Settings.ClipboardMode = page == "Phone" ? "both" : "off";
                    Navigate(window, page);
                    Snapshot(window, "82-" + page.ToLowerInvariant().Replace(' ', '-'));
                    link.Settings.ClipboardMode = "off";
                }
                await BankingSafe(window);
            }
            finally
            {
                window.Close();
            }
        }

        async Task BankingSafe(MainWindow window)
        {
            fakeSession.Write(Json.Message("settings", "values", new Dictionary<string, object> { ["phone.bankingSafe"] = true }));
            fakeSession.Write(Json.Message("grants", "secureSettings", false, "accessibility", false));
            await Until("Safe for banking apps on and control blocked", () => link.BankingControlBlocked, 5);
            Expect(!link.BankingSafe.Changeable && !link.BankingSafe.Set(false), "the PC cannot turn off Safe for banking apps");
            link.Send(Json.Message("checkGrants"));
            await PcSent("checkGrants after the refused setting change", message =>
            {
                Expect(message.Str("t") != "setSetting" || message.Str("id") != "phone.bankingSafe", "no request to change Safe for banking apps went to the phone");
                return message.Str("t") == "checkGrants";
            });

            Navigate(window, "Phone");
            Expect(Descendants<DockPanel>(CurrentPage(window)).Any(row =>
                row.Children.OfType<TextBlock>().Select(text => text.Text).SequenceEqual(new[] { "On", "Safe for banking apps" })), "the Phone page lists Safe for banking apps as On");

            link.Settings.ClipboardMode = "both";
            try
            {
                await RenderPages("banking", "Phone", "Screens");
                await RenderStates("banking", "Screens");
                Navigate(window, "Phone");
                Expect(OnPage<TextBlock>(window, "ModeNote").Text.Contains("Phone to PC is manual while Safe for banking apps is on: on the phone, select text and choose Copy to PC, or use Send clipboard."), "the Clipboard view explains manual phone-to-PC copying");

                Navigate(window, "Screens");
                Expect(OnPage<TextBlock>(window, "ControlText").Visibility == Visibility.Visible &&
                    OnPage<TextBlock>(window, "ControlText").Text == "Needs Hands-free extras while Safe for banking apps is on.", "the Screen view explains why control needs Hands-free extras");

                fakeSession.Write(Json.Message("settings", "values", new Dictionary<string, object> { ["phone.bankingSafe"] = false }));
                await Until("Safe for banking apps off and the Screen note updated", () => link.BankingSafe.Value as bool? == false &&
                    OnPage<TextBlock>(window, "ControlText").Text.StartsWith("Turn on Duet control"), 5);
                Navigate(window, "Phone");
                Expect(!OnPage<TextBlock>(window, "ModeNote").Text.Contains("Safe for banking apps"), "the Clipboard view restores its usual explanation");
                Navigate(window, "Phone");
                Expect(Descendants<DockPanel>(CurrentPage(window)).Any(row =>
                    row.Children.OfType<TextBlock>().Select(text => text.Text).SequenceEqual(new[] { "Off", "Safe for banking apps" })), "the Phone page lists Safe for banking apps as Off");
            }
            finally
            {
                link.Settings.ClipboardMode = "off";
            }
        }

        async Task SnapshotPhone(string name)
        {
            if (renders == null) return;
            const string devicePath = "/data/local/tmp/duet-page.png";
            Directory.CreateDirectory(renders);
            var path = Path.Combine(renders, name + ".png");
            try
            {
                await Task.Delay(700);
                await phone.ShellAsync("screencap -p " + devicePath);
                await phone.RunAsync("pull " + devicePath + " \"" + path + "\"");
                Expect(File.Exists(path), "the phone picture to be saved");
            }
            finally
            {
                await phone.ShellAsync("rm " + devicePath);
            }
        }
    }
}
