using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;

namespace Duet
{
    sealed class StorageItem
    {
        public StorageItem(string folder, Dictionary<string, object> entry)
        {
            Name = entry.Str("name", 255);
            DisplayName = FileTransfer.SafeName(Name);
            IsFolder = entry.Bool("dir");
            Size = entry.Number("size", 0, 1L << 50) ?? 0;
            Modified = entry.Number("modified", 0, 32503680000000) ?? 0;
            Path = folder == "/" ? "/" + Name : folder + "/" + Name;
        }

        public string Name { get; }
        public string DisplayName { get; }
        public bool IsFolder { get; }
        public long Size { get; }
        public long Modified { get; }
        public string Path { get; }

        public string SizeText => IsFolder ? "" : FileTransfer.FormatSize(Size);

        public string CacheKey => Path + "|" + Size + "|" + Modified;

        public string DateText => Modified > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(Modified).LocalDateTime.ToString("d MMM yyyy") : "";

        public Geometry Glyph
        {
            get
            {
                var kind = PreviewFile.KindOf(System.IO.Path.GetExtension(DisplayName));
                return (Geometry)Design.Shared["Icon." + (IsFolder ? "Folder" : kind == PreviewKind.Picture ? "Image" : kind == PreviewKind.Media ? "Play" : "Copy")];
            }
        }
    }

    sealed class ProgressStream : Stream
    {
        readonly Stream inner;
        readonly Action<long> progress;
        long total;

        public ProgressStream(Stream inner, Action<long> progress)
        {
            this.inner = inner;
            this.progress = progress;
        }

        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => inner.CanWrite;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => inner.Flush();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = inner.Read(buffer, offset, count);
            progress(total += read);
            return read;
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            inner.Write(buffer, offset, count);
            progress(total += count);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) inner.Dispose();
            base.Dispose(disposing);
        }
    }

    sealed class StorageBrowser
    {
        const long OpenCap = 100L * 1024 * 1024;

        readonly PhoneLink link;
        readonly PhoneRequests requests;
        readonly Action changed;

        public StorageBrowser(PhoneLink link, Action changed)
        {
            this.link = link;
            this.changed = changed;
            requests = new PhoneRequests(link, "fsListing", "fsResult");
            link.SessionClosed += Reset;
            link.Forgotten += Reset;
        }

        public string Folder { get; private set; } = "/";
        public ObservableCollection<StorageItem> Items { get; private set; } = new ObservableCollection<StorageItem>();
        public string Notice { get; private set; }
        public bool Busy { get; private set; }
        public bool Loaded { get; private set; }
        public string Next { get; private set; }

        public Action<string> OpenFile { get; set; } = file => Process.Start(new ProcessStartInfo(file) { UseShellExecute = true })?.Dispose();

        public Action<string> RevealFile { get; set; } = file => Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + file + "\"") { UseShellExecute = false })?.Dispose();

        public Func<string> ChooseFolder { get; set; } = () =>
        {
            using (var dialog = new System.Windows.Forms.FolderBrowserDialog { Description = "Copy to this folder" })
                return dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK ? dialog.SelectedPath : null;
        };

        public Func<string, string> ChooseSaveFile { get; set; } = name =>
        {
            var dialog = new Microsoft.Win32.SaveFileDialog { FileName = name, OverwritePrompt = false, Title = "Copy to this PC" };
            return dialog.ShowDialog() == true ? dialog.FileName : null;
        };

        public Func<string[]> ChooseUploads { get; set; } = () =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = "Upload to this folder on the phone" };
            return dialog.ShowDialog() == true ? dialog.FileNames : null;
        };

        void Reset()
        {
            Items = new ObservableCollection<StorageItem>();
            Next = null;
            Loaded = false;
            Notice = null;
            changed();
        }

        public void Stale() => Loaded = false;

        public void EnsureLoaded()
        {
            if (link.IsConnected && !link.OverRelay && !Loaded && !Busy) _ = Refresh();
        }

        static string Explain(string reason) =>
            reason == "permission" || reason == "storage-permission" ? "Allow file access for Duet on the phone, then try again."
            : reason == "no-space" ? "The phone doesn't have enough free space for that."
            : reason == "exists" ? "Something with that name is already there on the phone."
            : reason == "protected" ? "That part of the phone's storage is protected. Pick a folder outside Android."
            : reason == "disconnected" || reason == "no-session" ? "The phone has not finished connecting to this PC. Try again in a moment."
            : reason == "too-large" ? "That is too large for the phone to handle."
            : reason;

        static string Problem(Dictionary<string, object> reply) =>
            reply == null ? "The phone didn't answer."
            : reply.Str("error") is string error ? Explain(error)
            : reply.ContainsKey("ok") && !reply.Bool("ok") ? "The phone couldn't do that."
            : null;

        Task Reject(string text)
        {
            Notice = text;
            changed();
            return Task.CompletedTask;
        }

        async Task Work(string busy, Func<Task<string>> job)
        {
            if (Busy || !link.IsConnected || link.OverRelay) return;
            Busy = true;
            Notice = busy;
            changed();
            try
            {
                Notice = await job();
            }
            catch (Exception error)
            {
                Log.Write("phone storage: " + Log.Describe(error));
                Notice = error.GetBaseException().Message;
            }
            Busy = false;
            changed();
        }

        Action<long> Reporter(string text, long size)
        {
            var last = -1;
            return done =>
            {
                var percent = size > 0 ? (int)(done * 100 / size) : 0;
                if (percent == last) return;
                last = percent;
                link.OnUi(() =>
                {
                    Notice = text + " " + percent + "%";
                    changed();
                });
            };
        }

        async Task<string> List(string folder, string cursor = null)
        {
            var message = Json.Message("fsList", "path", folder, "limit", 500);
            if (cursor != null) message["cursor"] = cursor;
            var reply = await requests.Ask(message);
            Loaded = true;
            if (Problem(reply) is string problem) return problem;
            var page = ((reply.TryGetValue("items", out var entries) ? entries as object[] : null) ?? new object[0])
                .OfType<Dictionary<string, object>>().Where(entry => Valid(entry.Str("name", 255))).Select(entry => new StorageItem(folder, entry))
                .OrderByDescending(item => item.IsFolder).ThenBy(item => item.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (cursor == null)
            {
                Folder = folder;
                Items = new ObservableCollection<StorageItem>(page);
            }
            else foreach (var item in page) Items.Add(item);
            Next = reply.Str("next", 2000);
            return null;
        }

        async Task<string> Change(Dictionary<string, object> message) => Problem(await requests.Ask(message));

        static bool Valid(string name) => !string.IsNullOrWhiteSpace(name) && name.IndexOf('/') < 0 && name != "." && name != "..";

        public Task Navigate(string folder) => Work("Loading…", () => List(folder));

        public Task LoadMore() => Next == null ? Task.CompletedTask : Work("Loading more…", () => List(Folder, Next));

        public Task Refresh() => Navigate(Folder);

        public Task Rename(StorageItem item, string name) => !Valid(name) ? Reject("A name can't be empty or contain /.")
            : Work("Renaming…", async () => await Change(Json.Message("fsRename", "path", item.Path, "name", name.Trim())) ?? await List(Folder));

        public Task NewFolder(string name) => !Valid(name) ? Reject("A name can't be empty or contain /.")
            : Work("Creating the folder…", async () => await Change(Json.Message("fsMkdir", "path", Folder, "name", name.Trim())) ?? await List(Folder));

        public Task Delete(IReadOnlyList<StorageItem> items) => Work("Moving to the recycle folder…", async () =>
        {
            foreach (var item in items)
            {
                if (!(await Change(Json.Message("fsDelete", "path", item.Path)) is string problem)) continue;
                await List(Folder);
                return problem;
            }
            return await List(Folder) ?? "Moved " + (items.Count == 1 ? "1 item" : items.Count + " items") + " to .Duet recycle on the phone.";
        });

        public Task Open(StorageItem item)
        {
            if (item.IsFolder) return Navigate(item.Path);
            var phoneId = link.Phone?.Id;
            var preview = Preview(item);
            var cached = !preview.Sniff && preview.Kind != PreviewKind.Text ? preview.Cached(phoneId, false) : null;
            if (item.Size > OpenCap && cached == null) return Reject(item.DisplayName + " is too big to open from here. Copy it to this PC instead.");
            return Work("Opening " + item.DisplayName + "…", async () =>
            {
                var extension = Path.GetExtension(item.DisplayName);
                var reporter = Reporter("Opening " + item.DisplayName, item.Size);
                var file = cached ?? DiskCache.Find(phoneId, "phone-files", item.CacheKey, extension) ?? await Task.Run(() =>
                    DiskCache.Store(phoneId, "phone-files", item.CacheKey, extension, target => PhoneTransfer.Fetch(link, Json.Message("fsGet", "path", item.Path), new ProgressStream(target, reporter), OpenCap)));
                if (!FileSafety.IsDangerous(item.DisplayName))
                {
                    OpenFile(file);
                    return null;
                }
                RevealFile(file);
                return "Duet won't run " + item.DisplayName + " from the phone, because programs and scripts can harm this PC. Its folder is open with the file selected.";
            });
        }

        public PreviewFile Preview(StorageItem item)
        {
            var extension = PreviewFile.SafeExtension(item.DisplayName);
            var kind = PreviewFile.KindOf(extension);
            var sniff = kind == PreviewKind.Other && (Path.GetExtension(item.DisplayName).Length == 0 || !FileSafety.IsDangerous(item.DisplayName));
            return new PreviewFile
            {
                Key = "files|" + item.CacheKey,
                Extension = kind == PreviewKind.Text || sniff || FileSafety.IsDangerous(item.DisplayName) ? ".bin" : extension,
                Name = item.DisplayName,
                Size = item.Size,
                Modified = item.Modified > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(item.Modified).LocalDateTime : (DateTime?)null,
                Kind = kind,
                Sniff = sniff,
                Request = _ => Json.Message("fsGet", "path", item.Path),
                FindExisting = (id, _) => DiskCache.Find(id, "phone-files", item.CacheKey, Path.GetExtension(item.DisplayName)),
                Open = () => _ = Open(item),
                Save = () => _ = CopyToPc(new[] { item })
            };
        }

        public Task CopyToPc(IReadOnlyList<StorageItem> items)
        {
            if (link.OverRelay) return Task.CompletedTask;
            string folder;
            string single = null;
            if (items.Count == 1)
            {
                var chosen = ChooseSaveFile(items[0].DisplayName);
                if (chosen == null) return Task.CompletedTask;
                folder = Path.GetDirectoryName(chosen);
                single = Path.GetFileName(chosen);
            }
            else if ((folder = ChooseFolder()) == null) return Task.CompletedTask;
            return Work("Copying…", async () =>
            {
                for (var index = 0; index < items.Count; index++)
                {
                    var item = items[index];
                    var reporter = Reporter("Copying " + item.DisplayName + (items.Count > 1 ? " (" + (index + 1) + " of " + items.Count + ")" : ""), item.Size);
                    await Task.Run(() => FileTransfer.Download(folder, single ?? item.Name, target =>
                        PhoneTransfer.Fetch(link, Json.Message("fsGet", "path", item.Path), new ProgressStream(target, reporter), FileSafety.MaxDownload, size => FileSafety.EnsureRoom(folder, size))));
                }
                return "Copied " + (items.Count == 1 ? "1 file" : items.Count + " files") + " to " + folder + ".";
            });
        }

        public Task UploadChosen()
        {
            if (link.OverRelay) return Task.CompletedTask;
            var chosen = ChooseUploads();
            return chosen == null ? Task.CompletedTask : Upload(chosen);
        }

        public Task Upload(IEnumerable<string> paths)
        {
            var files = paths.Where(File.Exists).Select(path => new FileInfo(path)).ToList();
            if (files.Count == 0) return Reject("Only files can be uploaded, not folders.");
            return Work("Uploading…", async () =>
            {
                for (var index = 0; index < files.Count; index++)
                {
                    var file = files[index];
                    var reporter = Reporter("Uploading " + file.Name + (files.Count > 1 ? " (" + (index + 1) + " of " + files.Count + ")" : ""), file.Length);
                    var reply = await Task.Run(() =>
                    {
                        using (var source = new ProgressStream(file.OpenRead(), reporter))
                            return PhoneTransfer.Put(link, Json.Message("fsPut", "path", Folder == "/" ? "/" + file.Name : Folder + "/" + file.Name, "size", file.Length), source);
                    });
                    if (reply?.Str("t") != "fsSaved") return "The phone did not save " + file.Name + ": " + Explain(reply?.Str("reason") ?? "no answer");
                }
                return await List(Folder) ?? "Uploaded " + (files.Count == 1 ? "1 file" : files.Count + " files") + " to this folder.";
            });
        }
    }
}
