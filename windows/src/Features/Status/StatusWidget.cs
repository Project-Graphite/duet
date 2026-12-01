using System;

namespace Duet
{
    sealed class StatusWidget : Page
    {
        const string Layout = @"
<StackPanel>
  <StackPanel x:Name='Facts' Margin='0,0,0,16' MinHeight='60'>
    <UniformGrid x:Name='Stats' Rows='1'>
      <StackPanel x:Name='BatteryStat'>
        <StackPanel Orientation='Horizontal'><Path Style='{DynamicResource Icon}' Data='{DynamicResource Icon.Battery}'/><TextBlock Style='{DynamicResource Muted}' Margin='6,0,0,0' VerticalAlignment='Center' Text='Battery'/></StackPanel>
        <TextBlock x:Name='BatteryText' Style='{DynamicResource Title}' Margin='0,6,0,0'/>
        <TextBlock x:Name='BatteryNote' Style='{DynamicResource Muted}'/>
      </StackPanel>
      <StackPanel x:Name='NetworkStat'>
        <StackPanel Orientation='Horizontal'><Path x:Name='NetworkGlyph' Style='{DynamicResource Icon}' Data='{DynamicResource Icon.Wifi}'/><TextBlock x:Name='NetworkLabel' Style='{DynamicResource Muted}' Margin='6,0,0,0' VerticalAlignment='Center'/></StackPanel>
        <TextBlock x:Name='NetworkText' Style='{DynamicResource Title}' Margin='0,6,0,0'/>
      </StackPanel>
      <StackPanel x:Name='BluetoothStat'>
        <StackPanel Orientation='Horizontal'><Path Style='{DynamicResource Icon}' Data='{DynamicResource Icon.Bluetooth}'/><TextBlock Style='{DynamicResource Muted}' Margin='6,0,0,0' VerticalAlignment='Center' Text='Bluetooth'/></StackPanel>
        <TextBlock x:Name='BluetoothText' Style='{DynamicResource Title}' Margin='0,6,0,0'/>
      </StackPanel>
    </UniformGrid>
    <UniformGrid x:Name='StatsSkeleton' Rows='1' Visibility='Collapsed'>
      <StackPanel><Border Style='{DynamicResource Skeleton}' Width='72' Height='12' HorizontalAlignment='Left'/><Border Style='{DynamicResource Skeleton}' Width='64' Height='28' HorizontalAlignment='Left'/></StackPanel>
      <StackPanel><Border Style='{DynamicResource Skeleton}' Width='72' Height='12' HorizontalAlignment='Left'/><Border Style='{DynamicResource Skeleton}' Width='84' Height='28' HorizontalAlignment='Left'/></StackPanel>
      <StackPanel><Border Style='{DynamicResource Skeleton}' Width='72' Height='12' HorizontalAlignment='Left'/><Border Style='{DynamicResource Skeleton}' Width='48' Height='28' HorizontalAlignment='Left'/></StackPanel>
    </UniformGrid>
  </StackPanel>
  <DockPanel>
    <Border DockPanel.Dock='Right' Style='{DynamicResource SegmentGroup}' Margin='12,0,0,0' HorizontalAlignment='Right' VerticalAlignment='Center'><UniformGrid x:Name='DndOptions' Rows='1'/></Border>
    <TextBlock Style='{DynamicResource SettingLabel}' Text='Do Not Disturb'/>
  </DockPanel>
</StackPanel>";
        readonly StatusFeature status;

        public StatusWidget(PhoneLink link, StatusFeature status) : base(link, new Feature[] { status }, Layout)
        {
            this.status = status;
            Options("DndOptions", "Do Not Disturb", new[] { Tuple.Create("Off", "off"), Tuple.Create("Priority", "priority"), Tuple.Create("Alarms", "alarms"), Tuple.Create("Silent", "silent") }, status.Dnd);
        }

        static string Bars(int level) => new[] { "None", "Weak", "Fair", "Good", "Strong" }[level];

        public override void Render()
        {
            var reported = Link.IsConnected && status.Reported;
            var network = reported && status.Network != null;
            Show("StatsSkeleton", status.AwaitingStatus);
            Show("Stats", reported);
            Show("Facts", status.AwaitingStatus || reported);
            Show("BatteryStat", reported && status.Battery != null);
            Show("NetworkStat", network);
            Show("BluetoothStat", reported);
            Text("BatteryText", status.Battery + "%");
            Text("BatteryNote", status.Charging ? "Charging" : "");
            Show("BatteryNote", status.Charging);
            var cellular = network && status.Network == "cellular";
            Text("NetworkLabel", cellular ? "Mobile data" : "Wi-Fi");
            Find<System.Windows.Shapes.Path>("NetworkGlyph").SetResourceReference(System.Windows.Shapes.Path.DataProperty, cellular ? "Icon.Signal" : "Icon.Wifi");
            Text("NetworkText", status.Network == "wifi" ? Bars(status.Wifi) : cellular ? Bars(status.Signal) : "None");
            Text("BluetoothText", status.Bluetooth ? "On" : "Off");
        }
    }
}
