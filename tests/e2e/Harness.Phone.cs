using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        FoundPhone Emulator() => link.NearbyPhones.FirstOrDefault(f => f.WiFi != null && IPAddress.IsLoopback(f.WiFi.Route.Host));

        async Task StartEmulatorPairing()
        {
            await phone.LaunchAsync();
            await Until("the emulator phone to answer discovery through the relay", () => Emulator() != null, 30);
            link.StartPairing(Emulator());
            await Until("the PC to show a pairing code", () => link.PairingCode != null, 20);
            var code = link.PairingCode;
            await phone.WaitForAsync("the pairing code " + code, n => Regex.Replace(n.Text, @"\D", "") == code, 20);
        }

        async Task PhonePairDecline()
        {
            PopupsOn(PopupKind.Connection);
            var mark = toasts.Count;
            await StartEmulatorPairing();
            await phone.TapAsync("Decline");
            await Toasted("Pairing declined", mark, 15);
            Expect(link.State == LinkState.NotPaired, "state NotPaired after a decline, not " + link.State);
        }

        async Task PhonePairBusy()
        {
            PopupsOn(PopupKind.Connection);
            var mark = toasts.Count;
            await Until("the emulator phone in the nearby list", () => Emulator() != null, 10);
            link.StartPairing(Emulator());
            await Toasted("Pairing didn't start", mark, 20);
            Expect(link.State == LinkState.NotPaired, "state NotPaired after busy, not " + link.State);
        }

        async Task PhonePairCancel()
        {
            await Task.Delay(11000);
            PopupsOn(PopupKind.Connection);
            var mark = toasts.Count;
            await StartEmulatorPairing();
            link.CancelPairing();
            Expect(link.State == LinkState.NotPaired, "state NotPaired after cancelling, not " + link.State);
            await phone.WaitUntilGoneAsync("the pairing dialog", n => n.Text == "Decline", 20);
            Expect(!toasts.Skip(mark).Any(t => t.Item1 == "Pairing stopped"), "no \"Pairing stopped\" toast when the PC cancels");
        }

        async Task PhonePair()
        {
            await Task.Delay(11000);
            await StartEmulatorPairing();
            var id = Emulator().Preferred.Id;
            await phone.TapAsync("Pair");
            await Until("the PC to connect to the emulator phone", () => link.State == LinkState.Connected, 20);
            Expect(link.Phone.Id == id, "the paired phone to be the emulator");
            Expect(File.ReadAllText(Path.Combine(Log.DataDir, "trust.json")).Contains(id), "trust.json to hold the emulator phone");
            await Until("the phone's battery", () => Of<BatteryFeature>().Level != null, 10);
        }

        async Task PhoneRing()
        {
            var changes = 0;
            Action changed = () => changes++;
            Of<RingFeature>().Changed += changed;
            try
            {
                Of<RingFeature>().Ring();
                await Until("the phone to report ringing", () => changes >= 2 && Of<RingFeature>().Ringing, 10);
                await Task.Delay(2000);
                Expect(Of<RingFeature>().Ringing, "the phone to keep ringing");
                await phone.LaunchAsync();
                await phone.TapAsync("PC");
                await phone.WaitForAsync("the banner saying the PC is ringing this phone", n => n.Text == "Your PC is ringing this phone", 15);
                await phone.TapAsync("Stop ringing");
                await Until("the PC to see the phone stop ringing from the banner", () => !Of<RingFeature>().Ringing, 10);
                await phone.WaitUntilGoneAsync("the ringing banner", n => n.Text == "Your PC is ringing this phone", 10);
                await phone.TapAsync("Home");
                changes = 0;
                Of<RingFeature>().Ring();
                await Until("the phone to ring again", () => changes >= 2 && Of<RingFeature>().Ringing, 10);
                changes = 0;
                Of<RingFeature>().Ring();
                await Until("the phone to report it stopped ringing", () => changes >= 2 && !Of<RingFeature>().Ringing, 10);
                changes = 0;
                Of<RingFeature>().Ring();
                await Until("the phone to ring before the link drops", () => changes >= 2 && Of<RingFeature>().Ringing, 10);
                await phone.TapAsync("PC");
                await phone.WaitForAsync("the ringing banner before the link drops", n => n.Text == "Your PC is ringing this phone", 15);
                link.Disconnect();
                await Until("the PC to disconnect while the phone rings", () => link.State == LinkState.Disconnected, 10);
                await phone.WaitForAsync("the ringing banner after the link drops", n => n.Text == "Your PC is ringing this phone", 15);
                await phone.TapAsync("Stop ringing");
                await phone.WaitUntilGoneAsync("the ringing banner after stopping with no link", n => n.Text == "Your PC is ringing this phone", 10);
                await phone.TapAsync("Connect");
                await Until("the phone to resume the session", () => link.State == LinkState.Connected && !Of<RingFeature>().Ringing, 30);
                await phone.TapAsync("Home");
            }
            finally
            {
                Of<RingFeature>().Changed -= changed;
            }
        }

        async Task PhoneClipboard()
        {
            using (var saved = new ClipboardSnapshot())
            try
            {
                PopupsOn(PopupKind.Errors);
                var mark = toasts.Count;
                var fromPhone = "duet-e2e-from-phone-" + Guid.NewGuid().ToString("N");
                await phone.ShellAsync("am start -a android.intent.action.SEND -t text/plain --es android.intent.extra.TEXT " + fromPhone + " -n " + Phone.Package + "/.ui.ShareActivity");
                await Toasted("Copied from", mark, 15);
                Expect(ClipboardText.TryGet() == fromPhone, "the PC clipboard to hold the phone's text");
                var fromPc = "duet-e2e-from-pc-" + Guid.NewGuid().ToString("N");
                Expect(ClipboardText.TrySet(fromPc), "the PC clipboard to accept the test text");
                mark = toasts.Count;
                Of<ClipboardFeature>().SendClipboard();
                await Toasted("Sent to", mark, 5);
                Expect(ClipboardText.TrySet("duet-e2e-placeholder"), "the PC clipboard to accept a placeholder");
                await phone.LaunchAsync();
                await phone.TapAsync("Send clipboard");
                await Until("the phone to send the PC's text back", () => ClipboardText.TryGet() == fromPc, 15);
            }
            finally
            {
                saved.Restore();
                if (saved.Lost.Count > 0) Console.WriteLine("  clipboard formats not restored: " + string.Join(", ", saved.Lost));
            }
        }

        async Task PhoneFiles()
        {
            var name = "duet-e2e-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".bin";
            var path = Path.Combine(Log.DataDir, name);
            var bytes = new byte[3 * 1024 * 1024 + 123];
            new Random().NextBytes(bytes);
            File.WriteAllBytes(path, bytes);
            string hash;
            using (var sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
            PopupsOn(PopupKind.Errors);
            var mark = toasts.Count;
            Of<FilesFeature>().SendFiles(new[] { path });
            await Toasted("Sent to", mark, 60);
            Expect((await phone.ShellAsync("sha256sum /sdcard/Download/Duet/" + name)).StartsWith(hash), "the file on the phone to have the same SHA-256");
            var query = await phone.ShellAsync("content query --uri content://media/external/downloads --projection _id --where \\\"_display_name='" + name + "'\\\"");
            var id = Regex.Match(query, @"_id=(\d+)");
            Expect(id.Success, "MediaStore to list the received file, got: " + query);
            try
            {
                mark = toasts.Count;
                await phone.ShellAsync("am start -a android.intent.action.SEND -t application/octet-stream --eu android.intent.extra.STREAM content://media/external/downloads/" + id.Groups[1].Value + " " + Phone.Package);
                var received = await Toasted("Received from", mark, 60);
                try
                {
                    using (var sha = SHA256.Create())
                        Expect(BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(received.Item3))).Replace("-", "").ToLowerInvariant() == hash, "the file received from the phone to have the same SHA-256");
                }
                finally
                {
                    File.Delete(received.Item3);
                }
            }
            finally
            {
                await phone.ShellAsync("content delete --uri content://media/external/downloads/" + id.Groups[1].Value);
            }
        }

        async Task AllowNotificationAccess()
        {
            var listener = (await phone.ShellAsync("cmd package query-services --brief -a android.service.notification.NotificationListenerService"))
                .Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith(Phone.Package + "/"));
            Expect(listener != null, "the phone app to declare a notification listener");
            await phone.ShellAsync("cmd notification allow_listener " + listener);
            await Task.Delay(3000);
        }

        async Task PhoneNotification()
        {
            await AllowNotificationAccess();
            var text = "duet-e2e-" + Guid.NewGuid().ToString("N");
            await phone.ShellAsync("cmd notification post -t DuetE2E duet-e2e " + text);
            await Until("the notification to reach the PC", () => Of<NotificationsFeature>().Items.Any(n => n.Text == text && n.Title == "DuetE2E"), 20);
        }

        async Task PhoneDisconnectFromPc()
        {
            await phone.LaunchAsync();
            await phone.TapAsync("Home");
            link.Disconnect();
            Expect(link.State == LinkState.Disconnected, "state Disconnected, not " + link.State);
            await phone.WaitForAsync("its Connect button", n => n.Text == "Connect", 15);
            await Task.Delay(5000);
            Expect(link.State == LinkState.Disconnected, "the PC to stay disconnected");
            link.Reconnect();
            await Until("the PC to resume the session", () => link.State == LinkState.Connected, 30);
            await phone.WaitForAsync("that it is connected", n => n.Text.StartsWith("Connected"), 15);
        }

        async Task PhoneDisconnectFromPhone()
        {
            PopupsOn(PopupKind.Connection);
            var mark = toasts.Count;
            await phone.LaunchAsync();
            await phone.TapAsync("Home");
            await phone.TapAsync("More");
            await phone.TapAsync("Disconnect");
            await Until("the PC to see the phone disconnect", () => link.State == LinkState.Disconnected, 15);
            await Toasted("Disconnected from", mark, 5);
            await Task.Delay(5000);
            Expect(link.State == LinkState.Disconnected, "the PC to stay disconnected");
            await phone.TapAsync("Connect");
            await Until("the phone to resume the session", () => link.State == LinkState.Connected, 30);
        }

        async Task PhoneReconnect()
        {
            await phone.ShellAsync("am force-stop " + Phone.Package);
            await Until("the PC to lose the session", () => link.State != LinkState.Connected, 20);
            await phone.LaunchAsync();
            await Until("the PC to reconnect", () => link.State == LinkState.Connected, 45);
        }

        Task<string> RawFirstLine(string line, PairedPhone paired) => Task.Run(() =>
        {
            using (var channel = TlsChannel.Open(Route.WiFi(IPAddress.Loopback, paired.Port), Route.SessionService, paired.Fingerprint, 4000))
            {
                channel.Stream.ReadTimeout = 10000;
                var bytes = Encoding.UTF8.GetBytes(line + "\n");
                try
                {
                    channel.Stream.Write(bytes, 0, bytes.Length);
                    channel.Stream.Flush();
                    return channel.ReadLine() ?? "(closed)";
                }
                catch (IOException error) when (!(error.InnerException is SocketException socket && socket.SocketErrorCode == SocketError.TimedOut))
                {
                    return "(closed: " + error.Message + ")";
                }
            }
        });

        async Task PhoneMalformed()
        {
            var paired = link.Phone;
            var hello = await RawFirstLine("{\"t\":\"hello\",\"v\":1}", paired);
            Expect(hello.Contains("\"malformed\""), "a hello without fields to be rejected as malformed, got " + hello);
            var pair = await RawFirstLine("{\"t\":\"pair\",\"v\":1,\"pcId\":\"e2e\"}", paired);
            Expect(pair.Contains("\"malformed\""), "a pair without a commit to be rejected as malformed, got " + pair);
            var garbage = await RawFirstLine("not json", paired);
            Expect(garbage.StartsWith("(closed") || garbage.Contains("\"rejected\""), "a line that is not JSON to be refused, got " + garbage);
            var oversized = await RawFirstLine(new string('a', 1024 * 1024 + 16), paired);
            Expect(oversized.StartsWith("(closed") || oversized.Contains("\"rejected\""), "a line over 1 MiB to be refused, got " + oversized);
            await Task.Delay(3000);
            Expect(link.State == LinkState.Connected, "the PC's own session to survive, state " + link.State);
        }

        async Task PhoneForget()
        {
            await AgreeToDisclosure();
            var paired = link.Phone;
            var token = paired.Token;
            await phone.ShellAsync("pm grant " + Phone.Package + " android.permission.CAMERA");
            await phone.LaunchAsync();
            var recorder = new StreamRecorder(dispatcher);
            link.OpenStream("camera", CameraParameters(), recorder);
            await Until("a camera stream before Forget", () => recorder.ReadyParameters != null || recorder.EndReason != null, 20);
            Expect(recorder.EndReason == null, "a running camera stream, it ended: " + recorder.EndReason);
            Func<Task<bool>> cameraHeld = async () => System.Text.RegularExpressions.Regex.Match(await phone.ShellAsync("dumpsys media.camera"), @"Active Camera Clients:\s*\n\s*(\S.*)").Groups[1].Value.Trim() != "[]";
            Expect(await cameraHeld(), "the phone to hold its camera during the stream");
            link.Forget();
            Expect(link.State == LinkState.NotPaired, "state NotPaired, not " + link.State);
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (await cameraHeld())
            {
                Expect(DateTime.UtcNow < deadline, "the phone to stop the camera stream after Forget");
                await Task.Delay(500);
            }
            await Task.Delay(2000);
            var hello = await RawFirstLine(Json.Write(Json.Message("hello", "v", 1, "pcId", link.PcId, "pcName", Environment.MachineName, "token", token, "app", "e2e", "resume", false)), paired);
            Expect(hello.Contains("\"unknown-pc\""), "the phone to have forgotten this PC, got " + hello);

            await StartEmulatorPairing();
            await phone.TapAsync("Pair");
            await Until("the PC to pair with the emulator again", () => link.State == LinkState.Connected, 20);
            await phone.TapAsync("Settings");
            var row = await phone.WaitForAsync("the row that forgets the PC", n => n.Text.StartsWith("Forget "), 15);
            await phone.ShellAsync("input tap " + row.X + " " + row.Y);
            await phone.TapAsync("Forget");
            await Until("the PC to be told the phone forgot it", () => link.Phone == null && link.State == LinkState.NotPaired, 10);
            await Task.Delay(15000);
            Expect(link.Phone == null && link.State == LinkState.NotPaired, "the PC to stay unpaired and stop reconnecting after the phone forgot it, state " + link.State);
        }
    }
}
