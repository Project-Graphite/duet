using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        async Task<bool> PhoneUntil(Func<Task<bool>> condition, int seconds)
        {
            var deadline = DateTime.UtcNow.AddSeconds(seconds);
            while (!await condition())
            {
                if (DateTime.UtcNow > deadline) return false;
                await Task.Delay(500);
            }
            return true;
        }

        async Task<string> Rows(string uri, string projection, string column, string value)
        {
            var output = await phone.ShellAsync("content query --uri " + uri + " --projection " + projection + " --where \\\"" + column + "='" + value + "'\\\"");
            return output.Contains("Row:") ? output : "";
        }

        async Task PhoneCrossCheck2()
        {
            var permissions = new[] { "READ_SMS", "RECEIVE_SMS", "SEND_SMS", "READ_CALL_LOG", "READ_CONTACTS", "READ_PHONE_STATE", "CALL_PHONE", "ANSWER_PHONE_CALLS", "READ_MEDIA_IMAGES" };
            var listener = Phone.Package + "/com.projectgraphite.duet.link.NotificationMirror";
            foreach (var permission in permissions) Console.WriteLine("  grant " + permission + ": " + await phone.ShellAsync("pm grant " + Phone.Package + " android.permission." + permission));
            Console.WriteLine("  listener: " + await phone.ShellAsync("cmd notification allow_listener " + listener));
            Console.WriteLine("  dnd: " + await phone.ShellAsync("cmd notification allow_dnd " + Phone.Package));
            Console.WriteLine("  storage: " + await phone.ShellAsync("appops set " + Phone.Package + " MANAGE_EXTERNAL_STORAGE allow"));
            await Task.Delay(4000);
            if (link.State != LinkState.Connected)
            {
                await phone.LaunchAsync();
                await Until("the PC to be connected after the grants", () => link.State == LinkState.Connected, 45);
            }
            var tag = Guid.NewGuid().ToString("N").Substring(0, 8);
            var notifications = Of<NotificationsFeature>();
            var status = Of<StatusFeature>();
            var photos = Of<PhotosFeature>();
            var messages = Of<MessagesFeature>();
            var calls = Of<CallsFeature>();
            var clipboard = Of<ClipboardFeature>();
            var storage = Of<FilesFeature>().Storage;
            var work = Path.Combine(Log.DataDir, "crosscheck2");
            Directory.CreateDirectory(work);
            var launched = new List<string>();
            var opened = new List<string>();
            var placed = new List<byte[]>();
            var (launch, openFile, placeImage) = (photos.Launch, storage.OpenFile, clipboard.PlaceImage);
            photos.Launch = launched.Add;
            storage.OpenFile = opened.Add;
            clipboard.PlaceImage = clip =>
            {
                placed.Add(clip.Png);
                return true;
            };
            try
            {
                await Step("1 notifications", async () =>
                {
                    var report = new List<string>();
                    var sms = "sms" + tag;
                    await phone.RunAsync("emu sms send 5551234 " + sms);
                    await Until("the SMS notification on the PC", () => notifications.Items.Any(item => item.Text.Contains(sms)), 25);
                    var item = notifications.Items.First(candidate => candidate.Text.Contains(sms));
                    report.Add("feed: package " + item.Package + ", title " + item.Title + ", conversation " + item.Conversation + ", actions " + string.Join("/", item.Actions.Select(action => action.Title + (action.Reply ? "(reply)" : ""))));
                    var icon = await PhoneUntil(() => Task.FromResult(notifications.IconOf(item.IconPackage) != null), 10);
                    report.Add(icon ? "icon agreed" : "mismatch: no appIcon image arrived for " + item.IconPackage);
                    if (item.ReplyAction == null) report.Add("mismatch: no reply action on the SMS notification");
                    else
                    {
                        notifications.Run(item.ReplyAction, "reply" + tag);
                        var sent = await PhoneUntil(async () => (await Rows("content://sms", "address:body", "body", "reply" + tag)).Contains("reply" + tag), 20);
                        report.Add(sent ? "reply agreed: the phone sent the PC's reply as an SMS" : "mismatch: the PC's reply never reached content://sms");
                    }
                    var posted = new List<PhoneNotification>();
                    foreach (var name in new[] { "dismiss", "phoneside" })
                    {
                        await phone.ShellAsync("cmd notification post -t Duet" + name + " " + name + tag + " body" + name + tag);
                        await Until(name + " notification on the PC", () => notifications.Items.Any(candidate => candidate.Text == "body" + name + tag), 15);
                        posted.Add(notifications.Items.First(candidate => candidate.Text == "body" + name + tag));
                    }
                    notifications.Dismiss(posted[0]);
                    var gone = await PhoneUntil(async () => !(await phone.ShellAsync("cmd notification list")).Contains("dismiss" + tag), 10);
                    report.Add(gone ? "PC dismiss agreed: gone on the phone" : "mismatch: still on the phone after the PC's notificationDismiss, key " + posted[0].Key);
                    await phone.ShellAsync("\"cmd notification snooze --for 600000 '" + posted[1].Key + "'\"");
                    var removed = await PhoneUntil(() => Task.FromResult(notifications.Items.All(candidate => candidate.Key != posted[1].Key)), 10);
                    report.Add(removed ? "phone dismiss agreed: removed on the PC" : "mismatch: still on the PC after the phone removed " + posted[1].Key);
                    await phone.ShellAsync("\"cmd notification unsnooze '" + posted[1].Key + "'\"");
                    notifications.SetMode("com.android.shell", "off");
                    await Task.Delay(1500);
                    await phone.ShellAsync("cmd notification post -t Dueto ff" + tag + " bodyoff" + tag);
                    var onPhone = await PhoneUntil(async () => (await phone.ShellAsync("cmd notification list")).Contains("ff" + tag), 10);
                    await Task.Delay(4000);
                    var reached = notifications.Items.Any(candidate => candidate.Text == "bodyoff" + tag);
                    notifications.SetMode("com.android.shell", "banner");
                    report.Add(!onPhone ? "off filter not checked: the phone never posted it" : reached ? "mismatch: an app set to off still reached the PC" : "notificationApps agreed: an off app posted on the phone and stayed off the PC");
                    return string.Join("; ", report);
                });

                await Step("2 do not disturb", async () =>
                {
                    var report = new List<string>();
                    await Until("the phone's phone.dnd", () => status.Dnd.Value is string, 10);
                    foreach (var pair in new[] { Tuple.Create("priority", "1"), Tuple.Create("alarms", "3"), Tuple.Create("silent", "2"), Tuple.Create("off", "0") })
                    {
                        status.Dnd.Set(pair.Item1);
                        var applied = await PhoneUntil(async () => (await phone.ShellAsync("settings get global zen_mode")) == pair.Item2, 10);
                        report.Add("PC " + pair.Item1 + (applied ? " agreed" : " mismatch: zen_mode is " + await phone.ShellAsync("settings get global zen_mode") + ", expected " + pair.Item2));
                    }
                    foreach (var pair in new[] { Tuple.Create("priority", "priority"), Tuple.Create("alarms", "alarms"), Tuple.Create("on", "silent"), Tuple.Create("off", "off") })
                    {
                        await phone.ShellAsync("cmd notification set_dnd " + pair.Item1);
                        var followed = await PhoneUntil(() => Task.FromResult(status.Dnd.Value as string == pair.Item2), 10);
                        report.Add("phone " + pair.Item1 + (followed ? " agreed" : " mismatch: the PC shows " + status.Dnd.Value + ", expected " + pair.Item2));
                    }
                    return string.Join("; ", report);
                });

                await Step("3 phoneStatus", async () =>
                {
                    await Until("phoneStatus", () => status.Network != null, 15);
                    var battery = Regex.Match(await phone.ShellAsync("dumpsys battery"), @"level: (\d+)").Groups[1].Value;
                    return (status.Battery.ToString() == battery ? "agreed" : "mismatch: battery " + status.Battery + " on the PC, " + battery + " on the phone") + ": battery " + status.Battery + ", charging " + status.Charging + ", wifi " + status.Wifi + ", signal " + status.Signal + ", network " + status.Network + ", bluetooth " + status.Bluetooth;
                });

                await Step("4 photos", async () =>
                {
                    var report = new List<string>();
                    await phone.ShellAsync("mkdir -p /sdcard/DCIM/Duet-test");
                    var first = Path.Combine(work, "duet-xc2-a.png");
                    var second = Path.Combine(work, "duet-xc2-b.png");
                    File.WriteAllBytes(first, PhotoBytes(1));
                    File.WriteAllBytes(second, PhotoBytes(2));
                    await phone.RunAsync("push \"" + first + "\" /sdcard/DCIM/Duet-test/duet-xc2-a.png");
                    await phone.ShellAsync("am broadcast -a android.intent.action.MEDIA_SCANNER_SCAN_FILE -d file:///sdcard/DCIM/Duet-test/duet-xc2-a.png");
                    Func<string, Task<string>> idOf = async name => Regex.Match(await Rows("content://media/external/images/media", "_id", "_display_name", name), @"_id=(\d+)").Groups[1].Value;
                    string firstId = "";
                    Expect(await PhoneUntil(async () => (firstId = await idOf("duet-xc2-a.png")) != "", 15), "MediaStore to index duet-xc2-a.png");
                    photos.Viewing(true);
                    await Until("the photo list", () => photos.Revision > 0 && !photos.Loading, 20);
                    var listed = photos.Items.FirstOrDefault(photo => photo.Id == firstId);
                    report.Add(listed != null ? "list agreed: MediaStore id " + firstId + " in the PC's " + photos.Items.Count + " photos (" + listed.Mime + ")" : "mismatch: MediaStore id " + firstId + " not in the PC's photoList ids " + string.Join(",", photos.Items.Take(10).Select(photo => photo.Id)));
                    await phone.RunAsync("push \"" + second + "\" /sdcard/DCIM/Duet-test/duet-xc2-b.png");
                    await phone.ShellAsync("am broadcast -a android.intent.action.MEDIA_SCANNER_SCAN_FILE -d file:///sdcard/DCIM/Duet-test/duet-xc2-b.png");
                    string secondId = "";
                    await PhoneUntil(async () => (secondId = await idOf("duet-xc2-b.png")) != "", 15);
                    var pushed = await PhoneUntil(() => Task.FromResult(photos.Items.Any(photo => photo.Id == secondId)), 15);
                    report.Add(pushed ? "photoNew agreed" : "mismatch: no photoNew inserted id " + secondId + " in 15 s");
                    var target = listed ?? photos.Items.FirstOrDefault();
                    if (target != null)
                    {
                        var thumbnail = await photos.Thumbnail(target, 64);
                        report.Add(thumbnail != null ? "thumbnail agreed " + (int)thumbnail.Width + "x" + (int)thumbnail.Height : "mismatch: no thumbnail");
                        var full = await photos.Full(target);
                        var sameBytes = listed != null && File.ReadAllBytes(full).SequenceEqual(PhotoBytes(1));
                        report.Add("full " + (listed == null ? "fetched " : sameBytes ? "agreed: identical bytes " : "differs from the pushed file: ") + new FileInfo(full).Length + " bytes");
                        photos.Open(target);
                        await Until("the open seam", () => launched.Count == 1, 10);
                        report.Add("open seam agreed");
                        photos.Delete(target);
                        var asked = await PhoneUntil(() => Task.FromResult(photos.Confirming == target.Id), 20);
                        report.Add(asked ? "delete agreed: the phone answered ok with confirm" : "mismatch: delete gave no confirm (Deleting " + photos.Deleting + ", toast " + toasts.LastOrDefault()?.Item1 + ")");
                        var kept = await idOf("duet-xc2-a.png") != "";
                        report.Add(kept ? "unconfirmed photo kept on the phone" : "note: the photo was already gone from MediaStore");
                    }
                    photos.Viewing(false);
                    return string.Join("; ", report);
                });

                await Step("5 messages", async () =>
                {
                    var report = new List<string>();
                    await messages.LoadThreads();
                    report.Add("threads loaded " + messages.Threads.Count);
                    var text = "inbound" + tag;
                    await phone.RunAsync("emu sms send 5551234 " + text);
                    await Until("smsNew on the PC", () => messages.Threads.Any(thread => thread.Snippet == text), 20);
                    var thread = messages.Threads.First(candidate => candidate.Snippet == text);
                    report.Add("smsNew agreed: thread " + thread.ThreadId + " address " + thread.Address + " name " + thread.Name + " unread " + thread.Unread);
                    await Task.Delay(3000);
                    messages.OpenThread(thread);
                    var loaded = await PhoneUntil(() => Task.FromResult(messages.Messages.Any(message => message.Body == text)), 15);
                    report.Add(loaded ? "thread agreed: " + messages.Messages.Count + " messages, newest " + messages.Messages.Last().Body : "mismatch: smsThread did not return the new message");
                    var outgoing = "outbound" + tag;
                    await messages.Send("5551234", outgoing);
                    report.Add(messages.SendError == null ? "smsResult agreed: ok" : "mismatch: smsResult error " + messages.SendError);
                    messages.CloseThread();
                    return string.Join("; ", report);
                });

                await Step("6 calls", async () =>
                {
                    var report = new List<string>();
                    await phone.RunAsync("emu gsm call 5551234");
                    var rang = await PhoneUntil(() => Task.FromResult(calls.State == "ringing"), 15);
                    report.Add(rang ? "ringing agreed: number " + calls.Number + " name " + calls.Name : "mismatch: callState never ringing, PC state " + calls.State);
                    if (rang)
                    {
                        calls.Answer();
                        var active = await PhoneUntil(() => Task.FromResult(calls.State == "active"), 15);
                        var callState = "telephony mCallState=" + Regex.Match(await phone.ShellAsync("dumpsys telephony.registry"), @"mCallState=(\d)").Groups[1].Value;
                        report.Add(active ? "answer agreed: active; " + callState : "mismatch: Answer did not make the call active; PC state " + calls.State + "; " + callState);
                        calls.End();
                        var idle = await PhoneUntil(() => Task.FromResult(calls.State == "idle"), 15);
                        if (!idle)
                        {
                            report.Add("mismatch: End did not end the call; PC state " + calls.State + "; ended with gsm cancel");
                            await phone.RunAsync("emu gsm cancel 5551234");
                            await Until("idle after gsm cancel", () => calls.State == "idle", 10);
                        }
                        else report.Add("end agreed: idle");
                    }
                    else await phone.RunAsync("emu gsm cancel 5551234");
                    await Task.Delay(1500);
                    await calls.LoadLog();
                    var entry = calls.History.FirstOrDefault(candidate => candidate.Number.Contains("5551234") || candidate.Number.Contains("555-1234") || candidate.Number.Contains("555 1234"));
                    report.Add(entry != null ? "call log agreed: " + entry.Type + " " + entry.DurationSec + " s of " + calls.History.Count + " entries" : "mismatch: call log has " + calls.History.Count + " entries, none for 5551234: " + string.Join(",", calls.History.Take(5).Select(candidate => candidate.Number + "/" + candidate.Type)));
                    return string.Join("; ", report);
                });

                await Step("7 storage", async () =>
                {
                    var report = new List<string>();
                    var folder = "duet-xc2-" + tag;
                    var renamed = folder + "-r";
                    await storage.Navigate("/");
                    report.Add(storage.Items.Count > 0 && storage.Notice == null ? "list agreed: " + storage.Items.Count + " items, first " + storage.Items[0].Name : "mismatch: list of / gave " + storage.Items.Count + " items, notice " + storage.Notice);
                    await storage.NewFolder(folder);
                    report.Add(storage.Items.Any(item => item.Name == folder) ? "mkdir agreed" : "mismatch: mkdir left no " + folder + ", notice " + storage.Notice);
                    var made = storage.Items.FirstOrDefault(item => item.Name == folder);
                    if (made == null) return string.Join("; ", report);
                    await storage.Rename(made, renamed);
                    report.Add(storage.Items.Any(item => item.Name == renamed) ? "rename agreed" : "mismatch: rename left no " + renamed + ", notice " + storage.Notice);
                    var moved = storage.Items.First(item => item.Name == renamed || item.Name == folder);
                    await storage.Open(moved);
                    var bytes = Content(70000, 9);
                    var upload = Path.Combine(work, "xc2-upload.bin");
                    File.WriteAllBytes(upload, bytes);
                    await storage.Upload(new[] { upload });
                    var uploaded = storage.Items.FirstOrDefault(item => item.Name == "xc2-upload.bin");
                    report.Add(uploaded != null ? "fsPut agreed: " + uploaded.Size + " bytes listed in " + storage.Folder : "mismatch: fsPut left no xc2-upload.bin, notice " + storage.Notice);
                    if (uploaded != null)
                    {
                        await storage.Open(uploaded);
                        report.Add(opened.Count == 1 && File.ReadAllBytes(opened[0]).SequenceEqual(bytes) ? "fsGet agreed: identical bytes" : "mismatch: fsGet gave " + (opened.Count == 1 ? File.ReadAllBytes(opened[0]).Length + " different bytes" : "no file, notice " + storage.Notice));
                    }
                    await storage.Navigate("/");
                    var target = storage.Items.FirstOrDefault(item => item.Name == renamed);
                    if (target != null)
                    {
                        await storage.Delete(new[] { target });
                        var recycle = await phone.ShellAsync("\"ls '/sdcard/.Duet recycle'\"");
                        report.Add(!storage.Items.Any(item => item.Name == renamed) && recycle.Contains(renamed) ? "delete agreed: in .Duet recycle" : "mismatch: after delete the list has " + storage.Items.Any(item => item.Name == renamed) + " and the recycle folder holds " + recycle + "; notice " + storage.Notice);
                    }
                    return string.Join("; ", report);
                });

                await Step("8 clipboard image", async () =>
                {
                    var report = new List<string>();
                    clipboard.Mode.Set("both");
                    await Task.Delay(2000);
                    var image = Picture(64, 48, 7, false);
                    var expected = ClipboardImage.Encode(image, int.MaxValue).Png;
                    clipboard.PastedImage(image);
                    var landed = await PhoneUntil(async () => (await phone.ShellAsync("run-as " + Phone.Package + " ls cache/clipboard")).Contains(".png"), 15);
                    if (!landed) return "mismatch: the phone wrote no cache/clipboard png after the PC's clipboardImage: " + await phone.ShellAsync("run-as " + Phone.Package + " ls cache");
                    var file = (await phone.ShellAsync("run-as " + Phone.Package + " ls cache/clipboard")).Split('\n').First(line => line.Contains(".png")).Trim();
                    var bytes = Convert.FromBase64String(Regex.Replace(await phone.ShellAsync("run-as " + Phone.Package + " base64 cache/clipboard/" + file), @"\s", ""));
                    report.Add(bytes.SequenceEqual(expected) ? "PC to phone agreed: identical PNG bytes (" + bytes.Length + ")" : "PC to phone: PNG on the phone differs, " + bytes.Length + " vs " + expected.Length + " bytes");
                    await PhoneHome();
                    await phone.TapScrolledAsync("Clipboard now");
                    var back = await PhoneUntil(() => Task.FromResult(placed.Count > 0), 15);
                    if (!back) report.Add("phone to PC not driven or mismatch: tapping Clipboard now put nothing through the PC's PlaceImage; the phone shows " + string.Join(" | ", (await phone.ScreenAsync()).Select(node => node.Text)));
                    else
                    {
                        var decoded = ClipboardImage.Decode(placed.Last());
                        report.Add(decoded.PixelWidth == 64 && decoded.PixelHeight == 48 ? "phone to PC agreed: " + decoded.PixelWidth + "x" + decoded.PixelHeight + " back through the seam" : "mismatch: the phone's image came back " + decoded.PixelWidth + "x" + decoded.PixelHeight);
                    }
                    return string.Join("; ", report);
                });
            }
            finally
            {
                photos.Launch = launch;
                storage.OpenFile = openFile;
                clipboard.PlaceImage = placeImage;
                clipboard.Mode.Set("off");
                notifications.SetMode("com.android.shell", "banner");
                status.Dnd.Set("off");
                await phone.ShellAsync("cmd notification set_dnd off");
            }
        }
    }
}
