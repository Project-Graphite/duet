using System;
using System.Collections.Generic;
using System.Linq;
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
        readonly List<Page> inside = new List<Page>();
        FrameworkElement filled;
        DockPanel strip;
        Panel home;
        Func<bool> fills;
        ScrollViewer scroller;

        public event Action Refreshed;

        protected Page(PhoneLink link, Feature[] watched, string content)
        {
            Link = link;
            this.watched = watched;
            root = Design.Parse(content);
            Content = root;
            Focusable = false;
        }

        public void Attach()
        {
            Link.Changed += Refresh;
            Design.ThemeChanged += Refresh;
            foreach (var feature in watched) feature.Changed += Refresh;
            Shown();
            foreach (var inner in inside) inner.Attach();
            Refresh();
        }

        public void Arrive()
        {
            Design.Cascade(Arriving());
        }

        protected virtual IEnumerable<UIElement> Arriving() =>
            ((root as Border)?.Child as Panel)?.Children.Cast<UIElement>().SelectMany(child => child is SectionFlow flow ? flow.Children.Cast<UIElement>() : new[] { child }) ?? Enumerable.Empty<UIElement>();

        public void Detach()
        {
            Link.Changed -= Refresh;
            Design.ThemeChanged -= Refresh;
            foreach (var feature in watched) feature.Changed -= Refresh;
            if (scroller != null) scroller.ScrollChanged -= ScrollerResized;
            scroller = null;
            foreach (var inner in inside) inner.Detach();
            Hidden();
        }

        protected void Fill(FrameworkElement target, Func<bool> when = null)
        {
            filled = target;
            fills = when;
            SizeChanged += (s, e) => Fit();
        }

        void Fit()
        {
            if (fills != null && !fills())
            {
                filled.Height = double.NaN;
                return;
            }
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
            foreach (var inner in inside) inner.Refresh();
            Refreshed?.Invoke();
        }

        public abstract void Render();

        protected virtual void Shown()
        {
        }

        protected virtual void Hidden()
        {
        }

        public void Untitle()
        {
            strip = Find<DockPanel>("TitleRow");
            if (strip == null) return;
            home = (Panel)strip.Parent;
            Find<UIElement>("TitleText").Visibility = Visibility.Collapsed;
        }

        public double StripWidth
        {
            get
            {
                if (strip == null) return 0;
                var shown = strip.Children.OfType<Button>().Where(button => button.Visibility == Visibility.Visible).ToList();
                foreach (var button in shown) button.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                return shown.Sum(button => button.DesiredSize.Width);
            }
        }

        public void PlaceStrip(Panel header)
        {
            if (strip == null) return;
            strip.Visibility = StripWidth > 0 ? Visibility.Visible : Visibility.Collapsed;
            var host = header ?? home;
            if (strip.Parent == host) return;
            ((Panel)strip.Parent).Children.Remove(strip);
            strip.Margin = header == null ? new Thickness(0, 0, 0, 20) : new Thickness(0, 0, 12, 0);
            host.Children.Insert(0, strip);
            if (IsLoaded && header != null) Design.Enter(strip);
        }

        public void Embed() => Find<UIElement>("TitleRow")?.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);

        public void Host(Page inner)
        {
            Find<Panel>("Within").Children.Add(inner);
            inside.Add(inner);
        }

        public virtual FrameworkElement Resolve(string name) => root.FindName(name) as FrameworkElement ?? inside.Select(inner => inner.Resolve(name)).FirstOrDefault(found => found != null);

        protected T Find<T>(string name) where T : class => root.FindName(name) as T;

        protected Brush Token(string key) => (Brush)root.FindResource(key);

        protected Style Look(string key) => (Style)root.FindResource(key);

        protected void On(string button, Action action) => Find<ButtonBase>(button).Click += (s, e) => action();

        protected void Text(string name, string text) => Find<TextBlock>(name).Text = text;

        protected void Show(string name, bool visible) => Design.Reveal(Find<UIElement>(name), visible);

        protected void ShowEmpty(string title, string hint = null, string glyph = null)
        {
            var empty = Find<ContentControl>("EmptyState");
            empty.Content = title;
            empty.Tag = hint;
            Design.SetGlyph(empty, glyph == null ? null : (Geometry)Design.Shared["Icon." + glyph]);
            Design.Reveal(empty, title != null);
            Show("Body", title == null);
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
            button.IsEnabled = action?.Enabled ?? true;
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
                var radio = new RadioButton { Content = option.Item1, Style = Look("SegmentItem") };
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
                var radio = new RadioButton { Content = option.Item1, IsChecked = option.Item2 == current, Style = Look("SegmentItem") };
                AutomationProperties.SetName(radio, label + ": " + option.Item1);
                var value = option.Item2;
                radio.Checked += (s, e) => picked(value);
                panel.Children.Add(radio);
            }
        }

        protected void Allow(string panelName, int index, bool allowed) => ((UIElement)Find<Panel>(panelName).Children[index]).IsEnabled = allowed;
    }
}
