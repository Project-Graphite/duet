using System;
using System.Collections.Generic;

namespace Duet
{
    partial class Settings
    {
        public bool MirrorNotifications = true;
    }

    sealed class PhoneNotification
    {
        public string Key;
        public string App;
        public string Title;
        public string Text;
        public DateTime Time;
    }

    sealed class NotificationsFeature : Feature
    {
        public readonly List<PhoneNotification> Items = new List<PhoneNotification>();

        public NotificationsFeature(PhoneLink link) : base(link)
        {
            link.On("notification", OnNotification);
            link.On("notificationRemoved", message =>
            {
                Items.RemoveAll(n => n.Key == message.Str("key"));
                Notify();
            });
            link.Forgotten += Clear;
            Mirror = link.Share("notifications.mirror", value => value is bool, () => link.Settings.MirrorNotifications, value =>
            {
                link.Settings.MirrorNotifications = (bool)value;
                link.Settings.Save();
                Notify();
            });
        }

        public SharedSetting Mirror { get; }

        public override string Title => "Notifications";

        public override string Status => !Link.IsConnected ? null
            : !Link.Settings.MirrorNotifications ? "Off"
            : Items.Count == 0 ? "Nothing new"
            : Items.Count + " new · " + Items[0].App;

        public override System.Windows.FrameworkElement CreateView() => new NotificationsView(Link, this);

        void OnNotification(Dictionary<string, object> message)
        {
            if (!Link.Settings.MirrorNotifications) return;
            var key = message.Str("key");
            var isUpdate = Items.RemoveAll(n => n.Key == key) > 0;
            var notification = new PhoneNotification
            {
                Key = key,
                App = message.Str("app") ?? message.Str("package") ?? "Phone",
                Title = message.Str("title") ?? "",
                Text = message.Str("text") ?? "",
                Time = DateTimeOffset.FromUnixTimeMilliseconds(message.Long("time")).LocalDateTime
            };
            Items.Insert(0, notification);
            if (Items.Count > 30) Items.RemoveRange(30, Items.Count - 30);
            if (!isUpdate) ShowToast(notification.App + (notification.Title.Length > 0 ? ": " + notification.Title : ""), notification.Text);
            Notify();
        }

        public void Clear()
        {
            Items.Clear();
            Notify();
        }
    }
}
