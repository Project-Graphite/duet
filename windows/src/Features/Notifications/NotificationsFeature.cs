using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;

namespace Duet
{
    partial class Settings
    {
        public bool MirrorNotifications = true;
        public Dictionary<string, string> NotificationApps = new Dictionary<string, string>();
    }

    sealed class NotificationsFeature : Feature
    {
        const int MaxApps = 500;
        const int MaxItems = 100;

        readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>();
        readonly Dictionary<string, Task<string>> iconFiles = new Dictionary<string, Task<string>>();

        public readonly ObservableCollection<PhoneNotification> Items = new ObservableCollection<PhoneNotification>();
        public readonly Dictionary<string, string> Apps = new Dictionary<string, string>();

        public NotificationsFeature(PhoneLink link) : base(link)
        {
            link.On("notification", OnNotification);
            link.On("notifications", OnCurrent);
            link.On("notificationRemoved", OnRemoved);
            link.On("appIcon", OnAppIcon);
            link.Forgotten += () =>
            {
                icons.Clear();
                iconFiles.Clear();
                Apps.Clear();
                Clear();
            };
            Mirror = link.Share("notifications.mirror", value => value is bool, () => link.Settings.MirrorNotifications, value =>
            {
                link.Settings.MirrorNotifications = (bool)value;
                link.Settings.Save();
                Notify();
            });
            link.Connected += SendApps;
        }

        public SharedSetting Mirror { get; }

        public override string Title => "Notifications";
        public override string Glyph => "Bell";

        public override int Unread => Link.IsConnected && Link.Settings.MirrorNotifications ? Items.Count : 0;

        public override string Status => !Link.IsConnected ? null
            : !Link.Settings.MirrorNotifications ? "Off"
            : Items.Count == 0 ? "Nothing new"
            : Items.Count + " new · " + Items[0].App;

        public override System.Windows.FrameworkElement CreateView() => new NotificationsView(Link, this);

        public override IEnumerable<FeedItem> Feed() => Items.Select(notification => new FeedItem
        {
            Key = "notification " + notification.Key,
            Time = notification.Time,
            Title = notification.Title.Length > 0 ? notification.Title : notification.App,
            Kind = notification.App,
            Text = notification.Text,
            Glyph = Glyph,
            Picture = notification.Icon,
            Actions = notification.Chips.Select(action => new FeatureAction(action.Title, () => Run(action))).ToArray(),
            Reply = notification.HasReply ? text => Task.FromResult(Run(notification.ReplyAction, text) ? null : "your phone isn't connected") : (Func<string, Task<string>>)null,
            Open = RequestOpen,
            Dismiss = () => Dismiss(notification)
        });

        public string ModeOf(string package) => package != null && Link.Settings.NotificationApps.TryGetValue(package, out var mode) ? mode : "banner";

        public ImageSource IconOf(string package) => package != null && icons.TryGetValue(package, out var icon) ? icon : null;

        public void SetMode(string package, string mode)
        {
            if (ModeOf(package) == mode) return;
            Link.Settings.NotificationApps[package] = mode;
            Link.Settings.Save();
            foreach (var hidden in Items.Where(notification => ModeOf(notification.Package) == "off").ToList()) Items.Remove(hidden);
            SendApps();
            Notify();
        }

        void SendApps() => Link.Send(Json.Message("notificationApps", "apps", Link.Settings.NotificationApps.ToDictionary(app => app.Key, app => (object)app.Value)));

        public bool Run(NotificationAction action, string text = null)
        {
            var sent = Link.Send(action.Reply ? Json.Message("notificationAction", "key", action.Notification.Key, "action", action.Id, "text", text?.Length > 2000 ? text.Substring(0, 2000) : text)
                : Json.Message("notificationAction", "key", action.Notification.Key, "action", action.Id));
            if (sent && action.Reply) ClearResult();
            return sent;
        }

        public void Reply(PhoneNotification notification)
        {
            if (notification.ReplyText.Trim().Length == 0) return;
            if (Run(notification.ReplyAction, notification.ReplyText)) notification.ReplyText = "";
            else ReportError("Not sent to " + notification.App, "Your phone isn't connected to Duet right now.");
        }

        public void Dismiss(PhoneNotification notification)
        {
            Items.Remove(notification);
            Link.Send(Json.Message("notificationDismiss", "key", notification.Key));
            Notify();
        }

        public void Clear()
        {
            Items.Clear();
            Notify();
        }

        public void DismissAll()
        {
            foreach (var notification in Items) Link.Send(Json.Message("notificationDismiss", "key", notification.Key));
            Clear();
        }

        void OnRemoved(Dictionary<string, object> message)
        {
            var key = message.Str("key");
            foreach (var notification in Items.Where(item => item.Key == key).ToList()) Items.Remove(notification);
            Notify();
        }

        void OnCurrent(Dictionary<string, object> message)
        {
            if (!Link.Settings.MirrorNotifications || !(message.TryGetValue("current", out var sent) && sent is object[] current)) return;
            Items.Clear();
            foreach (var notification in current.OfType<Dictionary<string, object>>().Take(MaxItems).Select(Read).Where(item => ModeOf(item.Package) != "off"))
            {
                Items.Add(notification);
                ShowIcon(notification);
            }
            Notify();
        }

        PhoneNotification Read(Dictionary<string, object> message)
        {
            var package = message.Str("package", 200);
            var notification = new PhoneNotification
            {
                Key = message.Str("key", 500),
                Package = package,
                IconPackage = message.Str("icon", 200) ?? package,
                App = message.Str("app", 200) ?? package ?? "Phone",
                Title = (message.Str("title", 512) ?? "").Trim(),
                Text = message.Str("text", 4096) ?? "",
                Time = PhoneTimes.Parse(message, "time") ?? DateTime.Now,
                Conversation = message.Bool("conversation"),
                Actions = ((message.TryGetValue("actions", out var sent) ? sent as object[] : null) ?? new object[0])
                    .OfType<Dictionary<string, object>>().Where(action => action.Str("id", 100) != null).Take(3)
                    .Select(action => new NotificationAction { Id = action.Str("id", 100), Title = action.Str("title", 40) ?? "", Reply = action.Bool("reply") }).ToArray()
            };
            foreach (var action in notification.Actions) action.Notification = notification;
            if (package != null && (Apps.ContainsKey(package) || Apps.Count < MaxApps)) Apps[package] = notification.App;
            return notification;
        }

        void OnNotification(Dictionary<string, object> message)
        {
            if (!Link.Settings.MirrorNotifications) return;
            var notification = Read(message);
            var mode = ModeOf(notification.Package);
            var removed = Items.Where(item => item.Key == notification.Key).ToList();
            foreach (var old in removed) Items.Remove(old);
            if (mode != "off")
            {
                Items.Insert(0, notification);
                while (Items.Count > MaxItems) Items.RemoveAt(Items.Count - 1);
                ShowIcon(notification);
                if (removed.Count == 0 && mode == "banner") Announce(notification);
            }
            Notify();
        }

        void ShowIcon(PhoneNotification notification)
        {
            var package = notification.IconPackage;
            if (package == null) return;
            if (icons.TryGetValue(package, out var icon)) notification.Icon = icon;
            else if (!iconFiles.ContainsKey(package) && iconFiles.Count < MaxApps)
            {
                var phoneId = Link.Phone?.Id;
                LoadIcon(package, iconFiles[package] = Task.Run(() => DiskCache.Find(phoneId, "appicons", package, ".png")));
            }
        }

        void OnAppIcon(Dictionary<string, object> message)
        {
            var package = message.Str("package", 200);
            var encoded = message.Str("png");
            if (package == null || encoded == null || encoded.Length > 44000 || !(iconFiles.ContainsKey(package) || iconFiles.Count < MaxApps)) return;
            var phoneId = Link.Phone?.Id;
            LoadIcon(package, iconFiles[package] = Task.Run(() => StoreIcon(phoneId, package, encoded)));
        }

        static string StoreIcon(string phoneId, string package, string encoded)
        {
            try
            {
                var bytes = Convert.FromBase64String(encoded);
                return DiskCache.Store(phoneId, "appicons", package, ".png", file => file.Write(bytes, 0, bytes.Length));
            }
            catch (Exception error) when (error is FormatException || error is IOException || error is UnauthorizedAccessException)
            {
                Log.Write("app icon: " + Log.Describe(error));
                return null;
            }
        }

        async void LoadIcon(string package, Task<string> file)
        {
            ImageSource icon;
            try
            {
                var path = await file;
                if (path == null) return;
                icon = await Images.Decode(path, 48);
            }
            catch (Exception error) when (Images.Unreadable(error))
            {
                Log.Write("app icon: " + Log.Describe(error));
                return;
            }
            icons[package] = icon;
            foreach (var notification in Items.Where(item => item.IconPackage == package)) notification.Icon = icon;
            Notify();
        }

        async void Announce(PhoneNotification notification)
        {
            var image = notification.IconPackage != null && iconFiles.TryGetValue(notification.IconPackage, out var file) ? await file : null;
            var toast = new Toast
            {
                Kind = PopupKind.Banners,
                Tag = notification.Key,
                Title = notification.App + (notification.Title.Length > 0 ? ": " + notification.Title : ""),
                Text = notification.Text,
                Image = image,
                InputHint = notification.ReplyAction?.Title,
                Activated = (id, text) =>
                {
                    var action = notification.Actions.FirstOrDefault(candidate => candidate.Id == id);
                    if (action == null) RequestOpen();
                    else if (!Run(action, text)) ReportError("Not sent to " + notification.App, "Your phone isn't connected to Duet right now.");
                }
            };
            foreach (var action in notification.Chips.Concat(notification.Actions.Where(candidate => candidate == notification.ReplyAction)))
                toast.Buttons.Add(new ToastButton { Id = action.Id, Label = action.Title, SendsInput = action.Reply });
            ShowToast(toast);
        }
    }
}
