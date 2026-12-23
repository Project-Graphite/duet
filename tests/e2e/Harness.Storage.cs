using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Security;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        [DllImport("kernel32.dll", EntryPoint = "GlobalAlloc")]
        static extern IntPtr AllocateGlobal(uint flags, UIntPtr bytes);

        [DllImport("kernel32.dll", EntryPoint = "GlobalLock")]
        static extern IntPtr LockGlobal(IntPtr memory);

        [DllImport("kernel32.dll", EntryPoint = "GlobalUnlock")]
        static extern bool UnlockGlobal(IntPtr memory);

        static IntPtr DropHandle(string[] paths)
        {
            var list = Encoding.Unicode.GetBytes(string.Join("\0", paths) + "\0\0");
            var memory = AllocateGlobal(0x42, (UIntPtr)(20 + list.Length));
            var pointer = LockGlobal(memory);
            Marshal.WriteInt32(pointer, 20);
            Marshal.WriteInt32(pointer, 16, 1);
            Marshal.Copy(list, 0, pointer + 20, list.Length);
            UnlockGlobal(memory);
            return memory;
        }

        static Dictionary<string, object> StorageEntry(string name, bool folder, long size) =>
            new Dictionary<string, object> { ["name"] = name, ["dir"] = folder, ["size"] = size, ["modified"] = 1795000000000L };

        static byte[] Content(int length, int seed) => Enumerable.Range(0, length).Select(i => (byte)(i * 31 + seed)).ToArray();

        async Task<Dictionary<string, object>> TransferStart(SslStream stream)
        {
            var line = await Task.Run(() =>
            {
                var bytes = new MemoryStream();
                for (var next = stream.ReadByte(); next != '\n'; next = stream.ReadByte())
                {
                    if (next < 0) throw new IOException("the transfer closed before its first line");
                    bytes.WriteByte((byte)next);
                }
                return Encoding.UTF8.GetString(bytes.ToArray());
            });
            return Json.Read(line);
        }

        async Task<(System.Net.Sockets.TcpClient, SslStream, Dictionary<string, object>)> AcceptStorageTransfer()
        {
            while (true)
            {
                var (client, stream) = await fake.AcceptRawAsync(10);
                var first = await TransferStart(stream);
                if (first.Str("t") != "mediaGet") return (client, stream, first);
                stream.Dispose();
                client.Dispose();
            }
        }

        async Task ServeFsGet(string path, byte[] bytes)
        {
            var (client, stream, first) = await AcceptStorageTransfer();
            using (client)
            using (stream)
            {
                Expect(first.Str("t") == "fsGet" && first.Str("path") == path && first.Str("pcId") == link.PcId && first.Str("token") == fake.Token, "an fsGet for " + path + " with pcId and token, got " + Json.Write(first));
                var header = Line(new Dictionary<string, object> { ["size"] = bytes.Length, ["mime"] = "application/octet-stream" });
                await Task.Run(() =>
                {
                    stream.Write(header, 0, header.Length);
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush();
                });
                await Task.Delay(300);
            }
        }

        async Task<byte[]> TakeFsPut(string path, byte[] answer)
        {
            var (client, stream, first) = await AcceptStorageTransfer();
            using (client)
            using (stream)
            {
                Expect(first.Str("t") == "fsPut" && first.Str("path") == path && first.Str("pcId") == link.PcId && first.Str("token") == fake.Token, "an fsPut for " + path + " with pcId and token, got " + Json.Write(first));
                var received = await Task.Run(() =>
                {
                    var bytes = new byte[first.Long("size")];
                    for (var done = 0; done < bytes.Length;)
                    {
                        var read = stream.Read(bytes, done, bytes.Length - done);
                        if (read <= 0) throw new IOException("the upload ended early");
                        done += read;
                    }
                    stream.Write(answer, 0, answer.Length);
                    stream.Flush();
                    return bytes;
                });
                await Task.Delay(300);
                return received;
            }
        }

        async Task TakeFilePut(string name, string refusal)
        {
            var (client, stream, first) = await AcceptStorageTransfer();
            using (client)
            using (stream)
            {
                Expect(first.Str("t") == "filePut" && first.Str("name") == name, "a filePut for " + name + ", got " + Json.Write(first));
                await Task.Run(() =>
                {
                    for (var left = first.Long("size"); left > 0; left--) if (stream.ReadByte() < 0) throw new IOException("the file ended early");
                    var answer = Line(refusal == null ? Json.Message("fileSaved", "name", name) : Json.Message("rejected", "reason", refusal));
                    stream.Write(answer, 0, answer.Length);
                    stream.Flush();
                });
                await Task.Delay(300);
            }
        }

        async Task Listing(string path, params Dictionary<string, object>[] entries)
        {
            var ask = await PcSent("fsList " + path, m => m.Str("t") == "fsList" && m.Str("path") == path);
            fakeSession.Write(Json.Message("fsListing", "request", ask["request"], "path", path, "items", entries.Cast<object>().ToArray()));
        }

        async Task FsResult(Func<Dictionary<string, object>, bool> matches, string what, string error = null)
        {
            var ask = await PcSent(what, matches);
            fakeSession.Write(error == null ? Json.Message("fsResult", "request", ask["request"], "ok", true) : Json.Message("fsResult", "request", ask["request"], "ok", false, "error", error));
        }

        async Task FakeStorage()
        {
            var files = Of<FilesFeature>();
            var storage = files.Storage;
            var work = Path.Combine(Log.DataDir, "storage-scenario");
            Directory.CreateDirectory(work);
            var opened = new List<string>();
            var upload = Path.Combine(work, "upload.bin");
            File.WriteAllBytes(upload, Content(5000, 7));
            storage.OpenFile = opened.Add;
            storage.ChooseSaveFile = name => Path.Combine(work, "saved-" + name);
            storage.ChooseFolder = () => Path.Combine(work, "many");
            storage.ChooseUploads = () => new[] { upload };
            var notes = Content(1200, 1);
            var photo = Content(70000, 2);
            var window = new MainWindow(link, features);
            try
            {
                Navigate(window, "Files");
                Expect(Descendants<Button>(OnPage<DockPanel>(window, "TitleRow")).Select(button => button.Content as string).SequenceEqual(new[] { "Send files", "Received files" }) && OnPage<DockPanel>(window, "TitleRow").Visibility == System.Windows.Visibility.Visible, "the Files header to hold Send files and Received files, with no settings button");
                await Listing("/", StorageEntry("notes.txt", false, notes.Length), StorageEntry("photo.jpg", false, photo.Length), StorageEntry("Download", true, 0), StorageEntry("DCIM", true, 0));
                await Until("the root listing", () => storage.Loaded && !storage.Busy && storage.Items.Count == 4, 5);
                Expect(storage.Items.Select(item => item.Name).SequenceEqual(new[] { "DCIM", "Download", "notes.txt", "photo.jpg" }), "folders first, then files by name, got " + string.Join(", ", storage.Items.Select(item => item.Name)));
                var list = OnPage<ListBox>(window, "StorageList");
                Expect(list.Items.Count == 4 && Descendants<Button>(OnPage<WrapPanel>(window, "Crumbs")).Single().Content as string == "Phone storage", "the list and the root breadcrumb");
                Expect(!OnPage<Button>(window, "UpButton").IsEnabled && !OnPage<Button>(window, "OpenChip").IsEnabled && OnPage<Button>(window, "UploadChip").IsEnabled, "Up and Open off at the root with nothing selected, Upload here on");

                var folderOpened = storage.Open(storage.Items[0]);
                await Listing("/DCIM", StorageEntry("shot.jpg", false, 10));
                await folderOpened;
                Expect(storage.Folder == "/DCIM" && storage.Items.Count == 1 && OnPage<WrapPanel>(window, "Crumbs").Children.OfType<Button>().Select(button => button.Content as string).SequenceEqual(new[] { "Phone storage", "DCIM" }), "the DCIM folder with a two-part breadcrumb");
                Click(OnPage<Button>(window, "UpButton"));
                await Listing("/", StorageEntry("notes.txt", false, notes.Length), StorageEntry("photo.jpg", false, photo.Length), StorageEntry("Download", true, 0), StorageEntry("DCIM", true, 0));
                await Until("the root again", () => storage.Folder == "/" && !storage.Busy && storage.Items.Count == 4, 5);

                list.SelectedItem = storage.Items[2];
                await ServeFsGet("/notes.txt", notes);
                Expect(OnPage<Button>(window, "RenameChip").IsEnabled, "Rename on with one item selected");
                Click(OnPage<Button>(window, "RenameChip"));
                var field = OnPage<TextBox>(window, "NameField");
                Expect(field.Text == "notes.txt" && OnPage<Grid>(window, "EditRow").Visibility == System.Windows.Visibility.Visible, "the rename field filled with the name");
                field.Text = "ideas.txt";
                Click(OnPage<Button>(window, "ConfirmEdit"));
                await FsResult(m => m.Str("t") == "fsRename" && m.Str("path") == "/notes.txt" && m.Str("name") == "ideas.txt", "fsRename of notes.txt");
                await Listing("/", StorageEntry("ideas.txt", false, notes.Length), StorageEntry("photo.jpg", false, photo.Length), StorageEntry("Download", true, 0), StorageEntry("DCIM", true, 0));
                await Until("the renamed item", () => !storage.Busy && storage.Items.Any(item => item.Name == "ideas.txt"), 5);

                Click(OnPage<Button>(window, "NewFolderChip"));
                field.Text = "Projects";
                Click(OnPage<Button>(window, "ConfirmEdit"));
                await FsResult(m => m.Str("t") == "fsMkdir" && m.Str("path") == "/" && m.Str("name") == "Projects", "fsMkdir of Projects");
                await Listing("/", StorageEntry("ideas.txt", false, notes.Length), StorageEntry("photo.jpg", false, photo.Length), StorageEntry("Download", true, 0), StorageEntry("DCIM", true, 0), StorageEntry("Projects", true, 0));
                await Until("the new folder", () => !storage.Busy && storage.Items.Any(item => item.Name == "Projects"), 5);

                list.SelectedItem = storage.Items.First(item => item.Name == "ideas.txt");
                await ServeFsGet("/ideas.txt", notes);
                Click(OnPage<Button>(window, "DeleteChip"));
                Expect(OnPage<DockPanel>(window, "DeleteRow").Visibility == System.Windows.Visibility.Visible && OnPage<TextBlock>(window, "DeleteText").Text.Contains(".Duet recycle"), "an inline confirmation naming the recycle folder");
                Snapshot(window, "files-delete-confirm");
                Click(OnPage<Button>(window, "CancelDelete"));
                await PcSendsNo("fsDelete", 500);
                Click(OnPage<Button>(window, "DeleteChip"));
                Click(OnPage<Button>(window, "ConfirmDelete"));
                await FsResult(m => m.Str("t") == "fsDelete" && m.Str("path") == "/ideas.txt", "fsDelete of ideas.txt");
                await Listing("/", StorageEntry("photo.jpg", false, photo.Length), StorageEntry("Download", true, 0), StorageEntry("DCIM", true, 0), StorageEntry("Projects", true, 0));
                await Until("the deleted item to go and the recycle notice", () => !storage.Busy && storage.Items.All(item => item.Name != "ideas.txt") && storage.Notice != null && storage.Notice.Contains(".Duet recycle"), 5);

                list.SelectedItem = storage.Items.First(item => item.Name == "photo.jpg");
                Expect(OnPage<Button>(window, "OpenChip").IsEnabled && OnPage<Button>(window, "CopyChip").IsEnabled, "Open and Copy to PC on for a file");
                await ServeFsGet("/photo.jpg", photo);
                Click(OnPage<Button>(window, "OpenChip"));
                await Until("the photo to be handed to the opener", () => opened.Count == 1 && !storage.Busy, 5);
                Expect(Path.GetExtension(opened[0]) == ".jpg" && File.ReadAllBytes(opened[0]).SequenceEqual(photo) && opened[0].StartsWith(Log.DataDir), "the photo fetched under the data folder with its extension, got " + opened[0]);
                Click(OnPage<Button>(window, "OpenChip"));
                await Until("the cached photo to open again without a transfer", () => opened.Count == 2 && !storage.Busy, 5);

                Click(OnPage<Button>(window, "CopyChip"));
                await ServeFsGet("/photo.jpg", photo);
                await Until("the single copy", () => !storage.Busy && storage.Notice != null && storage.Notice.StartsWith("Copied 1 file"), 5);
                Expect(File.ReadAllBytes(Path.Combine(work, "saved-photo.jpg")).SequenceEqual(photo), "the photo saved where the dialog seam said");

                var scratch = new[] { StorageEntry("a.bin", false, 300), StorageEntry("b.bin", false, 400) };
                var multi = storage.Navigate("/");
                await Listing("/", scratch);
                await multi;
                list.SelectAll();
                Click(OnPage<Button>(window, "CopyChip"));
                await ServeFsGet("/a.bin", Content(300, 3));
                await ServeFsGet("/b.bin", Content(400, 4));
                await Until("the folder copy", () => !storage.Busy && storage.Notice != null && storage.Notice.StartsWith("Copied 2 files"), 5);
                Expect(File.ReadAllBytes(Path.Combine(work, "many", "a.bin")).SequenceEqual(Content(300, 3)) && File.ReadAllBytes(Path.Combine(work, "many", "b.bin")).SequenceEqual(Content(400, 4)), "both files copied into the chosen folder");

                Click(OnPage<Button>(window, "UploadChip"));
                var received = await TakeFsPut("/upload.bin", Line(Json.Message("fsSaved")));
                await Listing("/", scratch.Concat(new[] { StorageEntry("upload.bin", false, 5000) }).ToArray());
                await Until("the upload to finish", () => !storage.Busy && storage.Items.Any(item => item.Name == "upload.bin"), 5);
                Expect(received.SequenceEqual(Content(5000, 7)) && storage.Notice.StartsWith("Uploaded 1 file"), "the uploaded bytes and the notice");

                var dropped = storage.Upload(new[] { upload });
                await TakeFsPut("/upload.bin", Line(Json.Message("rejected", "reason", "storage-permission")));
                await dropped;
                Expect(storage.Notice.Contains("Allow file access"), "a refused upload to explain the permission, got " + storage.Notice);

                var spare = Path.Combine(work, "spare.bin");
                File.WriteAllBytes(spare, Content(900, 8));
                PopupsOn(PopupKind.Errors);
                files.SendFiles(new[] { upload, work, spare });
                await TakeFilePut("upload.bin", "save-failed");
                await TakeFilePut("spare.bin", null);
                await Until("the files that were not sent to be named", () => toasts.Last().Item1.StartsWith("Some files weren't sent to "), 5);
                Expect(toasts.Last().Item2.Contains("storage-scenario: Duet sends files, not folders.") && toasts.Last().Item2.Contains("upload.bin: ") && !toasts.Last().Item2.Contains("spare.bin"), "the folder and the refused file named and the sent one left out, got " + toasts.Last().Item2);

                var failing = storage.Navigate("/Projects");
                var ask = await PcSent("fsList for Projects", m => m.Str("t") == "fsList" && m.Str("path") == "/Projects");
                fakeSession.Write(Json.Message("fsListing", "request", ask["request"], "path", "/Projects", "error", "permission"));
                await failing;
                Expect(storage.Folder == "/" && storage.Notice.Contains("Allow file access"), "a refused listing to keep the folder and explain, got " + storage.Notice);
                Expect(!bindingErrors.Seen.Any(), "no binding errors, got " + string.Join(" | ", bindingErrors.Seen));

                var refresh = storage.Refresh();
                await Listing("/", scratch.Concat(new[] { StorageEntry("upload.bin", false, 5000), StorageEntry("Download", true, 0), StorageEntry("DCIM", true, 0), StorageEntry("Projects", true, 0) }).ToArray());
                await refresh;
                DiskCache.Store(link.Phone.Id, "phone-files", storage.Items.First(item => item.Name == "a.bin").CacheKey, ".bin", target => target.WriteByte(0));
                list.SelectedItem = storage.Items.First(item => item.Name == "a.bin");
                try
                {
                    foreach (var theme in new[] { "light", "dark" })
                    {
                        Design.Use(theme);
                        Snapshot(window, "files-browser-" + theme);
                    }
                }
                finally
                {
                    Design.Use("system");
                }
            }
            finally
            {
                window.Close();
            }
        }
    }
}
