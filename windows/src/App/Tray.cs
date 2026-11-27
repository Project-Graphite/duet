using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Duet
{
    sealed class TrayColors : ProfessionalColorTable
    {
        static readonly Color Surface = Color.FromArgb(0x13, 0x13, 0x16);
        static readonly Color Line = Color.FromArgb(0x26, 0x26, 0x2C);

        public override Color ToolStripDropDownBackground => Surface;
        public override Color ImageMarginGradientBegin => Surface;
        public override Color ImageMarginGradientMiddle => Surface;
        public override Color ImageMarginGradientEnd => Surface;
        public override Color MenuBorder => Line;
        public override Color MenuItemBorder => Line;
        public override Color MenuItemSelected => Line;
        public override Color SeparatorDark => Line;
        public override Color SeparatorLight => Surface;
    }

    sealed class TrayRenderer : ToolStripProfessionalRenderer
    {
        public TrayRenderer() : base(new TrayColors())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Color.FromArgb(0xE8, 0xE8, 0xEA) : Color.FromArgb(0x8B, 0x8B, 0x95);
            base.OnRenderItemText(e);
        }
    }

    sealed class Tray : IDisposable
    {
        readonly PhoneLink link;
        readonly Features features;
        readonly Action open;
        readonly Action quit;
        readonly NotifyIcon icon;
        readonly Icon idleIcon;
        readonly Icon activeIcon;
        readonly ContextMenuStrip menu = new ContextMenuStrip { ShowImageMargin = false };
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
            if (!SystemInformation.HighContrast) menu.Renderer = new TrayRenderer();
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
            icon.Icon = features.All.Any(feature => feature.Active) ? activeIcon : idleIcon;
            var text = "Duet: " + Status();
            icon.Text = text.Length > 63 ? text.Substring(0, 63) : text;
        }

        string Status()
        {
            var parts = new List<string> { link.Phone?.Name, LinkText.State(link) };
            if (link.State == LinkState.Connected)
            {
                parts.AddRange(features.All.Where(feature => feature.Title == null && feature.Status != null).Select(feature => feature.Status));
                parts.AddRange(features.All.Where(feature => feature.Active).Select(feature => feature.Title));
            }
            return string.Join(" · ", parts.Where(part => part != null));
        }

        void BuildMenu()
        {
            menu.Items.Clear();
            var status = Status();
            var header = menu.Items.Add(char.ToUpperInvariant(status[0]) + status.Substring(1));
            header.Enabled = false;
            menu.Items.Add(new ToolStripSeparator());
            if (link.State == LinkState.Connected)
            {
                foreach (var items in features.Groups.Select(group => group.SelectMany(feature => feature.TrayItems()).ToList()).Where(items => items.Count > 0))
                {
                    foreach (var item in items) menu.Items.Add(item.Label, null, (s, e) => item.Run());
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
