using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;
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

        public string Detail
        {
            get
            {
                var label = Type == "incoming" ? "Incoming" : Type == "outgoing" ? "Outgoing" : Type == "missed" ? "Missed" : Type == "rejected" ? "Declined" : "Call";
                var length = DurationSec <= 0 ? null : DurationSec >= 60 ? DurationSec / 60 + " min" : DurationSec + " s";
                return string.Join(" · ", new[] { label, length, PhoneTimes.Short(Date) }.Where(part => part != null));
            }
        }
    }

    sealed class ContactNumber
    {
        public string Name { get; set; }
        public string Number { get; set; }
    }

    sealed class CallsFeature : Feature
    {
        readonly PhoneRequests requests;
        readonly Dictionary<string, ContactNumber> known = new Dictionary<string, ContactNumber>();
        bool wanted;

        public CallsFeature(PhoneLink link) : base(link)
        {
            requests = new PhoneRequests(link, "contactList", "callLogList");
            link.On("callState", OnState);
            link.On("callError", OnError);
            link.Connected += () =>
            {
                if (wanted) _ = LoadLog();
            };
            link.SessionClosed += () =>
            {
                State = "idle";
                Placing = null;
                Notify();
            };
            link.Forgotten += () =>
            {
                History.Clear();
                known.Clear();
            };
        }

        public ObservableCollection<CallEntry> History { get; } = new ObservableCollection<CallEntry>();
        public string State { get; private set; } = "idle";
        public string Number { get; private set; }
        public string Name { get; private set; }
        public string Placing { get; private set; }
        public string DialError { get; private set; }
        public string Caller => !string.IsNullOrEmpty(Name) ? Name : !string.IsNullOrEmpty(Number) ? Number : "Unknown number";

        public override string Title => "Calls";
        public override string Glyph => "Call";
        public override string WidgetSize => "small";
        public override string WidgetEmpty => History.Count == 0 && !LoadingLog && State == "idle" ? "No recent calls" : null;
        public override bool Active => State != "idle";
        public override string Status => State == "ringing" ? "Ringing · " + Caller : State == "active" ? "On a call · " + Caller : null;

        public override int Unread => State == "ringing" ? 1 : 0;

        public override IEnumerable<FeatureAction> TrayItems()
        {
            if (State != "ringing") yield break;
            yield return new FeatureAction("Answer " + Caller, Answer);
            yield return new FeatureAction("Decline " + Caller, End);
        }

        public override System.Windows.FrameworkElement CreateView() => new CallsView(Link, this);

        public override System.Windows.FrameworkElement CreateWidget() => new CallsWidget(Link, this);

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
            Link.Send(Json.Message("call", "number", number));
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
            if (started)
            {
                var toast = new Toast { Kind = PopupKind.Calls, Tag = "call", Title = Caller, Text = "Incoming call" };
                toast.Buttons.Add(new ToastButton { Id = "answer", Label = "Answer" });
                toast.Buttons.Add(new ToastButton { Id = "decline", Label = "Decline" });
                toast.Activated = (button, input) =>
                {
                    if (button == "answer") Answer();
                    else if (button == "decline") End();
                    else RequestOpen();
                };
                ShowToast(toast);
            }
            if (state == "idle" && wasBusy) _ = LoadLog();
            Notify();
        }
    }
}
