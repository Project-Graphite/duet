using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Threading.Tasks;
using System.Windows.Media;

namespace Duet
{
    sealed class SmsThread
    {
        public string ThreadId { get; set; }
        public string Address { get; set; }
        public string Name { get; set; }
        public string Snippet { get; set; }
        public DateTime Date { get; set; }
        public int Unread { get; set; }
        public string Title => string.IsNullOrEmpty(Name) ? Address : Name;
        public string TimeText => PhoneTimes.Short(Date);
        public bool HasUnread => Unread > 0;

        public override string ToString() => Title + (HasUnread ? ", " + Unread + " unread" : "") + ", " + Snippet + ", " + TimeText;
    }

    sealed class SmsPart : INotifyPropertyChanged
    {
        readonly MessagesFeature feature;
        ImageSource picture;
        bool requested;

        public SmsPart(MessagesFeature feature, string id, long stamp)
        {
            this.feature = feature;
            Id = id;
            Stamp = stamp;
        }

        public event PropertyChangedEventHandler PropertyChanged;

        public string Id { get; }
        public long Stamp { get; }


        public ImageSource Picture
        {
            get
            {
                if (!requested)
                {
                    requested = true;
                    feature.FetchPicture(Id, Stamp).ContinueWith(fetched =>
                    {
                        picture = fetched.Result;
                        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Picture"));
                    }, TaskScheduler.FromCurrentSynchronizationContext());
                }
                return picture;
            }
        }
    }

    sealed class SmsMessage : INotifyPropertyChanged
    {
        string state;
        string error;
        string separator;

        public SmsMessage(string state = "sent")
        {
            this.state = state;
        }

        public event PropertyChangedEventHandler PropertyChanged;

        public string Id { get; set; }
        public string Address { get; set; }
        public string Body { get; set; }
        public DateTime Date { get; set; }
        public bool Sent { get; set; }
        public List<SmsPart> Pictures { get; } = new List<SmsPart>();
        public bool HasBody => !string.IsNullOrEmpty(Body);
        public bool HasSeparator => separator != null;
        public bool HasStateText => StateText != null;
        public bool Failed => state == "failed";

        public string StateText => state == "pending" ? "Sending…" : state == "failed" ? "Not sent: " + (error ?? "the phone could not send it") : null;

        public string Separator
        {
            get => separator;
            set
            {
                if (separator == value) return;
                separator = value;
                Changed("Separator");
                Changed("HasSeparator");
            }
        }

        public void Settle(bool ok, string reason)
        {
            state = ok ? "sent" : "failed";
            error = reason;
            Changed("StateText");
            Changed("HasStateText");
            Changed("Failed");
        }

        public override string ToString() => (Sent ? "You: " : "") + Body + (HasStateText ? ", " + StateText : "");

        void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
    }

    sealed class MessagesFeature : Feature
    {
        readonly PhoneRequests requests;
        readonly Dictionary<string, string> drafts = new Dictionary<string, string>();
        bool wanted;
        int pendingCount;
        string olderCursor;

        public MessagesFeature(PhoneLink link) : base(link)
        {
            requests = new PhoneRequests(link, "smsThreadList", "smsMessages", "smsResult");
            link.On("smsNew", OnNew);
            link.Connected += () =>
            {
                if (wanted) _ = LoadThreads();
            };
            link.Forgotten += () =>
            {
                Threads.Clear();
                drafts.Clear();
                CloseThread();
            };
        }

        public ObservableCollection<SmsThread> Threads { get; } = new ObservableCollection<SmsThread>();
        public ObservableCollection<SmsMessage> Messages { get; } = new ObservableCollection<SmsMessage>();
        public string OpenThreadId { get; private set; }
        public string OpenAddress { get; private set; }
        public string OpenName { get; private set; }
        public bool HasOlder => olderCursor != null;
        public bool LoadingThreads { get; private set; }
        public string SendError { get; private set; }

        public override string Title => "Messages";
        public override string Glyph => "Message";
        public override bool FeedLoading => LoadingThreads && Threads.Count == 0;

        public override void LoadFeed() => _ = LoadThreads();

        public override IEnumerable<FeedItem> Feed() => Threads.Select(thread => new FeedItem
        {
            Key = "thread " + (thread.ThreadId ?? thread.Address),
            Time = thread.Date,
            Title = thread.Title,
            Kind = "Text message",
            Text = thread.Snippet,
            Glyph = Glyph,
            Unread = thread.Unread,
            Reply = text => Send(thread.Address, text),
            Open = () =>
            {
                OpenThread(thread);
                RequestOpen();
            }
        });

        public override int Unread => Link.IsConnected ? Threads.Sum(thread => thread.Unread) : 0;

        public override string Status => Unread > 0 ? Unread + " unread" : null;

        public override System.Windows.FrameworkElement CreateView() => new MessagesView(Link, this);

        public override IEnumerable<PaletteEntry> Search(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return Enumerable.Empty<PaletteEntry>();
            var glyph = (Geometry)Design.Shared["Icon.Message"];
            return Threads.Where(thread => thread.Title.IndexOf(query.Trim(), StringComparison.OrdinalIgnoreCase) >= 0).Take(8)
                .Select(thread => new PaletteEntry(thread.Title, thread.Snippet, glyph, () =>
                {
                    OpenThread(thread);
                    RequestOpen();
                })).ToList();
        }

        static string Explain(string error) =>
            error == "invalid" ? "that number can't be texted"
            : error == "too-many" ? "a message can go to 10 numbers at most"
            : error == "emergency" ? "emergency numbers can only be texted from the phone itself"
            : error == "no-access" ? "Duet is not allowed to send texts. Allow SMS for Duet on the phone"
            : error == "rate-limited" ? "too many messages: the phone allows 30 a minute"
            : error == "too-long" || error == "too-large" ? "a message can be 2,000 characters at most"
            : error == "not-sent" || error == null ? "the phone could not send it"
            : error;

        static string Digits(string number) => new string((number ?? "").Where(char.IsDigit).ToArray());

        static bool SameNumber(string a, string b)
        {
            var first = Digits(a);
            var second = Digits(b);
            if (first.Length == 0 || second.Length == 0) return a == b;
            var length = Math.Min(9, Math.Min(first.Length, second.Length));
            return first.Substring(first.Length - length) == second.Substring(second.Length - length);
        }

        static IEnumerable<Dictionary<string, object>> Objects(Dictionary<string, object> message, string key) =>
            (message.TryGetValue(key, out var value) ? value as object[] : null)?.OfType<Dictionary<string, object>>() ?? Enumerable.Empty<Dictionary<string, object>>();

        SmsMessage Parse(Dictionary<string, object> item)
        {
            if (!(PhoneTimes.Parse(item, "date") is DateTime date)) return null;
            var message = new SmsMessage
            {
                Id = item.Str("id", 100),
                Address = item.Str("address", 100) ?? "",
                Body = item.Str("body", 20000) ?? "",
                Date = date,
                Sent = item.Bool("sent")
            };
            foreach (var part in Objects(item, "parts"))
            {
                if (part.Str("id", 100) is string id && (part.Str("mime") ?? "").StartsWith("image/")) message.Pictures.Add(new SmsPart(this, id, date.Ticks));
            }
            return message;
        }

        static string Snippet(SmsMessage message) => message.HasBody ? message.Body : message.Pictures.Count > 0 ? "Picture" : "";

        void Relabel()
        {
            SmsMessage previous = null;
            foreach (var message in Messages)
            {
                message.Separator = previous == null || previous.Date.Date != message.Date.Date ? PhoneTimes.Day(message.Date) : null;
                previous = message;
            }
        }

        void Upsert(string threadId, string address, string name, string snippet, DateTime date, int unreadChange)
        {
            var old = Threads.FirstOrDefault(thread => threadId != null && thread.ThreadId == threadId) ?? Threads.FirstOrDefault(thread => SameNumber(thread.Address, address));
            if (old != null) Threads.Remove(old);
            Threads.Insert(0, new SmsThread
            {
                ThreadId = threadId ?? old?.ThreadId,
                Address = address,
                Name = string.IsNullOrEmpty(name) ? old?.Name : name,
                Snippet = snippet,
                Date = date,
                Unread = (old?.Unread ?? 0) + unreadChange
            });
        }

        public async Task LoadThreads()
        {
            wanted = true;
            if (LoadingThreads) return;
            LoadingThreads = true;
            Notify();
            var reply = await requests.Ask(Json.Message("smsThreads"));
            LoadingThreads = false;
            if (reply != null)
            {
                var loaded = Objects(reply, "items").Where(item => PhoneTimes.Parse(item, "date") != null).Select(item => new SmsThread
                {
                    ThreadId = item.Str("threadId", 100),
                    Address = item.Str("address", 100) ?? "",
                    Name = item.Str("name", 200),
                    Snippet = item.Str("snippet", 2000) ?? "",
                    Date = PhoneTimes.Parse(item, "date").Value,
                    Unread = item.Int("unread", 0, 100000) ?? 0
                }).Where(thread => thread.ThreadId != null).OrderByDescending(thread => thread.Date).ToList();
                Threads.Clear();
                foreach (var thread in loaded) Threads.Add(thread);
                if (OpenThreadId == null && OpenAddress != null && Threads.FirstOrDefault(thread => SameNumber(thread.Address, OpenAddress)) is SmsThread adopted)
                {
                    OpenThreadId = adopted.ThreadId;
                    OpenName = adopted.Name;
                }
            }
            Notify();
        }

        public void OpenThread(SmsThread thread)
        {
            if (OpenThreadId == thread.ThreadId) return;
            OpenThreadId = thread.ThreadId;
            OpenAddress = thread.Address;
            OpenName = thread.Name;
            Messages.Clear();
            olderCursor = null;
            var row = Threads.IndexOf(Threads.FirstOrDefault(listed => listed.ThreadId == thread.ThreadId));
            if (row >= 0 && Threads[row].Unread > 0) Threads[row] = new SmsThread { ThreadId = thread.ThreadId, Address = thread.Address, Name = thread.Name, Snippet = thread.Snippet, Date = thread.Date };
            Notify();
            _ = LoadMessages(null);
        }

        public void OpenNumber(string number)
        {
            if (Threads.FirstOrDefault(thread => SameNumber(thread.Address, number)) is SmsThread existing)
            {
                OpenThread(existing);
                return;
            }
            OpenThreadId = null;
            OpenAddress = number;
            OpenName = null;
            Messages.Clear();
            olderCursor = null;
            Notify();
        }

        public void CloseThread()
        {
            OpenThreadId = null;
            OpenAddress = null;
            OpenName = null;
            Messages.Clear();
            olderCursor = null;
            Notify();
        }

        public Task LoadOlder() => olderCursor == null ? Task.CompletedTask : LoadMessages(olderCursor);

        async Task LoadMessages(string cursor)
        {
            var threadId = OpenThreadId;
            if (threadId == null) return;
            var request = Json.Message("smsThread", "threadId", threadId);
            if (cursor != null) request["cursor"] = cursor;
            var reply = await requests.Ask(request);
            if (reply == null || threadId != OpenThreadId || reply.Str("threadId") != threadId) return;
            var known = new HashSet<string>(Messages.Select(message => message.Id));
            var merged = Messages.Concat(Objects(reply, "items").Select(Parse).Where(message => message != null && message.Id != null && known.Add(message.Id))).OrderBy(message => message.Date).ToList();
            olderCursor = reply.Str("next", 2000);
            Messages.Clear();
            foreach (var message in merged) Messages.Add(message);
            Relabel();
            Notify();
        }

        public async Task Reply(string to, string text, PopupKind kind)
        {
            var problem = await Send(to, text);
            if (problem == null) return;
            drafts[to] = text;
            ReportError("Message to " + (Threads.FirstOrDefault(thread => SameNumber(thread.Address, to))?.Title ?? to) + " not sent", char.ToUpper(problem[0]) + problem.Substring(1) + ". Your text is waiting in the conversation.", kind);
        }

        public string TakeDraft()
        {
            var kept = drafts.Keys.FirstOrDefault(address => OpenAddress != null && SameNumber(address, OpenAddress));
            if (kept == null) return null;
            var text = drafts[kept];
            drafts.Remove(kept);
            return text;
        }

        public async Task<string> Send(string to, string text)
        {
            text = text.Trim();
            if (text.Length == 0 || string.IsNullOrEmpty(to)) return null;
            var message = new SmsMessage("pending") { Id = "pending-" + ++pendingCount, Address = to, Body = text, Date = DateTime.Now, Sent = true };
            if (OpenAddress != null && SameNumber(OpenAddress, to))
            {
                Messages.Add(message);
                Relabel();
            }
            Notify();
            var reply = text.Length > 2000 ? Json.Message("refused", "ok", false, "error", "too-long") : await requests.Ask(Json.Message("smsSend", "to", to, "text", text), 30000);
            var ok = reply != null && reply.Bool("ok");
            SendError = ok ? null : reply == null ? "the phone did not answer" : Explain(reply.Str("error"));
            message.Settle(ok, SendError);
            if (!ok) Log.Write("sms send: failed");
            else if (Threads.Any(thread => SameNumber(thread.Address, to))) Upsert(null, to, null, text, message.Date, 0);
            else _ = LoadThreads();
            if (ok) ClearResult();
            Notify();
            return ok ? null : SendError;
        }

        void OnNew(Dictionary<string, object> received)
        {
            if (!(received.TryGetValue("message", out var item) && item is Dictionary<string, object> fields)) return;
            var message = Parse(fields);
            if (message == null) return;
            var threadId = received.Str("threadId");
            var name = received.Str("name");
            var inOpen = threadId != null && threadId == OpenThreadId || OpenThreadId == null && OpenAddress != null && SameNumber(OpenAddress, message.Address);
            if (inOpen)
            {
                if (OpenThreadId == null) OpenThreadId = threadId;
                if (string.IsNullOrEmpty(message.Id) || Messages.All(shown => shown.Id != message.Id))
                {
                    Messages.Add(message);
                    Relabel();
                }
            }
            Upsert(threadId, message.Address, name, Snippet(message), message.Date, message.Sent || inOpen ? 0 : 1);
            if (!message.Sent)
            {
                var toast = new Toast { Kind = PopupKind.Messages, Tag = "sms-" + (threadId ?? message.Address), Title = string.IsNullOrEmpty(name) ? message.Address : name, Text = Snippet(message), InputHint = "Reply" };
                toast.Buttons.Add(new ToastButton { Id = "reply", Label = "Reply", SendsInput = true });
                toast.Activated = (button, input) =>
                {
                    if (button == "reply" && !string.IsNullOrWhiteSpace(input))
                    {
                        _ = Reply(message.Address, input, PopupKind.Messages);
                        return;
                    }
                    OpenNumber(message.Address);
                    RequestOpen();
                };
                ShowToast(toast);
            }
            Notify();
        }

        public async Task<ImageSource> FetchPicture(string partId, long stamp)
        {
            var phoneId = Link.Phone?.Id;
            var key = partId + "|" + stamp;
            try
            {
                var path = await Task.Run(() => DiskCache.Find(phoneId, "mms", key, ".img") ?? DiskCache.Store(phoneId, "mms", key, ".img", file => PhoneTransfer.Fetch(Link, Json.Message("mediaGet", "id", partId, "variant", "mms"), file, 64L * 1024 * 1024)));
                return await Images.Decode(path, 520);
            }
            catch (Exception error) when (Images.Unreadable(error) || error is SocketException || error is AuthenticationException)
            {
                Log.Write("mms picture: " + Log.Describe(error));
                return null;
            }
        }
    }
}
