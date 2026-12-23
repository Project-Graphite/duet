using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Duet
{
    sealed class PhoneFace : Page
    {
        const double UsualRatio = 19.5 / 9;
        const double RoomForBoth = 380;
        const double Brightest = 0.42;

        const string Layout = @"
<Border x:Name='Case' CornerRadius='30' BorderThickness='1.5' BorderBrush='{DynamicResource OutlineStrong}' Background='{DynamicResource SurfaceOverlay}' Padding='6'>
  <Grid>
    <Border x:Name='Glass' CornerRadius='24'/>
    <Border x:Name='Shade' CornerRadius='24' Background='#0C0C0E' Opacity='0' IsHitTestVisible='False'/>
    <Button x:Name='ShowButton' Style='{DynamicResource PhoneGlass}'/>
    <DockPanel Margin='10,12' LastChildFill='False' TextElement.Foreground='White'>
      <DockPanel DockPanel.Dock='Top' Height='24' Margin='6,0' LastChildFill='False'>
        <TextBlock x:Name='SmallClock' DockPanel.Dock='Left' FontSize='12' FontWeight='SemiBold' VerticalAlignment='Center' IsHitTestVisible='False'/>
        <TextBlock x:Name='BatteryText' DockPanel.Dock='Right' FontSize='12' FontWeight='SemiBold' VerticalAlignment='Center' Margin='4,0,0,0' IsHitTestVisible='False'/>
        <Viewbox x:Name='SignalGlyph' DockPanel.Dock='Right' Width='15' Height='15' IsHitTestVisible='False'><Path x:Name='SignalPath' Style='{DynamicResource Icon}' Stroke='White'/></Viewbox>
        <ToggleButton x:Name='QuietToggle' DockPanel.Dock='Right' Style='{DynamicResource GlassToggle}' duet:Design.Glyph='{DynamicResource Icon.Moon}' Margin='0,0,4,0' AutomationProperties.Name='Do Not Disturb'/>
      </DockPanel>
      <StackPanel x:Name='Watch' DockPanel.Dock='Top' Margin='0,26,0,0' IsHitTestVisible='False'>
        <TextBlock x:Name='BigClock' FontFamily='Segoe UI Variable Display, Segoe UI' FontWeight='Light' HorizontalAlignment='Center'/>
        <TextBlock x:Name='Today' FontSize='13' HorizontalAlignment='Center'/>
      </StackPanel>
      <Border x:Name='HomeBar' DockPanel.Dock='Bottom' Width='72' Height='4' CornerRadius='2' Background='White' Opacity='0.8' Margin='0,10,0,0' IsHitTestVisible='False'/>
      <Border x:Name='Playing' DockPanel.Dock='Bottom' Padding='10,10,10,4' CornerRadius='16' Background='{DynamicResource Surface}' TextElement.Foreground='{DynamicResource Text}' Visibility='Collapsed'><ContentControl x:Name='Player' Focusable='False'/></Border>
      <TextBlock x:Name='Waiting' DockPanel.Dock='Bottom' FontSize='13' FontWeight='Medium' TextAlignment='Center' TextWrapping='Wrap' Margin='0,0,0,14' IsHitTestVisible='False'/>
    </DockPanel>
  </Grid>
</Border>";

        readonly StatusFeature status;
        readonly BatteryFeature battery;
        readonly MediaFeature media;
        readonly InfoFeature info;
        readonly ScreenFeature screen;
        readonly MediaWidget player;
        readonly DispatcherTimer clock = new DispatcherTimer();
        string painted;

        public PhoneFace(PhoneLink link, Features features) : base(link, features.All, Layout)
        {
            status = features.All.OfType<StatusFeature>().Single();
            battery = features.All.OfType<BatteryFeature>().Single();
            media = features.All.OfType<MediaFeature>().Single();
            info = features.All.OfType<InfoFeature>().Single();
            screen = features.All.OfType<ScreenFeature>().Single();
            Find<ContentControl>("Player").Content = player = new MediaWidget(link, media);
            On("ShowButton", () => screen.MainAction?.Run());
            var quiet = Find<ToggleButton>("QuietToggle");
            quiet.Click += (s, e) => status.Dnd.Set(quiet.IsChecked == true ? "priority" : "off");
            clock.Tick += (s, e) => Tick();
        }

        public double Ratio
        {
            get
            {
                var display = info.Phone != null && info.Phone.TryGetValue("display", out var sent) ? sent as System.Collections.Generic.Dictionary<string, object> : null;
                var width = display?.Int("width", 1, 20000) ?? 0;
                var height = display?.Int("height", 1, 20000) ?? 0;
                return width == 0 || height == 0 ? UsualRatio : Math.Max(1.2, Math.Min(2.4, (double)Math.Max(width, height) / Math.Min(width, height)));
            }
        }

        protected override void Shown()
        {
            player.Attach();
            Tick();
        }

        protected override void Hidden()
        {
            clock.Stop();
            player.Detach();
        }

        void Tick()
        {
            var now = DateTime.Now;
            Text("SmallClock", now.ToString("HH:mm"));
            Text("BigClock", now.ToString("HH:mm"));
            Text("Today", now.ToString("dddd d MMMM"));
            clock.Interval = TimeSpan.FromSeconds(60.5 - now.Second);
            clock.Start();
        }

        public void Fit(double width, double room)
        {
            Width = width;
            Height = Math.Min(room, width * Ratio);
            Find<TextBlock>("BigClock").FontSize = width * 0.24;
            ShowWatch();
        }

        void ShowWatch() => Show("Watch", Height >= RoomForBoth || Find<UIElement>("Playing").Visibility != Visibility.Visible);

        static Color Dimmed(Color color, double most)
        {
            var light = (0.299 * color.R + 0.587 * color.G + 0.114 * color.B) / 255;
            return light <= most ? color : Color.FromRgb((byte)(color.R * most / light), (byte)(color.G * most / light), (byte)(color.B * most / light));
        }

        void Paint()
        {
            var shades = info.Wallpaper ?? new[] { "#4A4A55", "#23232A" };
            var key = string.Join(" ", shades);
            if (painted == key) return;
            painted = key;
            var colors = shades.Select(shade => Dimmed((Color)ColorConverter.ConvertFromString(shade), Brightest)).ToList();
            colors.Add(Dimmed(colors.Last(), 0.08));
            var brush = new RadialGradientBrush { Center = new Point(0.2, 0.08), GradientOrigin = new Point(0.2, 0.08), RadiusX = 1.3, RadiusY = 1.05 };
            for (var index = 0; index < colors.Count; index++) brush.GradientStops.Add(new GradientStop(colors[index], index / (colors.Count - 1.0)));
            brush.Freeze();
            Find<Border>("Glass").Background = brush;
        }

        public override void Render()
        {
            var connected = Link.IsConnected;
            Paint();
            Design.Glide(Find<Border>("Shade"), OpacityProperty, connected ? 0 : 0.62, IsLoaded);
            var level = status.Battery ?? battery.Level;
            Show("BatteryText", connected && level != null);
            Text("BatteryText", level + "%");
            var cellular = status.Network == "cellular";
            Show("SignalGlyph", connected && status.Reported && (cellular || status.Network == "wifi"));
            Find<Path>("SignalPath").SetResourceReference(Path.DataProperty, cellular ? "Icon.Signal" : "Icon.Wifi");
            var quiet = Find<ToggleButton>("QuietToggle");
            quiet.IsChecked = status.Dnd.Value is string mode && mode != "off";
            Show("QuietToggle", connected && status.Included && status.Dnd.Changeable);
            quiet.ToolTip = quiet.IsChecked == true ? "Do Not Disturb is on" : "Turn on Do Not Disturb";
            Show("Playing", connected && media.Included && media.Present);
            ShowWatch();
            var action = connected && screen.Included ? screen.MainAction : null;
            var button = Find<Button>("ShowButton");
            button.IsEnabled = action != null;
            button.Content = action?.Label;
            AutomationProperties.SetName(button, action?.Label ?? "Phone");
            Text("Waiting", screen.State == StreamState.Connecting ? screen.Status : "");
            Show("Waiting", screen.State == StreamState.Connecting);
        }
    }
}
