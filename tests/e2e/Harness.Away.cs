using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        sealed class LocalRelay : IDisposable
        {
            readonly Process process;

            public int Port { get; }

            public string Address => "ws://127.0.0.1:" + Port;

            public LocalRelay(string repository)
            {
                var listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                Port = ((IPEndPoint)listener.LocalEndpoint).Port;
                listener.Stop();
                process = Process.Start(new ProcessStartInfo("node", "\"" + Path.Combine(repository, "relay", "local.mjs") + "\" " + Port)
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                });
                process.OutputDataReceived += (sender, line) => { };
                process.ErrorDataReceived += (sender, line) => { };
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                for (var attempt = 0; ; attempt++)
                {
                    try
                    {
                        using (var probe = new TcpClient()) probe.Connect(IPAddress.Loopback, Port);
                        return;
                    }
                    catch (SocketException) when (attempt < 50)
                    {
                        Thread.Sleep(100);
                    }
                }
            }

            public async Task<bool> PeerPresent(string room, string role)
            {
                using (var socket = new ClientWebSocket())
                using (var timeout = new CancellationTokenSource(3000))
                {
                    await socket.ConnectAsync(new Uri(Address + "/v1/room/" + room + "?role=" + role), timeout.Token);
                    try
                    {
                        var buffer = new ArraySegment<byte>(new byte[256]);
                        var received = await socket.ReceiveAsync(buffer, timeout.Token);
                        return received.MessageType == WebSocketMessageType.Text && Encoding.UTF8.GetString(buffer.Array, 0, received.Count).Contains("\"ready\":true");
                    }
                    catch (OperationCanceledException)
                    {
                        return false;
                    }
                }
            }

            public void Dispose()
            {
                if (!process.HasExited) process.Kill();
                process.Dispose();
            }
        }

        async Task CutLocalRoute()
        {
            await phone.RunAsync("emu redir del tcp:47821");
            await phone.RunAsync("emu redir del udp:47822");
            typeof(PhoneLink).GetMethod("Detach", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(link, new object[] { "harness: local route cut", null });
        }

        async Task RestoreLocalRoute()
        {
            var redirects = await phone.RunAsync("emu redir list");
            if (!redirects.Contains("tcp:47821")) await phone.RunAsync("emu redir add tcp:47821:47821");
            if (!redirects.Contains("udp:47822")) await phone.RunAsync("emu redir add udp:47822:47820");
        }

        async Task EnterAway(LocalRelay server, string room)
        {
            await phone.LaunchAsync();
            Expect(link.RelayAddress.Set(server.Address) && link.Away.Set(true), "the PC to accept the loopback relay address and turn Away on");
            await phone.TapAsync("Settings");
            await phone.WaitForAsync("the relay address the PC shared", n => n.Text == server.Address, 15);
            await phone.TapAsync("Home");
            Expect(link.State == LinkState.Connected && !link.OverRelay, "the local session to stay up while Away is on");
            Expect(!await server.PeerPresent(room, "pc") && !await server.PeerPresent(room, "phone"), "neither side to dial the relay while the local session is up");

            await CutLocalRoute();
            await Until("the PC to meet the phone through the relay", () => LinkText.State(link) == "Connected · Away" && link.OverRelay, 90);
            Expect(LinkText.Detail(link) == "Over the internet. Audio, phone screen, camera and files need the same network.", "the PC's Away detail, got " + LinkText.Detail(link));
            await phone.WaitForAsync("Connected · Away on the phone", n => n.Text == "Connected · Away", 15);
        }

        async Task LeaveAway()
        {
            await RestoreLocalRoute();
            await Until("the session to move back to Wi-Fi", () => LinkText.State(link) == "Connected · Wi-Fi" && !link.OverRelay, 60);
            await phone.WaitForAsync("Connected · Wi-Fi on the phone", n => n.Text == "Connected · Wi-Fi", 15);
        }

        async Task PhoneAway()
        {
            var repository = Path.GetFullPath(Path.Combine(nativeTools, "..", "..", ".."));
            var room = RelayRoom.Control(link.Phone.Token);
            using (var server = new LocalRelay(repository))
            {
                await phone.RunAsync("reverse tcp:" + server.Port + " tcp:" + server.Port);
                try
                {
                    await EnterAway(server, room);

                    PopupsOn(PopupKind.Errors);
                    var mark = toasts.Count;
                    using (var saved = new ClipboardSnapshot())
                    try
                    {
                        var fromPhone = "duet-e2e-away-from-phone-" + Guid.NewGuid().ToString("N");
                        await phone.ShellAsync("am start -a android.intent.action.SEND -t text/plain --es android.intent.extra.TEXT " + fromPhone + " " + Phone.Package);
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

                    var refused = new StreamRecorder(dispatcher);
                    link.OpenStream("screen", ScreenParameters(), refused);
                    await Until("the phone's screen stream to be refused", () => refused.EndReason != null, 5);
                    Expect(refused.EndReason == "needs-wifi", "the phone's screen stream to be refused with needs-wifi over Away, got " + refused.EndReason);
                    Expect(link.OverRelay && link.IsConnected, "the control session to stay on the relay after the refusal");

                    await LeaveAway();

                    Expect(link.Away.Set(false), "the PC to turn Away off");
                    await Task.Delay(2000);
                    await CutLocalRoute();
                    await Until("the link to lose the phone", () => !link.IsConnected, 10);
                    await Task.Delay(30000);
                    Expect(!link.OverRelay && !link.IsConnected, "no relay session with Away off");
                    Expect(!await server.PeerPresent(room, "phone"), "the PC not to dial the relay with Away off");
                    Expect(!await server.PeerPresent(room, "pc"), "the phone not to dial the relay with Away off");
                }
                finally
                {
                    link.Away.Set(false);
                    link.RelayAddress.Set(Settings.DefaultRelayUrl);
                    await RestoreLocalRoute();
                    await phone.RunAsync("reverse --remove tcp:" + server.Port);
                }
            }
            await Until("the PC to reconnect over Wi-Fi", () => link.State == LinkState.Connected, 60);
        }
    }
}
