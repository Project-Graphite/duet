using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Duet
{
    abstract class Page : ContentControl
    {
        protected readonly PhoneLink Link;
        readonly Feature[] watched;
        readonly FrameworkElement root;
        readonly List<Action> refreshers = new List<Action>();
        FrameworkElement filled;
        ScrollViewer scroller;

        protected Page(PhoneLink link, Feature[] watched, string content)
        {
            Link = link;
            this.watched = watched;
            root = Design.Parse(content);
            Content = root;
            Focusable = false;
            if (Find<ToggleButton>("SettingsButton") is ToggleButton settings) settings.Click += (s, e) => Show("SettingsPanel", settings.IsChecked == true);
            if (Find<SectionFlow>("Body") is SectionFlow flow)
            {
                var column = Find<ColumnDefinition>("HeaderColumn");
                flow.SizeChanged += (s, e) => column.MaxWidth = flow.ActualWidth > 0 ? flow.ActualWidth : 760;
            }
        }

        public void Attach()
        {
            Link.Changed += Refresh;
            Design.ThemeChanged += Refresh;
            foreach (var feature in watched) feature.Changed += Refresh;
            Shown();
            Refresh();
        }

        public void Detach()
        {
            Link.Changed -= Refresh;
            Design.ThemeChanged -= Refresh;
            foreach (var feature in watched) feature.Changed -= Refresh;
            if (scroller != null) scroller.ScrollChanged -= ScrollerResized;
            scroller = null;
            Hidden();
        }

        protected void Fill(FrameworkElement target)
        {
            filled = target;
            SizeChanged += (s, e) => Fit();
        }

        void Fit()
        {
            if (scroller == null)
            {
                for (DependencyObject up = VisualTreeHelper.GetParent(this); up != null && scroller == null; up = VisualTreeHelper.GetParent(up)) scroller = up as ScrollViewer;
                if (scroller != null) scroller.ScrollChanged += ScrollerResized;
            }
            if (scroller != null) filled.Height = Math.Max(360, scroller.ViewportHeight - filled.TranslatePoint(new Point(), (UIElement)scroller.Content).Y);
        }

        void ScrollerResized(object sender, ScrollChangedEventArgs e)
        {
            if (e.ViewportHeightChange != 0) Fit();
        }

        public void Refresh()
        {
            Render();
            foreach (var refresh in refreshers) refresh();
        }

        public abstract void Render();

        protected virtual void Shown()
        {
        }

        protected virtual void Hidden()
        {
        }

        protected T Find<T>(string name) where T : class => root.FindName(name) as T;

        protected Brush Token(string key) => (Brush)root.FindResource(key);

        protected Style Look(string key) => (Style)root.FindResource(key);

        protected void On(string button, Action action) => Find<ButtonBase>(button).Click += (s, e) => action();

        protected void Text(string name, string text) => Find<TextBlock>(name).Text = text;

        protected void Show(string name, bool visible) => Find<UIElement>(name).Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

        protected void ShowError(string text)
        {
            Text("ErrorLine", text ?? "");
            Show("ErrorLine", text != null);
        }

        protected void ShowEmpty(string title, string hint = null, string glyph = null)
        {
            var empty = Find<ContentControl>("EmptyState");
            empty.Content = title;
            empty.Tag = hint;
            Design.SetGlyph(empty, glyph == null ? null : (Geometry)Design.Shared["Icon." + glyph]);
            empty.Visibility = title == null ? Visibility.Collapsed : Visibility.Visible;
            Show("Body", title == null);
        }

        protected bool RequireLocal()
        {
            if (Link.OverAway) ShowEmpty(LinkText.NeedsLocal, "Connect your phone and PC to the same network to use this.", "Info");
            else if (Equals(Find<ContentControl>("EmptyState").Content, LinkText.NeedsLocal)) ShowEmpty(null);
            if (Find<ToggleButton>("SettingsButton") is ToggleButton settings)
            {
                settings.Visibility = Link.OverAway ? Visibility.Collapsed : Visibility.Visible;
                if (Link.OverAway)
                {
                    settings.IsChecked = false;
                    Show("SettingsPanel", false);
                }
            }
            return !Link.OverAway;
        }

        protected void Badge(string name, string text, string tone)
        {
            var badge = Find<ContentControl>(name);
            if (!Equals(badge.Content, text)) Design.Settle(badge);
            badge.Content = text;
            badge.SetResourceReference(ForegroundProperty, tone);
        }

        protected void Status(string text, string tone)
        {
            Show("StatusLine", text != null && text != "Ready");
            var line = Find<TextBlock>("StatusText");
            if (line.Text != text) Design.Settle(line);
            line.Text = text;
            Find<Ellipse>("StateDot").SetResourceReference(Shape.FillProperty, tone);
        }

        protected void ShowAction(string name, FeatureAction action)
        {
            var button = Find<Button>(name);
            button.Visibility = action == null ? Visibility.Collapsed : Visibility.Visible;
            button.Content = action?.Label;
            button.Tag = action;
        }

        protected void WireAction(string name) => Find<Button>(name).Click += (s, e) => ((FeatureAction)((Button)s).Tag)?.Run();

        protected void Toggle(string name, bool initial, Action<bool> changed)
        {
            var toggle = Find<ToggleButton>(name);
            toggle.IsChecked = initial;
            toggle.Click += (s, e) => changed(toggle.IsChecked == true);
        }

        protected void Toggle(string name, SharedSetting setting)
        {
            var toggle = Find<ToggleButton>(name);
            var detail = toggle.Tag;
            toggle.Click += (s, e) => setting.Set(toggle.IsChecked == true);
            refreshers.Add(() =>
            {
                toggle.IsChecked = setting.Value as bool? == true;
                toggle.IsEnabled = setting.Changeable;
                toggle.Tag = setting.Changeable ? detail : Link.IsConnected ? "The phone hasn't reported this yet." : "Connect your phone to change this.";
            });
        }

        protected void Options<T>(string panelName, string label, Tuple<string, T>[] options, SharedSetting setting)
        {
            var panel = Find<Panel>(panelName);
            AutomationProperties.SetName(panel, label);
            foreach (var option in options)
            {
                var radio = new RadioButton { Content = option.Item1, GroupName = panelName, Style = Look("SegmentItem") };
                AutomationProperties.SetName(radio, label + ": " + option.Item1);
                object value = option.Item2;
                radio.Checked += (s, e) => setting.Set(value);
                panel.Children.Add(radio);
                refreshers.Add(() => radio.IsChecked = Equals(setting.Value, value));
            }
        }

        protected void Options(string panelName, string label, Tuple<string, int>[] options, int current, Action<int> picked)
        {
            var panel = Find<Panel>(panelName);
            AutomationProperties.SetName(panel, label);
            foreach (var option in options)
            {
                var radio = new RadioButton { Content = option.Item1, GroupName = panelName, IsChecked = option.Item2 == current, Style = Look("SegmentItem") };
                AutomationProperties.SetName(radio, label + ": " + option.Item1);
                var value = option.Item2;
                radio.Checked += (s, e) => picked(value);
                panel.Children.Add(radio);
            }
        }

        protected void Allow(string panelName, int index, bool allowed) => ((UIElement)Find<Panel>(panelName).Children[index]).IsEnabled = allowed;
    }
}
