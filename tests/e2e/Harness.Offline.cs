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
        FakePhone fake;
        FakeSession fakeSession;

        async Task Startup()
        {
            var realDataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Duet");
            Expect(!string.Equals(Path.GetFullPath(Log.DataDir).TrimEnd('\\'), realDataDir, StringComparison.OrdinalIgnoreCase), "the data directory to be redirected away from " + realDataDir);
            Expect(File.Exists(Path.Combine(Log.DataDir, "trust.json")), "trust.json in " + Log.DataDir);
            Expect(File.Exists(Path.Combine(Log.DataDir, "settings.json")), "settings.json in " + Log.DataDir);
            await Task.Delay(1000);
            Expect(link.State == LinkState.NotPaired, "state NotPaired, not " + link.State);
        }

        Task DiscoveryStarted() => Until("a discover broadcast from this PC on UDP " + Discovery.Port, () => relay.LastHeard != DateTime.MinValue, 10);

        async Task FakeBadNonce()
        {
            using (var badFake = new FakePhone())
            {
                foreach (var popups in new[] { false, true })
                {
                    if (popups) PopupsOn(PopupKind.Connection);
                    var mark = toasts.Count;
                    link.StartPairing(badFake.Nearby);
                    using (var session = await badFake.AcceptAsync(10))
                    {
                        var pair = await session.ReadAsync(10);
                        Expect(pair.Str("t") == "pair" && pair.Str("commit") != null, "a pair line with a commit, got " + Json.Write(pair));
                        session.Write(Json.Message("pairNonce", "nonce", "not-a-nonce"));
                        if (popups) await Toasted("Pairing stopped", mark, 10);
                        await Until("the PC to give up pairing", () => link.State == LinkState.NotPaired, 5);
                        if (!popups)
                        {
                            await Task.Delay(300);
                            Expect(toasts.Count == mark && link.ConnectionProblem != null && link.ConnectionProblem.StartsWith("Pairing stopped"), "no pairing pop-up while off, the problem kept for the pair page, got " + link.ConnectionProblem);
                        }
                    }
                }
            }
        }

        async Task<FakeSession> PairFake(FakePhone phone)
        {
            var session = await phone.AcceptAsync(10);
            var commit = (await session.ReadAsync(10)).Str("commit");
            var phoneNonce = Guid.NewGuid().ToByteArray();
            session.Write(Json.Message("pairNonce", "nonce", Convert.ToBase64String(phoneNonce)));
            var reveal = await session.ReadAsync(10);
            Expect(reveal.Str("t") == "pairReveal", "pairReveal, got " + Json.Write(reveal));
            var pcNonce = Convert.FromBase64String(reveal.Str("nonce"));
            Expect(Convert.ToBase64String(TlsChannel.SHA256Hash(pcNonce)) == commit, "the revealed nonce to match the commit");
            var code = TlsChannel.PairingCode(phone.Certificate, pcNonce, phoneNonce);
            await Until("the PC to show a pairing code", () => link.PairingCode != null, 5);
            Expect(link.PairingCode == code, "the PC code " + link.PairingCode + " to equal the phone code " + code);
            session.Write(Json.Message("paired", "token", phone.Token));
            session.Write(FakePhone.Welcome);
            await Until("the PC to connect", () => link.State == LinkState.Connected, 10);
            return session;
        }

        async Task FakePair()
        {
            fake = new FakePhone();
            link.StartPairing(fake.Nearby);
            fakeSession = await PairFake(fake);
            Expect(link.Phone.Id == FakePhone.Id && link.Phone.Token == fake.Token, "the pairing to be stored with the phone's token");
            fakeSession.Write(Json.Message("battery", "level", 80, "charging", false));
            await Until("the battery level", () => Of<BatteryFeature>().Level == 80, 5);
        }

        async Task UiBindings()
        {
            var window = new MainWindow(link, features);
            try
            {
                var root = Root(window);
                Func<string, string> text = name => ((TextBlock)root.FindName(name)).Text;
                Func<string> badge = () => (string)((ContentControl)root.FindName("StatusBadge")).Content;
                Expect(CurrentPage(window) is OverviewPage && text("PhoneName") == "Fake phone", "the overview for the fake phone, got " + CurrentPage(window).GetType().Name + " / " + text("PhoneName"));
                Expect(badge() == "Connected · Wi-Fi" && text("Facts").Contains("80% battery"), "status and battery, got " + badge() + " / " + text("Facts"));
                Snapshot(window, "03-overview");
                Snapshot(window, "04-overview-narrow", 680);
                fakeSession.Write(Json.Message("notification", "key", "e2e", "app", "E2E", "title", "Hello", "text", "From the fake phone", "time", 1795000000000));
                fakeSession.Write(Json.Message("ringState", "ringing", true));
                await Until("the notification and ring state to render", () => Of<NotificationsFeature>().Items.Count == 1 && Descendants<Button>(CurrentPage(window)).Any(button => (string)button.Content == "Stop ringing" && button.Visibility == Visibility.Visible), 5);
                Snapshot(window, "05-overview-ringing");
                Navigate(window, "Notifications");
                Expect(OnPage<ListBox>(window, "NotificationList").Items.Count == 1, "the notification on the Notifications page");
                Snapshot(window, "06-notifications");
                var tray = string.Join(" | ", features.Groups.Select(group => string.Join(", ", group.SelectMany(feature => feature.TrayItems()).Select(item => item.Label))).Where(labels => labels.Length > 0));
                Expect(tray == "Show phone screen, Play phone audio | Send files, Send clipboard, Stop ringing", "the tray items, got " + tray);
                fakeSession.Write(Json.Message("notificationRemoved", "key", "e2e"));
                fakeSession.Write(Json.Message("ringState", "ringing", false));
                await Until("the notification to be removed", () => OnPage<ListBox>(window, "NotificationList").Items.Count == 0 && !Of<RingFeature>().Ringing, 5);
                fakeSession.Write(Json.Message("ringState", "ringing", false, "error", "blocked"));
                await Until("a ring the phone refused to be explained", () => Of<RingFeature>().ResultFailed && Of<RingFeature>().ResultLine.StartsWith("Your phone didn't ring"), 5);
                Of<RingFeature>().ClearResult();
                Snapshot(window, "07-notifications-empty");
                var number = 8;
                foreach (var page in new[] { "Screens", "Audio", "Camera", "Files", "Phone", "Settings" })
                {
                    Navigate(window, page);
                    if (page == "Phone") await Until("the USB check to report the missing setup tool", () => Of<SetupFeature>().Usb == UsbState.ToolMissing, 5);
                    Snapshot(window, (number++).ToString("00") + "-" + page.ToLowerInvariant().Replace(' ', '-'));
                }
                await RenderStates("camera-off", "Camera");
                ForceCamera(CameraState.Idle);
                await RenderStates("camera-ready", "Camera");
                ForceCamera(CameraState.Streaming, "back");
                await RenderStates("camera-streaming", "Camera");
                ForceCamera(CameraState.Off);
                Navigate(window, "Phone");
                Snapshot(window, (number++).ToString("00") + "-hands-free-extras-narrow", 680);
                Navigate(window, "Screens");
                Expect(Of<ScreenFeature>().ChooseMethod("usb") && Of<ScreenFeature>().UsingUsb && Of<ScreenFeature>().Method.Value.Equals("duet"), "choosing scrcpy (USB) to keep the shared method a valid duet or scrcpy");
                Expect(Descendants<ScrcpyView>(CurrentPage(window)).Single().Visibility == Visibility.Visible && Of<ScreenFeature>().TrayItems().Single().Label == "Show phone screen" && !features.All.SelectMany(feature => feature.TrayItems()).Any(item => item.Label.Contains("over USB")), "the USB settings inside the Phone screen section and one Show phone screen action, with no separate USB action");
                Snapshot(window, (number++).ToString("00") + "-usb-mirroring-quality");
                await RenderStates("usb", "Screens");
                Of<ScreenFeature>().ChooseMethod("duet");
                Expect(Descendants<ScrcpyView>(CurrentPage(window)).Single().Visibility == Visibility.Collapsed, "the USB settings hidden once another method is chosen");
                Navigate(window, "Settings");
                Click(OnPage<Button>(window, "PairOtherButton"));
                Expect(CurrentPage(window) is PairPage && link.AddingPhone, "Pair a different phone to open the pair page and look for phones");
                Snapshot(window, (number++).ToString("00") + "-pair-another");
                Navigate(window, "Home");
                Expect(!link.AddingPhone && NavItems(window).All(nav => (string)nav.Content != "Pair a phone" || nav.Visibility != Visibility.Visible), "leaving the pair page to stop looking for phones and hide it");
                link.Disconnect();
                await Until("the PC to disconnect", () => link.State == LinkState.Disconnected, 5);
                Expect(badge() == "Disconnected on this PC" && OnPage<Button>(window, "ConnectButton").Visibility == Visibility.Visible, "the disconnected state with a Connect button, got " + badge());
                Snapshot(window, (number++).ToString("00") + "-overview-disconnected");
                link.Reconnect();
                Snapshot(window, (number++).ToString("00") + "-overview-searching");
                await AcceptFakeReconnect();
                Expect(badge() == "Connected · Wi-Fi", "connected again, got " + badge());
            }
            finally
            {
                window.Close();
            }
        }
        async Task FakeMalformed()
        {
            var problems = new List<string>();
            foreach (var line in new[] { "{\"t\":\"zzz\"}", "[1,2]", "{\"x\":1}", "\"text\"", "null", "{\"t\":null}", "{\"t\":5}", "{\"t\":\"ringState\",\"ringing\":\"yes\"}", "{\"t\":\"streamRequest\",\"mode\":5}", "{\"t\":\"fileOffer\",\"id\":\"1\",\"name\":\"x\",\"size\":\"big\"}", "{\"t\":\"audioRequest\",\"on\":\"yes\"}", "{\"t\":\"screenRequest\"}", "{\"t\":\"grants\",\"projectMedia\":\"yes\",\"overlay\":3}", "{\"t\":\"adb\"}" })
                await SendMalformed(line, problems);
            foreach (var line in new[] { "{\"t\":\"battery\",\"level\":\"abc\",\"charging\":false}", "{\"t\":\"notification\",\"key\":\"k\",\"title\":\"t\",\"time\":\"soon\"}", "{\"t\":\"notification\",\"key\":\"k\",\"title\":\"t\",\"time\":99999999999999999}", "{\"t\":\"adb\",\"tlsPort\":{}}", "{\"t\":\"battery\",\"level\":99999999999}" })
                await SendMalformed(line, problems);
            await PairedWithoutTokenKeepsPairing(problems);
            fakeSession.WriteRaw(new string('a', 1024 * 1024 + 16) + "\n");
            await Until("the PC to drop a session that sent a line over 1 MiB", () => fakeSession.EndReason != null && link.State != LinkState.Connected, 10);
            await AcceptFakeReconnect();
            fakeSession.WriteRaw("{\"t\":\n");
            await Until("the PC to drop a session that sent broken JSON", () => fakeSession.EndReason != null && link.State != LinkState.Connected, 10);
            await AcceptFakeReconnect();
            fakeSession.Dispose();
            (fakeSession, _) = await fake.AcceptHelloAsync(25);
            var welcome = FakePhone.Welcome;
            welcome["name"] = "Fake\u0007 phone " + new string('x', 5000) + "\\";
            fakeSession.Write(welcome);
            await Until("the PC to connect with a very long name", () => link.State == LinkState.Connected, 10);
            if (link.Phone.Name.Length > 64 || link.Phone.Name.Any(char.IsControl)) problems.Add("a 5000-character name with a control character was kept as " + link.Phone.Name.Length + " characters");
            await AcceptFakeReconnect();
            if (problems.Count > 0) throw new ScenarioFailure(string.Join("; ", problems));
        }

        async Task PairedWithoutTokenKeepsPairing(List<string> problems)
        {
            var trustFile = Path.Combine(Log.DataDir, "trust.json");
            var trustBefore = File.ReadAllText(trustFile);
            var unhandled = Unhandled.Count;
            PopupsOn(PopupKind.Connection);
            var mark = toasts.Count;
            using (var other = new FakePhone())
            {
                link.StartPairing(new FoundPhone { WiFi = new Announce { Id = "other-fake-phone", Name = "Other fake phone", Model = "Fake", Manufacturer = "Duet E2E", Route = other.Nearby.WiFi.Route } });
                using (var session = await other.AcceptAsync(10))
                {
                    await session.ReadAsync(10);
                    session.Write(Json.Message("pairNonce", "nonce", Convert.ToBase64String(Guid.NewGuid().ToByteArray())));
                    await session.ReadAsync(10);
                    await Until("the PC to show a pairing code", () => link.PairingCode != null, 5);
                    session.Write(Json.Message("paired"));
                    await Until("the PC to drop a pairing session whose paired has no token", () => session.EndReason != null && link.State != LinkState.Pairing, 10);
                }
            }
            await Toasted("Pairing stopped", mark, 5);
            if (Unhandled.Count > unhandled) problems.Add("paired without a token threw " + Unhandled.Last().GetBaseException().GetType().Name + " on the UI thread");
            if (File.ReadAllText(trustFile) != trustBefore || link.Phone?.Id != FakePhone.Id) problems.Add("paired without a token changed the existing pairing");
            await AcceptFakeReconnect();
        }

        async Task SendMalformed(string line, List<string> problems)
        {
            var unhandled = Unhandled.Count;
            fakeSession.WriteRaw(line + "\n");
            await Task.Delay(700);
            if (Unhandled.Count > unhandled) problems.Add(line + " threw " + Unhandled.Last().GetBaseException().GetType().Name + " on the UI thread (Duet.exe logs it and does not mark it handled)");
            if (fakeSession.EndReason != null || link.State != LinkState.Connected) problems.Add(line + " dropped the session");
        }

        async Task AcceptFakeReconnect()
        {
            fakeSession.Dispose();
            var (session, hello) = await fake.AcceptHelloAsync(25);
            fakeSession = session;
            Expect(hello.Str("t") == "hello" && hello.Str("token") == fake.Token && hello.Str("pcId") == link.PcId, "a hello with the stored token, got t=" + hello.Str("t"));
            fakeSession.Write(FakePhone.Welcome);
            await Until("the PC to reconnect", () => link.State == LinkState.Connected, 10);
        }

        async Task Shutdown()
        {
            var phoneId = link.Phone?.Id;
            link.Shutdown();
            var stopped = DateTime.UtcNow;
            if (fakeSession != null) await Until("the fake phone's session to close", () => fakeSession.EndReason != null, 5);
            await Task.Delay(7000);
            Expect(relay.LastHeard < stopped, "no discover broadcast after shutdown");
            var trust = Json.Read(File.ReadAllText(Path.Combine(Log.DataDir, "trust.json")));
            Expect(trust.Str("PcId") == link.PcId, "trust.json to keep the PC id");
            Expect(phoneId == null || Json.Write(trust).Contains(phoneId), "trust.json to keep the paired phone " + phoneId);
            fakeSession?.Dispose();
            fake?.Dispose();
        }
    }
}
