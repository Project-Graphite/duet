using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Threading.Tasks;

namespace Duet
{
    sealed class CallEntry
    {
        public string Number { get; set; }
        public string Name { get; set; }
        public string Type { get; set; }
        public DateTime Date { get; set; }
        public long DurationSec { get; set; }
        public string Title => string.IsNullOrEmpty(Name) ? Number : Name;
        public bool IsMissed => Type == "missed" || Type == "rejected";
        public string CallLabel => "Call " + Title;
        public string Kind => string.Join(" · ", new[] { Type == "missed" ? "Missed call" : Type == "rejected" ? "Declined call" : Type == "outgoing" ? "You called" : "Called you", Length }.Where(part => part != null));

        string Length => DurationSec <= 0 ? null : DurationSec >= 60 ? DurationSec / 60 + " min" : DurationSec + " s";

        public override string ToString() => Title + ", " + Detail;

        public string Detail
        {
            get
            {
                var label = Type == "incoming" ? "Incoming" : Type == "outgoing" ? "Outgoing" : Type == "missed" ? "Missed" : Type == "rejected" ? "Declined" : "Call";
                return string.Join(" · ", new[] { label, Length, PhoneTimes.Short(Date) }.Where(part => part != null));
            }
        }
    }

    sealed class MissedCall
    {
        public string Number { get; set; }
        public string Name { get; set; }
        public DateTime Date { get; set; }
        public string PhotoFile { get; set; }
        public string Title => string.IsNullOrEmpty(Name) ? Number : Name;
    }

    sealed class ContactNumber
    {
        public string Name { get; set; }
        public string Number { get; set; }

        public override string ToString() => Name + ", " + Number;
    }

    sealed class CallsFeature : Feature
    {
        const int MaxMissed = 10;
        const string CardTag = "call";

        static readonly string[] QuickReplies =
        {
            "Can't talk right now. I'll call you back.",
            "I'm in a meeting. Can I call you later?",
            "Call me back in a few minutes."
        };

        readonly PhoneRequests requests;
        readonly Func<string, string, PopupKind, Task> reply;
        readonly Action<string> openMessages;
        readonly Dictionary<string, ContactNumber> known = new Dictionary<string, ContactNumber>();
        string card;
        string photoFile;
        string photoNumber;
        bool wanted;

        public CallsFeature(PhoneLink link, Func<string, string, PopupKind, Task> reply, Action<string> openMessages) : base(link)
        {
            this.reply = reply;
            this.openMessages = openMessages;
            requests = new PhoneRequests(link, "contactList", "callLogList");
            link.On("callState", OnState);
            link.On("callMissed", OnMissed);
            link.On("callResult", OnResult);
            link.On("callError", OnError);
            Popups.Changed += UpdateCard;
            link.Connected += () =>
            {
                UpdateCard();
                if (wanted) _ = LoadLog();
            };
            link.SessionClosed += () =>
            {
                State = "idle";
                Placing = null;
                ControlError = null;
                UpdateCard();
                Notify();
            };
            link.Forgotten += () =>
            {
                History.Clear();
                known.Clear();
                MissedCalls.Clear();
                UpdateCard();
            };
        }

        public ObservableCollection<CallEntry> History { get; } = new ObservableCollection<CallEntry>();
        public ObservableCollection<MissedCall> MissedCalls { get; } = new ObservableCollection<MissedCall>();
        public ImageSource Photo { get; private set; }
        public bool CanSilence { get; private set; }
        public string ControlError { get; private set; }
        public bool Reachable => Link.IsConnected;
        public bool CardWanted => (State == "ringing" || MissedCalls.Count > 0) && Popups.Allows(Link.Settings, PopupKind.Calls);
        public string State { get; private set; } = "idle";
        public string Number { get; private set; }
        public string Name { get; private set; }
        public string Placing { get; private set; }
        public string DialError { get; private set; }
        public string Caller => !string.IsNullOrEmpty(Name) ? Name : !string.IsNullOrEmpty(Number) ? Number : "Unknown number";

        public override string Title => "Calls";
        public override string Glyph => "Call";
        public override bool Active => State != "idle";
        public override string Status => State == "ringing" ? "Ringing · " + Caller : State == "active" ? "On a call · " + Caller : null;

        public override int Unread => (State == "ringing" ? 1 : 0) + MissedCalls.Count;

        public override IEnumerable<FeatureAction> TrayItems()
        {
            if (State == "ringing")
            {
                yield return new FeatureAction("Answer " + Caller, Answer);
                yield return new FeatureAction("Decline " + Caller, End);
            }
            else if (MissedCalls.Count > 0) yield return new FeatureAction(MissedCalls.Count == 1 ? "Dismiss missed call from " + MissedCalls[0].Title : "Dismiss " + MissedCalls.Count + " missed calls", DismissAll);
        }

        public override void Shutdown()
        {
            Popups.Changed -= UpdateCard;
            Toasts.Dismiss(CardTag);
        }

        public override System.Windows.FrameworkElement CreateView() => new CallsView(Link, this);

        public override bool FeedLoading => LoadingLog && History.Count == 0;

        public override void LoadFeed() => _ = LoadLog();

        public override IEnumerable<FeedItem> Feed()
        {
            if (State != "idle")
                yield return new FeedItem
                {
                    Key = "call",
                    Now = true,
                    Time = DateTime.Now,
                    Title = Caller,
                    Kind = State == "ringing" ? "Incoming call" : "On a call",
                    Glyph = Glyph,
                    Picture = Photo,
                    Actions = State == "ringing" ? new[] { new FeatureAction("Answer", Answer), new FeatureAction("Decline", End) } : new[] { new FeatureAction("End", End) },
                    Open = RequestOpen
                };
            foreach (var entry in History.GroupBy(entry => entry.Number).Select(group => group.First()))
                yield return new FeedItem
                {
                    Key = "call " + entry.Number,
                    Time = entry.Date,
                    Alert = entry.IsMissed,
                    Title = entry.Title,
                    Kind = entry.Kind,
                    Glyph = Glyph,
                    Actions = entry.Number.Length == 0 ? new FeatureAction[0] : new[] { new FeatureAction(entry.Type == "outgoing" ? "Call again" : "Call back", () => Dial(entry.Number)) },
                    Open = RequestOpen
                };
        }

        public bool LoadingLog { get; private set; }
        public string PendingNumber { get; private set; }

        public string TakePendingNumber()
        {
            var number = PendingNumber;
            PendingNumber = null;
            return number;
        }

        public override IEnumerable<PaletteEntry> Search(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return Enumerable.Empty<PaletteEntry>();
            var glyph = (System.Windows.Media.Geometry)Design.Shared["Icon.Call"];
            return History.Select(entry => new ContactNumber { Name = entry.Name, Number = entry.Number }).Concat(known.Values)
                .Where(contact => !string.IsNullOrEmpty(contact.Name) && contact.Name.IndexOf(query.Trim(), StringComparison.OrdinalIgnoreCase) >= 0)
                .GroupBy(contact => contact.Number).Select(group => group.First()).Take(8)
                .Select(contact => new PaletteEntry(contact.Name, contact.Number, glyph, () =>
                {
                    PendingNumber = contact.Number;
                    Notify();
                    RequestOpen();
                })).ToList();
        }

        public async Task LoadLog()
        {
            wanted = true;
            LoadingLog = true;
            Notify();
            var reply = await requests.Ask(Json.Message("callLog"));
            LoadingLog = false;
            if (reply == null || !(reply.TryGetValue("items", out var items) && items is object[] entries))
            {
                Notify();
                return;
            }
            var loaded = entries.OfType<Dictionary<string, object>>().Where(item => PhoneTimes.Parse(item, "date") != null).Select(item => new CallEntry
            {
                Number = item.Str("number", 100) ?? "",
                Name = item.Str("name", 200),
                Type = item.Str("type", 20),
                Date = PhoneTimes.Parse(item, "date").Value,
                DurationSec = item.Number("durationSec", 0, 31536000) ?? 0
            }).OrderByDescending(entry => entry.Date).ToList();
            History.Clear();
            foreach (var entry in loaded) History.Add(entry);
            Notify();
        }

        public async Task<List<ContactNumber>> FindContacts(string query)
        {
            var reply = await requests.Ask(Json.Message("contacts", "query", query));
            if (reply == null || !(reply.TryGetValue("items", out var items) && items is object[] contacts)) return new List<ContactNumber>();
            var found = contacts.OfType<Dictionary<string, object>>().SelectMany(contact =>
                (contact.TryGetValue("numbers", out var numbers) && numbers is object[] list ? list : new object[0]).Select(number => new ContactNumber { Name = contact.Str("name") ?? "", Number = Convert.ToString(number) })).ToList();
            foreach (var contact in found.Where(contact => known.Count < 500 || known.ContainsKey(contact.Number))) known[contact.Number] = contact;
            return found;
        }

        public void Dial(string number)
        {
            if (string.IsNullOrWhiteSpace(number)) return;
            number = Regex.Replace(number, @"[\s().\-]", "");
            DialError = null;
            if (!Regex.IsMatch(number, @"^\+?\d+$"))
            {
                DialError = "Duet can only dial numbers made of digits, with a + at the start for international calls.";
                Notify();
                return;
            }
            if (!Link.Send(Json.Message("call", "number", number)))
            {
                DialError = "Your phone isn't connected to Duet right now.";
                Notify();
                return;
            }
            foreach (var missed in MissedCalls.Where(entry => entry.Number == number).ToList()) MissedCalls.Remove(missed);
            UpdateCard();
            Placing = number;
            Notify();
            Task.Delay(15000).ContinueWith(_ => Link.OnUi(() =>
            {
                if (Placing != number) return;
                Placing = null;
                Notify();
            }));
        }

        public void Answer() => Link.Send(Json.Message("callAnswer"));

        public void End() => Link.Send(Json.Message("callEnd"));

        public void Silence() => Link.Send(Json.Message("callSilence"));

        public void Reply(string text)
        {
            if (string.IsNullOrWhiteSpace(Number)) return;
            _ = reply(Number, text, PopupKind.Calls);
            End();
        }

        public void CallBack(MissedCall missed) => Dial(missed.Number);

        public void Message(MissedCall missed)
        {
            openMessages(missed.Number);
            Dismiss(missed);
        }

        public void Dismiss(MissedCall missed)
        {
            MissedCalls.Remove(missed);
            UpdateCard();
            Notify();
        }

        void DismissAll()
        {
            MissedCalls.Clear();
            UpdateCard();
            Notify();
        }

        void UpdateCard()
        {
            if (!CardWanted)
            {
                if (card != null) Toasts.Dismiss(CardTag);
                card = null;
                return;
            }
            var toast = State == "ringing" ? RingingCard() : MissedCard(MissedCalls[0]);
            var says = string.Join("\n", new[] { toast.Title, toast.Text, toast.Image }.Concat(toast.Buttons.Select(button => button.Id)));
            if (says == card) return;
            card = says;
            Toasts.Show(toast);
        }

        Toast RingingCard()
        {
            var toast = new Toast
            {
                Kind = PopupKind.Calls,
                Tone = ToastTone.Asks,
                Tag = CardTag,
                Title = Caller,
                Text = CardText("Incoming call", Number, Caller),
                Image = photoFile,
                Opens = false,
                Lasts = true,
                Urgent = true,
                Choices = QuickReplies,
                Activated = (button, reply) =>
                {
                    if (button == "answer") Answer();
                    else if (button == "message") Reply(reply);
                    else if (button == "decline") End();
                    else
                    {
                        Silence();
                        card = null;
                        UpdateCard();
                    }
                }
            };
            toast.Buttons.Add(new ToastButton { Id = "answer", Label = "Answer on phone" });
            toast.Buttons.Add(new ToastButton { Id = "decline", Label = "Decline" });
            if (CanSilence) toast.Buttons.Add(new ToastButton { Id = "silence", Label = "Silence ringer" });
            if (!string.IsNullOrEmpty(Number)) toast.Buttons.Add(new ToastButton { Id = "message", Label = "Decline with a message", SendsInput = true });
            return toast;
        }

        Toast MissedCard(MissedCall missed)
        {
            var toast = new Toast
            {
                Kind = PopupKind.Calls,
                Tag = CardTag,
                Title = missed.Title.Length > 0 ? missed.Title : "Unknown number",
                Text = CardText((MissedCalls.Count > 1 ? MissedCalls.Count + " missed calls · latest " : "Missed call · ") + PhoneTimes.Short(missed.Date), missed.Number, missed.Title),
                Image = missed.PhotoFile,
                Opens = false,
                Lasts = true,
                Closed = () => Dismiss(missed),
                Activated = (button, reply) =>
                {
                    if (button == "message") Message(missed);
                    else
                    {
                        card = null;
                        CallBack(missed);
                        UpdateCard();
                    }
                }
            };
            if (missed.Number.Length == 0) return toast;
            if (Reachable) toast.Buttons.Add(new ToastButton { Id = "call", Label = "Call back" });
            toast.Buttons.Add(new ToastButton { Id = "message", Label = "Message" });
            return toast;
        }

        string CardText(string what, string number, string title) =>
            what + (string.IsNullOrEmpty(number) || number == title ? "" : " · " + number) + (ControlError == null ? "" : "\n" + ControlError);

        async void LoadPhoto(string encoded, string number)
        {
            if (string.IsNullOrEmpty(encoded) || encoded.Length > 40000) return;
            try
            {
                var bytes = Convert.FromBase64String(encoded);
                var image = await Images.Decode(bytes, 112);
                if (photoNumber != number) return;
                Photo = image;
                Notify();
                var phoneId = Link.Phone?.Id;
                var file = await Task.Run(() => DiskCache.Store(phoneId, "callers", number ?? "", ".img", target => target.Write(bytes, 0, bytes.Length)));
                if (photoNumber != number) return;
                photoFile = file;
                UpdateCard();
            }
            catch (Exception error) when (error is FormatException || Images.Unreadable(error))
            {
                Log.Write("caller photo: " + Log.Describe(error));
            }
        }

        void OnMissed(Dictionary<string, object> message)
        {
            var number = message.Str("number", 100) ?? "";
            MissedCalls.Insert(0, new MissedCall
            {
                Number = number,
                Name = message.Str("name", 200),
                Date = PhoneTimes.Parse(message, "date") ?? DateTime.Now,
                PhotoFile = photoNumber == number ? photoFile : null
            });
            while (MissedCalls.Count > MaxMissed) MissedCalls.RemoveAt(MissedCalls.Count - 1);
            UpdateCard();
            Notify();
        }

        void OnResult(Dictionary<string, object> message)
        {
            var error = message.Str("error");
            var action = message.Str("action");
            ControlError = message.Bool("ok") ? null
                : error == "no-access" ? (action == "silence" ? "Allow Do Not Disturb access for Duet on the phone to silence the ringer from this PC." : "Allow Phone for Duet on the phone to answer or decline from this PC.")
                : error == "no-call" ? "That call is already over."
                : "The phone could not do that.";
            UpdateCard();
            Notify();
        }

        void OnError(Dictionary<string, object> message)
        {
            var error = message.Str("error");
            Placing = null;
            DialError = message.Str("message", 200)
                ?? (error == "emergency" ? "Call emergency numbers from the phone."
                : error == "no-access" ? "Duet is not allowed to place calls. Allow Phone for Duet on the phone."
                : "The phone could not dial that number.");
            Notify();
        }

        void OnState(Dictionary<string, object> message)
        {
            var state = message.Str("state");
            if (state != "ringing" && state != "active" && state != "idle") return;
            var started = state == "ringing" && State != "ringing";
            var wasBusy = State != "idle";
            State = state;
            Number = state == "idle" ? null : message.Str("number");
            Name = state == "idle" ? null : message.Str("name");
            Placing = null;
            ControlError = null;
            CanSilence = state == "ringing" && message.Bool("silence");
            if (started)
            {
                photoNumber = Number;
                Photo = null;
                photoFile = null;
            }
            if (state == "ringing") LoadPhoto(message.Str("photo"), Number);
            UpdateCard();
            if (state == "idle" && wasBusy) _ = LoadLog();
            Notify();
        }
    }
}
