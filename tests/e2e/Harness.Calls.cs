using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        async Task FakeCalls()
        {
            var calls = Of<CallsFeature>();
            var now = DateTime.Now;
            var window = new MainWindow(link, features);
            try
            {
                var asked = await PcSent("callLog", message => message.Str("t") == "callLog");
                fakeSession.Write(Json.Message("callLogList", "request", asked.Int("request"), "items", new object[]
                {
                    new System.Collections.Generic.Dictionary<string, object> { ["number"] = "+15550101", ["name"] = "Ada Lovelace", ["type"] = "missed", ["date"] = UnixMs(now.AddMinutes(-10)), ["durationSec"] = 0 },
                    new System.Collections.Generic.Dictionary<string, object> { ["number"] = "+15550102", ["name"] = "", ["type"] = "outgoing", ["date"] = UnixMs(now.AddHours(-3)), ["durationSec"] = 185 },
                    new System.Collections.Generic.Dictionary<string, object> { ["number"] = "+15550101", ["name"] = "Ada Lovelace", ["type"] = "incoming", ["date"] = UnixMs(now.AddDays(-1)), ["durationSec"] = 42 },
                    new System.Collections.Generic.Dictionary<string, object> { ["number"] = "+15550103", ["name"] = "Grace Hopper", ["type"] = "rejected", ["date"] = UnixMs(now.AddDays(-2)), ["durationSec"] = 0 }
                }));
                await Until("four calls in the history", () => calls.History.Count == 4, 5);
                Expect(calls.Title == "Calls" && calls.Glyph == "Call" && calls.History[0].Detail.StartsWith("Missed · ") && calls.History[1].Title == "+15550102" && calls.History[1].Detail.StartsWith("Outgoing · 3 min · "), "the history with names, numbers and durations, got " + string.Join(" | ", calls.History.Select(entry => entry.Title + ": " + entry.Detail)));

                Navigate(window, "Calls");
                Expect(CurrentPage(window) is CallsView, "the Calls page");
                var number = OnPage<TextBox>(window, "NumberField");
                foreach (var key in OnPage<Panel>(window, "Keypad").Children.OfType<Button>().Where(key => "42+".Contains((string)key.Tag))) Click(key);
                Expect(number.Text == "24+", "keypad chips typing into the number field, got " + number.Text);
                Expect(OnPage<Panel>(window, "Keypad").Children.OfType<Button>().All(key => "0123456789+".Contains((string)key.Tag)), "a keypad of digits and + only, with no * or #");
                number.Text = "+1 555-0188";
                Click(OnPage<Button>(window, "CallButton"));
                var dialed = await PcSent("call", message => message.Str("t") == "call");
                Expect(dialed.Str("number") == "+15550188", "call with the number's digits only, got " + Json.Write(dialed));

                OnPage<TextBox>(window, "SearchField").Text = "a";
                OnPage<TextBox>(window, "SearchField").Text = "ad";
                OnPage<TextBox>(window, "SearchField").Text = "ada";
                var query = await PcSent("contacts", message => message.Str("t") == "contacts");
                Expect(query.Str("query") == "ada", "one debounced contacts query for the final text, got " + Json.Write(query));
                fakeSession.Write(Json.Message("contactList", "request", query.Int("request"), "items", new object[]
                {
                    new System.Collections.Generic.Dictionary<string, object> { ["name"] = "Ada Lovelace", ["numbers"] = new object[] { "+1 555 0101", "+1 555 0102" } }
                }));
                var results = OnPage<ListBox>(window, "Results");
                await Until("two contact results", () => results.Items.Count == 2 && results.Visibility == Visibility.Visible, 5);
                results.SelectedIndex = 1;
                Expect(number.Text == "+1 555 0102" && results.SelectedItem == null, "a contact result filling the number field");

                var history = OnPage<ListBox>(window, "HistoryList");
                history.SelectedIndex = 0;
                history.SelectedIndex = 1;
                await Task.Delay(300);
                Expect(calls.Placing == "+15550188", "moving through the history calls no one, got " + calls.Placing);
                LayoutAt(window);
                Click(Visuals<Button>(history.ItemContainerGenerator.ContainerFromIndex(1)).Single());
                await PcSent("a call back from a history row", message => message.Str("t") == "call" && message.Str("number") == "+15550102");

                link.Disconnect();
                await Until("the PC to disconnect", () => !link.IsConnected, 5);
                var missed = calls.MissedCalls.Count;
                calls.Dial("+15550101");
                Expect(calls.DialError != null && calls.Placing != "+15550101" && calls.MissedCalls.Count == missed, "a call back while the phone is away to say so and keep the missed call");
                link.Reconnect();
                await AcceptFakeReconnect();

                var silent = richToasts.Count;
                fakeSession.Write(Json.Message("callState", "state", "ringing", "number", "+15550103", "name", "Grace Hopper"));
                await Until("the ringing call with pop-ups off", () => calls.State == "ringing", 5);
                await Task.Delay(300);
                Expect(richToasts.Count == silent, "no incoming-call pop-up while pop-ups are off");
                Expect(calls.Unread == 1 && Badge(window, "Calls") == "1" && calls.TrayItems().Select(item => item.Label).SequenceEqual(new[] { "Answer Grace Hopper", "Decline Grace Hopper" }), "the ringing call counted on the rail and answerable from the tray");
                fakeSession.Write(Json.Message("callState", "state", "idle"));
                await Until("the call to end", () => calls.State == "idle", 5);
                PopupsOn(PopupKind.Calls);
                var toastsBefore = richToasts.Count;
                fakeSession.Write(Json.Message("callState", "state", "ringing", "number", "+15550103", "name", "Grace Hopper"));
                await Until("the incoming-call card", () => calls.CardWanted, 5);
                Expect(richToasts.Count == toastsBefore, "the incoming call is a persistent card, not a toast");
                Expect(OnPage<FrameworkElement>(window, "CurrentCall").Visibility == Visibility.Visible && OnPage<FrameworkElement>(window, "AnswerButton").Visibility == Visibility.Visible && OnPage<FrameworkElement>(window, "DeclineButton").Visibility == Visibility.Visible && OnPage<FrameworkElement>(window, "EndButton").Visibility == Visibility.Collapsed, "the view shows the ringing call with Answer and Decline");
                SnapshotThemes(window, "calls-ringing");
                Design.Use("light");

                calls.Answer();
                await PcSent("callAnswer", message => message.Str("t") == "callAnswer");
                calls.Silence();
                await PcSent("callSilence", message => message.Str("t") == "callSilence");
                calls.End();
                await PcSent("callEnd from Decline", message => message.Str("t") == "callEnd");
                Click(OnPage<Button>(window, "AnswerButton"));
                await PcSent("callAnswer from the view", message => message.Str("t") == "callAnswer");
                Click(OnPage<Button>(window, "DeclineButton"));
                await PcSent("callEnd from the view", message => message.Str("t") == "callEnd");

                Navigate(window, "Home");
                Expect(Fed(window, "call").TitleText.Text == "Grace Hopper" && Chip(Fed(window, "call"), "Answer") != null && Chip(Fed(window, "call"), "Decline") != null, "the feed shows the ringing call with Answer and Decline");
                Click(Chip(Fed(window, "call"), "Answer"));
                await PcSent("callAnswer from the feed", message => message.Str("t") == "callAnswer");

                fakeSession.Write(Json.Message("callState", "state", "active", "number", "+15550103", "name", "Grace Hopper"));
                await Until("the active call", () => calls.State == "active", 5);
                Expect(Chip(Fed(window, "call"), "End") != null && Chip(Fed(window, "call"), "Answer") == null, "the feed shows End for an active call");
                Navigate(window, "Calls");
                Expect(OnPage<FrameworkElement>(window, "EndButton").Visibility == Visibility.Visible && OnPage<FrameworkElement>(window, "AnswerButton").Visibility == Visibility.Collapsed && OnPage<TextBlock>(window, "CallText").Text == "On a call", "the view shows End for an active call");
                Click(OnPage<Button>(window, "EndButton"));
                await PcSent("callEnd from End", message => message.Str("t") == "callEnd");

                fakeSession.Write(Json.Message("callState", "state", "idle"));
                await Until("the call to clear", () => calls.State == "idle", 5);
                Expect(OnPage<FrameworkElement>(window, "CurrentCall").Visibility == Visibility.Collapsed && !calls.Active && calls.Status == null, "idle clears the call");
                await PcSent("callLog after the call ends", message => message.Str("t") == "callLog");

                Navigate(window, "Home");
                Expect(Fed(window, "call") == null && Descendants<FeedList>(CurrentPage(window)).Single().Rows.Where(row => row.ItemKey.StartsWith("call ")).Select(row => row.TitleText.Text).SequenceEqual(new[] { "Ada Lovelace", "+15550102", "Grace Hopper" }), "the feed's calls, one per number");
                Click(Descendants<Button>(Fed(window, "call +15550102")).Single(button => button.Content is string label && label.StartsWith("Call ")));
                await PcSent("call from a widget chip", message => message.Str("t") == "call" && message.Str("number") == "+15550102");
                Click(Fed(window, "call +15550102").OpenButton);
                Expect(CurrentPage(window) is CallsView, "the widget heading opens the view");

                fakeSession.Write(Json.Message("callState", "state", "ringing", "number", "", "name", ""));
                await Until("a call from a withheld number", () => calls.State == "ringing", 5);
                Expect(calls.Caller == "Unknown number" && calls.CardWanted, "a withheld number to ring on the PC too, got " + calls.Caller);
                fakeSession.Write(Json.Message("callState", "state", "idle"));
                await Until("the withheld call to end", () => calls.State == "idle", 5);

                Navigate(window, "Calls");
                SnapshotThemes(window, "calls");
                Navigate(window, "Home");
                SnapshotThemes(window, "calls-dashboard");
                Design.Use("light");
            }
            finally
            {
                Design.Use("system");
                window.Close();
            }
        }
    }
}
