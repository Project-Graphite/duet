using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        static string Badge(MainWindow window, string label) => Design.GetBadge(NavItems(window).Single(nav => Label(nav) == label));

        async Task Silent(Action trigger, Func<bool> arrived, string what)
        {
            var before = richToasts.Count + toasts.Count;
            trigger();
            await Until(what, arrived, 5);
            await Task.Delay(400);
            Expect(richToasts.Count + toasts.Count == before, "no pop-up for " + what + " while its switch is off");
        }

        async Task FakePopups()
        {
            link.Disconnect();
            link.Reconnect();
            await AcceptFakeReconnect();
            var settings = link.Settings;
            Expect(Popups.Kinds.Length == 9 && Popups.Kinds.All(kind => !Popups.Allows(new Settings(), kind.Item1)), "every pop-up kind off in fresh settings");
            Popups.Use(settings, PopupLevel.Off);
            Expect(Popups.Kinds.All(kind => !Popups.Allows(Settings.Load(), kind.Item1)), "every pop-up kind off in settings.json");
            var messages = Of<MessagesFeature>();
            var notifications = Of<NotificationsFeature>();
            var calls = Of<CallsFeature>();
            var ring = Of<RingFeature>();
            var window = new MainWindow(link, features);
            try
            {
                Navigate(window, "Settings");
                var switches = OnPage<StackPanel>(window, "PopupSwitches").Children.OfType<ToggleButton>().ToArray();
                Expect(switches.Select(toggle => (string)toggle.Content).SequenceEqual(Popups.Kinds.Select(kind => kind.Item2)) && switches.All(toggle => toggle.IsChecked == false), "one switch per kind, all off");
                var levels = OnPage<Panel>(window, "PopupLevels").Children.OfType<RadioButton>().ToArray();
                Expect(levels.Select(level => (string)level.Content).SequenceEqual(new[] { "Off", "Important", "All" }) && levels[0].IsChecked == true, "Pop-ups to say Off while everything is off");
                SnapshotThemes(window, "popups-settings-off");
                Design.Use("light");

                var message = Json.Message("smsNew", "threadId", "pop1", "name", "Pop Test", "message", SmsItem("", "+15550190", "Hello once", DateTime.Now, false));
                var count = richToasts.Count;
                await Silent(() => fakeSession.Write(message), () => messages.Threads.Any(thread => thread.ThreadId == "pop1"), "a new message");
                var unread = messages.Unread;
                Expect(unread >= 1 && Badge(window, "Messages") == unread.ToString(), "the message counted on the rail item");
                var photos = Of<PhotosFeature>();
                var screenshots = photos.NewScreenshots;
                await Silent(() => fakeSession.Write(Json.Message("photoNew", "id", "pop-p1", "screenshot", true)), () => photos.NewScreenshots == screenshots + 1, "a new screenshot");
                Expect(photos.Unread == screenshots + 1 && Badge(window, "Photos") == photos.Attention.ToString(), "the screenshot counted on the rail item");
                switches[(int)PopupKind.Messages].IsChecked = true;
                Click(switches[(int)PopupKind.Messages]);
                Expect(Popups.Allows(settings, PopupKind.Messages) && Popups.Allows(Settings.Load(), PopupKind.Messages) && levels.All(level => level.IsChecked != true), "the Messages switch saved and none of the three levels chosen");
                fakeSession.Write(Json.Message("smsNew", "threadId", "pop2", "name", "Pop Two", "message", SmsItem("", "+15550191", "Hello twice", DateTime.Now, false)));
                await Until("the message pop-up once its switch is on", () => richToasts.Count == count + 1 && richToasts.Last().Kind == PopupKind.Messages, 5);

                foreach (var kind in new[] { PopupKind.Banners, PopupKind.Calls, PopupKind.Phone, PopupKind.Ringing })
                {
                    switches[(int)kind].IsChecked = true;
                    Click(switches[(int)kind]);
                }
                SnapshotThemes(window, "popups-settings-on");
                Design.Use("light");
                levels[1].IsChecked = true;
                var important = new[] { PopupKind.Messages, PopupKind.Calls, PopupKind.Ringing };
                Expect(Popups.Kinds.All(kind => Popups.Allows(settings, kind.Item1) == important.Contains(kind.Item1) && Popups.Allows(Settings.Load(), kind.Item1) == important.Contains(kind.Item1) && switches[(int)kind.Item1].IsChecked == important.Contains(kind.Item1)), "Important to keep only messages, calls and ringing and save it");
                levels[2].IsChecked = true;
                Expect(Popups.Kinds.All(kind => Popups.Allows(Settings.Load(), kind.Item1)) && switches.All(toggle => toggle.IsChecked == true), "All to switch every kind on and save it");
                levels[0].IsChecked = true;
                Expect(Popups.Kinds.All(kind => !Popups.Allows(settings, kind.Item1) && !Popups.Allows(Settings.Load(), kind.Item1)) && switches.All(toggle => toggle.IsChecked == false) && levels[0].IsChecked == true, "Off to switch every kind off and save it");

                notifications.Clear();
                await Silent(() => PhoneNotifies("pop-n1", "com.pop", "Popper", "Title", "Body"), () => notifications.Items.Any(item => item.Key == "pop-n1"), "a notification banner");
                Expect(Badge(window, "Notifications") == "1", "the notification counted on the rail item");
                PopupsOn(PopupKind.Banners);
                count = richToasts.Count;
                PhoneNotifies("pop-n2", "com.pop", "Popper", "Title", "Body again");
                await Until("the banner once its switch is on", () => richToasts.Count == count + 1 && richToasts.Last().Kind == PopupKind.Banners, 5);
                notifications.Clear();

                Popups.Use(settings, PopupLevel.Off);
                await Silent(() => fakeSession.Write(Json.Message("callState", "state", "ringing", "number", "+15550192", "name", "Pop Caller")), () => calls.State == "ringing", "an incoming call");
                Expect(Badge(window, "Calls") == "1" && calls.TrayItems().Select(item => item.Label).SequenceEqual(new[] { "Answer Pop Caller", "Decline Pop Caller" }), "the ringing call on the rail and in the tray menu");
                fakeSession.Write(Json.Message("callState", "state", "idle"));
                await Until("the call to end", () => calls.State == "idle", 5);
                PopupsOn(PopupKind.Calls);
                count = richToasts.Count;
                fakeSession.Write(Json.Message("callState", "state", "ringing", "number", "+15550192", "name", "Pop Caller"));
                await Until("the call card once its switch is on", () => calls.CardWanted, 5);
                fakeSession.Write(Json.Message("callState", "state", "idle"));
                await Until("the call to end again", () => calls.State == "idle", 5);

                Popups.Use(settings, PopupLevel.Off);
                fakeSession.Write(Json.Message("battery", "level", 60, "charging", false));
                await Silent(() => fakeSession.Write(Json.Message("battery", "level", 10, "charging", false)), () => Of<BatteryFeature>().Level == 10, "a low battery");
                fakeSession.Write(Json.Message("battery", "level", 60, "charging", false));
                await Until("the battery to recover", () => Of<BatteryFeature>().Level == 60, 5);
                PopupsOn(PopupKind.Phone);
                var mark = toasts.Count;
                fakeSession.Write(Json.Message("battery", "level", 15, "charging", false));
                var low = await Toasted("Fake phone battery is low", mark, 5);
                Expect(low.Item2 == "15% left." && toasts.Count == mark + 1, "one low battery pop-up at 15%, got " + low.Item2);
                fakeSession.Write(Json.Message("battery", "level", 14, "charging", false));
                await Until("the battery to drop to 14%", () => Of<BatteryFeature>().Level == 14, 5);
                fakeSession.Write(Json.Message("battery", "level", 18, "charging", false));
                await Until("the battery to rise to 18%", () => Of<BatteryFeature>().Level == 18, 5);
                await Task.Delay(400);
                Expect(toasts.Count == mark + 1, "no second low battery pop-up at 14% or after rising to 18%");
                fakeSession.Write(Json.Message("battery", "level", 16, "charging", true));
                await Until("the phone to charge", () => Of<BatteryFeature>().Charging, 5);
                fakeSession.Write(Json.Message("battery", "level", 15, "charging", false));
                await Until("the pop-up again after charging and dropping", () => toasts.Count == mark + 2, 5);
                fakeSession.Write(Json.Message("battery", "level", 25, "charging", false));
                await Until("the battery to pass 20%", () => Of<BatteryFeature>().Level == 25, 5);
                fakeSession.Write(Json.Message("battery", "level", 12, "charging", false));
                await Until("the pop-up again after passing 20%", () => toasts.Count == mark + 3 && toasts.Last().Item2 == "12% left.", 5);
                fakeSession.Write(Json.Message("battery", "level", 60, "charging", false));

                Popups.Use(settings, PopupLevel.Off);
                fakeSession.Write(Json.Message("ringPc"));
                await Until("the PC to ring", () => ring.PcRinging, 5);
                Expect(!ring.WindowShown && ring.Unread == 1 && ring.Feed().Any() && Badge(window, "Phone") == "1" && ring.TrayItems().First().Label == "Stop ringing this PC", "the PC ringing without a window, counted on the rail, shown in the feed and stoppable from the tray");
                Navigate(window, "Home");
                await Task.Delay(300);
                Snapshot(window, "popups-dashboard-ringing");
                ring.TrayItems().First().Run();
                await Until("the tray to stop the ringing", () => !ring.PcRinging, 5);
                PopupsOn(PopupKind.Ringing);
                fakeSession.Write(Json.Message("ringPc"));
                await Until("the PC to ring again", () => ring.PcRinging, 5);
                Expect(ring.WindowShown, "the ring window requested once its switch is on");
                fakeSession.Write(Json.Message("stopRingPc"));
                await Until("the phone to stop the ringing", () => !ring.PcRinging && !ring.WindowShown, 5);
            }
            finally
            {
                Popups.Use(settings, PopupLevel.Off);
                Design.Use("system");
                window.Close();
            }
        }
    }
}
