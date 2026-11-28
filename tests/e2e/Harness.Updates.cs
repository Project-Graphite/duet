using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        static Dictionary<string, object> Asset(string name, string url, byte[] bytes, string digest = null, long? size = null) => new Dictionary<string, object>
        {
            ["name"] = name,
            ["browser_download_url"] = url,
            ["size"] = size ?? bytes.Length,
            ["digest"] = digest ?? "sha256:" + TlsChannel.Hex(SHA256.Create().ComputeHash(bytes))
        };

        async Task<UpdateState> CheckAgainst(UpdateServer server, string tag, params Dictionary<string, object>[] assets)
        {
            server.Files["/api"] = System.Text.Encoding.UTF8.GetBytes(Json.Write(new Dictionary<string, object> { ["tag_name"] = tag, ["body"] = "## What's new\n**Faster** updates\n" + new string('x', 20000), ["assets"] = assets }));
            var updates = Of<UpdateFeature>();
            updates.Check();
            await Until("the check to finish", () => updates.State != UpdateState.Checking && updates.State != UpdateState.Downloading, 20);
            return updates.State;
        }

        async Task ReconnectFakeAs(string app)
        {
            fakeSession.Dispose();
            (fakeSession, _) = await fake.AcceptHelloAsync(25);
            var welcome = FakePhone.Welcome;
            welcome["app"] = app;
            fakeSession.Write(welcome);
            await Until("the PC to reconnect", () => link.State == LinkState.Connected, 10);
        }

        async Task FakeUpdate()
        {
            var updates = Of<UpdateFeature>();
            var folder = Path.Combine(Log.DataDir, "updates");
            using (var server = new UpdateServer())
            {
                UpdateFeature.Source = new UpdateSource { Api = server.Url("127.0.0.1", "/api"), Scheme = "http", AssetHosts = new[] { "127.0.0.1" }, Installed = "1.3.1" };
                var setup = new byte[300000];
                var apk = new byte[200000];
                new Random(7).NextBytes(setup);
                new Random(8).NextBytes(apk);
                server.Files["/files/Duet-Setup-1.3.2.exe"] = setup;
                server.Files["/files/Duet-1.3.2.apk"] = apk;

                await ReconnectFakeAs("1.3.0");

                var newer = await CheckAgainst(server, "v1.3.2", Asset("Duet-Setup-1.3.2.exe", server.Url("127.0.0.1", "/redirect/Duet-Setup-1.3.2.exe"), setup), Asset("Duet-1.3.2.apk", server.Url("127.0.0.1", "/redirect/Duet-1.3.2.apk"), apk));
                Expect(newer == UpdateState.Ready && updates.Summary == "Update to 1.3.2 ready" && updates.Notice == "Update to 1.3.2", "a newer release downloaded and ready, got " + updates.Summary);
                Expect(File.ReadAllBytes(Path.Combine(folder, "1.3.2", "Duet-Setup-1.3.2.exe")).SequenceEqual(setup) && File.ReadAllBytes(Path.Combine(folder, "1.3.2", "Duet-1.3.2.apk")).SequenceEqual(apk), "both files verified in updates\\1.3.2");
                Expect(updates.Notes.StartsWith("What's new\nFaster updates") && System.Text.Encoding.UTF8.GetByteCount(updates.Notes) <= 8192, "plain notes capped at 8 KiB");
                Expect(updates.TrayItems().Single().Label == "Update to 1.3.2", "the tray item");
                Expect(!toasts.Any(t => t.Item1.StartsWith("Duet 1.3.2")) && updates.Unread == 1, "no update pop-up while pop-ups are off, the update counted for the tray");
                var window = new MainWindow(link, features);
                try
                {
                    ((System.Windows.Controls.Primitives.ToggleButton)Root(window).FindName("AboutNav")).IsChecked = true;
                    Snapshot(window, "84-about-update-ready");
                }
                finally
                {
                    window.Close();
                }
                var offer = await PcSent("appUpdate", message => message.Str("t") == "appUpdate");
                Expect(offer.Str("version") == "1.3.2" && offer.Long("size") == apk.Length && offer.Str("sha256") == TlsChannel.Hex(SHA256.Create().ComputeHash(apk)) && offer.Str("notes") == updates.Notes, "appUpdate with version, size, sha256 and notes, got " + Json.Write(offer).Substring(0, 120));

                fakeSession.Write(Json.Message("appUpdateFetch", "version", "1.3.1"));
                await Task.Delay(1500);
                Expect(!fake.Knocking, "a fetch for a version not offered to be ignored");
                fakeSession.Write(Json.Message("appUpdateFetch", "version", "1.3.2"));
                var (client, stream) = await fake.AcceptRawAsync(10);
                using (client)
                using (stream)
                {
                    var line = new List<byte>();
                    for (var next = stream.ReadByte(); next != '\n'; next = stream.ReadByte()) line.Add((byte)next);
                    var first = Json.Read(System.Text.Encoding.UTF8.GetString(line.ToArray()));
                    Expect(first.Str("t") == "appUpdateGet" && first.Str("pcId") == link.PcId && first.Str("token") == fake.Token && first.Str("version") == "1.3.2", "the transfer's first line, got " + first.Str("t") + " " + first.Str("version"));
                    var received = new MemoryStream();
                    stream.CopyTo(received);
                    Expect(received.ToArray().SequenceEqual(apk), "exactly the APK's bytes, got " + received.Length);
                }

                await ReconnectFakeAs("1.3.2");
                Expect(await CheckAgainst(server, "v1.3.1") == UpdateState.UpToDate && updates.Summary == "Up to date" && !Directory.EnumerateFileSystemEntries(folder).Any(), "the same version up to date with old files deleted");
                Expect(await CheckAgainst(server, "v1.3.0") == UpdateState.UpToDate, "an older release up to date");

                server.Files["/files/Duet-Setup-1.3.3.exe"] = setup;
                Expect(await CheckAgainst(server, "v1.3.3", Asset("Duet-Setup-1.3.3.exe", server.Url("127.0.0.1", "/files/Duet-Setup-1.3.3.exe"), setup, "sha256:" + new string('0', 64))) == UpdateState.Failed
                    && updates.Summary == "Couldn't check: Duet-Setup-1.3.3.exe didn't match its checksum" && !Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Any(), "a digest mismatch reported with the file deleted, got " + updates.Summary);
                var asked = server.Requests.Count;
                Expect(await CheckAgainst(server, "v1.3.3", Asset("Duet-Setup-1.3.3.exe", server.Url("localhost", "/files/Duet-Setup-1.3.3.exe"), setup)) == UpdateState.Failed
                    && updates.Summary == "Couldn't check: a download pointed outside GitHub" && server.Requests.Count == asked + 1, "an asset on a foreign host refused without a request, got " + updates.Summary);
                Expect(await CheckAgainst(server, "v1.3.3", Asset("Duet-Setup-1.3.3.exe", server.Url("127.0.0.1", "/files/Duet-Setup-1.3.3.exe"), setup, size: 65L * 1024 * 1024)) == UpdateState.Failed
                    && updates.Summary == "Couldn't check: Duet-Setup-1.3.3.exe is too large", "an oversized asset refused, got " + updates.Summary);
                Expect(updates.Notice == null && !updates.TrayItems().Any(), "no update notice after a failure");

                PopupsOn(PopupKind.Updates);
                var mark = toasts.Count;
                server.Files["/files/Duet-Setup-1.3.4.exe"] = setup;
                Expect(await CheckAgainst(server, "v1.3.4", Asset("Duet-Setup-1.3.4.exe", server.Url("127.0.0.1", "/files/Duet-Setup-1.3.4.exe"), setup)) == UpdateState.Ready, "a newer release ready again");
                await Toasted("Duet 1.3.4 is ready", mark, 5);
            }
        }
    }
}
