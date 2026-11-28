using System;

namespace Duet
{
    sealed class StatusWidget : Page
    {
        const string Layout = @"
<WrapPanel>
  <StackPanel x:Name='Facts' Margin='0,0,32,8'>
    <WrapPanel x:Name='Stats'>
      <StackPanel x:Name='BatteryStat' Margin='0,0,28,8'>
        <StackPanel Orientation='Horizontal'><Path Style='{DynamicResource Icon}' Data='{DynamicResource Icon.Battery}'/><TextBlock Style='{DynamicResource Muted}' Margin='6,0,0,0' VerticalAlignment='Center' Text='Battery'/></StackPanel>
        <TextBlock x:Name='BatteryText' Style='{DynamicResource Title}' Margin='0,6,0,0'/>
        <TextBlock x:Name='BatteryNote' Style='{DynamicResource Muted}'/>
      </StackPanel>
      <StackPanel x:Name='NetworkStat' Margin='0,0,28,8'>
        <StackPanel Orientation='Horizontal'><Path x:Name='NetworkGlyph' Style='{DynamicResource Icon}' Data='{DynamicResource Icon.Wifi}'/><TextBlock x:Name='NetworkLabel' Style='{DynamicResource Muted}' Margin='6,0,0,0' VerticalAlignment='Center'/></StackPanel>
        <TextBlock x:Name='NetworkText' Style='{DynamicResource Title}' Margin='0,6,0,0'/>
      </StackPanel>
      <StackPanel x:Name='BluetoothStat' Margin='0,0,0,8'>
        <StackPanel Orientation='Horizontal'><Path Style='{DynamicResource Icon}' Data='{DynamicResource Icon.Bluetooth}'/><TextBlock Style='{DynamicResource Muted}' Margin='6,0,0,0' VerticalAlignment='Center' Text='Bluetooth'/></StackPanel>
        <TextBlock x:Name='BluetoothText' Style='{DynamicResource Title}' Margin='0,6,0,0'/>
      </StackPanel>
    </WrapPanel>
    <WrapPanel x:Name='StatsSkeleton' Visibility='Collapsed'>
      <StackPanel Margin='0,0,28,8'><Border Style='{DynamicResource Skeleton}' Width='72' Height='12'/><Border Style='{DynamicResource Skeleton}' Width='64' Height='28'/></StackPanel>
      <StackPanel Margin='0,0,28,8'><Border Style='{DynamicResource Skeleton}' Width='72' Height='12'/><Border Style='{DynamicResource Skeleton}' Width='84' Height='28'/></StackPanel>
      <StackPanel Margin='0,0,0,8'><Border Style='{DynamicResource Skeleton}' Width='72' Height='12'/><Border Style='{DynamicResource Skeleton}' Width='48' Height='28'/></StackPanel>
    </WrapPanel>
  </StackPanel>
  <StackPanel Margin='0,0,0,8'>
    <TextBlock Style='{DynamicResource Muted}' Text='Do not disturb'/>
    <Border Style='{DynamicResource SegmentGroup}'><StackPanel x:Name='DndOptions' Orientation='Horizontal'/></Border>
  </StackPanel>
</WrapPanel>";

        readonly StatusFeature status;

        public StatusWidget(PhoneLink link, StatusFeature status) : base(link, new Feature[] { status }, Layout)
        {
            this.status = status;
            Options("DndOptions", "Do not disturb", new[] { Tuple.Create("Off", "off"), Tuple.Create("Priority", "priority"), Tuple.Create("Alarms", "alarms"), Tuple.Create("Silent", "silent") }, status.Dnd);
        }

        static string Bars(int level) => new string('▮', level) + new string('▯', 4 - level);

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
