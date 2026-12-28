using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Duet
{
    partial class Settings
    {
        public bool CheckForUpdates = true;
        public string UpdateAnnounced;
    }

    enum UpdateState { NotChecked, Development, Checking, UpToDate, Found, Downloading, Ready, Failed }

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

        public static Action<ProcessStartInfo> Starter = info => Process.Start(info)?.Dispose();

        static string Folder => System.IO.Path.Combine(Log.DataDir, "updates");

        readonly DispatcherTimer schedule = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        Version latest;
        UpdateFile apk;
        string requested;
        Dictionary<string, object>[] assets;
        bool needsSetup;
        bool updating;
        CancellationTokenSource cancel;
        long received;
        long lastReported;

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
                if (apk == null && (latest == null ? Link.Settings.CheckForUpdates : Older(Link.PhoneAppVersion, latest))) Check();
                else Offer();
            };
            link.On("appUpdateFetch", message =>
            {
                if (Link.OverAway) return;
                requested = message.Str("version");
                if (apk == null) Check();
                else ServeRequested();
            });
        }

        void ServeRequested()
        {
            var version = requested;
            requested = null;
            if (!Link.IsConnected || Link.OverAway || apk == null || version != apk.Version || !Older(Link.PhoneAppVersion, latest)) return;
            var file = apk;
            var phone = Link.Phone;
            var pcId = Link.PcId;
            var open = Link.TransferOpener(phone, "appUpdateGet").Open;
            Task.Run(() => Serve(file, phone, pcId, open)).ContinueWith(served =>
            {
                if (served.IsFaulted) Log.Write("phone update: " + Log.Describe(served.Exception));
            });
        }

        public UpdateState State { get; private set; }
        public string Problem { get; private set; }
        public string Notes { get; private set; }
        public UpdateFile Setup { get; private set; }
        public string Release => Text(latest);

        public long Total { get; private set; }

        public long Received => Interlocked.Read(ref received);

        public bool Cancellable => State == UpdateState.Downloading && needsSetup;

        public string ProgressLine => string.Format(CultureInfo.InvariantCulture, "{0:0.0} of {1:0.0} MB", Received / 1048576.0, Total / 1048576.0);

        public bool PhoneUpdatePending => apk != null && Older(Link.PhoneAppVersion, latest);

        public string Summary =>
            State == UpdateState.Development ? "Development build"
            : State == UpdateState.Checking ? "Checking…"
            : State == UpdateState.UpToDate ? "Up to date"
            : State == UpdateState.Found ? "Duet " + Release + " is available"
            : State == UpdateState.Downloading ? "Downloading " + Release + "…"
            : State == UpdateState.Ready ? "Update to " + Release + " ready"
            : State == UpdateState.Failed ? (updating ? "Couldn't update: " : "Couldn't check: ") + Problem
            : "Not checked yet";

        public override string Notice => State == UpdateState.Ready ? "Update to " + Release : null;

        public override int Unread => State == UpdateState.Ready ? 1 : 0;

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

        public void Check() => Check(false);

        public void CheckNow() => Check(true);

        public async void TryAgain()
        {
            if (assets == null) CheckNow();
            else await Obtain(updating);
        }

        public void Cancel() => cancel?.Cancel();

        public async void DownloadAndInstall() => await Obtain(true);

        async void Check(bool manual)
        {
            if (State == UpdateState.Checking || State == UpdateState.Downloading) return;
            var running = Parse(Source.Installed);
            if (Development(running))
            {
                Set(UpdateState.Development, null);
                return;
            }
            Set(UpdateState.Checking, null);
            assets = null;
            try
            {
                var release = await Task.Run(() => Json.Read(Download(Source.Api, new[] { new Uri(Source.Api).Host }, "application/vnd.github+json")));
                latest = Parse(release?.Str("tag_name")) ?? throw new UpdateProblem("the release has no version");
                Notes = Plain(release.Str("body"));
                needsSetup = latest > running;
                var forPhone = Older(Link.PhoneAppVersion, latest);
                var keep = needsSetup || forPhone ? Release : null;
                Clean(keep);
                if (Setup?.Version != keep) Setup = null;
                if (apk?.Version != keep) apk = null;
                if (!needsSetup && !forPhone)
                {
                    Set(UpdateState.UpToDate, null);
                    return;
                }
                assets = release.TryGetValue("assets", out var listed) && listed is object[] items ? items.OfType<Dictionary<string, object>>().ToArray() : new Dictionary<string, object>[0];
                if (manual && needsSetup) Set(UpdateState.Found, null);
                else await Obtain(false);
            }
            catch (Exception error) when (Recoverable(error))
            {
                requested = null;
                Setup = null;
                apk = null;
                updating = false;
                Log.Write("update check: " + (error is UpdateProblem ? error.Message : Log.Describe(error)));
                Set(UpdateState.Failed, Reason(error));
            }
        }

        async Task Obtain(bool install)
        {
            if (State == UpdateState.Downloading || assets == null) return;
            var source = new CancellationTokenSource();
            var token = source.Token;
            cancel = source;
            var setupName = "Duet-Setup-" + Release + ".exe";
            var apkName = "Duet-" + Release + ".apk";
            Interlocked.Exchange(ref received, 0);
            Total = assets.Where(item => item.Str("name") == apkName || needsSetup && item.Str("name") == setupName).Sum(item => item.Long("size"));
            Set(UpdateState.Downloading, null);
            try
            {
                var folder = System.IO.Path.Combine(Folder, Release);
                Setup = needsSetup ? await Task.Run(() => Fetch(assets, setupName, folder, token, Report)) : null;
                try
                {
                    apk = await Task.Run(() => Fetch(assets, apkName, folder, token, Report));
                }
                catch (Exception error) when (needsSetup && !token.IsCancellationRequested && Recoverable(error))
                {
                    apk = null;
                    Log.Write("update check: the phone app was not downloaded, " + Reason(error));
                }
                token.ThrowIfCancellationRequested();
                Set(needsSetup ? UpdateState.Ready : UpdateState.UpToDate, null);
                if (needsSetup && !install && Link.Settings.UpdateAnnounced != Release)
                {
                    Link.Settings.UpdateAnnounced = Release;
                    Link.Settings.Save();
                    ShowToast(PopupKind.Updates, "Duet " + Release + " is ready", "Install it from About in Duet.");
                }
                Offer();
                if (requested != null) ServeRequested();
                if (install && needsSetup) Install();
            }
            catch (Exception) when (token.IsCancellationRequested)
            {
                requested = null;
                Setup = null;
                apk = null;
                Set(needsSetup ? UpdateState.Found : UpdateState.UpToDate, null);
            }
            catch (Exception error) when (Recoverable(error))
            {
                requested = null;
                Setup = null;
                apk = null;
                updating = install;
                Log.Write("update check: " + (error is UpdateProblem ? error.Message : Log.Describe(error)));
                Set(UpdateState.Failed, Reason(error));
            }
            finally
            {
                cancel = null;
                source.Dispose();
            }
        }

        void Report(long bytes)
        {
            Interlocked.Add(ref received, bytes);
            var now = Stopwatch.GetTimestamp();
            if (now - lastReported < Stopwatch.Frequency / 10) return;
            lastReported = now;
            schedule.Dispatcher.BeginInvoke(new Action(Notify));
        }

        static bool Recoverable(Exception error) => error is UpdateProblem || error is WebException || error is IOException || error is UnauthorizedAccessException
            || error is ArgumentException || error is FormatException || error is InvalidCastException || error is OverflowException;

        static string Reason(Exception error) =>
            error is UpdateProblem ? error.Message
            : error is WebException ? "no connection"
            : error is IOException || error is UnauthorizedAccessException ? "couldn't save the download"
            : "GitHub's answer was unreadable";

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
            foreach (var folder in Directory.GetDirectories(Folder).Where(folder => System.IO.Path.GetFileName(folder) != keep))
            {
                try
                {
                    Directory.Delete(folder, true);
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                {
                    Log.Write("update check: an old download is still in use, " + Log.Describe(error));
                }
            }
        }

        static HttpWebResponse Open(string url, string[] hosts, string accept, CancellationToken token)
        {
            for (var hops = 0; hops < 5; hops++)
            {
                token.ThrowIfCancellationRequested();
                var uri = new Uri(url);
                if (uri.Scheme != Source.Scheme || !hosts.Contains(uri.Host)) throw new UpdateProblem("a download pointed outside GitHub");
                var request = (HttpWebRequest)WebRequest.Create(uri);
                request.AllowAutoRedirect = false;
                request.UserAgent = "Duet-Updater/" + AppInfo.Version;
                request.Accept = accept;
                request.Timeout = 30000;
                request.ReadWriteTimeout = 30000;
                HttpWebResponse response;
                using (token.Register(request.Abort))
                {
                    try
                    {
                        response = (HttpWebResponse)request.GetResponse();
                    }
                    catch (WebException error)
                    {
                        using (error.Response)
                            if (error.Response is HttpWebResponse answer) throw new UpdateProblem("GitHub answered " + (int)answer.StatusCode);
                        throw;
                    }
                }
                if ((int)response.StatusCode < 300 || (int)response.StatusCode >= 400) return response;
                using (response) url = new Uri(uri, response.Headers["Location"] ?? throw new UpdateProblem("a redirect had no address")).ToString();
            }
            throw new UpdateProblem("too many redirects");
        }

        static string Download(string url, string[] hosts, string accept)
        {
            using (var response = Open(url, hosts, accept, CancellationToken.None))
            using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
            {
                var buffer = new char[1024 * 1024 + 1];
                var length = reader.ReadBlock(buffer, 0, buffer.Length);
                if (length == buffer.Length) throw new UpdateProblem("the release information is too large");
                return new string(buffer, 0, length);
            }
        }

        static string Hash(Stream file)
        {
            using (var sha = SHA256.Create())
                return TlsChannel.Hex(sha.ComputeHash(file));
        }

        static FileStream Hold(string path) => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetFinalPathNameByHandle(SafeFileHandle file, StringBuilder path, uint length, uint flags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetLongPathName(string shortPath, StringBuilder longPath, uint length);

        static string LongPath(string path)
        {
            var full = new StringBuilder(1024);
            var length = GetLongPathName(path, full, (uint)full.Capacity);
            return length == 0 || length >= full.Capacity ? path : full.ToString();
        }

        static string FinalPath(FileStream file)
        {
            var path = new StringBuilder(1024);
            var length = GetFinalPathNameByHandle(file.SafeFileHandle, path, (uint)path.Capacity, 0);
            if (length == 0 || length >= path.Capacity) throw new UpdateProblem("the downloaded update couldn't be located");
            var text = path.ToString();
            return text.StartsWith(@"\\?\UNC\") ? @"\\" + text.Substring(8) : text.StartsWith(@"\\?\") ? text.Substring(4) : text;
        }

        static void RefuseLinks(params string[] items)
        {
            foreach (var item in items.Where(item => File.Exists(item) || Directory.Exists(item)))
                if ((File.GetAttributes(item) & FileAttributes.ReparsePoint) != 0) throw new UpdateProblem("the updates folder was redirected");
        }

        static UpdateFile Fetch(Dictionary<string, object>[] assets, string name, string folder, CancellationToken token, Action<long> progress)
        {
            token.ThrowIfCancellationRequested();
            var asset = assets.FirstOrDefault(item => item.Str("name") == name) ?? throw new UpdateProblem("the release has no " + name);
            var expected = Regex.Match(asset.Str("digest") ?? "", "^sha256:([0-9a-fA-F]{64})$").Groups[1].Value.ToLowerInvariant();
            if (expected.Length == 0) throw new UpdateProblem("the release has no checksum for " + name);
            if (asset.Long("size") > MaxDownload) throw new UpdateProblem(name + " is too large");
            Directory.CreateDirectory(folder);
            var target = System.IO.Path.Combine(folder, name);
            RefuseLinks(Folder, folder, target);
            if (File.Exists(target) && Verified(target, expected))
            {
                progress(new FileInfo(target).Length);
                return new UpdateFile { Path = target, Size = new FileInfo(target).Length, Sha256 = expected, Version = System.IO.Path.GetFileName(folder) };
            }
            var partial = target + ".part";
            try
            {
                using (var response = Open(asset.Str("browser_download_url") ?? "", Source.AssetHosts, "application/octet-stream", token))
                using (token.Register(response.Close))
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
                        token.ThrowIfCancellationRequested();
                        total += read;
                        if (total > MaxDownload) throw new UpdateProblem(name + " is too large");
                        file.Write(buffer, 0, read);
                        sha.TransformBlock(buffer, 0, read, null, 0);
                        progress(read);
                    }
                    sha.TransformFinalBlock(buffer, 0, 0);
                    if (TlsChannel.Hex(sha.Hash) != expected) throw new UpdateProblem(name + " didn't match its checksum");
                }
                File.Delete(target);
                File.Move(partial, target);
                RefuseLinks(Folder, folder, target);
                return new UpdateFile { Path = target, Size = new FileInfo(target).Length, Sha256 = expected, Version = System.IO.Path.GetFileName(folder) };
            }
            catch
            {
                File.Delete(partial);
                throw;
            }
        }

        static bool Verified(string path, string expected)
        {
            using (var file = Hold(path)) return Hash(file) == expected;
        }

        void Offer()
        {
            if (apk == null || !Link.IsConnected || Link.OverAway || !Older(Link.PhoneAppVersion, latest)) return;
            Link.Send(Json.Message("appUpdate", "version", apk.Version, "size", apk.Size, "sha256", apk.Sha256, "notes", Notes));
        }

        static void Serve(UpdateFile file, PairedPhone phone, string pcId, Func<TlsChannel> open)
        {
            using (var source = Hold(file.Path))
            {
                if (Hash(source) != file.Sha256) throw new UpdateProblem("the downloaded phone app changed on disk");
                source.Position = 0;
                using (var channel = open())
                {
                    channel.WriteLine(Json.Message("appUpdateGet", "pcId", pcId, "token", phone.Token, "version", file.Version));
                    source.CopyTo(channel.Stream, 81920);
                    channel.Stream.Flush();
                }
            }
        }

        public void Install()
        {
            if (Setup == null) return;
            ClearResult();
            try
            {
                var expected = LongPath(System.IO.Path.GetFullPath(Setup.Path));
                RefuseLinks(Folder, System.IO.Path.GetDirectoryName(expected), expected);
                using (var held = Hold(expected))
                {
                    var final = FinalPath(held);
                    if (!string.Equals(final, expected, StringComparison.OrdinalIgnoreCase)) throw new UpdateProblem("the updates folder was redirected");
                    if (Hash(held) != Setup.Sha256) throw new UpdateProblem("the downloaded update changed on disk");
                    Starter(new ProcessStartInfo(final, "/SILENT /SUPPRESSMSGBOXES /NORESTART /RELAUNCH") { UseShellExecute = true, Verb = "runas" });
                }
            }
            catch (Win32Exception error) when (error.NativeErrorCode == 1223)
            {
                ReportError("Update not installed", "To install the update, try again and approve the Windows prompt.", PopupKind.Updates);
            }
            catch (Exception error) when (error is UpdateProblem || error is IOException || error is UnauthorizedAccessException || error is Win32Exception)
            {
                Log.Write("update install: " + (error is UpdateProblem ? error.Message : Log.Describe(error)));
                Setup = null;
                updating = true;
                Set(UpdateState.Failed, error is UpdateProblem ? error.Message : "the update couldn't start");
            }
        }

        public override void Shutdown()
        {
            schedule.Stop();
            Cancel();
        }
    }
}
