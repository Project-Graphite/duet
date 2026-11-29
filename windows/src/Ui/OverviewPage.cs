using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Duet
{
    partial class Settings
    {
        public List<string> DashboardOrder = new List<string>();
        public List<string> DashboardHidden = new List<string>();
        public Dictionary<string, string> DashboardSizes = new Dictionary<string, string>();
    }

    sealed class OverviewPage : Page
    {
        const string Layout = @"
<StackPanel>
  <DockPanel Height='40' Margin='0,0,0,20'>
    <ToggleButton x:Name='ArrangeButton' DockPanel.Dock='Right' Style='{DynamicResource IconButton}' duet:Design.Glyph='{DynamicResource Icon.Dashboard}' ToolTip='Arrange the dashboard' AutomationProperties.Name='Arrange'/>
    <TextBlock Style='{DynamicResource Title}' Text='Overview' VerticalAlignment='Center'/>
  </DockPanel>
  <Border x:Name='LinkCard' Style='{DynamicResource Panel}'>
    <DockPanel>
      <StackPanel DockPanel.Dock='Right' Orientation='Horizontal' VerticalAlignment='Center' Margin='16,0,0,0'>
        <Button x:Name='ConnectButton' Style='{DynamicResource AccentButton}' Content='Connect'/>
        <Button x:Name='PairAgainButton' Style='{DynamicResource AccentButton}' Content='Pair again'/>
      </StackPanel>
      <StackPanel VerticalAlignment='Center'>
        <TextBlock x:Name='LinkTitle' Style='{DynamicResource Headline}'/>
        <TextBlock x:Name='LinkText' Style='{DynamicResource Muted}' Margin='0,2,0,0'/>
      </StackPanel>
    </DockPanel>
  </Border>
  <TextBlock x:Name='ArrangeHint' Style='{DynamicResource Muted}' Margin='0,0,0,12' Visibility='Collapsed' Text='Drag widgets or use the arrows; the size button cycles small, wide, tall and large; the eye shows or hides one.'/>
  <duet:DashboardPanel x:Name='Widgets'/>
</StackPanel>";

        static readonly string[] Sizes = { "small", "wide", "tall", "large" };

        sealed class Widget
        {
            public string Id;
            public string Title;
            public string DefaultSize;
            public Func<bool> Shown;
            public Func<bool> Loading;
            public Func<string> Empty;
            public WidgetFrame Frame;
            public Page Body;
            public ToggleButton Visible;
        }

        readonly List<Widget> widgets = new List<Widget>();
        readonly Settings settings;
        readonly List<Tuple<Feature, Button>> quick = new List<Tuple<Feature, Button>>();
        bool arranging;

        public OverviewPage(PhoneLink link, Feature[] features, Func<Feature, bool> hasPage, Action<Feature> open) : base(link, features, Layout)
        {
            settings = link.Settings;
            if (settings.DashboardOrder == null) settings.DashboardOrder = new List<string>();
            if (settings.DashboardHidden == null) settings.DashboardHidden = new List<string>();
            if (settings.DashboardSizes == null) settings.DashboardSizes = new Dictionary<string, string>();
            On("ConnectButton", link.Reconnect);
            On("PairAgainButton", link.PairAgain);
            var arrange = Find<ToggleButton>("ArrangeButton");
            arrange.Click += (s, e) =>
            {
                arranging = arrange.IsChecked == true;
                Refresh();
            };
            foreach (var feature in features)
            {
                if (!(feature.CreateWidget() is Page body)) continue;
                var opener = hasPage(feature) ? () => open(feature) : (Action)null;
                widgets.Add(Build(new Widget { Id = feature.Id, Title = feature.WidgetTitle, DefaultSize = feature.WidgetSize, Shown = () => feature.WidgetShown, Loading = () => feature.WidgetLoading, Empty = () => feature.WidgetEmpty, Body = body }, feature.Glyph, opener));
            }
            widgets.Insert(Math.Min(1, widgets.Count), Build(new Widget { Id = "QuickActions", Title = "Quick actions", DefaultSize = "wide", Shown = () => link.IsConnected, Body = QuickActions(features) }, "Sparkle", null));
            Order();
        }

        Page QuickActions(Feature[] features)
        {
            var body = new WidgetPage(Link, features);
            var chips = new EvenGrid();
            foreach (var feature in features.Where(feature => feature.Title != null && (feature.Quick != null || feature.MainAction != null)))
            {
                var chip = new Button { Style = Look("Chip"), Margin = new Thickness(0) };
                Design.SetGlyph(chip, (Geometry)Design.Shared["Icon." + feature.Glyph]);
                chip.Click += (s, e) => (feature.MainAction ?? feature.Quick)?.Run();
                chips.Children.Add(chip);
                quick.Add(Tuple.Create(feature, chip));
            }
            body.Host(chips);
            body.Rendered = () =>
            {
                foreach (var item in quick)
                {
                    var action = item.Item1.MainAction ?? item.Item1.Quick;
                    item.Item2.Content = action?.Label;
                    item.Item2.Visibility = action == null ? Visibility.Collapsed : Visibility.Visible;
                    AutomationProperties.SetName(item.Item2, action?.Label ?? "");
                }
            };
            return body;
        }

        Widget Build(Widget widget, string glyph, Action open)
        {
            widget.Frame = new WidgetFrame(widget.Title, glyph, open, widget.Body);
            widget.Visible = new ToggleButton { Style = Look("IconButton"), ToolTip = "Show on the dashboard" };
            AutomationProperties.SetName(widget.Visible, "Show " + widget.Title);
            widget.Visible.Click += (s, e) =>
            {
                settings.DashboardHidden.Remove(widget.Id);
                if (widget.Visible.IsChecked != true) settings.DashboardHidden.Add(widget.Id);
                settings.Save();
                Refresh();
            };
            var resize = new Button { Style = Look("IconButton"), ToolTip = "Change the size" };
            Design.SetGlyph(resize, (Geometry)Design.Shared["Icon.Dashboard"]);
            AutomationProperties.SetName(resize, "Resize " + widget.Title);
            resize.Click += (s, e) =>
            {
                settings.DashboardSizes[widget.Id] = Sizes[(Array.IndexOf(Sizes, SizeOf(widget)) + 1) % Sizes.Length];
                settings.Save();
                DashboardPanel.SetSpan(widget.Frame, SizeOf(widget));
            };
            foreach (var tool in new UIElement[] { Mover("Icon.ArrowUp", "Move earlier", widget, -1), Mover("Icon.ArrowDown", "Move later", widget, 1), resize, widget.Visible }) widget.Frame.Tools.Children.Add(tool);
            DashboardPanel.SetSpan(widget.Frame, SizeOf(widget));
            widget.Frame.MouseMove += (s, e) =>
            {
                if (arranging && e.LeftButton == MouseButtonState.Pressed) DragDrop.DoDragDrop(widget.Frame, widget.Id, DragDropEffects.Move);
            };
            widget.Frame.Drop += (s, e) =>
            {
                if (!(e.Data.GetData(typeof(string)) is string moved) || moved == widget.Id) return;
                e.Handled = true;
                var order = Ordered().Select(item => item.Id).ToList();
                order.Remove(moved);
                order.Insert(order.IndexOf(widget.Id), moved);
                Save(order);
            };
            return widget;
        }

        string SizeOf(Widget widget) => settings.DashboardSizes.TryGetValue(widget.Id, out var size) && Sizes.Contains(size) ? size : widget.DefaultSize;

        Button Mover(string glyph, string label, Widget widget, int step)
        {
            var button = new Button { Style = Look("IconButton"), ToolTip = label };
            Design.SetGlyph(button, (Geometry)Design.Shared[glyph]);
            AutomationProperties.SetName(button, label + ": " + widget.Title);
            button.Click += (s, e) =>
            {
                var order = Ordered().Select(item => item.Id).ToList();
                var index = order.IndexOf(widget.Id);
                order.RemoveAt(index);
                order.Insert(Math.Max(0, Math.Min(order.Count, index + step)), widget.Id);
                Save(order);
            };
            return button;
        }

        List<Widget> Ordered() => widgets.OrderBy(widget =>
        {
            var index = settings.DashboardOrder.IndexOf(widget.Id);
            return index < 0 ? settings.DashboardOrder.Count + widgets.IndexOf(widget) : index;
        }).ToList();

        void Save(List<string> order)
        {
            settings.DashboardOrder = order;
            settings.Save();
            Order();
        }

        void Order()
        {
            var host = Find<DashboardPanel>("Widgets");
            host.Children.Clear();
            foreach (var widget in Ordered()) host.Children.Add(widget.Frame);
        }

        protected override void Shown()
        {
            foreach (var widget in widgets) widget.Body.Attach();
        }

        protected override void Hidden()
        {
            foreach (var widget in widgets) widget.Body.Detach();
        }

        public override void Render()
        {
            var connected = Link.IsConnected;
            var reinstalled = Link.PhoneReinstalled && !connected;
            Show("LinkCard", !connected || Link.OverBluetooth || Link.OverRelay);
            Show("ConnectButton", Link.State == LinkState.Disconnected && !reinstalled);
            Show("PairAgainButton", reinstalled);
            Show("ArrangeHint", arranging);
            Text("LinkTitle", LinkText.State(Link));
            Text("LinkText", LinkText.Detail(Link) ?? "");
            foreach (var widget in widgets)
            {
                var hidden = settings.DashboardHidden.Contains(widget.Id);
                widget.Frame.Visibility = arranging || (!hidden && widget.Shown()) ? Visibility.Visible : Visibility.Collapsed;
                widget.Frame.Opacity = arranging && (hidden || !widget.Shown()) ? 0.5 : 1;
                widget.Frame.Arranging(arranging);
                widget.Frame.Present(connected && widget.Loading?.Invoke() == true, connected ? widget.Empty?.Invoke() : null);
                widget.Visible.IsChecked = !hidden;
                Design.SetGlyph(widget.Visible, (Geometry)Design.Shared[hidden ? "Icon.EyeOff" : "Icon.Eye"]);
            }
        }
    }

    sealed class WidgetPage : Page
    {
        public Action Rendered;

        public WidgetPage(PhoneLink link, Feature[] watched) : base(link, watched, "<Grid x:Name='Host'/>")
        {
        }

        public void Host(UIElement content) => Find<Grid>("Host").Children.Add(content);

        public override void Render() => Rendered?.Invoke();
    }
}
