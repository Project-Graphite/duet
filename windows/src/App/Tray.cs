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
        public static Color Token(string name) => ColorTranslator.FromHtml("#" + ((string)(Design.Dark ? typeof(DesignTokens.Dark) : typeof(DesignTokens.Light)).GetField(name).GetValue(null)).Substring(3));

        public override Color ToolStripDropDownBackground => Token("SurfaceRaised");
        public override Color ImageMarginGradientBegin => Token("SurfaceRaised");
        public override Color ImageMarginGradientMiddle => Token("SurfaceRaised");
        public override Color ImageMarginGradientEnd => Token("SurfaceRaised");
        public override Color MenuBorder => Token("Outline");
        public override Color MenuItemBorder => Token("SurfaceOverlay");
        public override Color MenuItemSelected => Token("SurfaceOverlay");
        public override Color SeparatorDark => Token("Outline");
        public override Color SeparatorLight => Token("SurfaceRaised");
    }

    sealed class TrayRenderer : ToolStripProfessionalRenderer
    {
        public TrayRenderer() : base(new TrayColors())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = TrayColors.Token(e.Item.Enabled ? "Text" : "TextMuted");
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
        readonly Icon attentionIcon;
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
            activeIcon = WithDot(idleIcon, "Positive");
            attentionIcon = WithDot(idleIcon, "Accent");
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
                feature.PhoneNeeded += () =>
                {
                    if (Popups.Allows(link.Settings, PopupKind.Errors) || System.Windows.Application.Current.Windows.OfType<MainWindow>().Any(window => window.IsVisible)) return;
                    open();
                    feature.RequestOpen();
                };
                feature.RichToast += toast =>
                {
                    if (Popups.Allows(link.Settings, toast.Kind) && !Toasts.Show(toast, System.Windows.Threading.Dispatcher.CurrentDispatcher)) ShowToast(toast.Kind, toast.Title, toast.Text, null);
                };
            }
            BuildMenu();
            Refresh();
        }

        void Refresh()
        {
            var attention = features.Included.Sum(feature => feature.Attention);
            icon.Icon = features.Included.Any(feature => feature is PcScreenFeature && feature.Active) ? activeIcon
                : attention > 0 ? attentionIcon : features.Included.Any(feature => feature.Active) ? activeIcon : idleIcon;
            var text = "Duet: " + (attention > 0 ? attention + " new · " : "") + Status();
            icon.Text = text.Length > 63 ? text.Substring(0, 63) : text;
        }

        string Status()
        {
            var parts = new List<string> { link.Phone?.Name, LinkText.State(link) };
            if (link.State == LinkState.Connected)
            {
                parts.AddRange(features.Included.Where(feature => feature.Title == null && feature.Status != null).Select(feature => feature.Status));
                parts.AddRange(features.Included.Where(feature => feature.Active).Select(feature => feature.Title));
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
            var waiting = features.Included.Where(feature => feature.Title != null && feature.Attention > 0).ToList();
            foreach (var feature in waiting) menu.Items.Add(feature.Title + " · " + feature.Attention + (feature.Unread > 0 ? " new" : " needs a look"), null, (s, e) =>
            {
                open();
                feature.RequestOpen();
            });
            if (waiting.Count > 0) menu.Items.Add(new ToolStripSeparator());
            if (link.State == LinkState.Connected)
            {
                foreach (var items in features.Groups.Select(group => group.Where(feature => feature.Included).SelectMany(feature => feature.TrayItems()).ToList()).Where(items => items.Count > 0))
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

        void ShowToast(PopupKind kind, string title, string text, string path)
        {
            if (!Popups.Allows(link.Settings, kind)) return;
            toastPath = path;
            icon.ShowBalloonTip(5000, title, string.IsNullOrEmpty(text) ? " " : text, ToolTipIcon.None);
        }

        static Icon WithDot(Icon source, string color)
        {
            var bitmap = source.ToBitmap();
            using (var graphics = Graphics.FromImage(bitmap))
            using (var fill = new SolidBrush(TrayColors.Token(color)))
            using (var outline = new Pen(TrayColors.Token("Background"), Math.Max(1, bitmap.Width / 16f)))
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
