using System;

namespace Duet
{
    sealed class StatusWidget : Page
    {
        const string Layout = @"
<DockPanel>
  <Button x:Name='ScreenButton' DockPanel.Dock='Bottom' Style='{DynamicResource AccentButton}' HorizontalAlignment='Stretch' Margin='0,14,0,0' duet:Design.Glyph='{DynamicResource Icon.Screen}' Content='Show screen'/>
  <Grid>
    <Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition/></Grid.ColumnDefinitions>
    <Border Width='96' Height='168' CornerRadius='20' Background='{DynamicResource AccentSoft}' BorderBrush='{DynamicResource Accent}' BorderThickness='2' VerticalAlignment='Top'>
      <Grid>
        <Border Width='28' Height='4' CornerRadius='2' Background='{DynamicResource Accent}' VerticalAlignment='Top' Margin='0,10,0,0'/>
        <Path Style='{DynamicResource Icon}' Data='{DynamicResource Icon.Phone}' Stroke='{DynamicResource Accent}' HorizontalAlignment='Center' VerticalAlignment='Center'>
          <Path.LayoutTransform><ScaleTransform ScaleX='1.6' ScaleY='1.6'/></Path.LayoutTransform>
        </Path>
      </Grid>
    </Border>
    <StackPanel Grid.Column='1' Margin='20,0,0,0'>
      <TextBlock x:Name='HeroName' Style='{DynamicResource Title}' TextTrimming='CharacterEllipsis' TextWrapping='NoWrap'/>
      <ContentControl x:Name='HeroState' Style='{DynamicResource Pill}' Margin='0,8,0,0'/>
      <WrapPanel Margin='0,16,0,0'>
        <StackPanel Orientation='Horizontal' Margin='0,0,18,8'><Path Style='{DynamicResource Icon}' Data='{DynamicResource Icon.Battery}'/><TextBlock x:Name='BatteryText' Style='{DynamicResource Label}' Margin='6,0,0,0' VerticalAlignment='Center'/></StackPanel>
        <StackPanel Orientation='Horizontal' Margin='0,0,18,8'><Path Style='{DynamicResource Icon}' Data='{DynamicResource Icon.Wifi}'/><TextBlock x:Name='WifiText' Style='{DynamicResource Label}' Margin='6,0,0,0' VerticalAlignment='Center'/></StackPanel>
        <StackPanel Orientation='Horizontal' Margin='0,0,18,8'><Path Style='{DynamicResource Icon}' Data='{DynamicResource Icon.Bluetooth}'/><TextBlock x:Name='BluetoothText' Style='{DynamicResource Label}' Margin='6,0,0,0' VerticalAlignment='Center'/></StackPanel>
      </WrapPanel>
      <TextBlock Style='{DynamicResource Label}' Foreground='{DynamicResource TextMuted}' Margin='0,10,0,0' Text='Do not disturb'/>
      <Border Style='{DynamicResource SegmentGroup}'><StackPanel x:Name='DndOptions' Orientation='Horizontal'/></Border>
    </StackPanel>
  </Grid>
</DockPanel>";

        readonly StatusFeature status;

        public StatusWidget(PhoneLink link, StatusFeature status) : base(link, new Feature[] { status }, Layout)
        {
            this.status = status;
            On("ScreenButton", () => link.QuickOf("Screen")?.Run());
            Options("DndOptions", "Do not disturb", new[] { Tuple.Create("Off", "off"), Tuple.Create("Priority", "priority"), Tuple.Create("Alarms", "alarms"), Tuple.Create("Silent", "silent") }, status.Dnd);
        }

        static string Bars(int level) => new string('▮', level) + new string('▯', 4 - level);

        public override void Render()
        {
            Text("HeroName", Link.Phone?.Name ?? "Your phone");
            Badge("HeroState", LinkText.State(Link), LinkText.Tone(Link));
            var known = Link.IsConnected && status.Network != null;
            Text("BatteryText", status.Battery is int battery ? battery + "%" + (status.Charging ? " charging" : "") : "Battery");
            Text("WifiText", !known ? "Wi-Fi" : status.Network == "wifi" ? "Wi-Fi " + Bars(status.Wifi) : status.Network == "cellular" ? "Mobile " + Bars(status.Signal) : "No network");
            Text("BluetoothText", !known ? "Bluetooth" : status.Bluetooth ? "Bluetooth on" : "Bluetooth off");
            Find<System.Windows.Controls.Button>("ScreenButton").IsEnabled = Link.IsConnected && !Link.OverBluetooth;
        }
    }
}
