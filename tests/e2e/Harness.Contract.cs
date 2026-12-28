using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        async Task FakeContract()
        {
            var storage = Of<FilesFeature>().Storage;
            var messages = Of<MessagesFeature>();
            var calls = Of<CallsFeature>();
            var work = Path.Combine(Log.DataDir, "contract-scenario");
            Directory.CreateDirectory(work);
            var upload = Path.Combine(work, "up.bin");
            File.WriteAllBytes(upload, Content(100, 1));
            var window = new MainWindow(link, features);
            try
            {
                var listing = storage.Navigate("/");
                var firstPage = await PcSent("fsList for the first page", message => message.Str("t") == "fsList" && message.Str("path") == "/");
                Expect(firstPage.Int("limit") >= 1 && firstPage.Int("limit") <= 1000 && !firstPage.ContainsKey("cursor"), "a limit of 1 to 1,000 and no cursor on the first fsList, got " + Json.Write(firstPage));
                fakeSession.Write(Json.Message("fsListing", "request", firstPage["request"], "path", "/", "items", new object[] { StorageEntry("Pictures", true, 0), StorageEntry("b.txt", false, 1) }, "next", "s1"));
                await listing;
                Expect(storage.Items.Count == 2 && storage.Next == "s1", "the first page with a cursor for more");
                var more = storage.LoadMore();
                var secondPage = await PcSent("fsList with the cursor", message => message.Str("t") == "fsList" && message.Str("cursor") == "s1");
                Expect(secondPage.Str("path") == "/", "the same folder for the next page, got " + Json.Write(secondPage));
                fakeSession.Write(Json.Message("fsListing", "request", secondPage["request"], "path", "/", "items", new object[] { StorageEntry("c.txt", false, 2) }));
                await more;
                Expect(storage.Items.Select(item => item.Name).SequenceEqual(new[] { "Pictures", "b.txt", "c.txt" }) && storage.Next == null, "the next page appended and no more to load");

                foreach (var refusal in new[] { Tuple.Create("no-space", "free space"), Tuple.Create("exists", "already in use"), Tuple.Create("protected", "protected") })
                {
                    var uploading = storage.Upload(new[] { upload });
                    await TakeFsPut("/up.bin", Line(Json.Message("rejected", "reason", refusal.Item1)));
                    await uploading;
                    Expect(storage.Notice.Contains(refusal.Item2), "the " + refusal.Item1 + " refusal in plain words, got " + storage.Notice);
                }

                Navigate(window, "Calls");
                var number = OnPage<TextBox>(window, "NumberField");
                number.Text = "1*2#3 (4)";
                Expect(number.Text == "123 (4)", "no * or # accepted in the number field, got " + number.Text);
                calls.Dial("*21#");
                await PcSendsNo("call", 500);
                Expect(calls.DialError != null && OnPage<TextBlock>(window, "DialError").Visibility == Visibility.Visible, "a code with * or # refused with a line in the view");
                fakeSession.Write(Json.Message("callError", "number", "112", "error", "emergency", "message", "Call emergency numbers from the phone"));
                await Until("the call error", () => calls.DialError == "Call emergency numbers from the phone", 5);
                Expect(OnPage<TextBlock>(window, "DialError").Text == "Call emergency numbers from the phone" && OnPage<TextBlock>(window, "DialError").Visibility == Visibility.Visible, "the phone's call error shown in the Calls view");

                Navigate(window, "Messages");
                Expect(OnPage<TextBox>(window, "Composer").MaxLength == 2000, "the composer to hold 2,000 characters at most");
                foreach (var failure in new[] { Tuple.Create("emergency", "emergency numbers"), Tuple.Create("rate-limited", "30 messages a minute"), Tuple.Create("too-many", "10 recipients"), Tuple.Create("no-access", "Duet SMS permission"), Tuple.Create("invalid", "can't be texted"), Tuple.Create("not-sent", "couldn't send") })
                {
                    var sending = messages.Send("+15550999", "hello");
                    var sent = await PcSent("smsSend for " + failure.Item1, message => message.Str("t") == "smsSend");
                    fakeSession.Write(Json.Message("smsResult", "request", sent.Int("request"), "ok", false, "error", failure.Item1));
                    await sending;
                    Expect(messages.SendError.Contains(failure.Item2), "the " + failure.Item1 + " error in plain words, got " + messages.SendError);
                }
                await messages.Send("+15550999", new string('a', 2001));
                await PcSendsNo("smsSend", 500);
                Expect(messages.SendError.Contains("2,000"), "a text over 2,000 characters refused with the limit named, got " + messages.SendError);
            }
            finally
            {
                window.Close();
            }
        }
    }
}
