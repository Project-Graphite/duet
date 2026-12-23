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
        static long UnixMs(DateTime time) => new DateTimeOffset(time).ToUnixTimeMilliseconds();

        static T PageInner<T>(Page page, string name) where T : class => ((FrameworkElement)page.Content).FindName(name) as T;

        static byte[] PicturePng()
        {
            var pixels = new byte[320 * 240 * 4];
            for (var i = 0; i < pixels.Length; i += 4)
            {
                var x = i / 4 % 320;
                pixels[i] = (byte)(x * 255 / 320);
                pixels[i + 1] = 140;
                pixels[i + 2] = 220;
                pixels[i + 3] = 255;
            }
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(320, 240, 96, 96, PixelFormats.Bgra32, null, pixels, 320 * 4)));
            using (var memory = new MemoryStream())
            {
                encoder.Save(memory);
                return memory.ToArray();
            }
        }

        static Dictionary<string, object> SmsThreadItem(string id, string address, string name, string snippet, DateTime date, int unread) =>
            new Dictionary<string, object> { ["threadId"] = id, ["address"] = address, ["name"] = name, ["snippet"] = snippet, ["date"] = UnixMs(date), ["unread"] = unread };

        static Dictionary<string, object> SmsItem(string id, string address, string body, DateTime date, bool sent, string pictureId = null) =>
            new Dictionary<string, object>
            {
                ["id"] = id, ["address"] = address, ["body"] = body, ["date"] = UnixMs(date), ["sent"] = sent,
                ["parts"] = pictureId == null ? new object[0] : new object[] { new Dictionary<string, object> { ["id"] = pictureId, ["mime"] = "image/png" } }
            };

        void LayoutAt(MainWindow window, double width = 920)
        {
            Root(window).Measure(new Size(width, 680));
            Root(window).Arrange(new Rect(0, 0, width, 680));
            Root(window).UpdateLayout();
        }

        void SnapshotThemes(MainWindow window, string name)
        {
            foreach (var theme in new[] { "light", "dark" })
            {
                Design.Use(theme);
                Snapshot(window, name + "-" + theme);
            }
        }

        async Task FakeMessages()
        {
            var messages = Of<MessagesFeature>();
            var now = DateTime.Now;
            link.Disconnect();
            link.Reconnect();
            await AcceptFakeReconnect();
            var window = new MainWindow(link, features);
            try
            {
                var asked = await PcSent("smsThreads", message => message.Str("t") == "smsThreads");
                fakeSession.Write(Json.Message("smsThreadList", "request", asked.Int("request"), "items", new object[]
                {
                    SmsThreadItem("t1", "+15550101", "Ada Lovelace", "See you at six", now.AddMinutes(-5), 2),
                    SmsThreadItem("t2", "+15550102", null, "Thanks!", now.AddDays(-1), 0),
                    SmsThreadItem("t3", "+15550103", "Grace Hopper", "Sounds good", now.AddDays(-3), 0)
                }));
                await Until("three conversations", () => messages.Threads.Count == 3, 5);
                Expect(messages.Threads[0].Title == "Ada Lovelace" && messages.Threads[1].Title == "+15550102" && messages.Status == "2 unread", "conversations newest first with the number for an unnamed one and 2 unread, got " + messages.Status);

                Navigate(window, "Messages");
                Expect(CurrentPage(window) is MessagesView && messages.Title == "Messages" && messages.Glyph == "Message", "the Messages page");
                OnPage<ListBox>(window, "Conversations").SelectedIndex = 0;
                var firstDate = now.AddDays(-2);
                var thread = await PcSent("smsThread t1", message => message.Str("t") == "smsThread" && message.Str("threadId") == "t1");
                Expect(!thread.ContainsKey("before") && !thread.ContainsKey("cursor"), "no cursor on the first page of a thread");
                fakeSession.Write(Json.Message("smsMessages", "request", thread.Int("request"), "threadId", "t1", "items", new object[]
                {
                    SmsItem("m3", "+15550101", "Here it is", now.AddSeconds(-30), false, "p1"),
                    SmsItem("m1", "+15550101", "Dinner tonight?", firstDate, false),
                    SmsItem("m4", "+15550101", "See you at six", now.AddSeconds(-20), false),
                    SmsItem("m2", "+15550101", "Yes, where?", now.AddDays(-1), true)
                }, "next", "n1"));
                await Until("the thread's four messages", () => messages.Messages.Count == 4, 5);
                Expect(messages.Messages.Select(message => message.Id).SequenceEqual(new[] { "m1", "m2", "m3", "m4" }), "messages oldest first");
                Expect(messages.Messages.Select(message => message.Separator != null).SequenceEqual(new[] { true, true, true, false }) && messages.Messages[1].Separator == "Yesterday" && messages.Messages[2].Separator == "Today", "a date separator for each new day only, got " + string.Join(" | ", messages.Messages.Select(message => message.Separator)));
                Expect(OnPage<Button>(window, "OlderButton").Visibility == Visibility.Visible, "a way to load earlier messages");

                var accepted = fake.AcceptRawAsync(10);
                LayoutAt(window);
                var (client, stream) = await accepted;
                using (client)
                using (stream)
                {
                    var line = new List<byte>();
                    for (var next = stream.ReadByte(); next != '\n'; next = stream.ReadByte()) line.Add((byte)next);
                    var first = Json.Read(Encoding.UTF8.GetString(line.ToArray()));
                    Expect(first.Str("t") == "mediaGet" && first.Str("id") == "p1" && first.Str("variant") == "mms" && first.Str("pcId") == link.PcId && first.Str("token") == fake.Token, "the picture transfer's first line, got " + Json.Write(first));
                    var png = PicturePng();
                    var header = Encoding.UTF8.GetBytes("{\"size\":" + png.Length + ",\"mime\":\"image/png\"}\n");
                    stream.Write(header, 0, header.Length);
                    stream.Write(png, 0, png.Length);
                    stream.Flush();
                }
                var picture = messages.Messages[2].Pictures.Single();
                await Until("the picture to be decoded", () => picture.Picture != null, 5);
                Expect(((BitmapSource)picture.Picture).PixelWidth > 0 && DiskCache.Find(link.Phone.Id, "mms", "p1|" + messages.Messages[2].Date.Ticks, ".img") != null, "the picture decoded and cached");

                Click(OnPage<Button>(window, "OlderButton"));
                var older = await PcSent("smsThread with a cursor", message => message.Str("t") == "smsThread" && message.Str("threadId") == "t1" && message.ContainsKey("cursor"));
                Expect(older.Str("cursor") == "n1" && !older.ContainsKey("before"), "the cursor from the first page's next, got " + Json.Write(older));
                fakeSession.Write(Json.Message("smsMessages", "request", older.Int("request"), "threadId", "t1", "items", new object[] { SmsItem("m0", "+15550101", "Earlier", now.AddDays(-3), false) }));
                await Until("the older message", () => messages.Messages.Count == 5, 5);
                Expect(messages.Messages[0].Id == "m0" && messages.Messages[0].Separator != null && messages.Messages[1].Separator != null, "the older message first with separators");

                var composer = OnPage<TextBox>(window, "Composer");
                composer.Text = "On my way";
                Click(OnPage<Button>(window, "SendButton"));
                var sent = await PcSent("smsSend from the composer", message => message.Str("t") == "smsSend");
                Expect(sent.Str("to") == "+15550101" && sent.Str("text") == "On my way" && composer.Text == "", "smsSend to the open conversation and a cleared composer, got " + Json.Write(sent));
                Expect(messages.Messages.Last().StateText == "Sending…", "a pending bubble");
                fakeSession.Write(Json.Message("smsResult", "request", sent.Int("request"), "ok", true));
                await Until("the message sent", () => messages.Messages.Last().StateText == null, 5);
                Expect(messages.Threads[0].Snippet == "On my way" && messages.SendError == null, "the conversation's snippet updated");
                composer.Text = "Second try";
                Click(OnPage<Button>(window, "SendButton"));
                var failed = await PcSent("a second smsSend", message => message.Str("t") == "smsSend" && message.Str("text") == "Second try");
                fakeSession.Write(Json.Message("smsResult", "request", failed.Int("request"), "ok", false, "error", "no-service"));
                await Until("the failure", () => messages.Messages.Last().StateText == "Not sent: no-service", 5);
                Expect(messages.SendError == "no-service", "the failure kept for the widget");

                SnapshotThemes(window, "messages");
                Design.Use("light");
                Snapshot(window, "messages-narrow", 600);
                Expect(OnPage<FrameworkElement>(window, "ListPane").Visibility == Visibility.Collapsed && OnPage<FrameworkElement>(window, "ThreadPane").Visibility == Visibility.Visible, "one pane at a time on a narrow window");
                Click(OnPage<Button>(window, "BackButton"));
                Expect(messages.OpenAddress == null && OnPage<FrameworkElement>(window, "ListPane").Visibility == Visibility.Visible, "the back button returns to the conversation list");
                Snapshot(window, "messages-narrow-list", 600);
                LayoutAt(window);
                messages.OpenThread(messages.Threads.Single(known => known.ThreadId == "t1"));
                var reopened = await PcSent("smsThread again", message => message.Str("t") == "smsThread" && message.Str("threadId") == "t1");
                fakeSession.Write(Json.Message("smsMessages", "request", reopened.Int("request"), "threadId", "t1", "items", new object[0]));

                Navigate(window, "Home");
                var widget = Descendants<MessagesWidget>(CurrentPage(window)).Single();
                Expect(messages.WidgetSize == "tall" && PageInner<TextBlock>(widget, "Name0").Text == "Ada Lovelace" && PageInner<TextBlock>(widget, "Snippet0").Text == "On my way" && PageInner<TextBlock>(widget, "Name1").Text == "+15550102" && PageInner<FrameworkElement>(widget, "Row2").Visibility == Visibility.Visible, "the widget's three conversations");
                Expect(PageInner<Grid>(widget, "Reply0").Visibility == Visibility.Collapsed, "the reply box hidden until hover or focus");
                PageInner<TextBox>(widget, "Box0").Text = "From the widget";
                Click(PageInner<Button>(widget, "Send0"));
                var viaWidget = await PcSent("smsSend from the widget", message => message.Str("t") == "smsSend" && message.Str("text") == "From the widget");
                Expect(viaWidget.Str("to") == "+15550101", "the widget reply to the conversation's number, got " + Json.Write(viaWidget));
                fakeSession.Write(Json.Message("smsResult", "request", viaWidget.Int("request"), "ok", true));
                await Until("the widget reply sent", () => messages.Threads[0].Snippet == "From the widget", 5);
                PageInner<TextBox>(widget, "Box0").Text = "Blocked reply";
                Click(PageInner<Button>(widget, "Send0"));
                var blocked = await PcSent("a failing smsSend from the widget", message => message.Str("t") == "smsSend" && message.Str("text") == "Blocked reply");
                fakeSession.Write(Json.Message("smsResult", "request", blocked.Int("request"), "ok", false, "error", "blocked"));
                await Until("the widget to show the failure", () => PageInner<TextBlock>(widget, "Problem").Text == "Not sent to Ada Lovelace: blocked" && PageInner<TextBlock>(widget, "Problem").Visibility == Visibility.Visible, 5);
                SnapshotThemes(window, "messages-dashboard");
                Design.Use("light");

                Click(PageInner<Button>(widget, "Open1"));
                Expect(CurrentPage(window) is MessagesView && messages.OpenThreadId == "t2", "a tap on a widget conversation opens it in the view");
                var tapped = await PcSent("smsThread t2", message => message.Str("t") == "smsThread" && message.Str("threadId") == "t2");
                fakeSession.Write(Json.Message("smsMessages", "request", tapped.Int("request"), "threadId", "t2", "items", new object[0]));

                Navigate(window, "Home");
                var silent = richToasts.Count;
                var unreadBefore = messages.Unread;
                fakeSession.Write(Json.Message("smsNew", "threadId", "t4", "name", "Alan Turing", "message", SmsItem("", "+15550104", "Quiet hello", DateTime.Now, false)));
                await Until("the quiet message in the list", () => messages.Threads.Any(thread => thread.ThreadId == "t4"), 5);
                await Task.Delay(300);
                Expect(richToasts.Count == silent, "no new-message pop-up while pop-ups are off");
                Expect(messages.Unread == unreadBefore + 1 && Badge(window, "Messages") == messages.Unread.ToString(), "the quiet message counted on the rail item");
                PopupsOn(PopupKind.Messages);
                var toastsBefore = richToasts.Count;
                fakeSession.Write(Json.Message("smsNew", "threadId", "t3", "name", "Grace Hopper", "message", SmsItem("", "+15550103", "Running late", DateTime.Now, false)));
                await Until("the new-message toast", () => richToasts.Count > toastsBefore, 5);
                var toast = richToasts.Last();
                Expect(toast.Title == "Grace Hopper" && toast.Text == "Running late" && toast.InputHint == "Reply" && toast.Buttons.Single().Label == "Reply" && toast.Buttons.Single().SendsInput, "a toast with a reply input and a Reply button");
                Expect(messages.Threads[0].ThreadId == "t3" && messages.Threads[0].Unread == 1, "the conversation moved to the top with one unread");
                toast.Activated("reply", "Be there soon");
                var viaToast = await PcSent("smsSend from the toast", message => message.Str("t") == "smsSend" && message.Str("text") == "Be there soon");
                Expect(viaToast.Str("to") == "+15550103", "the toast reply to the sender, got " + Json.Write(viaToast));
                fakeSession.Write(Json.Message("smsResult", "request", viaToast.Int("request"), "ok", true));
                toast.Activated("open", null);
                Expect(CurrentPage(window) is MessagesView && messages.OpenThreadId == "t3" && messages.Threads[0].Unread == 0, "a click on the toast opens the thread and clears its unread count");
                var opened = await PcSent("smsThread t3", message => message.Str("t") == "smsThread" && message.Str("threadId") == "t3");
                fakeSession.Write(Json.Message("smsMessages", "request", opened.Int("request"), "threadId", "t3", "items", new object[] { SmsItem("m9", "+15550103", "Running late", DateTime.Now, false) }));
                await Until("the opened thread's message", () => messages.Messages.Count == 1, 5);
                fakeSession.Write(Json.Message("smsNew", "threadId", "t3", "name", "Grace Hopper", "message", SmsItem("", "+15550103", "First without an id", DateTime.Now, false)));
                fakeSession.Write(Json.Message("smsNew", "threadId", "t3", "name", "Grace Hopper", "message", SmsItem("", "+15550103", "Second without an id", DateTime.Now, false)));
                await Until("both arrivals without an id in the open thread", () => messages.Messages.Count == 3 && messages.Messages.Count(m => m.Body.EndsWith("without an id")) == 2, 5);

                messages.CloseThread();
                PopupsOn(PopupKind.Messages);
                var failures = toasts.Count;
                toast.Activated("reply", "Lost reply");
                var lost = await PcSent("a failing smsSend from the toast", message => message.Str("t") == "smsSend" && message.Str("text") == "Lost reply");
                fakeSession.Write(Json.Message("smsResult", "request", lost.Int("request"), "ok", false, "error", "no-service"));
                await Until("a pop-up about the failed reply", () => toasts.Count > failures && toasts.Last().Item1 == "Message to Grace Hopper not sent", 5);
                messages.OpenThread(messages.Threads.Single(known => known.ThreadId == "t3"));
                Expect(OnPage<TextBox>(window, "Composer").Text == "Lost reply", "the failed reply waiting in the conversation, got " + OnPage<TextBox>(window, "Composer").Text);
                Expect(messages.ResultFailed && messages.Attention == messages.Unread + 1, "the failure to stay on the page and the rail until it is dealt with");
                Click(OnPage<Button>(window, "SendButton"));
                var again = await PcSent("the kept reply sent again", message => message.Str("t") == "smsSend" && message.Str("text") == "Lost reply");
                fakeSession.Write(Json.Message("smsResult", "request", again.Int("request"), "ok", true));
                await Until("the failure to clear once the reply is sent", () => messages.ResultLine == null, 5);
            }
            finally
            {
                Design.Use("system");
                window.Close();
            }
        }
    }
}
