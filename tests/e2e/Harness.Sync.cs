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

        static Dictionary<string, object> BeaconState(bool waiting) => new Dictionary<string, object>
        {
            ["sessions"] = new object[]
            {
                new Dictionary<string, object> { ["session_id"] = "s1", ["state"] = waiting ? "needs_permission" : "working", ["display_title"] = "Fix the build", ["project"] = "duet", ["activity"] = "Running tests", ["last_message_preview"] = "All green", ["can_wake"] = true, ["overlays"] = new Dictionary<string, object>() }
            },
            ["ended_count"] = 0,
            ["pending"] = !waiting ? new object[0] : new object[]
            {
                new Dictionary<string, object> { ["id"] = 3, ["session_id"] = "s1", ["tool_name"] = "Bash", ["tool_input"] = new Dictionary<string, object> { ["command"] = "echo raw-secret" }, ["kind"] = "tool", ["preview"] = "echo ***", ["cwd"] = @"C:\work", ["expires_ms"] = 1795000000000L },
                new Dictionary<string, object>
                {
                    ["id"] = 4, ["session_id"] = "s1", ["tool_name"] = "AskUserQuestion", ["kind"] = "question", ["preview"] = "Proceed?", ["expires_ms"] = 1795000000000L,
                    ["tool_input"] = new Dictionary<string, object>
                    {
                        ["questions"] = new object[]
                        {
                            new Dictionary<string, object> { ["question"] = "Proceed?", ["header"] = "Go", ["multiSelect"] = false, ["options"] = new object[] { new Dictionary<string, object> { ["label"] = "Yes", ["description"] = "Carry on" }, new Dictionary<string, object> { ["label"] = "No", ["description"] = "Stop here" } } }
                        }
                    }
                }
            },
            ["resolved"] = new object[0]
        };

        Task<Dictionary<string, object>> BeaconResult(int request) => PcSent("beaconResult " + request, message => message.Str("t") == "beaconResult" && message.Int("request") == request);

        static Dictionary<string, object> MixedBeaconState()
        {
            var state = BeaconState(true);
            state["sessions"] = ((object[])state["sessions"]).Concat(new object[]
            {
                new Dictionary<string, object> { ["session_id"] = "codex:current", ["provider"] = "codex", ["state"] = "working", ["display_title"] = "Review queue", ["model"] = "GPT-5", ["tasks_created"] = 3, ["tasks_completed"] = 1, ["in_view"] = true },
                new Dictionary<string, object> { ["session_id"] = "agent:cursor:past", ["provider"] = "external", ["state"] = "ended", ["display_title"] = "Draft update" },
                new Dictionary<string, object> { ["session_id"] = "copilot:hidden", ["provider"] = "copilot", ["state"] = "done", ["display_title"] = "Hidden job", ["dismissed"] = true }
            }).ToArray();
            return state;
        }

        static Dictionary<string, object> PhoneBeaconState()
        {
            var state = MixedBeaconState();
            var pending = (object[])state["pending"];
            var question = List((Dictionary<string, object>)((Dictionary<string, object>)pending[1])["tool_input"], "questions").Single();
            question["question"] = "Proceed with `build`?";
            List(question, "options")[0]["label"] = "**Yes**";
            state["pending"] = pending.Concat(new object[]
            {
                new Dictionary<string, object> { ["id"] = 5, ["session_id"] = "s1", ["kind"] = "plan", ["plan"] = "# Deployment plan\n\n- **Build** the app\n- Review `output.log`" }
            }).ToArray();
            return state;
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

        async Task PhoneBeacon()
        {
            var beacon = Of<BeaconFeature>();
            using (var server = new BeaconServer(Environment.GetEnvironmentVariable("BEACON_HOME")))
            {
                server.Publish(PhoneBeaconState());
                beacon.SetEnabled(true);
                try
                {
                    await OpenPhoneAgents();
                    await phone.WaitForAsync("the request group", node => node.Text == "Needs you", 15);
                    await phone.WaitForAsync("the formatted question", node => node.Text == "Proceed with build?", 10);
                    await phone.TapScrolledAsync("Yes");
                    await phone.TapScrolledAsync("Send answer");
                    await Until("the original formatted answer reaching Beacon", () => server.Requests.Any(request =>
                        request.Str("op") == "decide" && Json.Write(request).Contains("\"Proceed with `build`?\":\"**Yes**\"")), 10);
                    await SnapshotPhone("agents-list");
                    await phone.TapScrolledAsync("Read the whole plan");
                    await phone.WaitForAsync("the rendered plan heading", node => node.Text == "Deployment plan", 10);
                    var plan = await phone.ScreenAsync();
                    Expect(plan.Any(node => node.Text == "Build the app") && plan.Any(node => node.Text == "Review output.log") && !plan.Any(node => node.Text.Contains("`")), "the plan's list with its formatting, got " + string.Join(" | ", plan.Select(node => node.Text)));
                    await SnapshotPhone("agents-plan");
                    await phone.ShellAsync("input keyevent KEYCODE_BACK");
                    await phone.TapScrolledAsync("Review queue");
                    await phone.WaitForAsync("Codex session metadata", node => node.Text.Contains("Codex") && node.Text.Contains("GPT-5"), 15);
                    await phone.WaitForAsync("the detail from the Windows bridge", node => node.Text == "Run tests", 15);
                    await phone.TapAsync("About this session");
                    await phone.WaitForAsync("an open task", node => node.Text.Contains("Check the build"), 10);
                    await SnapshotPhone("agents-detail");
                    Expect(!(await phone.ScreenAsync()).Any(node => node.Text == "Send" || node.Text.StartsWith("Reply to ")), "an observer-only session has no composer");
                    Expect(server.Requests.Any(request => request.Str("op") == "detail" && request.Str("session_id") == "codex:current"), "the provider-prefixed ID to reach Beacon intact");
                }
                finally
                {
                    beacon.SetEnabled(false);
                }
            }
        }

        async Task AgentsKnowWhoIsAtThePc(BeaconServer server)
        {
            var idle = PcInput.Idle;
            var locked = link.DesktopLocked;
            Func<string, bool, Task> told = (what, atPc) => PcSent(what, message => message.Str("t") == "beacon" && List(message, "sessions").Any(session => session.Str("id") == "s1" && session.Bool("atPc") == atPc));
            Action<string, int> publish = (state, minutesAgo) =>
            {
                var snapshot = BeaconState(state == "needs_permission");
                var session = List(snapshot, "sessions").Single();
                session["state"] = state;
                session["turn_ended_ms"] = DateTimeOffset.UtcNow.AddMinutes(-minutesAgo).ToUnixTimeMilliseconds();
                server.Publish(snapshot);
            };
            try
            {
                link.SetDesktopState(false, false);
                PcInput.Idle = () => TimeSpan.Zero;
                publish("needs_permission", 30);
                await told("a request while the PC is in use", true);
                PcInput.Idle = () => TimeSpan.FromMinutes(3);
                await told("the request once nobody is at the PC", false);
                publish("done", 4);
                await told("a turn that ended before the PC was last used", true);
                publish("done", 1);
                await told("a turn that ended after the PC was last used", false);
                PcInput.Idle = () => TimeSpan.Zero;
                await told("the ended turn once the PC is in use again", true);
                link.SetDesktopState(true, false);
                publish("needs_permission", 30);
                await told("a request while the PC is locked", false);
            }
            finally
            {
                PcInput.Idle = idle;
                link.SetDesktopState(locked, false);
            }
        }

        async Task FakeBeacon()
        {
            var beacon = Of<BeaconFeature>();
            fakeSession.Write(Json.Message("beaconWatch", "on", true));
            var off = await PcSent("beacon while off", message => message.Str("t") == "beacon");
            Expect(!off.Bool("available") && off.Str("reason") == "off" && !off.ContainsKey("sessions"), "available:false with reason off while the extension is off, got " + Json.Write(off));
            fakeSession.Write(Json.Message("beaconDecide", "request", 1, "id", 3, "decision", "allow"));
            Expect((await BeaconResult(1)).Str("error") == "off", "a decision refused while the extension is off");

            using (var server = new BeaconServer(Environment.GetEnvironmentVariable("BEACON_HOME")))
            {
                server.Publish(BeaconState(true));
                beacon.SetEnabled(true);
                var relayed = await PcSent("beacon with two pending requests", message => message.Str("t") == "beacon" && message.Bool("available") && List(message, "pending").Count == 2);
                var pending = List(relayed, "pending");
                var session = List(relayed, "sessions").Single();
                var question = List(pending[1], "questions").Single();
                Expect(session.Str("id") == "s1" && session.Str("title") == "Fix the build" && session.Str("lastMessage") == "All green" && session.Bool("canWake") && !session.ContainsKey("inView"), "the session reduced to the phone's fields, got " + Json.Write(session));
                Expect(pending[0].Long("id") == 3 && pending[0].Str("tool") == "Bash" && pending[0].Str("preview") == "echo ***" && pending[0].Str("kind") == "tool" && !pending[0].ContainsKey("questions"), "the tool request with its masked preview, got " + Json.Write(pending[0]));
                Expect(question.Str("question") == "Proceed?" && ((object[])question["options"]).SequenceEqual(new object[] { "Yes", "No" }) && !question.Bool("multi"), "the question with its options, got " + Json.Write(question));
                Expect(!Json.Write(relayed).Contains("raw-secret") && !Json.Write(relayed).Contains("tool_input"), "the raw tool input kept on the PC");
                await Until("one subscribed connection", () => server.Subscribers == 1, 5);

                fakeSession.Write(Json.Message("beaconDecide", "request", 7, "id", 3, "decision", "allow"));
                Expect((await BeaconResult(7)).Bool("ok"), "allow from the phone to succeed");
                fakeSession.Write(Json.Message("beaconDecide", "request", 8, "id", 4, "decision", "answer", "answers", new Dictionary<string, object> { ["Proceed?"] = "Yes" }));
                Expect((await BeaconResult(8)).Bool("ok"), "an answer from the phone to succeed");
                fakeSession.Write(Json.Message("beaconPrompt", "request", 9, "sessionId", "s1", "text", "e2e prompt words"));
                Expect((await BeaconResult(9)).Bool("ok"), "a prompt from the phone to be queued");
                fakeSession.Write(Json.Message("beaconDetail", "request", 10, "sessionId", "s1"));
                var detail = await BeaconResult(10);
                var step = List(detail, "steps").Single();
                Expect(detail.Bool("ok") && detail.Str("lastMessage") == "Done" && step.Str("label") == "Run tests" && step.Long("durationMs") == 1200, "the detail reduced to last message and steps, got " + Json.Write(detail));
                Expect(List(detail, "tasks").Count == 3 && List(detail, "tasks")[0].Bool("done"), "Beacon's task list and completion state to reach the phone");
                fakeSession.Write(Json.Message("beaconAck", "sessionId", "s1"));
                await Until("five requests at the pipe", () => server.Requests.Count == 5, 5);
                var requests = server.Requests.ToList();
                Expect(Json.Write(requests[0]) == "{\"op\":\"decide\",\"id\":3,\"decision\":{\"type\":\"allow\"}}", "allow to reach the pipe as decide allow, got " + Json.Write(requests[0]));
                Expect(Json.Write(requests[1]) == "{\"op\":\"decide\",\"id\":4,\"decision\":{\"type\":\"answer\",\"answers\":{\"Proceed?\":\"Yes\"}}}", "the answer to reach the pipe, got " + Json.Write(requests[1]));
                Expect(Json.Write(requests[2]) == "{\"op\":\"queue_prompt\",\"session_id\":\"s1\",\"text\":\"e2e prompt words\"}", "the prompt to reach the pipe as queue_prompt, got " + Json.Write(requests[2]));
                Expect(Json.Write(requests[3]) == "{\"op\":\"detail\",\"session_id\":\"s1\"}" && Json.Write(requests[4]) == "{\"op\":\"acknowledge\",\"session_id\":\"s1\"}", "detail and acknowledge at the pipe, got " + Json.Write(requests.Skip(3)));

                fakeSession.Write(Json.Message("beaconDecide", "request", 11, "id", 3, "decision", "allowAlways"));
                Expect((await BeaconResult(11)).Str("error") == "not-allowed", "allowAlways refused");
                fakeSession.Write(Json.Message("beaconDecide", "request", 12, "id", 3, "decision", "answer", "answers", new Dictionary<string, object> { ["Proceed?"] = "Yes" }));
                Expect((await BeaconResult(12)).Str("error") == "invalid", "an answer to a tool request refused");
                fakeSession.Write(Json.Message("beaconDecide", "request", 13, "id", 99, "decision", "allow"));
                Expect((await BeaconResult(13)).Str("error") == "unknown", "a decision for an unknown request refused");
                fakeSession.Write(Json.Message("beaconDecide", "request", 14, "id", 4, "decision", "answer", "answers", new Dictionary<string, object> { ["Something else?"] = "Yes" }));
                Expect((await BeaconResult(14)).Str("error") == "invalid", "an answer to a question that was not asked refused");
                fakeSession.Write(Json.Message("beaconPrompt", "request", 15, "sessionId", "s2", "text", "hello"));
                Expect((await BeaconResult(15)).Str("error") == "unknown", "a prompt for an unknown session refused");
                fakeSession.Write(Json.Message("beaconPrompt", "request", 16, "sessionId", "s1", "text", new string('x', 8001)));
                Expect((await BeaconResult(16)).Str("error") == "invalid", "a prompt over 8,000 characters refused");
                fakeSession.Write(Json.Message("beaconDecide", "request", 17, "id", 3, "decision", "allow", "message", 5));
                Expect((await BeaconResult(17)).Str("error") == "invalid", "a decision with a message that is not text refused");
                await Task.Delay(500);
                Expect(server.Requests.Count == 5, "nothing refused to reach the pipe, got " + server.Requests.Count + " requests");

                server.Publish(BeaconState(false));
                await PcSent("beacon with nothing pending", message => message.Str("t") == "beacon" && message.Bool("available") && List(message, "pending").Count == 0);

                server.Publish(MixedBeaconState());
                var mixed = await PcSent("multi-provider Beacon snapshot", message => message.Str("t") == "beacon" && List(message, "sessions").Count == 3);
                var codex = List(mixed, "sessions").Single(item => item.Str("id") == "codex:current");
                Expect(codex.Str("provider") == "codex" && codex.Str("model") == "GPT-5" && codex.Int("tasksCreated") == 3 && !codex.Bool("canPrompt"), "Codex activity and task counts without remote prompting");
                Expect(codex.Bool("inView"), "the session Beacon reports as in view marked for the phone");
                fakeSession.Write(Json.Message("beaconPrompt", "request", 18, "sessionId", "codex:current", "text", "e2e prompt words"));
                Expect((await BeaconResult(18)).Str("error") == "prompt-unavailable" && server.Requests.Count == 5, "an unsupported provider prompt to be refused by Duet");
                await AgentsKnowWhoIsAtThePc(server);

                var window = new MainWindow(link, features);
                try
                {
                    Navigate(window, "Settings");
                    Expect(Descendants<TextBlock>(CurrentPage(window)).Any(text => text.Text == "Beacon is running · your phone is watching"), "the extension status");
                    Snapshot(window, "83-settings-extensions");
                }
                finally
                {
                    window.Close();
                }

                var endpoint = Path.Combine(Environment.GetEnvironmentVariable("BEACON_HOME"), "endpoint");
                File.AppendAllText(endpoint, "2");
                await PcSent("a Beacon that is newer than Duet understands", message => message.Str("t") == "beacon" && message.Str("reason") == "needs-update");
                File.WriteAllLines(endpoint, File.ReadAllLines(endpoint).Take(2).ToArray());
                await PcSent("Beacon again", message => message.Str("t") == "beacon" && message.Bool("available"));

                beacon.SetEnabled(false);
                var stopped = await PcSent("beacon off after switching off", message => message.Str("t") == "beacon");
                Expect(!stopped.Bool("available") && stopped.Str("reason") == "off", "available:false with reason off after switching off, got " + Json.Write(stopped));
                await Until("the subscription to close", () => server.Subscribers == 0, 5);
                var logFile = Path.Combine(Log.LogsDir, "duet.log");
                var log = File.Exists(logFile) ? File.ReadAllText(logFile) : "";
                Expect(!log.Contains(server.Token) && !log.Contains("e2e prompt words") && !log.Contains("raw-secret") && !log.Contains("Fix the build"), "nothing from the Beacon relay in the log");
            }

            beacon.SetEnabled(true);
            await PcSent("Beacon removed from the PC", message => message.Str("t") == "beacon" && message.Str("reason") == "not-installed");
            beacon.SetEnabled(false);
            var hook = Directory.CreateDirectory(Path.Combine(Environment.GetEnvironmentVariable("BEACON_HOME"), "bin", "codex"));
            File.WriteAllText(Path.Combine(hook.FullName, "beacon-hook.exe"), "");
            beacon.SetEnabled(true);
            await PcSent("Beacon installed but closed", message => message.Str("t") == "beacon" && message.Str("reason") == "not-running");
            beacon.SetEnabled(false);
            fakeSession.Write(Json.Message("beaconWatch", "on", false));
        }
    }
}
