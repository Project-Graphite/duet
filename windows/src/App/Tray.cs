using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Duet
{
    sealed class Tray : IDisposable
    {
        readonly PhoneLink link;
        readonly Features features;
        readonly Action open;
        readonly Action quit;
        readonly NotifyIcon icon;
        readonly Icon idleIcon;
        readonly Icon activeIcon;
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        string toastPath;

        public Tray(PhoneLink link, Features features, Action open, Action quit)
        {
            this.link = link;
            this.features = features;
            this.open = open;
            this.quit = quit;
            using (var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
                idleIcon = new Icon(stream, SystemInformation.SmallIconSize);
            activeIcon = WithDot(idleIcon);
            icon = new NotifyIcon { Icon = idleIcon, Visible = true, ContextMenuStrip = menu };
            menu.Opening += (s, e) => BuildMenu();
            icon.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) open(); };
            icon.BalloonTipClicked += (s, e) =>
            {
                if (toastPath != null) Process.Start("explorer.exe", "/select,\"" + toastPath + "\"");
                else open();
            };
            link.Changed += Refresh;
            link.Toast += ShowToast;
            foreach (var feature in features.All)
            {
                feature.Changed += Refresh;
                feature.Toast += ShowToast;
            }
            BuildMenu();
            Refresh();
        }

        void Refresh()
        {
            icon.Icon = features.Streaming.Mode == StreamMode.Audio || features.Streaming.Mode == StreamMode.Screen ? activeIcon : idleIcon;
            var text = "Duet: " + Status();
            icon.Text = text.Length > 63 ? text.Substring(0, 63) : text;
        }

        string Status()
        {
            var phone = link.Phone;
            if (link.State == LinkState.Pairing) return "pairing with " + link.PairingWith.Name;
            if (phone == null) return "no phone paired";
            if (link.State == LinkState.Disconnected) return "disconnected from " + phone.Name;
            if (link.State == LinkState.Connecting) return "connecting to " + phone.Name;
            if (link.State != LinkState.Connected) return "looking for " + phone.Name;
            var battery = features.Battery.Level != null ? " · " + features.Battery.Level + "%" : "";
            var transport = link.OverBluetooth ? " · Bluetooth" : " · Wi-Fi";
            switch (features.Streaming.Mode)
            {
                case StreamMode.Audio: return phone.Name + battery + transport + " · audio";
                case StreamMode.Screen: return phone.Name + battery + transport + " · screen";
                case StreamMode.Connecting: return phone.Name + battery + transport + " · connecting";
                default: return phone.Name + battery + transport;
            }
        }

        void BuildMenu()
        {
            menu.Items.Clear();
            var header = menu.Items.Add(Status().Substring(0, 1).ToUpperInvariant() + Status().Substring(1));
            header.Enabled = false;
            menu.Items.Add(new ToolStripSeparator());
            if (link.State == LinkState.Connected)
            {
                foreach (var group in features.TrayGroups)
                {
                    foreach (var item in group.SelectMany(feature => feature.TrayItems())) menu.Items.Add(item.Label, null, (s, e) => item.Action());
                    menu.Items.Add(new ToolStripSeparator());
                }
            }
            if (link.State == LinkState.Disconnected) menu.Items.Add("Connect to " + link.Phone.Name, null, (s, e) => link.Reconnect());
            else if (link.Phone != null) menu.Items.Add("Disconnect", null, (s, e) => link.Disconnect());
            menu.Items.Add("Open Duet", null, (s, e) => open());
            menu.Items.Add("Quit", null, (s, e) => quit());
        }

        void ShowToast(string title, string text, string path)
        {
            toastPath = path;
            icon.ShowBalloonTip(5000, title, string.IsNullOrEmpty(text) ? " " : text, ToolTipIcon.None);
        }

        static Icon WithDot(Icon source)
        {
            var bitmap = source.ToBitmap();
            using (var graphics = Graphics.FromImage(bitmap))
            using (var fill = new SolidBrush(Color.FromArgb(0x46, 0xB9, 0x7A)))
            using (var outline = new Pen(Color.FromArgb(0x0C, 0x0C, 0x0E), Math.Max(1, bitmap.Width / 16f)))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                var size = bitmap.Width * 0.42f;
                var position = bitmap.Width - size - 1;
                graphics.FillEllipse(fill, position, position, size, size);
                graphics.DrawEllipse(outline, position, position, size, size);
            }
            return Icon.FromHandle(bitmap.GetHicon());
        }

        public void Dispose()
        {
            icon.Visible = false;
            icon.Dispose();
            menu.Dispose();
        }
    }
}
