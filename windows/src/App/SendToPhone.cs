using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Threading;

namespace Duet
{
    static class SendInbox
    {
        public const string SignalName = "Duet.Send";

        static string Folder => Path.Combine(Log.DataDir, "send");

        public static void Queue(IEnumerable<string> paths)
        {
            Directory.CreateDirectory(Folder);
            var name = Path.Combine(Folder, Guid.NewGuid().ToString("N"));
            File.WriteAllLines(name + ".tmp", paths.Select(Path.GetFullPath), Encoding.UTF8);
            File.Move(name + ".tmp", name + ".send");
        }

        public static string[] Take()
        {
            if (!Directory.Exists(Folder)) return new string[0];
            var taken = new List<string>();
            foreach (var file in Directory.GetFiles(Folder, "*.send"))
            {
                taken.AddRange(File.ReadAllLines(file, Encoding.UTF8));
                File.Delete(file);
            }
            return taken.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }
    }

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
            var arrived = SendInbox.Take();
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
            else MessageBox.Show("Files is off in Duet. Turn it on under Settings, Paired phone, then send again.", "Duet", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
