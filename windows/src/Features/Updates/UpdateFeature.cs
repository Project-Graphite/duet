using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Duet
{
    partial class Settings
    {
        public bool CheckForUpdates = true;
        public string UpdateAnnounced;
    }

    enum UpdateState { NotChecked, Development, Checking, UpToDate, Downloading, Ready, Failed }

    sealed class UpdateSource
    {
        public string Api;
        public string Scheme;
        public string[] AssetHosts;
        public string Installed;
    }

    sealed class UpdateProblem : Exception
    {
        public UpdateProblem(string message) : base(message)
        {
        }
    }

    sealed class UpdateFile
    {
        public string Path;
        public long Size;
        public string Sha256;
        public string Version;
    }

    sealed class UpdateFeature : Feature
    {
        const long MaxDownload = 64L * 1024 * 1024;
        const int NotesBytes = 8 * 1024;

        public static UpdateSource Source = new UpdateSource
        {
            Api = "https://api.github.com/repos/Project-Graphite/duet/releases/latest",
            Scheme = "https",
            AssetHosts = new[] { "github.com", "release-assets.githubusercontent.com" },
            Installed = AppInfo.Version
        };

        static string Folder => System.IO.Path.Combine(Log.DataDir, "updates");

        readonly DispatcherTimer schedule = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        Version latest;
        UpdateFile apk;

        public UpdateFeature(PhoneLink link) : base(link)
        {
            schedule.Tick += (s, e) =>
            {
                schedule.Interval = TimeSpan.FromHours(12);
                if (Link.Settings.CheckForUpdates) Check();
            };
            schedule.Start();
            link.Connected += () =>
            {
                if (apk == null && latest != null && Older(Link.PhoneAppVersion, latest)) Check();
                else Offer();
            };
            link.On("appUpdateFetch", message =>
            {
                if (apk == null || message.Str("version") != apk.Version || !Older(Link.PhoneAppVersion, latest)) return;
                var file = apk;
                var phone = Link.Phone;
                var pcId = Link.PcId;
                var route = Link.Route;
                Task.Run(() => Serve(file, phone, pcId, route)).ContinueWith(served =>
                {
                    if (served.IsFaulted) Log.Write("phone update: " + Log.Describe(served.Exception));
                });
            });
        }

        public UpdateState State { get; private set; }
        public string Problem { get; private set; }
        public string Notes { get; private set; }
        public UpdateFile Setup { get; private set; }
        public string Release => Text(latest);

        public string Summary =>
            State == UpdateState.Development ? "Development build"
            : State == UpdateState.Checking ? "Checking…"
            : State == UpdateState.UpToDate ? "Up to date"
            : State == UpdateState.Downloading ? "Downloading " + Release + "…"
            : State == UpdateState.Ready ? "Update to " + Release + " ready"
            : State == UpdateState.Failed ? "Couldn't check: " + Problem
            : "Not checked yet";

        public override string Notice => State == UpdateState.Ready ? "Update to " + Release : null;

        public override IEnumerable<FeatureAction> TrayItems()
        {
            if (State == UpdateState.Ready) yield return new FeatureAction("Update to " + Release, Install);
        }

        public override System.Windows.FrameworkElement CreateAboutSection() => new UpdateAbout(Link, this);

        public override System.Windows.FrameworkElement CreateSettingsSection() => new UpdateSettings(Link);

        static Version Parse(string text) => Regex.IsMatch(text ?? "", @"^v?\d+\.\d+\.\d+$") ? new Version(text.TrimStart('v')) : null;

        static string Text(Version version) => version?.ToString(3);

        static bool Development(Version version) => version == null || version == new Version(0, 0, 0);

        static bool Older(string installed, Version than) => Parse(installed) is Version version && !Development(version) && version < than;

        public async void Check()
        {
            if (State == UpdateState.Checking || State == UpdateState.Downloading) return;
            var running = Parse(Source.Installed);
            if (Development(running))
            {
                Set(UpdateState.Development, null);
                return;
            }
            Set(UpdateState.Checking, null);
            try
            {
                var release = await Task.Run(() => Json.Read(Download(Source.Api, new[] { new Uri(Source.Api).Host }, "application/vnd.github+json")));
                latest = Parse(release?.Str("tag_name")) ?? throw new UpdateProblem("the release has no version");
                Notes = Plain(release.Str("body"));
                var forPc = latest > running;
                var forPhone = Older(Link.PhoneAppVersion, latest);
                Clean(forPc || forPhone ? Release : null);
                if (!forPc && !forPhone)
                {
                    Set(UpdateState.UpToDate, null);
                    return;
                }
                Set(UpdateState.Downloading, null);
                var assets = release.TryGetValue("assets", out var listed) && listed is object[] items ? items.OfType<Dictionary<string, object>>().ToArray() : new Dictionary<string, object>[0];
                var folder = System.IO.Path.Combine(Folder, Release);
                Setup = forPc ? await Task.Run(() => Fetch(assets, "Duet-Setup-" + Release + ".exe", folder)) : null;
                apk = await Task.Run(() => Fetch(assets, "Duet-" + Release + ".apk", folder));
                Set(forPc ? UpdateState.Ready : UpdateState.UpToDate, null);
                if (forPc && Link.Settings.UpdateAnnounced != Release)
                {
                    Link.Settings.UpdateAnnounced = Release;
                    Link.Settings.Save();
                    ShowToast("Duet " + Release + " is ready", "Install it from About in Duet.");
                }
                Offer();
            }
            catch (Exception error) when (error is UpdateProblem || error is WebException || error is IOException || error is UnauthorizedAccessException)
            {
                Setup = null;
                apk = null;
                Log.Write("update check: " + (error is UpdateProblem ? error.Message : Log.Describe(error)));
                Set(UpdateState.Failed, error is UpdateProblem ? error.Message : error is WebException web && web.Response is HttpWebResponse answer ? "GitHub answered " + (int)answer.StatusCode : "no connection");
            }
        }

        void Set(UpdateState state, string problem)
        {
            State = state;
            Problem = problem;
            Notify();
        }

        static string Plain(string body)
        {
            var text = Regex.Replace(body ?? "", @"(?m)^#+\s*|\*\*|`|\r", "").Trim();
            while (Encoding.UTF8.GetByteCount(text) > NotesBytes) text = text.Substring(0, text.Length * 9 / 10);
            return text;
        }

        static void Clean(string keep)
        {
            if (!Directory.Exists(Folder)) return;
            foreach (var folder in Directory.GetDirectories(Folder).Where(folder => System.IO.Path.GetFileName(folder) != keep)) Directory.Delete(folder, true);
        }

        static HttpWebResponse Open(string url, string[] hosts, string accept)
        {
            for (var hops = 0; hops < 5; hops++)
            {
                var uri = new Uri(url);
                if (uri.Scheme != Source.Scheme || !hosts.Contains(uri.Host)) throw new UpdateProblem("a download pointed outside GitHub");
                var request = (HttpWebRequest)WebRequest.Create(uri);
                request.AllowAutoRedirect = false;
                request.UserAgent = "Duet-Updater/" + AppInfo.Version;
                request.Accept = accept;
                request.Timeout = 30000;
                request.ReadWriteTimeout = 30000;
                var response = (HttpWebResponse)request.GetResponse();
                if ((int)response.StatusCode < 300 || (int)response.StatusCode >= 400) return response;
                url = new Uri(uri, response.Headers["Location"]).ToString();
                response.Dispose();
            }
            throw new UpdateProblem("too many redirects");
        }

        static string Download(string url, string[] hosts, string accept)
        {
            using (var response = Open(url, hosts, accept))
            using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
            {
                var buffer = new char[1024 * 1024 + 1];
                var length = reader.ReadBlock(buffer, 0, buffer.Length);
                if (length == buffer.Length) throw new UpdateProblem("the release information is too large");
                return new string(buffer, 0, length);
            }
        }

        static string Hash(string path)
        {
            using (var sha = SHA256.Create())
            using (var file = File.OpenRead(path))
                return TlsChannel.Hex(sha.ComputeHash(file));
        }

        static UpdateFile Fetch(Dictionary<string, object>[] assets, string name, string folder)
        {
            var asset = assets.FirstOrDefault(item => item.Str("name") == name) ?? throw new UpdateProblem("the release has no " + name);
            var expected = Regex.Match(asset.Str("digest") ?? "", "^sha256:([0-9a-fA-F]{64})$").Groups[1].Value.ToLowerInvariant();
            if (expected.Length == 0) throw new UpdateProblem("the release has no checksum for " + name);
            if (asset.Long("size") > MaxDownload) throw new UpdateProblem(name + " is too large");
            Directory.CreateDirectory(folder);
            var target = System.IO.Path.Combine(folder, name);
            if (File.Exists(target) && Hash(target) == expected) return new UpdateFile { Path = target, Size = new FileInfo(target).Length, Sha256 = expected, Version = System.IO.Path.GetFileName(folder) };
            var partial = target + ".part";
            try
            {
                using (var response = Open(asset.Str("browser_download_url") ?? "", Source.AssetHosts, "application/octet-stream"))
                using (var body = response.GetResponseStream())
                using (var file = File.Create(partial))
                using (var sha = SHA256.Create())
                {
                    if (response.ContentLength > MaxDownload) throw new UpdateProblem(name + " is too large");
                    var buffer = new byte[81920];
                    long total = 0;
                    int read;
                    while ((read = body.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        total += read;
                        if (total > MaxDownload) throw new UpdateProblem(name + " is too large");
                        file.Write(buffer, 0, read);
                        sha.TransformBlock(buffer, 0, read, null, 0);
                    }
                    sha.TransformFinalBlock(buffer, 0, 0);
                    if (TlsChannel.Hex(sha.Hash) != expected) throw new UpdateProblem(name + " didn't match its checksum");
                }
                File.Delete(target);
                File.Move(partial, target);
                return new UpdateFile { Path = target, Size = new FileInfo(target).Length, Sha256 = expected, Version = System.IO.Path.GetFileName(folder) };
            }
            catch
            {
                File.Delete(partial);
                throw;
            }
        }

        void Offer()
        {
            if (apk == null || !Link.IsConnected || !Older(Link.PhoneAppVersion, latest)) return;
            Link.Send(Json.Message("appUpdate", "version", apk.Version, "size", apk.Size, "sha256", apk.Sha256, "notes", Notes));
        }

        static void Serve(UpdateFile file, PairedPhone phone, string pcId, Route route)
        {
            if (Hash(file.Path) != file.Sha256) throw new UpdateProblem("the downloaded phone app changed on disk");
            using (var channel = TlsChannel.OpenTransfer(phone, route))
            using (var source = File.OpenRead(file.Path))
            {
                channel.WriteLine(Json.Message("appUpdateGet", "pcId", pcId, "token", phone.Token, "version", file.Version));
                source.CopyTo(channel.Stream, 81920);
                channel.Stream.Flush();
            }
        }

        public void Install()
        {
            if (Setup == null) return;
            if (Hash(Setup.Path) != Setup.Sha256)
            {
                File.Delete(Setup.Path);
                Setup = null;
                Set(UpdateState.Failed, "the downloaded update changed on disk");
                return;
            }
            try
            {
                Process.Start(new ProcessStartInfo(Setup.Path, "/SILENT /SUPPRESSMSGBOXES /NORESTART /RELAUNCH") { UseShellExecute = true, Verb = "runas" });
            }
            catch (Win32Exception error) when (error.NativeErrorCode == 1223)
            {
                ShowToast("Update not installed", "Windows asked for permission and it wasn't given.");
            }
        }

        public override void Shutdown() => schedule.Stop();
    }
}
