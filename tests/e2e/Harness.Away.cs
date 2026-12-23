using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        async Task CutLocalRoute()
        {
            await phone.RunAsync("emu redir del tcp:47821");
            await phone.RunAsync("emu redir del udp:47822");
            typeof(PhoneLink).GetMethod("Detach", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(link, new object[] { "harness: local route cut", null });
        }

        async Task LoseLocalRoute()
        {
            await phone.RunAsync("emu redir del tcp:47821");
            await phone.RunAsync("emu redir del udp:47822");
            LoseRoute();
        }

        void LoseRoute() => ((PhoneSession)typeof(PhoneLink).GetField("session", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(link)).Close("harness: route lost");

        async Task RestoreLocalRoute()
        {
            var redirects = await phone.RunAsync("emu redir list");
            if (!redirects.Contains("tcp:47821")) await phone.RunAsync("emu redir add tcp:47821:47821");
            if (!redirects.Contains("udp:47822")) await phone.RunAsync("emu redir add udp:47822:47820");
        }

        ConnectOver connectOverBeforeAway;

        void StopPhoneAway()
        {
            link.Away.Set(false);
            link.AwayAddress.Set("");
            link.Settings.ConnectOver = connectOverBeforeAway;
            link.ApplyConnectOver();
        }

        int StartPhoneAway()
        {
            connectOverBeforeAway = link.Settings.ConnectOver;
            link.Settings.ConnectOver = ConnectOver.Auto;
            link.ApplyConnectOver();
            Expect(link.Away.Set(true), "the PC to turn Away on");
            var port = link.AwayListenEndpoint.Port;
            Expect(link.AwayAddress.Set("10.0.2.2:" + port), "the PC to accept the emulator's address for this PC");
            return port;
        }

        async Task EnterAway()
        {
            await phone.LaunchAsync();
            await phone.TapAsync("Settings");
            await phone.WaitForAsync("Away mode on the phone", n => n.Text == "Away mode", 15);
            await phone.TapAsync("Home");
            Expect(link.State == LinkState.Connected && !link.OverAway, "the local session to stay up while Away is on");

            await CutLocalRoute();
            await Until("the phone to dial the PC's Away listener", () => LinkText.State(link) == "Connected · Away" && link.OverAway, 90);
            Expect(LinkText.Detail(link) == "Directly over the internet. May use mobile data.", "the PC's Away detail, got " + LinkText.Detail(link));
            await phone.WaitForAsync("Connected · Away on the phone", n => n.Text == "Connected · Away", 15);
        }

        async Task LeaveAway()
        {
            await RestoreLocalRoute();
            await Until("the session to move back to Wi-Fi", () => LinkText.State(link) == "Connected · Wi-Fi" && !link.OverAway, 60);
            await phone.LaunchAsync();
            await phone.WaitForAsync("Connected · Wi-Fi on the phone", n => n.Text == "Connected · Wi-Fi", 15);
        }

        sealed class SlowStream : Stream
        {
            readonly Stream inner;

            public SlowStream(Stream inner) { this.inner = inner; }

            public override bool CanRead => true;
            public override bool CanSeek => true;
            public override bool CanWrite => true;
            public override long Length => inner.Length;
            public override long Position { get => inner.Position; set => inner.Position = value; }
            public override void Flush() => inner.Flush();
            public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
            public override void SetLength(long value) => inner.SetLength(value);

            public override int Read(byte[] buffer, int offset, int count)
            {
                System.Threading.Thread.Sleep(50);
                return inner.Read(buffer, offset, count);
            }

            public override void Write(byte[] buffer, int offset, int count)
            {
                System.Threading.Thread.Sleep(count / 2000);
                inner.Write(buffer, offset, count);
            }
        }

        async Task MeterWiFi(string metered)
        {
            foreach (var network in (await phone.ShellAsync("cmd netpolicy list wifi-networks")).Split('\n').Where(line => line.Contains(";")).Select(line => line.Trim().Substring(0, line.Trim().LastIndexOf(';'))).Distinct())
                await phone.ShellAsync("cmd netpolicy set metered-network '" + network + "' " + metered);
        }

        async Task PhoneHandover()
        {
            StartPhoneAway();
            var ended = 0;
            var moved = 0;
            Action end = () => ended++;
            var over = link.Route.Kind;
            Action move = () =>
            {
                if (link.Route.Kind == over) return;
                over = link.Route.Kind;
                moved++;
            };
            link.PcScreenSessionEnded += end;
            link.LimitsChanged += move;
            try
            {
                await PhoneHome();
                await phone.TapAsync("Settings");
                await phone.WaitForAsync("Away mode on the phone", n => n.Text == "Away mode", 15);
                await AgreeToDisclosure();
                await AllowNotificationAccess();
                await MeterWiFi("true");
                await phone.ShellAsync("appops set " + Phone.Package + " MANAGE_EXTERNAL_STORAGE allow");
                await ToBackground();
                var recorder = new StreamRecorder(dispatcher);
                var channel = link.OpenStream("screen", ScreenParameters(), recorder);
                await WithStream(recorder, channel, async () =>
                {
                    await Until("the stream to ask for a tap or become ready", () => recorder.PendingReasons.Length > 0 || recorder.ReadyParameters != null || recorder.EndReason != null, 15);
                    if (recorder.PendingReasons.Contains("tap"))
                        await TapNotification(n => n.Text == ScreenRequestTitle, "the screen request notification");
                    await AllowCaptureUnless(() => recorder.ReadyParameters != null);
                    await Until("the first frame", () => Frames(recorder.Packets).Length > 0 || recorder.EndReason != null, 20);
                    await Until("the stream to be on Wi-Fi", () => link.IsConnected && link.Route.Kind == RouteKind.WiFi, 20);
                    ended = 0;
                    var bytes = new byte[24 * 1024 * 1024];
                    new Random(7).NextBytes(bytes);
                    var file = "/Download/duet-handover-" + Guid.NewGuid().ToString("N") + ".bin";
                    var copied = new MemoryStream();
                    Task transfer = Task.Run(() => Expect(PhoneTransfer.Put(link, Json.Message("fsPut", "path", file, "size", bytes.Length), new SlowStream(new MemoryStream(bytes))).Str("t") == "fsSaved", "the phone to save the upload"));
                    foreach (var toAway in new[] { true, false, true, false })
                    {
                        if (toAway && moved == 2)
                        {
                            await transfer;
                            transfer = Task.Run(() => PhoneTransfer.Fetch(link, Json.Message("fsGet", "path", file), new SlowStream(copied), bytes.Length));
                        }
                        var moves = moved;
                        var clock = System.Diagnostics.Stopwatch.StartNew();
                        if (toAway) await LoseLocalRoute();
                        else await RestoreLocalRoute();
                        var note = "handover-" + moves;
                        await phone.ShellAsync("cmd notification post -t " + note + " " + note + " text");
                        await Until("the PC to continue " + (toAway ? "over Away" : "over Wi-Fi"), () => moved == moves + 1 && link.OverAway == toAway, 25);
                        var control = clock.ElapsedMilliseconds;
                        var frames = Frames(recorder.Packets).Length;
                        await phone.ShellAsync("am start -W -a android.settings.SETTINGS");
                        await phone.ShellAsync("input keyevent KEYCODE_HOME");
                        await Until("the same screen stream to continue", () => Frames(recorder.Packets).Length > frames || recorder.EndReason != null, 20);
                        Console.WriteLine("  to " + (toAway ? "Away" : "Wi-Fi") + ": control after " + control + " ms, picture after " + clock.ElapsedMilliseconds + " ms");
                        await Until("the notification posted during the switch", () => Of<NotificationsFeature>().Items.Any(item => item.Title == note), 10);
                        Expect(recorder.EndReason == null && ended == 0 && link.IsConnected, "nothing to stop, got stream end " + recorder.EndReason + " and " + ended + " ended sessions");
                        await Until("both sides to settle", () => !link.Switching && link.SavingData == toAway, 5);
                    }
                    Expect(recorder.PendingReasons.Count(reason => reason == "tap") <= 1, "no second request to share the screen");
                    await transfer;
                    await phone.ShellAsync("rm /sdcard" + file);
                    Expect(copied.ToArray().SequenceEqual(bytes), "a file sent over two switches and copied back over two more to be unchanged");
                });
            }
            finally
            {
                link.PcScreenSessionEnded -= end;
                link.LimitsChanged -= move;
                await MeterWiFi("undefined");
                StopPhoneAway();
                await RestoreLocalRoute();
            }
        }

        async Task PhoneAway()
        {
            var port = StartPhoneAway();
            try
            {
                await EnterAway();

                PopupsOn(PopupKind.Errors);
                var mark = toasts.Count;
                using (var saved = new ClipboardSnapshot())
                try
                {
                    var fromPhone = "duet-e2e-away-from-phone-" + Guid.NewGuid().ToString("N");
                    await phone.ShellAsync("am start -a android.intent.action.SEND -t text/plain --es android.intent.extra.TEXT " + fromPhone + " -n " + Phone.Package + "/.ui.ShareActivity");
                    await Toasted("Copied from", mark, 15);
                    Expect(ClipboardText.TryGet() == fromPhone, "the PC clipboard to hold the text the phone sent over Away");
                    var fromPc = "duet-e2e-away-from-pc-" + Guid.NewGuid().ToString("N");
                    Expect(ClipboardText.TrySet(fromPc), "the PC clipboard to accept the test text");
                    mark = toasts.Count;
                    Of<ClipboardFeature>().SendClipboard();
                    await Toasted("Sent to", mark, 5);
                    Expect(ClipboardText.TrySet("duet-e2e-placeholder"), "the PC clipboard to accept a placeholder");
                    await phone.LaunchAsync();
                    await phone.TapAsync("Send clipboard");
                    await Until("the phone to send back the text the PC sent it over Away", () => ClipboardText.TryGet() == fromPc, 15);
                }
                finally
                {
                    saved.Restore();
                }

                var changes = 0;
                Action changed = () => changes++;
                Of<RingFeature>().Changed += changed;
                try
                {
                    Of<RingFeature>().Ring();
                    await Until("the phone to report ringing over Away", () => changes >= 2 && Of<RingFeature>().Ringing, 10);
                    changes = 0;
                    Of<RingFeature>().Ring();
                    await Until("the phone to report it stopped ringing", () => changes >= 2 && !Of<RingFeature>().Ringing, 10);
                }
                finally
                {
                    Of<RingFeature>().Changed -= changed;
                }

                await AgreeToDisclosure();
                await ToBackground();
                var recorder = new StreamRecorder(dispatcher);
                var channel = link.OpenStream("screen", ScreenParameters(), recorder);
                await WithStream(recorder, channel, async () =>
                {
                    await Until("the Away stream to ask for a tap or become ready", () => recorder.PendingReasons.Length > 0 || recorder.ReadyParameters != null || recorder.EndReason != null, 15);
                    if (recorder.PendingReasons.Contains("tap"))
                        await TapNotification(n => n.Text == ScreenRequestTitle, "the screen request notification");
                    await AllowCaptureUnless(() => recorder.ReadyParameters != null);
                    await Until("the Away screen stream to send a frame", () => Frames(recorder.Packets).Length > 0 || recorder.EndReason != null, 20);
                    Expect(recorder.EndReason == null && recorder.ReadyParameters != null
                        && Math.Max(recorder.ReadyParameters.Int("width") ?? 0, recorder.ReadyParameters.Int("height") ?? 0) <= 1280
                        && link.OverAway && link.IsConnected, "the Away screen stream to run at capped resolution with the control session active");
                });

                await LeaveAway();

                Expect(link.Away.Set(false), "the PC to turn Away off");
                await Task.Delay(2000);
                await CutLocalRoute();
                await Until("the link to lose the phone", () => !link.IsConnected, 10);
                Expect(!link.OverAway && !link.IsConnected && link.AwayListenEndpoint == null, "no Away session or listener with Away off");
            }
            finally
            {
                StopPhoneAway();
                await RestoreLocalRoute();
            }
            await Until("the PC to reconnect over Wi-Fi", () => link.State == LinkState.Connected, 60);
        }
    }
}
