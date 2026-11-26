using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Duet
{
    sealed class Tray : IDisposable
    {
        readonly PhoneController controller;
        readonly Action open;
        readonly Action quit;
        readonly NotifyIcon icon;
        readonly Icon idleIcon;
        readonly Icon activeIcon;
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        string toastPath;

        public Tray(PhoneController controller, Action open, Action quit)
        {
            this.controller = controller;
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
            controller.Changed += Refresh;
            controller.Toast += ShowToast;
            BuildMenu();
            Refresh();
        }

        void Refresh()
        {
            icon.Icon = controller.Mode == StreamMode.Audio || controller.Mode == StreamMode.Screen ? activeIcon : idleIcon;
            var text = "Duet: " + Status();
            icon.Text = text.Length > 63 ? text.Substring(0, 63) : text;
        }

        string Status()
        {
            var phone = controller.Phone;
            if (controller.State == LinkState.Pairing) return "pairing with " + controller.PairingWith.Name;
            if (phone == null) return "no phone paired";
            if (controller.State == LinkState.Disconnected) return "disconnected from " + phone.Name;
            if (controller.State == LinkState.Connecting) return "connecting to " + phone.Name;
            if (controller.State != LinkState.Connected) return "looking for " + phone.Name;
            var battery = controller.BatteryLevel != null ? " · " + controller.BatteryLevel + "%" : "";
            var transport = controller.OverBluetooth ? " · Bluetooth" : " · Wi-Fi";
            switch (controller.Mode)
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
            var connected = controller.State == LinkState.Connected;
            var mode = controller.Mode;
            if (connected)
            {
                if (mode == StreamMode.Audio || mode == StreamMode.Screen || mode == StreamMode.Connecting)
                    menu.Items.Add(mode == StreamMode.Audio ? "Stop audio" : mode == StreamMode.Screen ? "Stop mirroring" : "Cancel", null, (s, e) => controller.StopStream(null));
                if (mode != StreamMode.Audio && mode != StreamMode.Connecting) menu.Items.Add("Play phone audio", null, (s, e) => controller.StartStream(StreamMode.Audio));
                if (mode != StreamMode.Screen && mode != StreamMode.Connecting) menu.Items.Add("Mirror phone screen", null, (s, e) => controller.StartStream(StreamMode.Screen));
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(controller.Ringing ? "Stop ringing" : "Ring phone", null, (s, e) => controller.Ring());
                menu.Items.Add("Send clipboard to phone", null, (s, e) => controller.SendClipboard());
                menu.Items.Add("Send files to phone…", null, (s, e) => PickAndSendFiles());
                menu.Items.Add(new ToolStripSeparator());
            }
            if (controller.State == LinkState.Disconnected) menu.Items.Add("Connect to " + controller.Phone.Name, null, (s, e) => controller.Reconnect());
            else if (controller.Phone != null) menu.Items.Add("Disconnect", null, (s, e) => controller.Disconnect());
            menu.Items.Add("Open Duet", null, (s, e) => open());
            menu.Items.Add("Quit", null, (s, e) => quit());
        }

        void PickAndSendFiles()
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = "Send files to " + controller.Phone?.Name };
            if (dialog.ShowDialog() == true) controller.SendFiles(dialog.FileNames);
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
