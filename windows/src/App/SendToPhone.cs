using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Threading;

namespace Duet
{
    sealed class SendToPhone
    {
        static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(500);
        static readonly TimeSpan WaitForPhone = TimeSpan.FromSeconds(60);

        readonly PhoneLink link;
        readonly Features features;
        readonly Action open;
        readonly DispatcherTimer timer;
        readonly List<string> held = new List<string>();
        DateTime since;

        public SendToPhone(PhoneLink link, Features features, Action open)
        {
            this.link = link;
            this.features = features;
            this.open = open;
            timer = new DispatcherTimer { Interval = Quiet };
            timer.Tick += (s, e) => Flush();
        }

        public void Arrived()
        {
            var arrived = Inbox.Send.Take();
            if (arrived.Length == 0) return;
            if (held.Count == 0) since = DateTime.UtcNow;
            held.AddRange(arrived);
            open();
            timer.Stop();
            timer.Start();
        }

        void Flush()
        {
            if (!link.IsConnected && link.Phone != null && DateTime.UtcNow - since < WaitForPhone) return;
            timer.Stop();
            var paths = held.ToArray();
            held.Clear();
            var taker = features.Included.FirstOrDefault(feature => feature.TakeFiles(paths));
            if (taker != null) taker.RequestOpen();
            else MessageBox.Show("In Duet, open Settings, expand More options and enable Files under Only selected features. Then try again.", "Duet", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
