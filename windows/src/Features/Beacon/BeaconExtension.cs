namespace Duet
{
    sealed class BeaconExtension : Page
    {
        const string Layout = @"
<StackPanel Margin='0,12,0,0'>
  <ToggleButton x:Name='BeaconSwitch' Style='{StaticResource ToggleRow}' Margin='0' Content='Claude agents on your phone (Beacon)'/>
  <TextBlock Style='{StaticResource Small}' Margin='0,8,0,0' TextWrapping='Wrap' Text='Your phone can then see what the Claude agents on this PC are doing, approve or deny their requests and send them prompts. That is as powerful as sitting at this PC.'/>
  <TextBlock x:Name='BeaconState' Style='{StaticResource Small}' Margin='0,8,0,0'/>
</StackPanel>";

        readonly BeaconFeature beacon;

        public BeaconExtension(PhoneLink link, BeaconFeature beacon) : base(link, new Feature[] { beacon }, Layout)
        {
            this.beacon = beacon;
            Toggle("BeaconSwitch", beacon.Enabled, beacon.SetEnabled);
        }

        public override void Render()
        {
            var reason = beacon.Reason;
            Text("BeaconState", (reason == "off" ? "Off" : reason == "not-installed" ? "Beacon isn't installed on this PC" : reason == "not-running" ? "Beacon isn't running" : "Beacon is running")
                + (beacon.Enabled && beacon.Watching ? " · your phone is watching" : ""));
        }
    }
}
