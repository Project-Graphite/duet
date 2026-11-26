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
                var mark = toasts.Count;
                link.StartPairing(badFake.Nearby);
                using (var session = await badFake.AcceptAsync(10))
                {
                    var pair = await session.ReadAsync(10);
                    Expect(pair.Str("t") == "pair" && pair.Str("commit") != null, "a pair line with a commit, got " + Json.Write(pair));
                    session.Write(Json.Message("pairNonce", "nonce", "not-a-nonce"));
                    await Toasted("Pairing stopped", mark, 10);
                    await Until("the PC to give up pairing", () => link.State == LinkState.NotPaired, 5);
                }
            }
        }

        async Task FakePair()
        {
            fake = new FakePhone();
            link.StartPairing(fake.Nearby);
            fakeSession = await fake.AcceptAsync(10);
            var commit = (await fakeSession.ReadAsync(10)).Str("commit");
            var phoneNonce = Guid.NewGuid().ToByteArray();
            fakeSession.Write(Json.Message("pairNonce", "nonce", Convert.ToBase64String(phoneNonce)));
            var reveal = await fakeSession.ReadAsync(10);
            Expect(reveal.Str("t") == "pairReveal", "pairReveal, got " + Json.Write(reveal));
            var pcNonce = Convert.FromBase64String(reveal.Str("nonce"));
            Expect(Convert.ToBase64String(TlsChannel.SHA256Hash(pcNonce)) == commit, "the revealed nonce to match the commit");
            var code = TlsChannel.PairingCode(fake.Certificate, pcNonce, phoneNonce);
            await Until("the PC to show a pairing code", () => link.PairingCode != null, 5);
            Expect(link.PairingCode == code, "the PC code " + link.PairingCode + " to equal the phone code " + code);
            fakeSession.Write(Json.Message("paired", "token", fake.Token));
            fakeSession.Write(FakePhone.Welcome);
            await Until("the PC to connect", () => link.State == LinkState.Connected, 10);
            Expect(link.Phone.Id == FakePhone.Id && link.Phone.Token == fake.Token, "the pairing to be stored with the phone's token");
            fakeSession.Write(Json.Message("battery", "level", 80, "charging", false));
            await Until("the battery level", () => features.Battery.Level == 80, 5);
        }

        async Task UiBindings()
        {
            var window = new MainWindow(link, features);
            try
            {
                var root = (FrameworkElement)window.Content;
                Func<string, string> text = name => ((TextBlock)root.FindName(name)).Text;
                Expect(text("HeaderTitle") == "Duet" && text("PhoneName") == "Fake phone", "the home view for the fake phone, got " + text("HeaderTitle") + " / " + text("PhoneName"));
                Expect(text("StatusText") == "Connected · Wi-Fi" && text("Battery") == "80%", "status and battery, got " + text("StatusText") + " / " + text("Battery"));
                fakeSession.Write(Json.Message("notification", "key", "e2e", "app", "E2E", "title", "Hello", "text", "From the fake phone", "time", 1795000000000));
                fakeSession.Write(Json.Message("ringState", "ringing", true));
                await Until("the notification and ring state to render", () => ((StackPanel)root.FindName("NotificationList")).Children.Count == 1 && (string)((Button)root.FindName("RingButton")).Content == "Stop ringing", 5);
                var tray = string.Join(" | ", features.TrayGroups.Select(group => string.Join(", ", group.SelectMany(feature => feature.TrayItems()).Select(item => item.Label))));
                Expect(tray == "Play phone audio, Mirror phone screen | Stop ringing, Send clipboard to phone, Send files to phone…", "the tray items, got " + tray);
                fakeSession.Write(Json.Message("notificationRemoved", "key", "e2e"));
                fakeSession.Write(Json.Message("ringState", "ringing", false));
                await Until("the notification to be removed", () => ((StackPanel)root.FindName("NotificationList")).Children.Count == 0 && !features.Ring.Ringing, 5);
            }
            finally
            {
                window.Close();
            }
        }

        async Task FakeMalformed()
        {
            var problems = new List<string>();
            foreach (var line in new[] { "{\"t\":\"zzz\"}", "[1,2]", "{\"x\":1}", "\"text\"", "null", "{\"t\":null}", "{\"t\":5}", "{\"t\":\"ringState\",\"ringing\":\"yes\"}", "{\"t\":\"streamRequest\",\"mode\":5}", "{\"t\":\"fileOffer\",\"id\":\"1\",\"name\":\"x\",\"size\":\"big\"}" })
                await SendMalformed(line, problems);
            foreach (var line in new[] { "{\"t\":\"battery\",\"level\":\"abc\",\"charging\":false}", "{\"t\":\"notification\",\"key\":\"k\",\"title\":\"t\",\"time\":\"soon\"}", "{\"t\":\"notification\",\"key\":\"k\",\"title\":\"t\",\"time\":99999999999999999}", "{\"t\":\"adb\",\"tlsPort\":{}}", "{\"t\":\"battery\",\"level\":99999999999}" })
            {
                var unhandled = Unhandled.Count;
                fakeSession.WriteRaw(line + "\n");
                await Until("the PC to drop the session after " + line, () => fakeSession.EndReason != null && link.State != LinkState.Connected, 10);
                if (Unhandled.Count > unhandled) problems.Add(line + " threw " + Unhandled.Last().GetBaseException().GetType().Name + " on the UI thread");
                await AcceptFakeReconnect();
            }
            await PairedWithoutTokenKeepsPairing(problems);
            fakeSession.WriteRaw(new string('a', 1024 * 1024 + 16) + "\n");
            await Until("the PC to drop a session that sent a line over 1 MiB", () => fakeSession.EndReason != null && link.State != LinkState.Connected, 10);
            await AcceptFakeReconnect();
            fakeSession.WriteRaw("{\"t\":\n");
            await Until("the PC to drop a session that sent broken JSON", () => fakeSession.EndReason != null && link.State != LinkState.Connected, 10);
            await AcceptFakeReconnect();
            if (problems.Count > 0) throw new ScenarioFailure(string.Join("; ", problems));
        }

        async Task PairedWithoutTokenKeepsPairing(List<string> problems)
        {
            var trustFile = Path.Combine(Log.DataDir, "trust.json");
            var trustBefore = File.ReadAllText(trustFile);
            var unhandled = Unhandled.Count;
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
            fakeSession = await fake.AcceptAsync(25);
            var hello = await fakeSession.ReadAsync(10);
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
