using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Duet.E2E
{
    sealed partial class Harness
    {
        static IEnumerable<T> Visuals<T>(DependencyObject parent) where T : DependencyObject
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T match) yield return match;
                foreach (var inner in Visuals<T>(child)) yield return inner;
            }
        }

        static string Picture(Color color, bool jpeg, int size)
        {
            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen())
            {
                context.DrawRectangle(new SolidColorBrush(Colors.White), null, new Rect(0, 0, size, size));
                context.DrawEllipse(new SolidColorBrush(color), null, new Point(size / 2.0, size / 2.0), size * 0.42, size * 0.42);
            }
            var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            BitmapEncoder encoder = jpeg ? (BitmapEncoder)new JpegBitmapEncoder() : new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = new MemoryStream())
            {
                encoder.Save(stream);
                return Convert.ToBase64String(stream.ToArray());
            }
        }

        static Dictionary<string, object> PhoneAction(string id, string title, bool reply = false)
        {
            var action = new Dictionary<string, object> { { "id", id }, { "title", title } };
            if (reply) action["reply"] = true;
            return action;
        }

        void PhoneNotifies(string key, string package, string app, string title, string text, params object[] actions) =>
            fakeSession.Write(Json.Message("notification", "key", key, "package", package, "app", app, "title", title, "text", text, "icon", package, "conversation", actions.Length > 0,
                "time", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), "actions", actions));

        static Button ButtonIn(DependencyObject root, Func<Button, bool> match) => Visuals<Button>(root).FirstOrDefault(match);

        async Task<Dictionary<string, object>> PcSentAction(string action) =>
            await PcSent("notificationAction " + action, message => message.Str("t") == "notificationAction" && message.Str("action") == action);

        async Task FakeNotifications()
        {
            var notifications = Of<NotificationsFeature>();
            link.Settings.NotificationApps.Clear();
            notifications.Mirror.Set(true);
            notifications.Clear();
            link.Settings.NotificationApps["com.early"] = "off";
            link.Reconnect();
            await AcceptFakeReconnect();
            var atConnect = await PcSent("notificationApps at connect", message => message.Str("t") == "notificationApps");
            Expect((atConnect["apps"] as Dictionary<string, object>)?.Str("com.early") == "off", "notificationApps at session start to carry the PC's map, got " + Json.Write(atConnect));
            link.Settings.NotificationApps.Clear();
            var opened = 0;
            Action open = () => opened++;
            notifications.OpenRequested += open;
            var window = new MainWindow(link, features);
            try
            {
                var silent = richToasts.Count;
                fakeSession.Write(Json.Message("appIcon", "package", "com.chat", "png", Picture(Colors.DodgerBlue, false, 96)));
                PhoneNotifies("n1", "com.chat", "Chatty", "Sam", "Are you coming tonight?", PhoneAction("reply", "Reply", true), PhoneAction("mark", "Mark as read"));
                await Until("the notification with its app icon", () => notifications.Items.Count == 1 && notifications.Items[0].Icon != null, 5);
                var first = notifications.Items[0];
                Expect(first.Conversation && first.Actions.Length == 2 && first.ReplyAction.Id == "reply" && first.Chips.Single().Id == "mark", "the actions and the conversation flag on the notification");
                await Task.Delay(500);
                Expect(richToasts.Count == silent, "no banner while pop-ups are off");
                Expect(notifications.Unread == 1 && Badge(window, "Notifications") == "1", "the notification counted on the rail item");
                PopupsOn(PopupKind.Banners);
                notifications.Clear();
                PhoneNotifies("n1", "com.chat", "Chatty", "Sam", "Are you coming tonight?", PhoneAction("reply", "Reply", true), PhoneAction("mark", "Mark as read"));
                await Until("the banner toast", () => richToasts.Any(t => t.Tag == "n1"), 5);
                var toast = richToasts.Last(t => t.Tag == "n1");
                Expect(toast.Title == "Chatty: Sam" && toast.InputHint == "Reply" && toast.Image != null && File.Exists(toast.Image), "the toast with the app icon and a reply input, got " + toast.Title + " / " + toast.InputHint);
                Expect(toast.Buttons.Select(b => b.Id + (b.SendsInput ? "*" : "")).SequenceEqual(new[] { "mark", "reply*" }), "the toast buttons mark and reply with input, got " + string.Join(",", toast.Buttons.Select(b => b.Id)));

                Navigate(window, "Notifications");
                Snapshot(window, "n-feed-check");
                var list = OnPage<ListBox>(window, "NotificationList");
                Expect(list.Items.Count == 1 && Visuals<Image>(list).Any(image => image.Source != null), "the feed to list the notification with its icon");
                Click(ButtonIn(list, b => (string)b.Content == "Mark as read"));
                var marked = await PcSentAction("mark");
                Expect(marked.Str("key") == "n1" && !marked.ContainsKey("text"), "the chip to send notificationAction mark without text, got " + Json.Write(marked));
                var box = Visuals<TextBox>(list).Single();
                box.Text = "On my way";
                Click(ButtonIn(list, b => AutomationProperties.GetName(b) == "Send reply"));
                var replied = await PcSentAction("reply");
                Expect(replied.Str("key") == "n1" && replied.Str("text") == "On my way" && first.ReplyText == "", "the reply box to send notificationAction reply with its text and clear itself, got " + Json.Write(replied));

                link.Disconnect();
                await Until("the PC to disconnect", () => !link.IsConnected, 5);
                box = Visuals<TextBox>(list).Single();
                box.Text = "Too late";
                Click(ButtonIn(list, b => AutomationProperties.GetName(b) == "Send reply"));
                Expect(notifications.Items[0].ReplyText == "Too late" && await notifications.Feed().Single(item => item.Key == "notification n1").Reply("Too late") == "your phone isn't connected", "a reply written while the phone is away to stay and say why");
                Expect(notifications.ResultFailed && notifications.Attention == 1, "the reply that was not sent counted on the rail item");
                box.Text = "";
                link.Reconnect();
                await AcceptFakeReconnect();

                toast.Activated("mark", null);
                Expect((await PcSentAction("mark")).Str("key") == "n1", "the toast's action button to send notificationAction");
                toast.Activated("reply", "from the toast");
                var toastReply = await PcSentAction("reply");
                Expect(toastReply.Str("key") == "n1" && toastReply.Str("text") == "from the toast", "the toast's reply to send its text, got " + Json.Write(toastReply));
                Expect(notifications.ResultLine == null, "a reply that was sent to clear the earlier failure, got " + notifications.ResultLine);
                toast.Activated("open", null);
                Expect(opened == 1, "a click on the toast body to open the feed");

                Click(ButtonIn(list, b => AutomationProperties.GetName(b) == "Dismiss"));
                var dismissed = await PcSent("notificationDismiss", message => message.Str("t") == "notificationDismiss");
                Expect(dismissed.Str("key") == "n1" && notifications.Items.Count == 0, "dismissing on the PC to send notificationDismiss and empty the feed, got " + Json.Write(dismissed));
                PhoneNotifies("n2", "com.chat", "Chatty", "Sam", "Second");
                PhoneNotifies("n3", "com.chat", "Chatty", "Sam", "Third");
                await Until("two notifications", () => notifications.Items.Count == 2, 5);
                fakeSession.Write(Json.Message("notificationRemoved", "key", "n2"));
                await Until("the phone's removal of one", () => notifications.Items.Count == 1 && notifications.Items[0].Key == "n3", 5);
                fakeSession.Write(Json.Message("notificationRemoved", "key", "n3"));
                await Until("the phone's removal", () => notifications.Items.Count == 0, 5);

                PhoneNotifies("old", "com.chat", "Chatty", "Sam", "Dismissed on the phone");
                await Until("a notification the phone will dismiss", () => notifications.Items.Count == 1, 5);
                await Task.Delay(500);
                var quiet = richToasts.Count;
                fakeSession.Write(Json.Message("notifications", "current", new[] { "newer", "older" }.Select(key => (object)Json.Message("notification", "key", key, "package", "com.chat", "app", "Chatty", "title", "Sam", "text", key, "icon", "com.chat")).ToArray()));
                await Until("the phone's current notifications", () => notifications.Items.Select(n => n.Key).SequenceEqual(new[] { "newer", "older" }), 5);
                await Task.Delay(500);
                Expect(richToasts.Count == quiet && notifications.Items.All(n => n.Icon != null), "the current list to replace the PC's without pop-ups");
                fakeSession.Write(Json.Message("notifications", "current", new object[0]));
                await Until("an empty list from the phone", () => notifications.Items.Count == 0, 5);

                var radio = Descendants<RadioButton>(CurrentPage(window)).First(r => AutomationProperties.GetName(r) == "Chatty: Off");
                radio.IsChecked = true;
                var offApps = await PcSent("notificationApps with Chatty off", message => message.Str("t") == "notificationApps" && (message["apps"] as Dictionary<string, object>)?.Str("com.chat") == "off");
                Expect(link.Settings.NotificationApps["com.chat"] == "off" && offApps.ContainsKey("apps"), "the PC's own map to hold Chatty off");
                PhoneNotifies("n4", "com.chat", "Chatty", "Sam", "Hidden");
                PhoneNotifies("n5", "com.other", "Other", "Ann", "Shown");
                await Until("the other app's notification", () => notifications.Items.Any(n => n.Key == "n5"), 5);
                Expect(notifications.Items.All(n => n.Key != "n4"), "an app set to off to be dropped");
                notifications.Clear();

                notifications.SetMode("com.chat", "feed");
                await PcSent("notificationApps with Chatty feed", message => message.Str("t") == "notificationApps" && (message["apps"] as Dictionary<string, object>)?.Str("com.chat") == "feed");
                fakeSession.Write(Json.Message("setSetting", "id", "notifications.apps", "value", new Dictionary<string, object> { { "com.chat", "off" } }));
                await Task.Delay(300);
                Expect(notifications.ModeOf("com.chat") == "feed", "a setSetting for notifications.apps to change nothing");
                var toasted = richToasts.Count;
                PhoneNotifies("n6", "com.chat", "Chatty", "Sam", "Feed only");
                await Until("the feed-only notification", () => notifications.Items.Any(n => n.Key == "n6"), 5);
                await Task.Delay(500);
                Expect(richToasts.Count == toasted, "an app set to feed to be listed without a toast");

                notifications.SetMode("com.chat", "banner");
                PhoneNotifies("n7", "com.chat", "Chatty", "Sam", "Banner again");
                await Until("the banner toast again", () => richToasts.Count > toasted && richToasts.Last().Tag == "n7", 5);
                Expect(notifications.Items.Any(n => n.Key == "n7") && notifications.ModeOf("com.other") == "banner", "an app set to banner to be listed with a toast, and a missing app to mean banner");
                notifications.Clear();

                foreach (var theme in new[] { "light", "dark" })
                {
                    Design.Use(theme);
                    var themed = new MainWindow(link, features);
                    try
                    {
                        fakeSession.Write(Json.Message("appIcon", "package", "com.chat", "png", Picture(Colors.DodgerBlue, false, 96)));
                        fakeSession.Write(Json.Message("appIcon", "package", "com.mail", "png", Picture(Colors.OrangeRed, false, 96)));
                        PhoneNotifies("r1", "com.chat", "Chatty", "Sam", "Are you coming tonight? Dinner is at eight and Ann is bringing the dessert.", PhoneAction("reply", "Reply", true), PhoneAction("mark", "Mark as read"));
                        PhoneNotifies("r2", "com.mail", "Mail", "Build finished", "All 412 checks passed on main.", PhoneAction("archive", "Archive"), PhoneAction("delete", "Delete"));
                        PhoneNotifies("r3", "com.other", "Other", "Parcel", "Your parcel arrives today.");
                        await Until("the themed notifications and icons", () => notifications.Items.Count == 3 && notifications.Items.All(n => n.Key == "r3" || n.Icon != null), 5);
                        Snapshot(themed, "n-" + theme + "-dashboard");
                        Navigate(themed, "Notifications");
                        Snapshot(themed, "n-" + theme + "-feed");
                        Expect(OnPage<UIElement>(themed, "NotificationsSwitch").Visibility == Visibility.Visible, "the notification settings inline on the page");
                        var banners = OnPage<ToggleButton>(themed, "BannersSwitch");
                        var bannersWere = Popups.Allows(link.Settings, PopupKind.Banners);
                        Popups.Set(link.Settings, PopupKind.Banners, false);
                        foreach (var package in notifications.Apps.Keys.ToList()) notifications.SetMode(package, "feed");
                        CurrentPage(themed).Refresh();
                        Expect(banners.IsChecked == false && OnPage<UIElement>(themed, "BannerOffer").Visibility == Visibility.Collapsed, "notification pop-ups off and no offer before an app is set to Banner");
                        notifications.SetMode("com.chat", "feed");
                        var bannerChoice = Descendants<RadioButton>(CurrentPage(themed)).Single(radio => Equals(radio.Content, "Banner") && AutomationProperties.GetName(radio) == "Chatty: Banner");
                        bannerChoice.IsChecked = true;
                        Expect(notifications.ModeOf("com.chat") == "banner" && OnPage<UIElement>(themed, "BannerOffer").Visibility == Visibility.Visible, "choosing Banner while notification pop-ups are off to offer turning them on");
                        Click(OnPage<Button>(themed, "BannerOfferButton"));
                        Expect(Popups.Allows(link.Settings, PopupKind.Banners) && banners.IsChecked == true && OnPage<UIElement>(themed, "BannerOffer").Visibility == Visibility.Collapsed, "the offer to turn notification pop-ups on in place");
                        Navigate(themed, "Settings");
                        var kindSwitch = Descendants<ToggleButton>(CurrentPage(themed)).Single(toggle => Equals(toggle.Content, "Phone notifications"));
                        Expect(kindSwitch.IsChecked == true, "Settings > Pop-ups to show the same pop-ups value");
                        kindSwitch.IsChecked = false;
                        Click(kindSwitch);
                        Expect(!Popups.Allows(link.Settings, PopupKind.Banners), "the Settings switch to turn notification pop-ups off");
                        Navigate(themed, "Notifications");
                        Expect(OnPage<ToggleButton>(themed, "BannersSwitch").IsChecked == false, "the Notifications switch to follow Settings");
                        Popups.Set(link.Settings, PopupKind.Banners, bannersWere);
                    }
                    finally
                    {
                        themed.Close();
                    }
                    notifications.Clear();
                }
            }
            finally
            {
                Design.Use("system");
                window.Close();
                notifications.OpenRequested -= open;
                link.Settings.NotificationApps.Clear();
                link.Settings.Save();
                notifications.Clear();
            }
        }
    }
}
