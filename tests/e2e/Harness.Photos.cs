using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        const long PhotoBase = 1795000000000L;

        static byte[] PhotoBytes(int seed)
        {
            var pixels = new byte[64 * 64 * 4];
            for (var y = 0; y < 64; y++)
                for (var x = 0; x < 64; x++)
                {
                    var at = (y * 64 + x) * 4;
                    pixels[at] = (byte)(40 + seed * 37 % 200 + x / 3);
                    pixels[at + 1] = (byte)(60 + seed * 71 % 160 + y / 2);
                    pixels[at + 2] = (byte)(200 - seed * 53 % 150);
                    pixels[at + 3] = 255;
                }
            var bitmap = BitmapSource.Create(64, 64, 96, 96, PixelFormats.Bgra32, null, pixels, 256);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var memory = new MemoryStream())
            {
                encoder.Save(memory);
                return memory.ToArray();
            }
        }

        static Dictionary<string, object> PhotoItem(string id, int minutesAgo, bool screenshot) => new Dictionary<string, object>
        {
            ["id"] = id, ["date"] = PhotoBase - minutesAgo * 60000L, ["width"] = 64, ["height"] = 64, ["mime"] = "image/png", ["size"] = 1000, ["screenshot"] = screenshot
        };

        string PhotoPath(Photo photo, string variant, string extension) => DiskCache.PathFor(link.Phone.Id, "photos", variant + "/" + photo.Id + "|" + photo.Stamp, extension);

        static IEnumerable<PhotoTile> TilesIn(DependencyObject parent)
        {
            for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
            {
                var child = VisualTreeHelper.GetChild(parent, index);
                if (child is FrameworkElement element && element.DataContext is PhotoTile tile) yield return tile;
                foreach (var inner in TilesIn(child)) yield return inner;
            }
        }

        async Task<string> ServePhoto(Dictionary<string, byte[]> images)
        {
            var (client, stream) = await fake.AcceptRawAsync(10);
            using (client)
            using (stream)
            {
                var line = new List<byte>();
                for (var next = stream.ReadByte(); next != '\n'; next = stream.ReadByte()) line.Add((byte)next);
                var first = Json.Read(Encoding.UTF8.GetString(line.ToArray()));
                Expect(first.Str("t") == "mediaGet" && first.Str("pcId") == link.PcId && first.Str("token") == fake.Token && images.ContainsKey(first.Str("id")), "a mediaGet first line for a known photo with pcId and token, got " + Json.Write(first));
                var bytes = images[first.Str("id")];
                var header = Encoding.UTF8.GetBytes(Json.Write(new Dictionary<string, object> { ["size"] = bytes.Length, ["mime"] = "image/png" }) + "\n");
                stream.Write(header, 0, header.Length);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush();
                return first.Str("variant") + ":" + first.Str("id");
            }
        }

        async Task<List<string>> ServePhotos(int count, Dictionary<string, byte[]> images) => (await Task.WhenAll(Enumerable.Range(0, count).Select(_ => ServePhoto(images)))).ToList();

        async Task FakePhotos()
        {
            var photos = Of<PhotosFeature>();
            var launched = new List<string>();
            var copied = new List<string>();
            var saveName = (string)null;
            var saved = Path.Combine(Log.DataDir, "saved-photo.png");
            var (launch, copy, choose) = (photos.Launch, photos.CopyImage, photos.ChooseSavePath);
            photos.Launch = launched.Add;
            photos.CopyImage = (path, image) =>
            {
                copied.Add(path);
                return true;
            };
            photos.ChooseSavePath = name =>
            {
                saveName = name;
                return saved;
            };
            var images = new[] { "p1", "p2", "p3", "p4", "p5", "p8", "p9" }.Select((id, seed) => new { id, bytes = PhotoBytes(seed) }).ToDictionary(item => item.id, item => item.bytes);
            link.Disconnect();
            link.Reconnect();
            await AcceptFakeReconnect();
            Design.Use("light");
            link.Disconnect();
            link.Reconnect();
            await AcceptFakeReconnect();
            var window = new MainWindow(link, features);
            try
            {
                var asked = await PcSent("photos", message => message.Str("t") == "photos");
                Expect(asked.Int("limit") > 0 && !asked.ContainsKey("cursor") && !asked.ContainsKey("before"), "photos with a limit and no cursor for the first page, got " + Json.Write(asked));
                fakeSession.Write(Json.Message("photoList", "request", asked.Int("request"), "items", new object[] { PhotoItem("p1", 0, false), PhotoItem("p2", 5, true), PhotoItem("p3", 9, false) }, "next", "c1"));
                await Until("three photos listed", () => photos.Items.Count == 3, 5);

                Snapshot(window, "photos-dashboard-light");
                var served = await ServePhotos(3, images);
                Expect(served.OrderBy(line => line).SequenceEqual(new[] { "thumb:p1", "thumb:p2", "thumb:p3" }), "one thumb transfer per photo in the dashboard strip, got " + string.Join(", ", served));
                await Until("the dashboard thumbnails to appear", () => TilesIn(Root(window)).Distinct().Count(tile => tile.Ready) == 3, 5);
                Snapshot(window, "photos-dashboard-light");

                Navigate(window, "Photos");
                Snapshot(window, "photos-view-light");
                await Until("the view thumbnails to appear", () => TilesIn(Root(window)).Distinct().Count(tile => tile.Ready) == 3, 5);
                await Task.Delay(500);
                Expect(!fake.Knocking, "the same photos in the view to come from the disk cache without a new transfer");

                photos.LoadMore();
                var more = await PcSent("photos with the first page's cursor", message => message.Str("t") == "photos" && message.ContainsKey("cursor"));
                Expect(more.Str("cursor") == "c1" && !more.ContainsKey("before"), "the cursor from the first page's next, got " + Json.Write(more));
                fakeSession.Write(Json.Message("photoList", "request", more.Int("request"), "items", new object[] { PhotoItem("p4", 20, false), PhotoItem("p5", 30, true) }, "next", "c2"));
                await Until("five photos listed", () => photos.Items.Count == 5, 5);
                Snapshot(window, "photos-view-light");
                served = await ServePhotos(2, images);
                Expect(served.OrderBy(line => line).SequenceEqual(new[] { "thumb:p4", "thumb:p5" }), "thumbs for the two new photos only, got " + string.Join(", ", served));
                photos.LoadMore();
                var last = await PcSent("photos with the second page's cursor", message => message.Str("t") == "photos" && message.Str("cursor") == "c2");
                fakeSession.Write(Json.Message("photoList", "request", last.Int("request"), "items", new object[0]));
                await Until("the end of the list", () => !photos.HasMore && !photos.Loading, 5);
                await Until("all view thumbnails", () => TilesIn(Root(window)).Distinct().Count(tile => tile.Ready) == 5, 5);

                photos.Select("p2");
                Snapshot(window, "photos-view-light");
                var fullPath = PhotoPath(photos.SelectedPhoto, "full", ".png");
                Click(OnPage<Button>(window, "OpenButton"));
                Expect((await ServePhoto(images)) == "full:p2", "a full transfer for the opened photo");
                await Until("the photo opened", () => launched.Count == 1, 5);
                Expect(launched[0] == fullPath && File.ReadAllBytes(fullPath).SequenceEqual(images["p2"]), "Open to hand the cached full file to the seam, got " + launched[0]);
                Click(OnPage<Button>(window, "CopyButton"));
                await Until("the photo copied", () => copied.Count == 1, 5);
                Click(OnPage<Button>(window, "EditButton"));
                await Until("Snipping Tool launched", () => launched.Count == 2, 5);
                Expect(copied[0] == fullPath && launched[1] == "ms-screensketch:edit?isTemporary=false&filePath=" + Uri.EscapeDataString(fullPath), "Copy and Edit in Snipping Tool to use the same cached file, got " + launched[1]);
                Click(OnPage<Button>(window, "SaveButton"));
                await Until("the photo saved", () => File.Exists(saved), 5);
                Expect(saveName.StartsWith("Photo ") && saveName.EndsWith(".png") && File.ReadAllBytes(saved).SequenceEqual(images["p2"]), "Save as to copy the cached file to the chosen path, got " + saveName);
                await Task.Delay(500);
                Expect(!fake.Knocking, "the full file fetched once for Open, Copy, Edit and Save as");

                Click(OnPage<Button>(window, "DeleteButton"));
                Expect(OnPage<DockPanel>(window, "ConfirmRow").Visibility == Visibility.Visible && OnPage<WrapPanel>(window, "ActionChips").Visibility == Visibility.Collapsed, "an inline confirmation instead of the chips");
                Snapshot(window, "photos-view-confirm-light");
                PreviewRender(window, "preview-photos-confirm");
                Click(OnPage<Button>(window, "CancelButton"));
                Expect(OnPage<DockPanel>(window, "ConfirmRow").Visibility == Visibility.Collapsed, "Cancel to dismiss the confirmation");
                await PcSendsNo("photoDelete", 500);
                Click(OnPage<Button>(window, "DeleteButton"));
                Click(OnPage<Button>(window, "ConfirmButton"));
                var deleting = await PcSent("photoDelete", message => message.Str("t") == "photoDelete");
                Expect(deleting.Str("id") == "p2", "photoDelete for the selected photo, got " + Json.Write(deleting));
                fakeSession.Write(Json.Message("photoResult", "request", deleting.Int("request"), "ok", true));
                await Until("the deleted photo to leave the list", () => photos.Items.Count == 4 && photos.Selected == null, 5);
                photos.Select("p3");
                Click(OnPage<Button>(window, "DeleteButton"));
                Click(OnPage<Button>(window, "ConfirmButton"));
                var confirming = await PcSent("photoDelete for p3", message => message.Str("t") == "photoDelete");
                fakeSession.Write(Json.Message("photoResult", "request", confirming.Int("request"), "ok", true, "confirm", true));
                await Until("the confirm-on-phone state", () => photos.Confirming == "p3" && OnPage<TextBlock>(window, "PhoneConfirmText").Visibility == Visibility.Visible && OnPage<WrapPanel>(window, "ActionChips").Visibility == Visibility.Collapsed, 5);
                Expect(photos.Items.Count == 4, "a photo that needs confirming on the phone to stay listed");
                var relist = await PcSent("photos again to see p3 gone", message => message.Str("t") == "photos" && !message.ContainsKey("cursor"));
                fakeSession.Write(Json.Message("photoList", "request", relist.Int("request"), "items", new object[] { PhotoItem("p1", 0, false), PhotoItem("p4", 20, false), PhotoItem("p5", 30, true) }));
                await Until("p3 to leave the list once confirmed on the phone", () => photos.Items.Count == 3 && photos.Confirming == null && photos.Selected == null, 5);

                var silent = richToasts.Count;
                fakeSession.Write(Json.Message("photoNew", "id", "p9", "screenshot", true));
                await Until("the new screenshot in the list", () => photos.Items.Count == 4 && photos.Items[0].Id == "p9", 5);
                Expect((await ServePhoto(images)) == "thumb:p9", "a thumb transfer for the new screenshot's tile");
                await Task.Delay(300);
                Expect(richToasts.Count == silent && photos.Items[0].Id == "p9", "no screenshot pop-up while pop-ups are off, the screenshot listed");
                PopupsOn(PopupKind.Screenshots);
                var toastsBefore = richToasts.Count;
                fakeSession.Write(Json.Message("photoNew", "id", "p9", "screenshot", true));
                await Until("the screenshot toast", () => richToasts.Skip(toastsBefore).Any(toast => toast.Tag == "photo-p9"), 5);
                var toast = richToasts.Skip(toastsBefore).Single(item => item.Tag == "photo-p9");
                Expect(toast.Title == "New screenshot" && File.Exists(toast.Image) && toast.Buttons.Select(button => button.Label).SequenceEqual(new[] { "Edit in Snipping Tool", "Copy" }), "a toast with the thumbnail and the Edit and Copy buttons");
                Expect(photos.Items[0].Id == "p9" && photos.Items.Count == 4, "the new screenshot at the top of the list");
                toast.Activated("copy", null);
                Expect((await ServePhoto(images)) == "full:p9", "a full transfer for the toast's Copy");
                await Until("the screenshot copied", () => copied.Count == 2, 5);
                var screenshotPath = PhotoPath(photos.Items.Single(photo => photo.Id == "p9"), "full", ".jpg");
                Expect(copied[1] == screenshotPath, "Copy from the toast to use the cached full file, got " + copied[1]);
                toast.Activated("edit", null);
                await Until("Snipping Tool launched from the toast", () => launched.Count == 3, 5);
                Expect(launched[2] == "ms-screensketch:edit?isTemporary=false&filePath=" + Uri.EscapeDataString(screenshotPath), "Edit from the toast to open Snipping Tool with the cached file, got " + launched[2]);
                await Task.Delay(500);
                Expect(!fake.Knocking, "the toast's buttons to reuse the cached files");

                Design.Use("dark");
                photos.Select("p9");
                Snapshot(window, "photos-view-dark");
                Navigate(window, "Home");
                await Task.Delay(300);
                Snapshot(window, "photos-dashboard-dark", 1240, 800);
                await Until("the dashboard strip thumbnails", () => TilesIn(Root(window)).Distinct().Count(tile => tile.Ready) == 4, 5);
                Snapshot(window, "photos-dashboard-dark", 1240, 800);

                var count = richToasts.Count;
                fakeSession.Write(Json.Message("photoNew", "id", "p8", "screenshot", false));
                await Until("a photo that is not a screenshot listed", () => photos.Items[0].Id == "p8", 5);
                await Task.Delay(300);
                Expect(richToasts.Count == count, "no toast for a photo that is not a screenshot");
                Expect((await ServePhoto(images)) == "thumb:p8", "a thumb transfer for the new photo in the dashboard strip, served so it does not linger");
            }
            finally
            {
                (photos.Launch, photos.CopyImage, photos.ChooseSavePath) = (launch, copy, choose);
                Design.Use("system");
                window.Close();
            }
        }
    }
}
