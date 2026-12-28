using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        const long OutOfRange = 9000000000000000000L;

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

        static string ZoneOf(string path)
        {
            using (var handle = CreateFile(path + ":Zone.Identifier", 0x80000000, 7, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (handle.IsInvalid) return "";
                using (var reader = new StreamReader(new FileStream(handle, FileAccess.Read)))
                    return reader.ReadToEnd();
            }
        }

        static uint Crc32(byte[] bytes)
        {
            var crc = 0xFFFFFFFFu;
            foreach (var value in bytes)
            {
                crc ^= value;
                for (var bit = 0; bit < 8; bit++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
            return ~crc;
        }

        static byte[] Big(uint value) => new[] { (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value };

        static byte[] PngChunk(string type, byte[] data)
        {
            var body = System.Text.Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
            return Big((uint)data.Length).Concat(body).Concat(Big(Crc32(body))).ToArray();
        }

        static byte[] BombPng(int width, int height)
        {
            var header = Big((uint)width).Concat(Big((uint)height)).Concat(new byte[] { 8, 2, 0, 0, 0 }).ToArray();
            return new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }.Concat(PngChunk("IHDR", header)).Concat(PngChunk("IDAT", new byte[] { 0x78, 0x9C, 0x03, 0, 0, 0, 0, 1 })).Concat(PngChunk("IEND", new byte[0])).ToArray();
        }

        async Task AnswerPhone(Func<Dictionary<string, object>, Dictionary<string, object>> reply, Func<bool> done)
        {
            while (!done())
            {
                var answer = reply(await fakeSession.ReadAsync(10));
                if (answer == null) continue;
                fakeSession.Write(answer);
                await Task.Delay(300);
            }
        }

        async Task FakeSafety()
        {
            link.Disconnect();
            link.Reconnect();
            await AcceptFakeReconnect();
            var storage = Of<FilesFeature>().Storage;
            var photos = Of<PhotosFeature>();
            var messages = Of<MessagesFeature>();
            var calls = Of<CallsFeature>();
            var clipboard = Of<ClipboardFeature>();
            var notifications = Of<NotificationsFeature>();
            var work = Path.Combine(Log.DataDir, "safety-scenario");
            Directory.CreateDirectory(work);
            var (openFile, revealFile, chooseSave, placeImage) = (storage.OpenFile, storage.RevealFile, storage.ChooseSaveFile, clipboard.PlaceImage);
            var opened = new List<string>();
            var revealed = new List<string>();
            var placed = new List<ClipImage>();
            storage.OpenFile = opened.Add;
            storage.RevealFile = revealed.Add;
            storage.ChooseSaveFile = name => Path.Combine(work, "saved-" + name);
            clipboard.PlaceImage = clip =>
            {
                placed.Add(clip);
                return true;
            };
            try
            {
                var program = Content(900, 5);
                var notes = Content(300, 6);
                var listing = storage.Navigate("/");
                await Listing("/", StorageEntry("setup.exe", false, program.Length), StorageEntry("photo‮gpj.exe", false, 10), StorageEntry("notes.txt", false, notes.Length), StorageEntry("other.txt", false, 5),
                    new Dictionary<string, object> { ["name"] = "huge.bin", ["dir"] = false, ["size"] = OutOfRange, ["modified"] = OutOfRange });
                await listing;
                var disguised = storage.Items.Single(item => item.Name.Contains('‮'));
                var huge = storage.Items.Single(item => item.Name == "huge.bin");
                Expect(disguised.DisplayName == "photogpj.exe" && huge.Size == 0 && huge.Modified == 0 && storage.Items.Count == 5, "the right-to-left override stripped from the displayed name and out-of-range size and date read as unknown");

                var open = storage.Open(storage.Items.Single(item => item.Name == "setup.exe"));
                await ServeFsGet("/setup.exe", program);
                await open;
                Expect(opened.Count == 0 && revealed.Count == 1 && Path.GetExtension(revealed[0]) == ".exe" && storage.Notice.Contains("won't run"), "an .exe from the phone to open its folder through the seam, not run, with a line saying why, got " + storage.Notice);
                Expect(ZoneOf(revealed[0]).Contains("ZoneId=3"), "the Mark-of-the-Web stream on the cached file");
                open = storage.Open(disguised);
                await ServeFsGet("/" + disguised.Name, Content(10, 1));
                await open;
                Expect(opened.Count == 0 && revealed.Count == 2, "a name that displays as .jpg but ends in .exe to be revealed, not run");
                open = storage.Open(storage.Items.Single(item => item.Name == "notes.txt"));
                await ServeFsGet("/notes.txt", notes);
                await open;
                Expect(opened.Count == 1 && revealed.Count == 2, "a text file to open normally");
                var copy = storage.CopyToPc(new[] { storage.Items.Single(item => item.Name == "notes.txt") });
                await ServeFsGet("/notes.txt", notes);
                await copy;
                Expect(ZoneOf(Path.Combine(work, "saved-notes.txt")).Contains("ZoneId=3"), "the Mark-of-the-Web stream on a saved file");

                var refused = storage.Open(storage.Items.Single(item => item.Name == "other.txt"));
                var (client, stream, first) = await AcceptStorageTransfer();
                using (client)
                using (stream)
                {
                    Expect(first.Str("t") == "fsGet", "an fsGet for the refused file");
                    var line = Line(Json.Message("rejected", "reason", "no-session"));
                    stream.Write(line, 0, line.Length);
                    stream.Flush();
                    await refused;
                }
                Expect(storage.Notice.Contains("Wait for your phone to connect") && !storage.Busy, "an explicit open refused with no-session to show an error line, got " + storage.Notice);
                var photo = new Photo { Id = "r1", Date = PhotoBase, Stamp = "1|" + PhotoBase, Mime = "image/png" };
                var thumbnail = photos.Full(photo);
                var (photoClient, photoStream) = await fake.AcceptRawAsync(10);
                using (photoClient)
                using (photoStream)
                {
                    var request = await TransferStart(photoStream);
                    Expect(request.Str("t") == "mediaGet", "a mediaGet for the refused photo");
                    var line = Line(Json.Message("rejected", "reason", "no-session"));
                    photoStream.Write(line, 0, line.Length);
                    photoStream.Flush();
                    try
                    {
                        await thumbnail;
                        Expect(false, "a refused photo transfer to fail");
                    }
                    catch (TransferRefused error)
                    {
                        Expect(error.Reason == "no-session", "the refusal reason to reach the caller");
                    }
                }
                Expect(DiskCache.Find(link.Phone.Id, "photos", "full/r1|1|" + PhotoBase, ".png") == null, "nothing cached for a refused transfer");

                var bomb = BombPng(20000, 20000);
                var before = GC.GetTotalMemory(true);
                try
                {
                    await Images.Decode(bomb, 0);
                    Expect(false, "a 20000 by 20000 picture to be refused");
                }
                catch (InvalidDataException error)
                {
                    Expect(error.Message.Contains("20000"), "the refusal to name the size");
                }
                Expect(GC.GetTotalMemory(false) - before < 64 * 1024 * 1024, "nothing allocated for the refused picture");
                fakeSession.Write(Json.Message("clipboardImage", "png", Convert.ToBase64String(bomb), "manual", true));
                await Task.Delay(1000);
                Expect(placed.Count == 0, "the oversized clipboard picture from the phone to be dropped");

                var keyed = new Func<string, string, string, byte, string>((phone, bucket, key, value) => DiskCache.Store(phone, bucket, key, ".img", file => file.WriteByte(value)));
                var (one, two, again, icon) = (keyed("phone-a", "mms", "p1|1", 1), keyed("phone-b", "mms", "p1|1", 2), keyed("phone-a", "mms", "p1|2", 3), keyed("phone-b", "appicons", "com.example", 4));
                Expect(new[] { one, two, again, icon }.Distinct().Count() == 4 && File.ReadAllBytes(one)[0] == 1 && File.ReadAllBytes(two)[0] == 2, "two phones with the same part id or package and one phone with a changed stamp to get different files");
                Expect(ZoneOf(one).Contains("ZoneId=3"), "the Mark-of-the-Web stream on a cached file");
                DiskCache.Clear("phone-a");
                Expect(!File.Exists(one) && !File.Exists(again) && File.Exists(two), "clearing one phone's cache to leave the other's");
                DiskCache.Clear("phone-b");

                Expect(!link.Send(Json.Message("x", "blob", new string('a', 1100000))) && link.IsConnected && link.Send(Json.Message("ping")), "a line over 1 MiB to be refused while the session stays up");

                link.Disconnect();
                link.Reconnect();
                await AcceptFakeReconnect();
                Expect(photos.Items.Count == 0, "no photos kept across a reconnect");
                photos.Viewing(true);
                _ = messages.LoadThreads();
                _ = calls.LoadLog();
                var now = DateTime.Now;
                Func<Dictionary<string, object>, Dictionary<string, object>> badNumbers = asked =>
                    asked.Str("t") == "photos" ? Json.Message("photoList", "request", asked.Int("request"), "items", new object[]
                    {
                        PhotoItem("good", 1, false), new Dictionary<string, object> { ["id"] = "far", ["date"] = OutOfRange }, new Dictionary<string, object> { ["id"] = "old", ["date"] = -5 }, new Dictionary<string, object> { ["id"] = "text", ["date"] = "soon" }
                    })
                    : asked.Str("t") == "smsThreads" ? Json.Message("smsThreadList", "request", asked.Int("request"), "items", new object[]
                    {
                        SmsThreadItem("ok", "+15550001", "Fine", "hello", now, 1), new Dictionary<string, object> { ["threadId"] = "negative", ["date"] = -1L },
                        new Dictionary<string, object> { ["threadId"] = "far", ["date"] = OutOfRange, ["unread"] = OutOfRange }
                    })
                    : asked.Str("t") == "callLog" ? Json.Message("callLogList", "request", asked.Int("request"), "items", new object[]
                    {
                        new Dictionary<string, object> { ["number"] = "+15550001", ["type"] = "incoming", ["date"] = UnixMs(now), ["durationSec"] = OutOfRange }, new Dictionary<string, object> { ["number"] = "+15550002", ["type"] = "missed", ["date"] = -1L }
                    })
                    : null;
                try
                {
                    await AnswerPhone(badNumbers, () => photos.Items.Count == 1 && messages.Threads.Count == 1 && calls.History.Count == 1);
                }
                catch (TimeoutException)
                {
                    throw new ScenarioFailure("the phone to be asked for photos, threads and calls once each, got " + photos.Items.Count + " photos, " + messages.Threads.Count + " threads, " + calls.History.Count + " calls");
                }
                Expect(photos.Items[0].Id == "good" && messages.Threads[0].ThreadId == "ok" && calls.History[0].DurationSec == 0, "items with a date of 9e18 or a negative date skipped and an out-of-range duration read as zero");

                messages.OpenThread(messages.Threads[0]);
                await AnswerPhone(asked => asked.Str("t") == "smsThread"
                    ? Json.Message("smsMessages", "request", asked.Int("request"), "threadId", "ok", "items", new object[] { SmsItem("m1", "+15550001", "fine", now, false), SmsItem("m2", "+15550001", "far", DateTime.Now.AddYears(5000 - DateTime.Now.Year), false), new Dictionary<string, object> { ["id"] = "m3", ["date"] = -1L } })
                    : badNumbers(asked), () => messages.Messages.Count > 0);
                Expect(messages.Messages.Count == 1 && messages.Messages[0].Id == "m1", "a message dated past the year 3000 or before 1970 skipped");
                messages.CloseThread();

                fakeSession.Write(Json.Message("phoneStatus", "battery", OutOfRange, "wifi", 9, "signal", -1, "network", "wifi", "bluetooth", true));
                fakeSession.Write(Json.Message("nowPlaying", "app", "Player", "title", "Song", "durationMs", OutOfRange, "positionMs", -5, "playing", true));
                fakeSession.Write(Json.Message("notification", "key", "k-range", "package", "com.example.range", "app", "Range", "title", "  " + new string('t', 600) + " ", "text", new string('x', 5000), "time", OutOfRange));
                await Until("the out-of-range notification", () => notifications.Items.Any(item => item.Key == "k-range"), 5);
                var shown = notifications.Items.Single(item => item.Key == "k-range");
                var status = Of<StatusFeature>();
                var media = Of<MediaFeature>();
                Expect(shown.Title.Length == 510 && shown.Text.Length == 4096 && Math.Abs((shown.Time - DateTime.Now).TotalMinutes) < 5, "a notification with an out-of-range time stamped now and the title and text capped");
                Expect(status.Battery == null && status.Wifi == 0 && status.Signal == 0 && media.DurationMs == 0 && media.PositionMs < 5000, "out-of-range status and playback numbers read as unknown");
                fakeSession.Write(Json.Message("nowPlaying"));
                notifications.Clear();

                link.Disconnect();
                link.Reconnect();
                await AcceptFakeReconnect();
                Expect(photos.Items.Count == 0, "the photos forgotten again on the next reconnect until the view asks");
                var photosAsked = false;
                await AnswerPhone(asked =>
                {
                    if (asked.Str("t") != "photos") return badNumbers(asked);
                    photosAsked = true;
                    return Json.Message("photoList", "request", asked.Int("request"), "items", new object[0]);
                }, () => photosAsked);
                photos.Viewing(false);
            }
            finally
            {
                (storage.OpenFile, storage.RevealFile, storage.ChooseSaveFile, clipboard.PlaceImage) = (openFile, revealFile, chooseSave, placeImage);
            }
        }
    }
}
