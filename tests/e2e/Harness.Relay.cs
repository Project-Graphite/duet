using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        sealed class RelayServer : IDisposable
        {
            readonly string code;
            readonly string data = Path.Combine(Log.DataDir, "relay-" + Guid.NewGuid().ToString("N"));
            readonly int port;
            readonly StringBuilder said = new StringBuilder();
            Process node;

            public RelayServer(string code)
            {
                this.code = code;
                var free = new TcpListener(IPAddress.Loopback, 0);
                free.Start();
                port = ((IPEndPoint)free.LocalEndpoint).Port;
                free.Stop();
                Directory.CreateDirectory(data);
            }

            public string Host => "127.0.0.1:" + port;
            public int Port => port;
            public string OwnerLink => Regex.Match(Said, @"https://\S+").Value;

            string Said
            {
                get { lock (said) return said.ToString(); }
            }

            public async Task Start()
            {
                lock (said) said.Clear();
                var start = new ProcessStartInfo("node", "\"" + code + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                foreach (var setting in new Dictionary<string, string> { ["HOST"] = Host, ["PORT"] = port.ToString(), ["DATA"] = data }) start.EnvironmentVariables[setting.Key] = setting.Value;
                node = Process.Start(start);
                DataReceivedEventHandler hear = (s, e) => { lock (said) said.AppendLine(e.Data); };
                node.OutputDataReceived += hear;
                node.ErrorDataReceived += hear;
                node.BeginOutputReadLine();
                node.BeginErrorReadLine();
                await Until("the relay to start, it said: " + Said, () => Said.Contains("on port " + port), 60);
            }

            public void Stop()
            {
                if (node == null) return;
                if (!node.HasExited) node.Kill();
                node.WaitForExit(5000);
                node.Dispose();
                node = null;
            }

            public void Dispose() => Stop();
        }

        async Task JoinRelayFromSettings(RelayServer server)
        {
            await Until("the owner's link from the relay", () => server.OwnerLink.Length > 0, 10);
            var window = new MainWindow(link, features);
            try
            {
                window.OfferInvite(server.OwnerLink);
                await Task.Yield();
                Expect(OnPage<Button>(window, "JoinButton").IsEnabled && OnPage<TextBlock>(window, "JoinNote").Text.StartsWith("Joins " + server.Host + "."), "an invite link to say which relay it joins");
                OnPage<Button>(window, "JoinButton").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                await Until("the PC to join the relay", () => link.Relay.State == RelayState.Ready, 10);
                await Until("the owner's controls", () => OnPage<FrameworkElement>(window, "OwnerPanel").Visibility == Visibility.Visible && OnPage<FrameworkElement>(window, "JoinRow").Visibility == Visibility.Collapsed, 5);
            }
            finally
            {
                window.Close();
            }
        }

        async Task FakeRelay()
        {
            if (fake == null) await FakePair();
            var previousConnectOver = link.Settings.ConnectOver;
            link.Settings.ConnectOver = ConnectOver.Auto;
            link.ApplyConnectOver();
            var paused = false;
            using (var server = new RelayServer(relayCode))
            using (var phoneKey = RelayKey.Open(RelayKey.CreateSealed()))
            {
                try
                {
                    await RenderAwaySettings("relay-none", null);
                    await server.Start();
                    await JoinRelayFromSettings(server);
                    Expect(link.Relay.Owner && Settings.Load().Relay.Host == server.Host && link.Settings.Away && link.AwayListenEndpoint == null && link.AwayReachability == null,
                        "joining to turn Away on without opening a port");
                    var offered = (await PcSent("the relay for the phone", message => message.Str("t") == "awayEndpoints" && message["relay"] != null))["relay"] as Dictionary<string, object>;
                    Expect(offered.Str("host") == server.Host && offered.Str("device") == link.Relay.Device, "the relay's name and the PC's device id for the phone");
                    fakeSession.Write(Json.Message("relayKey", "key", phoneKey.Public));
                    await Until("the phone's relay key to be kept", () => Settings.Load().Relay.PhoneKey == phoneKey.Public, 5);
                    await RenderAwaySettings("relay-owner", null);

                    fake.PauseWiFi();
                    paused = true;
                    fakeSession.Dispose();
                    await Until("the PC to lose Wi-Fi", () => !link.IsConnected, 8);
                    await ConnectThroughRelay(server, phoneKey);
                    Expect(link.Route.Relay == server.Host && LinkText.Detail(link) == "Through " + server.Host + ". May use mobile data.", "the PC to say which relay it uses, got " + LinkText.Detail(link));
                    await RelayStream(server, phoneKey);
                    var owner = (await link.Relay.People()).Single();
                    Expect(owner.Owner && owner.Online && owner.Used > 8 * 1024 * 1024 && link.Relay.Used == owner.Used, "the owner's traffic to be counted, got " + owner.Used);

                    var control = fakeSession;
                    server.Stop();
                    await Until("the session to end with the relay", () => !link.IsConnected && control.EndReason != null, 10);
                    await server.Start();
                    Expect(server.OwnerLink.Length == 0, "a relay that has an owner not to print another owner link");
                    link.Relay.Refresh();
                    await ConnectThroughRelay(server, phoneKey);

                    await RelayGuests(server);
                    server.Stop();
                    await Until("the PC to notice that the relay is gone", () => link.Relay.State != RelayState.Ready, 10);
                    link.Relay.ForgetPhone();
                    Expect(Settings.Load().Relay.Forgotten.Count == 1, "a phone forgotten while the relay is away to be remembered for later");
                    await server.Start();
                    link.Relay.Refresh();
                    await Until("the relay to forget the phone too", () => Settings.Load().Relay.Forgotten.Count == 0, 20);
                    fake.ResumeWiFi();
                    paused = false;
                    await LeaveRelayFromSettings(server);
                }
                finally
                {
                    if (paused) fake.ResumeWiFi();
                    if (link.Relay.Joined) await link.LeaveRelay();
                    link.Away.Set(false);
                    link.Settings.ConnectOver = previousConnectOver;
                    link.ApplyConnectOver();
                }
            }
            await BackOnWiFi();
        }

        async Task BackOnWiFi()
        {
            var accepting = fake.AcceptHelloAsync(20);
            while (await Task.WhenAny(accepting, Task.Delay(500)) != accepting) relay.Announce(fake.AnnounceAs(FakePhone.Id, "Fake phone", "Fake"));
            (fakeSession, _) = await accepting;
            fakeSession.Write(FakePhone.Welcome);
            await Until("Connected · Wi-Fi", () => LinkText.State(link) == "Connected · Wi-Fi", 8);
        }

        async Task ConnectThroughRelay(RelayServer server, RelayKey phoneKey)
        {
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    fakeSession = await fake.JoinRelay(server.Host, phoneKey, link.Relay.Device, fake.AwayOpening());
                    break;
                }
                catch (IOException) when (attempt < 10)
                {
                    await Task.Delay(1000);
                }
            }
            var hello = await fakeSession.ReadAsync(5);
            Expect(hello.Str("t") == "hello" && hello.Str("token") == fake.Token, "the pinned TLS session to open through the relay");
            fakeSession.Write(FakePhone.Welcome);
            await Until("Connected · Away through the relay", () => LinkText.State(link) == "Connected · Away", 5);
        }

        async Task RelayStream(RelayServer server, RelayKey phoneKey)
        {
            var stream = new StreamRecorder(dispatcher);
            var clock = Stopwatch.StartNew();
            link.OpenStream("screen", ScreenParameters(), stream);
            var request = await PcSent("a screen pipe request", message => message.Str("t") == "awayPipe");
            using (var pipe = await fake.JoinRelay(server.Host, phoneKey, link.Relay.Device, fake.AwayOpening(1, request.Str("id"))))
            {
                Expect((await pipe.ReadAsync(5)).Str("t") == "screen", "the screen opening through the relay");
                pipe.Write(Json.Message("streamReady"));
                await Until("the stream to be ready", () => stream.ReadyParameters != null, 5);
                var opened = clock.ElapsedMilliseconds;
                var picture = new byte[1024 * 1024];
                new Random(3).NextBytes(picture);
                clock.Restart();
                await Task.Run(() =>
                {
                    for (var i = 0; i < 8; i++) pipe.WriteBytes(StreamRecorder.Encode(PacketFlags.KeyFrame, i, picture));
                });
                await Until("8 MB through the relay", () => stream.Packets.Length == 8, 20);
                Console.WriteLine("  a stream through the relay opened in " + opened + " ms, 8 MB took " + clock.ElapsedMilliseconds + " ms");
                Expect(stream.Packets.All(packet => packet.Payload.SequenceEqual(picture)) && link.IsConnected, "the stream to arrive unchanged while control stays connected");
                pipe.WriteBytes(StreamRecorder.Encode(PacketFlags.End, 0, Encoding.UTF8.GetBytes("stopped-on-phone")));
                await Until("the stream to end", () => stream.EndReason == "stopped-on-phone", 5);
            }
        }

        async Task RelayGuests(RelayServer server)
        {
            var invite = RelayInvite.Parse(await link.Relay.Invite("Sam"));
            Expect(invite?.Host == server.Host, "an invite link for the same relay");
            using (var guest = RelayKey.Open(RelayKey.CreateSealed()))
            {
                Func<Task<Dictionary<string, object>>> join = async () =>
                {
                    using (var line = await RelaySocket.Open(server.Host, CancellationToken.None))
                        return await line.Ask(Json.Message("join", "key", guest.Public, "name", "Sam's PC", "invite", invite.Code,
                            "proof", guest.Prove(server.Host, line.Nonce, "join", TlsChannel.Hex(TlsChannel.SHA256Hash(Encoding.UTF8.GetBytes(invite.Code))))), CancellationToken.None);
                };
                Expect((await join()).Str("name") == "Sam", "the guest to join under the name the owner gave");
                try
                {
                    await join();
                    throw new ScenarioFailure("expected an invite to work only once");
                }
                catch (RelayRefused refused)
                {
                    Expect(refused.Reason == "invalid-invite", "a used invite to be refused, got " + refused.Reason);
                }
                try
                {
                    (await FakePhone.CallRelay(server.Host, guest, link.Relay.Device)).Dispose();
                    throw new ScenarioFailure("expected a guest to be unable to call the owner's PC");
                }
                catch (RelayRefused refused)
                {
                    Expect(refused.Reason == "unknown-peer", "a guest's call to the owner's PC to be refused, got " + refused.Reason);
                }
            }
            var people = await link.Relay.People();
            Expect(people.Length == 2 && people[0].Owner && people[1].Name == "Sam" && !people[1].Online, "the owner to see both people");
            await RenderAwaySettings("relay-guests", null);
            await link.Relay.Remove(people[1]);
            Expect((await link.Relay.People()).Length == 1, "the owner to remove the guest");
        }

        async Task LeaveRelayFromSettings(RelayServer server)
        {
            var window = new MainWindow(link, features);
            try
            {
                Navigate(window, "Settings");
                await Task.Yield();
                var leave = OnPage<Button>(window, "LeaveButton");
                leave.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Expect(link.Relay.Joined && (string)leave.Content == "Leave for good?", "leaving to ask first");
                leave.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                await Until("the PC to leave the relay", () => !link.Relay.Joined, 10);
                await Until("Away to be off again", () => !link.Settings.Away && Settings.Load().Relay == null && link.Settings.AwayDirect, 5);
                await Until("the join row to come back", () => OnPage<FrameworkElement>(window, "JoinRow").Visibility == Visibility.Visible, 5);
            }
            finally
            {
                window.Close();
            }
        }

        async Task PhoneRelay()
        {
            connectOverBeforeAway = link.Settings.ConnectOver;
            link.Settings.ConnectOver = ConnectOver.Auto;
            link.ApplyConnectOver();
            using (var server = new RelayServer(relayCode))
            {
                try
                {
                    await server.Start();
                    await phone.RunAsync("reverse tcp:" + server.Port + " tcp:" + server.Port);
                    await link.JoinRelay(RelayInvite.Parse(server.OwnerLink));
                    await Until("the phone to send its relay key", () => Settings.Load().Relay.PhoneKey != null, 15);
                    await PhoneConnection();
                    await phone.WaitForAsync("the relay's name on the phone", n => n.Text == "Through " + server.Host, 15);
                    await PhoneHome();

                    var clock = Stopwatch.StartNew();
                    await LoseLocalRoute();
                    await Until("the phone to connect through the relay", () => link.OverAway && link.Route.Relay == server.Host && !link.Switching, 40);
                    Console.WriteLine("  Wi-Fi to the relay: " + clock.ElapsedMilliseconds + " ms");
                    await phone.WaitForAsync("Connected · Away on the phone", n => n.Text == "Connected · Away", 15);

                    var bytes = new byte[4 * 1024 * 1024];
                    new Random(11).NextBytes(bytes);
                    await phone.ShellAsync("appops set " + Phone.Package + " MANAGE_EXTERNAL_STORAGE allow");
                    var file = "/Download/duet-relay-" + Guid.NewGuid().ToString("N") + ".bin";
                    clock.Restart();
                    await Task.Run(() => Expect(PhoneTransfer.Put(link, Json.Message("fsPut", "path", file, "size", bytes.Length), new MemoryStream(bytes)).Str("t") == "fsSaved", "the phone to save an upload sent through the relay"));
                    var sent = clock.ElapsedMilliseconds;
                    var copied = new MemoryStream();
                    clock.Restart();
                    await Task.Run(() => PhoneTransfer.Fetch(link, Json.Message("fsGet", "path", file), copied, bytes.Length));
                    Console.WriteLine("  4 MB through the relay: to the phone " + sent + " ms, back " + clock.ElapsedMilliseconds + " ms");
                    await phone.ShellAsync("rm /sdcard" + file);
                    Expect(copied.ToArray().SequenceEqual(bytes), "a file sent and copied back through the relay to be unchanged");

                    server.Stop();
                    await Until("the session to notice the relay is gone", () => !link.IsConnected || link.Switching, 15);
                    await server.Start();
                    link.Relay.Refresh();
                    await phone.LaunchAsync();
                    await Until("the phone to come back when the relay does", () => link.OverAway && link.Route.Relay == server.Host && !link.Switching, 60);
                    await LeaveAway();
                }
                finally
                {
                    await RestoreLocalRoute();
                    if (link.Relay.Joined) await link.LeaveRelay();
                    link.Away.Set(false);
                    link.Settings.ConnectOver = connectOverBeforeAway;
                    link.ApplyConnectOver();
                    await phone.RunAsync("reverse --remove tcp:" + server.Port);
                }
            }
        }
    }
}
