using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Duet
{
    abstract class Page : ContentControl
    {
        protected readonly PhoneLink Link;
        readonly Feature[] watched;
        readonly FrameworkElement root;

        protected Page(PhoneLink link, Feature[] watched, string content)
        {
            Link = link;
            this.watched = watched;
            root = GraphiteXaml.Parse(content);
            Content = root;
            Focusable = false;
        }

        public void Attach()
        {
            Link.Changed += Render;
            foreach (var feature in watched) feature.Changed += Render;
            Shown();
            Render();
        }

        public void Detach()
        {
            Link.Changed -= Render;
            foreach (var feature in watched) feature.Changed -= Render;
            Hidden();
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

        protected void Badge(string name, string text, string tone)
        {
            var badge = Find<ContentControl>(name);
            badge.Content = text;
            badge.Foreground = Token(tone);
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

        protected void Options(string panelName, string label, Tuple<string, int>[] options, int current, Action<int> picked)
        {
            var panel = Find<StackPanel>(panelName);
            AutomationProperties.SetName(panel, label);
            foreach (var option in options)
            {
                var radio = new RadioButton { Content = option.Item1, GroupName = panelName, IsChecked = option.Item2 == current, Style = Look("Segment") };
                AutomationProperties.SetName(radio, label + ": " + option.Item1);
                var value = option.Item2;
                radio.Checked += (s, e) => picked(value);
                panel.Children.Add(radio);
            }
        }

        protected void Allow(string panelName, int index, bool allowed) => ((UIElement)Find<StackPanel>(panelName).Children[index]).IsEnabled = allowed;
    }
}
