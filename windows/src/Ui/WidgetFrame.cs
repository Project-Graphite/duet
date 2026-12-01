using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Shapes;

namespace Duet
{
    sealed class WidgetFrame : Border
    {
        public readonly StackPanel Tools = new StackPanel { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed };
        readonly DockPanel header = new DockPanel { LastChildFill = false, MinHeight = 28, Margin = new Thickness(0, 0, 0, 12) };
        readonly DockPanel layout = new DockPanel();
        readonly ContentControl badge = new ContentControl { Visibility = Visibility.Collapsed, Margin = new Thickness(10, 0, 0, 0) };
        readonly StackPanel skeleton = new StackPanel { Visibility = Visibility.Collapsed };
        readonly TextBlock emptyNote = new TextBlock { Visibility = Visibility.Collapsed, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        readonly UIElement body;
        readonly bool titled;
        bool arranging;

        public WidgetFrame(string title, string glyph, Action open, UIElement body)
        {
            titled = title != null;
            Style = (Style)Design.Shared["Panel"];
            Margin = new Thickness(0);
            Padding = new Thickness(20, 16, 20, 20);
            AllowDrop = true;
            IsVisibleChanged += (s, e) =>
            {
                if ((bool)e.NewValue) Design.Enter(this);
            };
            ClipToBounds = true;
            badge.Style = (Style)Design.Shared["Pill"];
            emptyNote.Style = (Style)Design.Shared["Muted"];
            DockPanel.SetDock(Tools, Dock.Right);
            DockPanel.SetDock(emptyNote, Dock.Right);
            header.Children.Add(Tools);
            if (titled)
            {
                var icon = new Path { Style = (Style)Design.Shared["Icon"], Data = (System.Windows.Media.Geometry)Design.Shared["Icon." + glyph], Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                header.Children.Add(icon);
                if (open == null) header.Children.Add(new TextBlock { Text = title, Style = (Style)Design.Shared["BodyStrong"], VerticalAlignment = VerticalAlignment.Center });
                else
                {
                    var link = new Button { Content = title, Style = (Style)Design.Shared["LinkHeading"], ToolTip = "Open " + title };
                    AutomationProperties.SetName(link, "Open " + title);
                    link.Click += (s, e) => open();
                    header.Children.Add(link);
                }
                header.Children.Add(badge);
                header.Children.Add(emptyNote);
            }
            DockPanel.SetDock(header, Dock.Top);
            layout.Children.Add(header);
            foreach (var width in new[] { 150, 100, 124 }) skeleton.Children.Add(new Border { Style = (Style)Design.Shared["Skeleton"], Width = width, HorizontalAlignment = HorizontalAlignment.Left });
            DockPanel.SetDock(skeleton, Dock.Top);
            layout.Children.Add(skeleton);
            this.body = body;
            layout.Children.Add(body);
            Child = layout;
            Arranging(false);
        }

        public void Arranging(bool on)
        {
            arranging = on;
            Tools.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            header.Visibility = on || titled ? Visibility.Visible : Visibility.Collapsed;
        }

        public void Present(bool loading, string empty)
        {
            var collapsed = empty != null;
            emptyNote.Text = empty ?? "";
            emptyNote.Visibility = collapsed && !arranging ? Visibility.Visible : Visibility.Collapsed;
            header.Margin = new Thickness(0, 0, 0, collapsed ? 0 : 12);
            skeleton.Visibility = loading && !collapsed ? Visibility.Visible : Visibility.Collapsed;
            body.Visibility = loading || collapsed ? Visibility.Collapsed : Visibility.Visible;
        }

        public void Badge(string text, string tone)
        {
            badge.Content = text;
            badge.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
            badge.SetResourceReference(Control.ForegroundProperty, tone ?? "TextMuted");
        }

        public void Footer(string label, Action run)
        {
            var button = new Button { Content = label, Style = (Style)Design.Shared["SubtleButton"], Margin = new Thickness(0, 10, 0, 0) };
            button.Click += (s, e) => run();
            DockPanel.SetDock(button, Dock.Bottom);
            layout.Children.Insert(1, button);
        }
    }
}
