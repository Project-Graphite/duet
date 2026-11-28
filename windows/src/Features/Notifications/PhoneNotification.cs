using System;
using System.ComponentModel;
using System.Linq;
using System.Windows.Media;

namespace Duet
{
    sealed class NotificationAction
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public bool Reply { get; set; }
        public PhoneNotification Notification { get; set; }
    }

    sealed class PhoneNotification : INotifyPropertyChanged
    {
        ImageSource icon;
        string replyText = "";

        public string Key { get; set; }
        public string Package { get; set; }
        public string IconPackage { get; set; }
        public string App { get; set; }
        public string Title { get; set; }
        public string Text { get; set; }
        public DateTime Time { get; set; }
        public bool Conversation { get; set; }
        public NotificationAction[] Actions { get; set; }

        public string TimeText => Time.ToString(Time.Date == DateTime.Today ? "HH:mm" : "d MMM");
        public NotificationAction[] Chips => Actions.Where(action => !action.Reply).ToArray();
        public NotificationAction ReplyAction => Actions.FirstOrDefault(action => action.Reply);
        public bool HasReply => ReplyAction != null;

        public ImageSource Icon
        {
            get => icon;
            set
            {
                icon = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Icon"));
            }
        }

        public string ReplyText
        {
            get => replyText;
            set
            {
                replyText = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("ReplyText"));
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
    }
}
