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
        public List<string> HandsFreeCardDismissed = new List<string>();
    }

    sealed class OverviewPage : Page
    {
        const string Layout = @"
<duet:PageColumn>
  <DockPanel Height='40' Margin='0,0,0,20'>
    <ToggleButton x:Name='ArrangeButton' DockPanel.Dock='Right' Style='{DynamicResource IconTile}' duet:Design.Glyph='{DynamicResource Icon.Edit}' ToolTip='Arrange Home' AutomationProperties.Name='Arrange'/>
    <TextBlock Style='{DynamicResource Title}' Text='Home' VerticalAlignment='Center'/>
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
  <Border x:Name='HandsFreeCard' Style='{DynamicResource Panel}' Visibility='Collapsed'>
    <DockPanel>
      <StackPanel DockPanel.Dock='Right' Orientation='Horizontal' VerticalAlignment='Center' Margin='16,0,0,0'>
        <Button x:Name='HandsFreeSetUp' Style='{DynamicResource AccentButton}' Content='Set up'/>
        <Button x:Name='HandsFreeDismiss' Style='{DynamicResource SubtleButton}' Margin='8,0,0,0' Content='Dismiss'/>
      </StackPanel>
      <StackPanel VerticalAlignment='Center'>
        <TextBlock Style='{DynamicResource Headline}' Text='Set up hands-free'/>
        <TextBlock Style='{DynamicResource Muted}' Margin='0,2,0,0' Text='Your phone is on a USB cable. One setup lets Duet share the screen and take control without a tap on the phone.'/>
      </StackPanel>
    </DockPanel>
  </Border>
  <ContentControl x:Name='ActionBar' Margin='0,0,0,12' Focusable='False'/>
  <TextBlock x:Name='ArrangeHint' Style='{DynamicResource Muted}' Margin='0,0,0,12' Visibility='Collapsed' Text='Drag widgets or use the arrows. The resize button cycles small, wide, tall and large. The eye shows or hides one.'/>
  <duet:DashboardPanel x:Name='Widgets'/>
</duet:PageColumn>";

        static readonly string[] Sizes = { "small", "wide", "tall", "large" };

        sealed class Widget
        {
            public string Id;
            public Feature Feature;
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
        readonly SetupFeature setup;
        readonly Action openSetup;
        bool arranging;
        bool watchingUsb;

        public OverviewPage(PhoneLink link, Feature[] features, Func<Feature, bool> hasPage, Action<Feature> open) : base(link, features, Layout)
        {
            settings = link.Settings;
            if (settings.DashboardOrder == null) settings.DashboardOrder = new List<string>();
            if (settings.DashboardHidden == null) settings.DashboardHidden = new List<string>();
            if (settings.DashboardSizes == null) settings.DashboardSizes = new Dictionary<string, string>();
            if (settings.HandsFreeCardDismissed == null) settings.HandsFreeCardDismissed = new List<string>();
            setup = features.OfType<SetupFeature>().FirstOrDefault();
            if (setup != null && hasPage(setup)) openSetup = () => open(setup);
            On("HandsFreeSetUp", () => openSetup());
            On("HandsFreeDismiss", () =>
            {
                settings.HandsFreeCardDismissed.Add(link.Phone.Id);
                settings.Save();
                Refresh();
            });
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
                widgets.Add(Build(new Widget { Id = feature.Id, Feature = feature, Title = feature.WidgetTitle, DefaultSize = feature.WidgetSize, Shown = () => feature.WidgetShown, Loading = () => feature.WidgetLoading, Empty = () => feature.WidgetEmpty, Body = body }, feature.Glyph, opener));
            }
            var actions = new ActionRow(Look("Chip"));
            Find<ContentControl>("ActionBar").Content = actions;
            foreach (var feature in features.Where(feature => feature.Title != null))
            {
                var chip = new Button { Style = Look("Chip"), Margin = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };
                Design.SetGlyph(chip, (Geometry)Design.Shared["Icon." + feature.Glyph]);
                chip.Click += (s, e) => (feature.MainAction ?? feature.Quick)?.Run();
                actions.Add(chip);
                quick.Add(Tuple.Create(feature, chip));
            }
            Order();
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
            Design.SetGlyph(resize, (Geometry)Design.Shared["Icon.Resize"]);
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

        void WatchUsb(bool watching)
        {
            if (watchingUsb == watching) return;
            watchingUsb = watching;
            setup.WatchUsb(watching);
        }

        protected override void Hidden()
        {
            if (setup != null) WatchUsb(false);
            foreach (var widget in widgets) widget.Body.Detach();
        }

        public override void Render()
        {
            var connected = Link.IsConnected;
            var reinstalled = Link.PhoneReinstalled && !connected;
            Show("LinkCard", !connected || Link.OverBluetooth || Link.OverAway);
            Show("ConnectButton", Link.State == LinkState.Disconnected && !reinstalled);
            Show("PairAgainButton", reinstalled);
            Show("ActionBar", connected);
            var handsFree = openSetup != null && setup.Included && connected && !Link.OverAway && Link.Grants?.Complete == false && !settings.HandsFreeCardDismissed.Contains(Link.Phone.Id);
            if (openSetup != null) WatchUsb(handsFree);
            Show("HandsFreeCard", handsFree && (setup.Usb == UsbState.NeedsAllow || setup.Usb == UsbState.Ready));
            Show("ArrangeHint", arranging);
            var accented = false;
            foreach (var item in quick)
            {
                var action = item.Item1.Included ? item.Item1.MainAction ?? item.Item1.Quick : null;
                item.Item2.Style = Look(action != null && !accented ? "AccentButton" : "Chip");
                accented |= action != null;
                item.Item2.Content = action?.Label;
                item.Item2.Visibility = action == null ? Visibility.Collapsed : Visibility.Visible;
                AutomationProperties.SetName(item.Item2, action?.Label ?? "");
            }
            Text("LinkTitle", LinkText.State(Link));
            Text("LinkText", LinkText.Detail(Link) ?? "");
            foreach (var widget in widgets)
            {
                var hidden = settings.DashboardHidden.Contains(widget.Id);
                Design.Reveal(widget.Frame, widget.Feature.Included && (arranging || (!hidden && widget.Shown())));
                widget.Frame.Opacity = arranging && (hidden || !widget.Shown()) ? 0.5 : 1;
                widget.Frame.Arranging(arranging);
                widget.Frame.Present(connected && widget.Loading?.Invoke() == true, connected ? widget.Empty?.Invoke() : null);
                widget.Visible.IsChecked = !hidden;
                Design.SetGlyph(widget.Visible, (Geometry)Design.Shared[hidden ? "Icon.EyeOff" : "Icon.Eye"]);
            }
        }
    }
}
