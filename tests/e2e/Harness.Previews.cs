using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32.SafeHandles;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle file, uint control, IntPtr input, uint inputSize, IntPtr output,
            uint outputSize, out uint returned, IntPtr overlapped);

        static byte[] PreviewWav()
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(8036);
                writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)1);
                writer.Write(8000);
                writer.Write(8000);
                writer.Write((short)1);
                writer.Write((short)8);
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(8000);
                writer.Write(Enumerable.Repeat((byte)128, 8000).ToArray());
                return stream.ToArray();
            }
        }

        static Button PreviewButton(PreviewPane pane, string label) =>
            Descendants<Button>(pane).Single(button => Equals(button.Content, label));

        static byte[] PreviewPdf()
        {
            var pdf = new StringBuilder("%PDF-1.4\n");
            var objects = new[]
            {
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 32 32] /Contents 4 0 R >>",
                "<< /Length 15 >>\nstream\n0 0 32 32 re f\nendstream"
            };
            var offsets = new List<int>();
            for (var index = 0; index < objects.Length; index++)
            {
                offsets.Add(pdf.Length);
                pdf.Append(index + 1).Append(" 0 obj\n").Append(objects[index]).Append("\nendobj\n");
            }
            var xref = pdf.Length;
            pdf.Append("xref\n0 5\n0000000000 65535 f \n");
            foreach (var offset in offsets) pdf.Append(offset.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
            pdf.Append("trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n").Append(xref).Append("\n%%EOF\n");
            return Encoding.ASCII.GetBytes(pdf.ToString());
        }

        static void SparsePreview(Stream stream, long length)
        {
            Expect(DeviceIoControl(((FileStream)stream).SafeFileHandle, 0x900C4, IntPtr.Zero, 0, IntPtr.Zero, 0, out _, IntPtr.Zero), "a sparse file for the preview cap check");
            stream.SetLength(length);
        }

        void PreviewCacheCap()
        {
            const string phone = "preview-cache-test";
            var oldest = DiskCache.PathFor(phone, DiskCache.PreviewBucket, "oldest", ".bin");
            var reused = DiskCache.PathFor(phone, DiskCache.PreviewBucket, "reused", ".bin");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(oldest));
                using (var large = File.Create(oldest)) SparsePreview(large, DiskCache.PreviewCap - 2);
                File.WriteAllBytes(reused, new byte[2]);
                File.SetLastAccessTimeUtc(oldest, DateTime.UtcNow.AddMinutes(-10));
                File.SetLastAccessTimeUtc(reused, DateTime.UtcNow.AddMinutes(-20));
                Expect(DiskCache.Find(phone, DiskCache.PreviewBucket, "reused", ".bin") == reused, "a preview hit to update recency");
                var newest = DiskCache.StorePreview(phone, "newest", ".bin", () => true, CancellationToken.None, stream => stream.WriteByte(1));
                Expect(!File.Exists(oldest) && File.Exists(reused) && File.Exists(newest), "preview cache to keep recent files under 2 GiB");
                var temporary = DiskCache.StorePreview(phone, "large", ".mp4", () => true, CancellationToken.None,
                    stream => SparsePreview(stream, DiskCache.PreviewCap + 1), allowTemporary: true);
                Expect(DiskCache.IsTemporaryPreview(temporary) && File.Exists(temporary) && !File.Exists(DiskCache.PathFor(phone, DiskCache.PreviewBucket, "large", ".mp4")), "a larger preview to stay outside the retained cache");
                DiskCache.DeleteTemporaryPreview(temporary);
                Expect(!File.Exists(temporary), "disposing the temporary preview to remove its bytes");
            }
            finally
            {
                DiskCache.Clear(phone);
            }
            Expect(!Directory.Exists(Path.GetDirectoryName(oldest)), "forgetting a phone to clear its preview cache");
        }

        void PreviewLayout()
        {
            var left = new Border();
            var split = new Grid();
            split.Children.Add(left);
            var pane = new PreviewPane(link, split, left, () => { });
            pane.Select(new PreviewFile { Key = "layout", Name = "example", Kind = PreviewKind.Other });
            foreach (var width in new[] { 900, 560 })
            {
                var size = new Size(width, 300);
                split.Measure(size);
                split.Arrange(new Rect(size));
                split.UpdateLayout();
                Expect(pane.Visibility == Visibility.Visible && (left.Visibility == Visibility.Visible) == (width > 720), "preview layout at " + width + " pixels");
            }
            pane.Close();
            Expect(left.Visibility == Visibility.Visible && pane.Visibility == Visibility.Collapsed, "closing a narrow preview to restore the list");
        }

        void PreviewRender(MainWindow window, string name)
        {
            foreach (var theme in new[] { "dark", "light" })
            {
                Design.Use(theme);
                Snapshot(window, name + "-" + theme + "-1024", 1024, 768);
                Snapshot(window, name + "-" + theme + "-760", 760, 768);
                CheckLayout(window, "Preview " + name, theme);
            }
            Design.Use("dark");
        }

        void PreviewBounds(StorageBrowser storage)
        {
            var script = storage.Preview(new StorageItem("/", StorageEntry("setup.ps1", false, 100)));
            var log = storage.Preview(new StorageItem("/", StorageEntry("big.log", false, 400000000)));
            Expect(script.Extension == ".bin" && log.Extension == ".bin" && log.PrefixOnly, "text and runnable names to be cached under a neutral extension and fetched as a prefix");
            Expect(PreviewFile.BreakLongLines(new string('a', 5000)).Split(new[] { '\n' }).All(line => line.Length <= PreviewFile.LineLimit), "a very long text line to be broken up");
            var tall = Path.Combine(Log.DataDir, "tall-preview.png");
            var pixels = new byte[64 * 3000];
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(System.Windows.Media.Imaging.BitmapSource.Create(64, 3000, 96, 96, System.Windows.Media.PixelFormats.Gray8, null, pixels, 64)));
            using (var file = File.Create(tall)) encoder.Save(file);
            var decoded = (System.Windows.Media.Imaging.BitmapSource)Images.Decode(tall, 0, true).GetAwaiter().GetResult();
            File.Delete(tall);
            Expect(Math.Max(decoded.PixelWidth, decoded.PixelHeight) <= 2560, "a tall picture to be decoded with its longer side bounded, got " + decoded.PixelWidth + " by " + decoded.PixelHeight);
            const string phone = "preview-clear-test";
            var held = DiskCache.PathFor(phone, DiskCache.PreviewBucket, "held", ".bin");
            var free = DiskCache.PathFor(phone, "thumbs", "free", ".bin");
            Directory.CreateDirectory(Path.GetDirectoryName(held));
            Directory.CreateDirectory(Path.GetDirectoryName(free));
            File.WriteAllBytes(free, new byte[1]);
            using (new FileStream(held, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                DiskCache.Clear(phone);
                Expect(!File.Exists(free) && File.Exists(held), "clearing a phone to remove every file that is not locked");
            }
            DiskCache.Clear(phone);
            Expect(!Directory.Exists(Path.GetDirectoryName(Path.GetDirectoryName(held))), "clearing again to remove the released file");
            Directory.CreateDirectory(Path.GetDirectoryName(held));
            File.WriteAllBytes(held, new byte[1]);
            using (DiskCache.OpenShared(held))
            {
                DiskCache.Clear(phone);
                Expect(!File.Exists(held), "clearing a phone to remove a cached file that a preview still has open");
            }
            DiskCache.Clear(phone);
        }

        async Task FakePreviews()
        {
            layoutFailures.Clear();
            layoutSkipped.Clear();
            link.Disconnect();
            link.Reconnect();
            await AcceptFakeReconnect();
            var storage = Of<FilesFeature>().Storage;
            var photos = Of<PhotosFeature>();
            var wave = PreviewWav();
            var image = PhotoBytes(4);
            var pdf = PreviewPdf();
            var notes = Encoding.UTF8.GetBytes("<b>plain text</b>");
            var script = Content(128, 1);
            var (open, reveal, copy) = (storage.OpenFile, storage.RevealFile, photos.CopyFile);
            var launched = new List<string>();
            var revealed = new List<string>();
            var copied = new List<string>();
            storage.OpenFile = launched.Add;
            storage.RevealFile = revealed.Add;
            photos.CopyFile = copied.Add;
            var window = new MainWindow(link, features);
            try
            {
                var video = PhotoItem("preview-video", 0, false);
                video["kind"] = "video";
                video["durationMs"] = 62000;
                video["mime"] = "video/mp4";
                video["size"] = wave.Length;
                var ask = await PcSent("photos for previews", message => message.Str("t") == "photos");
                fakeSession.Write(Json.Message("photoList", "request", ask.Int("request"), "items", new object[] { video, PhotoItem("preview-image", 5, true) }));
                await Until("mixed gallery", () => photos.Items.Count == 2, 5);
                Navigate(window, "Files");
                await Listing("/", StorageEntry("preview.png", false, image.Length), StorageEntry("preview.wav", false, wave.Length),
                    StorageEntry("preview.txt", false, notes.Length), StorageEntry("plain", false, notes.Length),
                    StorageEntry("preview.duetunknown", false, 128), StorageEntry("preview.pdf", false, pdf.Length),
                    StorageEntry("large.mp4", false, 400000000), StorageEntry("preview.exe", false, script.Length));
                await Until("preview test listing", () => storage.Loaded && !storage.Busy && storage.Items.Count == 8, 5);
                var list = OnPage<ListBox>(window, "StorageList");
                var pane = OnPage<Grid>(window, "PreviewSplit").Children.OfType<PreviewPane>().Single();
                Action<string> select = name => list.SelectedItem = storage.Items.Single(item => item.Name == name);

                select("preview.png");
                await ServeFsGet("/preview.png", image);
                await Until("picture preview", () => pane.Kind == PreviewKind.Picture && pane.HasContent && !pane.Downloading, 5);
                PreviewRender(window, "preview-files-picture");
                Expect(ZoneOf(storage.Preview((StorageItem)list.SelectedItem).Cached(link.Phone.Id, false)).Contains("ZoneId=3"), "Mark of the Web on cached picture bytes");

                select("preview.wav");
                await ServeFsGet("/preview.wav", wave);
                await Until("audio preview", () => pane.Kind == PreviewKind.Media && pane.HasContent && !pane.Downloading, 5);
                Expect(!Descendants<MediaElement>(pane).Any() && !PreviewButton(pane, "Play").IsEnabled, "headless media to stay silent and never create a player");
                PreviewRender(window, "preview-files-audio");

                select("preview.txt");
                await ServeFsGet("/preview.txt", notes);
                await Until("text preview", () => pane.Kind == PreviewKind.Text && pane.HasContent && !pane.Downloading, 5);
                var text = Descendants<TextBox>(pane).Single();
                Expect(text.IsReadOnly && text.Text == "<b>plain text</b>", "markup displayed as literal read-only text");
                PreviewRender(window, "preview-files-text");
                select("plain");
                await ServeFsGet("/plain", notes);
                await Until("text sniff without an extension", () => pane.Kind == PreviewKind.Text && pane.HasContent && !pane.Downloading, 5);

                select("preview.duetunknown");
                await ServeFsGet("/preview.duetunknown", new byte[128]);
                await Until("unknown file details", () => pane.Kind == PreviewKind.Other && pane.HasContent && !pane.Downloading, 5);
                PreviewRender(window, "preview-files-other");

                select("preview.pdf");
                await ServeFsGet("/preview.pdf", pdf);
                await Until("Windows-rendered PDF page", () => pane.Kind == PreviewKind.Pdf && pane.HasContent && !pane.Downloading, 5);
                Expect(Descendants<Image>(pane).Count() == 1, "one image for a one-page PDF");
                PreviewRender(window, "preview-files-pdf");

                select("large.mp4");
                Expect(pane.StatusText == "Download " + FileTransfer.FormatSize(400000000) + " to preview?" && !pane.Downloading && !fake.Knocking, "confirmation with the file size before a large transfer");
                PreviewRender(window, "preview-files-confirm");
                Click(PreviewButton(pane, "Download"));
                var (client, stream, first) = await AcceptStorageTransfer();
                using (client)
                using (stream)
                {
                    Expect(first.Str("t") == "fsGet" && first.Str("path") == "/large.mp4", "confirmation to use the file transfer");
                    var header = Line(new Dictionary<string, object> { ["size"] = 400000000, ["mime"] = "video/mp4" });
                    stream.Write(header, 0, header.Length);
                    stream.Write(wave, 0, wave.Length);
                    await Until("download progress", () => pane.Downloading && pane.DownloadProgress > 0 && pane.DownloadProgress < 1, 5);
                PreviewRender(window, "preview-files-downloading");
                    Click(PreviewButton(pane, "Cancel"));
                    Expect(!pane.Downloading && pane.StatusText == "Download cancelled", "Cancel to stop the active preview");
                    stream.ReadTimeout = 5000;
                    Expect(await Task.Run(() =>
                    {
                        try
                        {
                            return stream.ReadByte() == -1;
                        }
                        catch (IOException error) when (error.InnerException is System.Net.Sockets.SocketException socket &&
                            (socket.SocketErrorCode == System.Net.Sockets.SocketError.ConnectionReset || socket.SocketErrorCode == System.Net.Sockets.SocketError.ConnectionAborted))
                        {
                            return true;
                        }
                    }), "Cancel to close the phone transfer promptly");
                }
                var cacheDirectory = Path.GetDirectoryName(DiskCache.PathFor(link.Phone.Id, DiskCache.PreviewBucket, "check", ".bin"));
                await Until("canceled partial file to be removed", () => !Directory.EnumerateFiles(cacheDirectory, "*.part").Any(), 5);

                select("preview.exe");
                Expect(pane.Kind == PreviewKind.Other && !pane.Downloading, "program preview to show only file details");
                Click(PreviewButton(pane, "Open"));
                await ServeFsGet("/preview.exe", script);
                await Until("safe Open to reveal the program", () => revealed.Count == 1 && !storage.Busy, 5);
                Expect(launched.Count == 0 && storage.Notice.Contains("won't run"), "Open to refuse running the program");

                window.Close();
                window = new MainWindow(link, features);
                Navigate(window, "Photos");
                var gallery = OnPage<Grid>(window, "PreviewSplit").Children.OfType<PreviewPane>().Single();
                var galleryVideo = photos.Items.First();
                Expect(new PhotoTile(photos, galleryVideo, 96).VideoMark == Visibility.Visible && galleryVideo.Duration == "1:02" && !photos.Items.Last().IsVideo, "video badge, duration and Duet 2.5 image compatibility");
                photos.Select(galleryVideo.Id);
                Expect((await ServePhoto(new Dictionary<string, byte[]> { [galleryVideo.Id] = wave })) == "full:" + galleryVideo.Id, "a video preview to request the full original");
                await Until("gallery video player", () => gallery.Kind == PreviewKind.Media && gallery.HasContent && !gallery.Downloading, 5);
                Expect(OnPage<Button>(window, "EditButton").Visibility == Visibility.Collapsed, "Snipping Tool action hidden for videos");
                Click(OnPage<Button>(window, "CopyButton"));
                await Until("video copy as a file", () => copied.Count == 1, 5);
                Expect(File.ReadAllBytes(copied[0]).SequenceEqual(wave), "video Copy to hand off the original file bytes");

                var galleryImage = photos.Items.Last();
                var pictures = new Dictionary<string, byte[]> { [galleryImage.Id] = image };
                photos.Select(galleryImage.Id);
                Expect(await ServePhoto(pictures) == "thumb:" + galleryImage.Id, "gallery pictures to fetch the scaled preview first");
                await Until("scaled gallery image", () => gallery.HasContent && !gallery.Downloading, 5);
                Descendants<PreviewPicture>(gallery).Single().RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, 120)
                    { RoutedEvent = UIElement.MouseWheelEvent });
                Expect(await ServePhoto(pictures) == "full:" + galleryImage.Id, "zoom to request the full picture");
                await Until("full gallery image", () => gallery.HasContent && !gallery.Downloading, 5);
                var tileThumbnail = ServePhoto(new Dictionary<string, byte[]> { [galleryVideo.Id] = image });
                photos.Select(galleryVideo.Id);
                await Until("gallery video player again", () => gallery.Kind == PreviewKind.Media && gallery.HasContent && !gallery.Downloading, 5);
                PreviewRender(window, "preview-photos-video");
                Expect(await tileThumbnail == "thumb:" + galleryVideo.Id, "only the video tile to fetch its thumbnail once the gallery is laid out");
                photos.Select(galleryImage.Id);
                await Until("gallery picture again", () => gallery.Kind == PreviewKind.Picture && gallery.HasContent && !gallery.Downloading, 5);
                PreviewRender(window, "preview-photos-picture");
                PreviewLayout();
                PreviewCacheCap();
                PreviewBounds(storage);
                ReportLayout();
            }
            finally
            {
                (storage.OpenFile, storage.RevealFile, photos.CopyFile) = (open, reveal, copy);
                window.Close();
            }
        }
    }
}
