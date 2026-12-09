using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Documents;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        Task UiChangelog()
        {
            var window = new MainWindow(link, features);
            try
            {
                OpenAbout(window);
                var changelog = OnPage<Expander>(window, "ChangelogDisclosure");
                Expect(changelog != null, "Changelog under About and updates");
                changelog.IsExpanded = true;
                var releases = ((StackPanel)changelog.Content).Children.OfType<Expander>().ToList();
                Expect(releases.Count >= 20 && releases.Last().Header.Equals("Duet 1.0.0"), "the complete release history");
                var release = releases.Single(entry => entry.Header.Equals("Duet 2.8.1"));
                release.IsExpanded = true;
                var notes = string.Concat(((TextBlock)release.Content).Inlines.OfType<Run>().Select(run => run.Text));
                Expect(notes.Contains("• Automatic phone audio") && notes.Contains("Keep the phone display dark") && !notes.Contains("**"), "readable release notes, got " + notes);
                return Task.CompletedTask;
            }
            finally
            {
                window.Close();
            }
        }

        async Task PhoneChangelog()
        {
            await PhoneHome();
            await phone.TapAsync("Settings");
            await phone.TapScrolledAsync("About Duet", restore: false, maxY: 2200);
            await phone.TapScrolledAsync("Changelog");
            await phone.TapScrolledAsync("Duet 1.0.0", restore: false, maxY: 2200);
            await phone.WaitForAsync("the first release notes", node => node.Text.StartsWith("• First release:"), 10);
            await phone.ShellAsync("input keyevent KEYCODE_BACK");
            await phone.WaitForAsync("the changelog at the previous scroll position", node => node.Text == "Duet 1.0.0", 10);
        }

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
                    OpenAbout(window);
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
                Expect(await CheckAgainst(server, "v1.3.3", Asset("Duet-Setup-1.3.3.exe", server.Url("127.0.0.1", "/files/missing.exe"), setup)) == UpdateState.Failed
                    && updates.Summary == "Couldn't check: GitHub answered 404", "an error status reported without closing Duet, got " + updates.Summary);
                Expect(updates.Notice == null && !updates.TrayItems().Any(), "no update notice after a failure");

                PopupsOn(PopupKind.Updates);
                var mark = toasts.Count;
                server.Files["/files/Duet-Setup-1.3.4.exe"] = setup;
                Expect(await CheckAgainst(server, "v1.3.4", Asset("Duet-Setup-1.3.4.exe", server.Url("127.0.0.1", "/files/Duet-Setup-1.3.4.exe"), setup)) == UpdateState.Ready, "a newer release ready again");
                await Toasted("Duet 1.3.4 is ready", mark, 5);

                await ManualUpdate(server, updates, folder, setup, apk);
            }
        }

        static void Publish(UpdateServer server, string tag, string body, params Dictionary<string, object>[] assets) =>
            server.Files["/api"] = System.Text.Encoding.UTF8.GetBytes(Json.Write(new Dictionary<string, object> { ["tag_name"] = tag, ["body"] = body, ["assets"] = assets }));

        async Task RetryUpdates(UpdateServer server, UpdateFeature updates, List<System.Diagnostics.ProcessStartInfo> starts, byte[] setup, byte[] apk)
        {
            var broken = (byte[])setup.Clone();
            broken[0] ^= 1;
            var installed = starts.Count;

            server.Files["/files/Duet-Setup-1.3.9.exe"] = broken;
            server.Files["/files/Duet-1.3.9.apk"] = apk;
            Publish(server, "v1.3.9", "background", Asset("Duet-Setup-1.3.9.exe", server.Url("127.0.0.1", "/files/Duet-Setup-1.3.9.exe"), setup), Asset("Duet-1.3.9.apk", server.Url("127.0.0.1", "/files/Duet-1.3.9.apk"), apk));
            updates.Check();
            await Until("the background download to fail", () => updates.State == UpdateState.Failed, 20);
            Expect(updates.Summary.StartsWith("Couldn't check: "), "a failed background download reported as a check, got " + updates.Summary);
            server.Files["/files/Duet-Setup-1.3.9.exe"] = setup;
            updates.TryAgain();
            await Until("the retried background download to finish", () => updates.State == UpdateState.Ready, 20);
            await Task.Delay(500);
            Expect(starts.Count == installed, "Try again after a failed background download installed nothing, got " + (starts.Count - installed));

            server.Files["/files/Duet-Setup-1.3.10.exe"] = broken;
            Publish(server, "v1.3.10", "install", Asset("Duet-Setup-1.3.10.exe", server.Url("127.0.0.1", "/files/Duet-Setup-1.3.10.exe"), setup), Asset("Duet-1.3.10.apk", server.Url("127.0.0.1", "/files/Duet-1.3.9.apk"), apk));
            updates.CheckNow();
            await Until("the manual check to stop", () => updates.State == UpdateState.Found, 20);
            updates.DownloadAndInstall();
            await Until("the install download to fail", () => updates.State == UpdateState.Failed, 20);
            Expect(updates.Summary.StartsWith("Couldn't update: "), "a failed Download and install reported as an update, got " + updates.Summary);
            server.Files["/files/Duet-Setup-1.3.10.exe"] = setup;
            updates.TryAgain();
            await Until("the retried install to start", () => starts.Count == installed + 1, 20);
            Expect(starts[installed].FileName.EndsWith("Duet-Setup-1.3.10.exe"), "Try again after a failed Download and install installed, got " + starts[installed].FileName);

            Publish(server, "v1.3.11", "slow", Asset("Duet-Setup-1.3.11.exe", server.Url("127.0.0.1", "/files/Duet-Setup-1.3.11.exe"), setup));
            server.Files["/files/Duet-Setup-1.3.11.exe"] = setup;
            updates.CheckNow();
            await Until("the manual check to stop", () => updates.State == UpdateState.Found, 20);
            server.HeaderDelay = 15000;
            try
            {
                var asked = server.Requests.Count;
                updates.DownloadAndInstall();
                await Until("the download to wait for headers", () => server.Requests.Count > asked, 10);
                var waited = System.Diagnostics.Stopwatch.StartNew();
                updates.Cancel();
                await Until("Cancel to return to Found while the server holds back its headers", () => updates.State == UpdateState.Found, 5);
                Expect(waited.Elapsed < TimeSpan.FromSeconds(5) && starts.Count == installed + 1, "Cancel ended a request waiting for headers and installed nothing");
            }
            finally
            {
                server.HeaderDelay = 0;
            }
        }

        async Task StaleOffer(UpdateServer server, UpdateFeature updates, string folder, byte[] setup, byte[] apk)
        {
            var source = UpdateFeature.Source;
            var installed = source.Installed;
            source.Installed = "1.3.7";
            try
            {
                server.Files["/files/Duet-1.3.7.apk"] = apk;
                server.Files["/files/Duet-Setup-1.3.8.exe"] = setup;
                server.Files["/files/Duet-1.3.8.apk"] = apk;
                await ReconnectFakeAs("1.3.6");
                Publish(server, "v1.3.7", "same", Asset("Duet-1.3.7.apk", server.Url("127.0.0.1", "/files/Duet-1.3.7.apk"), apk));
                updates.Check();
                await Until("the phone-only download", () => updates.State == UpdateState.UpToDate && updates.PhoneUpdatePending, 20);
                Expect((await PcSent("the 1.3.7 offer", message => message.Str("t") == "appUpdate")).Str("version") == "1.3.7", "the phone offered 1.3.7");

                Publish(server, "v1.3.8", "newer", Asset("Duet-Setup-1.3.8.exe", server.Url("127.0.0.1", "/files/Duet-Setup-1.3.8.exe"), setup), Asset("Duet-1.3.8.apk", server.Url("127.0.0.1", "/files/Duet-1.3.8.apk"), apk));
                updates.CheckNow();
                await Until("the manual check to stop", () => updates.State != UpdateState.Checking, 20);
                Expect(updates.State == UpdateState.Found && !updates.PhoneUpdatePending && !Directory.Exists(Path.Combine(folder, "1.3.7")), "the deleted 1.3.7 APK no longer held");
                await ReconnectFakeAs("1.3.6");
                var offer = await PcSent("an offer", message => message.Str("t") == "appUpdate");
                Expect(offer.Str("version") == "1.3.8", "only the current release offered, got " + offer.Str("version"));
            }
            finally
            {
                source.Installed = installed;
            }
        }

        async Task ManualUpdate(UpdateServer server, UpdateFeature updates, string folder, byte[] setup, byte[] apk)
        {
            var starts = new List<System.Diagnostics.ProcessStartInfo>();
            var mark = toasts.Count;
            UpdateFeature.Starter = starts.Add;
            var release = Path.Combine(folder, "1.3.5");
            server.Files["/files/Duet-Setup-1.3.5.exe"] = setup;
            server.Files["/files/Duet-1.3.5.apk"] = apk;
            server.Files["/api"] = System.Text.Encoding.UTF8.GetBytes(Json.Write(new Dictionary<string, object>
            {
                ["tag_name"] = "v1.3.5",
                ["body"] = "## What's new\n**Progress** while downloading",
                ["assets"] = new[] { Asset("Duet-Setup-1.3.5.exe", server.Url("127.0.0.1", "/redirect/Duet-Setup-1.3.5.exe"), setup), Asset("Duet-1.3.5.apk", server.Url("127.0.0.1", "/redirect/Duet-1.3.5.apk"), apk) }
            }));
            var asked = server.Requests.Count;
            var window = new MainWindow(link, features);
            try
            {
                Design.Use("dark");
                OpenAbout(window);
                updates.CheckNow();
                await Until("the manual check to stop", () => updates.State != UpdateState.Checking, 20);
                Expect(updates.State == UpdateState.Found && updates.Summary == "Duet 1.3.5 is available" && updates.Notes.StartsWith("What's new\nProgress"), "a manual check stopped at Found with notes, got " + updates.Summary);
                Expect(server.Requests.Count == asked + 1 && (!Directory.Exists(release) || !Directory.EnumerateFileSystemEntries(release).Any()) && updates.Notice == null, "nothing downloaded at Found, requests " + (server.Requests.Count - asked));
                await Task.Delay(200);
                Snapshot(window, "85-about-update-found", 1024, 768);

                server.ChunkDelay = 80;
                updates.DownloadAndInstall();
                await Until("the download to start", () => updates.State == UpdateState.Downloading && updates.Received > 0, 10);
                Expect(updates.Total == setup.Length + apk.Length && updates.Cancellable, "progress counted over both files, total " + updates.Total);
                updates.Cancel();
                await Until("the cancelled download to return to Found", () => updates.State == UpdateState.Found, 10);
                await Until("the server to see the connection closed", () => server.Aborted > 0, 10);
                Expect(!Directory.Exists(release) || !Directory.EnumerateFileSystemEntries(release).Any(), "Cancel closed the connection and left no file behind");
                Expect(starts.Count == 0, "Cancel installed nothing");

                var samples = new List<long>();
                updates.DownloadAndInstall();
                await Until("the second download to start", () => updates.State == UpdateState.Downloading && updates.Received > 0, 10);
                var photographed = false;
                await Until("the download to finish", () =>
                {
                    if (updates.State == UpdateState.Downloading && (samples.Count == 0 || updates.Received > samples.Last())) samples.Add(updates.Received);
                    if (!photographed && updates.State == UpdateState.Downloading && updates.Received * 2 > updates.Total)
                    {
                        photographed = true;
                        Snapshot(window, "86-about-update-downloading", 1024, 768);
                        Expect(updates.ProgressLine.EndsWith(" MB") && updates.ProgressLine.Contains(" of "), "a size line, got " + updates.ProgressLine);
                    }
                    return updates.State == UpdateState.Ready;
                }, 30);
                Expect(samples.Count >= 3 && updates.Received == updates.Total, "progress grew to the total, " + samples.Count + " steps");
                Expect(starts.Count == 1 && File.ReadAllBytes(starts[0].FileName).SequenceEqual(setup) && Path.GetFileName(starts[0].FileName) == "Duet-Setup-1.3.5.exe" && Path.GetFileName(Path.GetDirectoryName(starts[0].FileName)) == "1.3.5" &&starts[0].Arguments.StartsWith("/SILENT"), "the install started once without a second click, got " + starts.Count + " " + string.Join(",", starts.Select(info => info.FileName)));
                Expect(File.ReadAllBytes(Path.Combine(release, "Duet-Setup-1.3.5.exe")).SequenceEqual(setup) && !Directory.EnumerateFiles(release, "*.part").Any(), "the verified setup under its final name, no .part");
                await Task.Delay(200);
                Expect(!toasts.Skip(mark).Any(toast => toast.Item1.StartsWith("Duet 1.3.5")), "no ready pop-up for an update the person started");
                Snapshot(window, "87-about-update-ready", 1024, 768);

                server.ChunkDelay = 0;
                server.Files["/files/Duet-Setup-1.3.6.exe"] = setup;
                server.Files["/files/Duet-1.3.6.apk"] = apk;
                server.Files["/api"] = System.Text.Encoding.UTF8.GetBytes(Json.Write(new Dictionary<string, object>
                {
                    ["tag_name"] = "v1.3.6",
                    ["body"] = "bad",
                    ["assets"] = new[] { Asset("Duet-Setup-1.3.6.exe", server.Url("127.0.0.1", "/files/Duet-Setup-1.3.6.exe"), setup, "sha256:" + new string('0', 64)), Asset("Duet-1.3.6.apk", server.Url("127.0.0.1", "/files/Duet-1.3.6.apk"), apk) }
                }));
                updates.CheckNow();
                await Until("the second manual check to stop", () => updates.State != UpdateState.Checking, 20);
                Expect(updates.State == UpdateState.Found, "a manual check stopped at Found again");
                updates.DownloadAndInstall();
                await Until("the mismatch to fail", () => updates.State == UpdateState.Failed, 20);
                Expect(updates.Summary == "Couldn't update: Duet-Setup-1.3.6.exe didn't match its checksum" && starts.Count == 1 && !Directory.EnumerateFiles(Path.Combine(folder, "1.3.6"), "*", SearchOption.AllDirectories).Any(), "a checksum mismatch failed, installed nothing and left no file, got " + updates.Summary);
                var before = server.Requests.Count;
                updates.TryAgain();
                await Until("Try again to fail the same way", () => updates.State == UpdateState.Failed && server.Requests.Count > before, 20);
                Expect(starts.Count == 1 && updates.Summary.StartsWith("Couldn't update: "), "Try again downloaded again and still installed nothing");
                await Task.Delay(200);
                Expect(Descendants<System.Windows.Controls.Button>(CurrentPage(window)).Single(button => (string)button.Content == "Check now").Visibility == System.Windows.Visibility.Visible
                    && Descendants<System.Windows.Controls.Button>(CurrentPage(window)).Single(button => (string)button.Content == "Try again").Visibility == System.Windows.Visibility.Visible, "Check now shown beside Try again after a failure");
                Publish(server, "v1.3.6", "fixed", Asset("Duet-Setup-1.3.6.exe", server.Url("127.0.0.1", "/files/Duet-Setup-1.3.6.exe"), setup), Asset("Duet-1.3.6.apk", server.Url("127.0.0.1", "/files/Duet-1.3.6.apk"), apk));
                before = server.Requests.Count;
                updates.CheckNow();
                await Until("the re-check to stop", () => updates.State != UpdateState.Checking, 20);
                Expect(updates.State == UpdateState.Found && server.Requests.Count == before + 1, "Check now after a failure fetched the release again, got " + updates.Summary);
                updates.DownloadAndInstall();
                await Until("the corrected release to install", () => updates.State == UpdateState.Ready && starts.Count == 2, 20);

                await RetryUpdates(server, updates, starts, setup, apk);

                await StaleOffer(server, updates, folder, setup, apk);
            }
            finally
            {
                UpdateFeature.Starter = info => throw new InvalidOperationException("a test tried to start " + info.FileName);
                window.Close();
            }
        }
    }
}
