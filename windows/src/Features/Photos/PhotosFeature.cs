using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Duet
{
    sealed class Photo
    {
        public string Id;
        public long Date;
        public string Stamp = "new";
        public string Mime;
        public bool Screenshot;
        public bool IsVideo;
        public long DurationMs;
        public long Size;

        public DateTime Time => DateTimeOffset.FromUnixTimeMilliseconds(Date).LocalDateTime;

        public string Name => (IsVideo ? "Video " : "Photo ") + Time.ToString("yyyy-MM-dd HHmmss") + FileSafety.ExtensionOf(Mime);

        public string Duration
        {
            get
            {
                var time = TimeSpan.FromMilliseconds(DurationMs);
                return time.TotalHours >= 1 ? (int)time.TotalHours + time.ToString(@"\:mm\:ss") : time.ToString(@"m\:ss");
            }
        }

        public static Photo From(Dictionary<string, object> item) =>
            item.Str("id", 200) is string id && item.Number("date", 0, 32503680000000) is long date
                ? From(item, id, date, item.Number("size", 0, 1L << 50) ?? 0)
                : null;

        static Photo From(Dictionary<string, object> item, string id, long date, long size) => new Photo
        {
            Id = id, Date = date, Stamp = size + "|" + date, Size = size, Mime = item.Str("mime", 100),
            IsVideo = item.Str("kind") == "video", DurationMs = item.Number("durationMs", 0, int.MaxValue) ?? 0,
            Screenshot = item.Str("kind") != "video" && item.Bool("screenshot")
        };
    }

    sealed class PhotosFeature : Feature
    {
        const string Bucket = "photos";
        const int PageSize = 60;
        const long ThumbnailCap = 256 * 1024;
        const long FullCap = 64L * 1024 * 1024;

        readonly PhoneRequests requests;
        readonly SemaphoreSlim thumbnailGate = new SemaphoreSlim(3);
        readonly Dictionary<string, Task<string>> running = new Dictionary<string, Task<string>>();
        bool loaded;
        bool refreshForVideo;
        int viewers;
        string next;

        public PhotosFeature(PhoneLink link) : base(link)
        {
            requests = new PhoneRequests(link, "photoList", "photoResult");
            link.On("photoNew", OnPhotoNew);
            link.Connected += () =>
            {
                loaded = false;
                refreshForVideo = false;
                Items.Clear();
                Selected = null;
                Revision++;
                Notify();
                if (viewers > 0) EnsureLoaded();
            };
            link.Forgotten += () =>
            {
                loaded = false;
                refreshForVideo = false;
                Items.Clear();
                Selected = null;
                Revision++;
                Notify();
            };
        }

        public readonly List<Photo> Items = new List<Photo>();

        public bool Loading { get; private set; }
        public int NewScreenshots { get; private set; }
        public bool HasMore { get; private set; } = true;
        public bool Deleting { get; private set; }
        public int Revision { get; private set; }
        public string Selected { get; private set; }
        public string Confirming { get; private set; }

        public Photo SelectedPhoto => Items.FirstOrDefault(photo => photo.Id == Selected);

        public Action<string> Launch { get; set; } = target => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });

        public Func<string, ImageSource, bool> CopyImage { get; set; } = (path, image) =>
        {
            try
            {
                Clipboard.SetImage((BitmapSource)image);
                return true;
            }
            catch (COMException error)
            {
                Log.Write("photo copy: " + Log.Describe(error));
                return false;
            }
        };

        public Func<string, string> ChooseSavePath { get; set; } = name =>
        {
            var dialog = new Microsoft.Win32.SaveFileDialog { FileName = name, Filter = "File|*" + Path.GetExtension(name) };
            return dialog.ShowDialog() == true ? dialog.FileName : null;
        };

        public Action<string> CopyFile { get; set; } = path =>
            Clipboard.SetFileDropList(new System.Collections.Specialized.StringCollection { path });

        public override string Title => "Photos";
        public override string Glyph => "Image";
        public override string WidgetSize => "wide";

        public override string WidgetEmpty => Link.OverRelay ? LinkText.NeedsLocal : Items.Count == 0 && !Loading ? "No photos yet" : null;
        public override int Unread => Link.IsConnected && !Link.OverRelay ? NewScreenshots : 0;

        public override string Status => Link.OverRelay ? LinkText.NeedsLocal : !Link.IsConnected ? null : Items.Count == 0 ? "Ready"
            : Items.Count + (HasMore ? "+" : "") + (Items.Any(photo => photo.IsVideo) ? " items" : " photos");

        public override FrameworkElement CreateView() => new PhotosView(Link, this);

        public override FrameworkElement CreateWidget() => new PhotosWidget(Link, this);

        public void Viewing(bool viewing)
        {
            viewers = Math.Max(0, viewers + (viewing ? 1 : -1));
            if (viewing && Confirming != null)
            {
                Confirming = null;
                loaded = false;
            }
            if (!viewing) return;
            if (NewScreenshots > 0)
            {
                NewScreenshots = 0;
                Notify();
            }
            EnsureLoaded();
        }

        void EnsureLoaded()
        {
            if (Link.IsConnected && !Link.OverRelay && !loaded && !Loading) Load(false);
        }

        public void LoadMore()
        {
            if (loaded && HasMore && !Loading && Link.IsConnected && !Link.OverRelay && Items.Count > 0) Load(true);
        }

        async void Load(bool more)
        {
            Loading = true;
            loaded = true;
            Notify();
            var message = Json.Message("photos", "limit", PageSize);
            if (more) message["cursor"] = next;
            var reply = await requests.Ask(message);
            Loading = false;
            if (reply != null && reply.TryGetValue("items", out var raw) && raw is object[] page)
            {
                if (!more) Items.Clear();
                var added = page.OfType<Dictionary<string, object>>()
                    .Select(Photo.From)
                    .Where(photo => photo != null && Items.All(known => known.Id != photo.Id))
                    .ToList();
                Items.AddRange(added);
                next = reply.Str("next", 2000);
                if (Items.All(photo => photo.Id != Confirming)) Confirming = null;
                if (Items.All(photo => photo.Id != Selected)) Selected = null;
                HasMore = next != null;
                Revision++;
            }
            else loaded = more;
            Notify();
            if (refreshForVideo)
            {
                refreshForVideo = false;
                loaded = false;
                if (viewers > 0) EnsureLoaded();
            }
        }

        void OnPhotoNew(Dictionary<string, object> message)
        {
            if (Link.OverRelay) return;
            var id = message.Str("id");
            if (id == null) return;
            if (message.Str("kind") == "video")
            {
                if (Loading) refreshForVideo = true;
                else
                {
                    loaded = false;
                    if (viewers > 0) EnsureLoaded();
                }
                return;
            }
            var photo = new Photo { Id = id, Date = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), Mime = "image/jpeg", Screenshot = message.Bool("screenshot") };
            if (loaded && Items.All(known => known.Id != id))
            {
                Items.Insert(0, photo);
                Revision++;
                Notify();
            }
            if (photo.Screenshot)
            {
                if (viewers == 0)
                {
                    NewScreenshots++;
                    Notify();
                }
                if (Popups.Allows(Link.Settings, PopupKind.Screenshots)) Announce(photo);
            }
        }

        void Remove(string id)
        {
            if (Items.RemoveAll(photo => photo.Id == id) == 0) return;
            if (Selected == id) Selected = null;
            Revision++;
            Notify();
        }

        public void Select(string id)
        {
            if (Selected == id) return;
            Selected = id;
            Notify();
        }

        public async void Delete(Photo photo)
        {
            if (Link.OverRelay) return;
            Deleting = true;
            Notify();
            var reply = await requests.Ask(Json.Message("photoDelete", "id", photo.Id), 60000);
            Deleting = false;
            if (reply?.Bool("ok") == true)
            {
                ClearResult();
                if (reply.Bool("confirm")) ListAgainSoon(photo.Id);
                else Remove(photo.Id);
            }
            else ReportError(photo.IsVideo ? "Could not delete the video" : "Could not delete the photo", reply == null ? "The phone didn't answer." : "The phone kept it.");
            Notify();
        }

        async void ListAgainSoon(string id)
        {
            Confirming = id;
            await Task.Delay(5000);
            loaded = false;
            EnsureLoaded();
        }

        Task<string> Cached(string variant, Photo photo, string extension, long cap, SemaphoreSlim gate)
        {
            if (Link.OverRelay) return Task.FromException<string>(new TransferRefused("needs-local"));
            var phoneId = Link.Phone?.Id;
            var key = variant + "/" + photo.Id + "|" + photo.Stamp;
            var runningKey = phoneId + "/" + key;
            if (running.TryGetValue(runningKey, out var existing)) return existing;
            var task = Task.Run(async () =>
            {
                if (gate != null) await gate.WaitAsync();
                try
                {
                    return DiskCache.Find(phoneId, Bucket, key, extension)
                        ?? (gate != null && Volatile.Read(ref viewers) <= 0 ? throw new OperationCanceledException("nobody is looking at the photos any more")
                        : DiskCache.Store(phoneId, Bucket, key, extension, file => PhoneTransfer.Fetch(Link, Json.Message("mediaGet", "id", photo.Id, "variant", variant), file, cap)));
                }
                finally
                {
                    gate?.Release();
                }
            });
            running[runningKey] = task;
            task.ContinueWith(_ => Link.OnUi(() => running.Remove(runningKey)));
            return task;
        }

        public PreviewFile Preview(Photo photo)
        {
            var extension = FileSafety.ExtensionOf(photo.Mime);
            return new PreviewFile
            {
                Key = "photos|" + photo.Id + "|" + photo.Stamp, Name = photo.Name, Kind = photo.IsVideo ? PreviewKind.Media : PreviewKind.Picture,
                Extension = extension, Size = photo.Size, Modified = photo.Time, HasThumbnail = !photo.IsVideo,
                Request = thumbnail => Json.Message("mediaGet", "id", photo.Id, "variant", thumbnail ? "thumb" : "full"),
                FindExisting = (id, thumbnail) => DiskCache.Find(id, Bucket, (thumbnail ? "thumb/" : "full/") + photo.Id + "|" + photo.Stamp, thumbnail ? ".jpg" : extension)
            };
        }

        Task<string> ThumbnailFile(Photo photo)
        {
            var cached = Preview(photo).Cached(Link.Phone?.Id, true);
            return cached == null ? Cached("thumb", photo, ".jpg", ThumbnailCap, thumbnailGate) : Task.FromResult(cached);
        }

        public Task<string> Full(Photo photo)
        {
            if (Link.OverRelay) return Task.FromException<string>(new TransferRefused("needs-local"));
            var preview = Preview(photo);
            var phone = Link.Phone;
            var cached = preview.Cached(phone?.Id, false);
            if (cached != null) return Task.FromResult(cached);
            if (!photo.IsVideo || phone == null) return Cached("full", photo, preview.Extension, FullCap, null);
            var key = phone.Id + "/" + preview.Key;
            if (running.TryGetValue(key, out var existing)) return existing;
            var task = Task.Run(() => preview.Fetch(Link, phone, false, FileSafety.MaxDownload, CancellationToken.None, null));
            running[key] = task;
            task.ContinueWith(_ => Link.OnUi(() => running.Remove(key)));
            return task;
        }
        public async Task<ImageSource> Thumbnail(Photo photo, int width) => await Images.Decode(await ThumbnailFile(photo), width);

        void Use(Photo photo, Action<string> use) => Use(photo, path =>
        {
            use(path);
            return Task.CompletedTask;
        });

        async void Use(Photo photo, Func<string, Task> use)
        {
            if (Link.OverRelay) return;
            try
            {
                await use(await Full(photo));
                ClearResult();
            }
            catch (Exception error)
            {
                Log.Write("photo: " + Log.Describe(error));
                ReportError(photo.IsVideo ? "Could not use the video" : "Could not use the photo", error.Message);
            }
        }

        public void Open(Photo photo)
        {
            if (FileSafety.IsDangerous(photo.Name))
            {
                ReportError("Could not open the file", "Duet won't run programs or scripts from the phone.");
                return;
            }
            Use(photo, path => Launch(path));
        }

        public void EditInSnippingTool(Photo photo)
        {
            if (photo.Screenshot) Use(photo, path => Launch("ms-screensketch:edit?isTemporary=false&filePath=" + Uri.EscapeDataString(path)));
        }

        public void Copy(Photo photo) => Use(photo, async path =>
        {
            if (photo.IsVideo) CopyFile(path);
            else if (!CopyImage(path, await Images.Decode(path, 0))) ReportError("Could not copy the photo", "Another app is using the clipboard.");
        });

        public async void SaveAs(Photo photo)
        {
            if (Link.OverRelay) return;
            var target = ChooseSavePath(photo.Name);
            if (target == null) return;
            try
            {
                if (photo.IsVideo && Preview(photo).Cached(Link.Phone?.Id, false) == null)
                {
                    var paired = Link.Phone;
                    await Task.Run(() => SaveVideo(photo, paired, target));
                }
                else
                {
                    var source = await Full(photo);
                    await Task.Run(() => SaveAtomically(target, partial => File.Copy(source, partial), new FileInfo(source).Length));
                }
                FileSafety.MarkFromInternet(target);
                ReportDone(photo.IsVideo ? "Video saved" : "Photo saved", Path.GetFileName(target), target);
            }
            catch (Exception error)
            {
                Log.Write("photo save: " + Log.Describe(error));
                ReportError(photo.IsVideo ? "Could not save the video" : "Could not save the photo", error.Message);
            }
        }

        void SaveVideo(Photo photo, PairedPhone paired, string target) => SaveAtomically(target, partial =>
        {
            using (var file = new FileStream(partial, FileMode.CreateNew))
                PhoneTransfer.Fetch(Link, Json.Message("mediaGet", "id", photo.Id, "variant", "full"), file,
                    FileSafety.MaxDownload, size => FileSafety.EnsureRoom(Path.GetDirectoryName(target), size), expectedPhone: paired);
        });

        static void SaveAtomically(string target, Action<string> write, long size = 0)
        {
            var folder = Path.GetDirectoryName(target);
            var partial = Path.Combine(folder, Path.GetRandomFileName() + ".part");
            try
            {
                if (size > 0) FileSafety.EnsureRoom(folder, size);
                write(partial);
                if (File.Exists(target)) File.Replace(partial, target, null);
                else File.Move(partial, target);
            }
            finally
            {
                if (File.Exists(partial)) File.Delete(partial);
            }
        }

        async void Announce(Photo photo)
        {
            string thumbnail = null;
            try
            {
                thumbnail = await ThumbnailFile(photo);
            }
            catch (Exception error)
            {
                Log.Write("photo toast thumbnail: " + Log.Describe(error));
            }
            ShowToast(new Toast
            {
                Kind = PopupKind.Screenshots,
                Tag = "photo-" + photo.Id,
                Title = "New screenshot",
                Text = "On " + Link.Phone?.Name,
                Image = thumbnail,
                Buttons = { new ToastButton { Id = "edit", Label = "Edit in Snipping Tool" }, new ToastButton { Id = "copy", Label = "Copy" } },
                Activated = (button, text) =>
                {
                    if (button == "edit") EditInSnippingTool(photo);
                    else if (button == "copy") Copy(photo);
                    else
                    {
                        Select(photo.Id);
                        RequestOpen();
                    }
                }
            });
        }
    }
}
