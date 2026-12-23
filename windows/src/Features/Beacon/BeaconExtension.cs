namespace Duet
{
    sealed class BeaconExtension : Page
    {
        const string Layout = @"
<StackPanel Margin='0,12,0,0'>
  <ToggleButton x:Name='BeaconSwitch' Style='{DynamicResource Switch}' Margin='0' Content='Agent sessions on your phone (Beacon)'/>
  <TextBlock Style='{DynamicResource Muted}' Margin='0,8,0,0' TextWrapping='Wrap' Text='Your phone can read your agents&#8217; conversations, answer their requests, and continue or start Claude Code and Codex on this PC.'/>
  <TextBlock x:Name='BeaconState' Style='{DynamicResource Muted}' Margin='0,8,0,0'/>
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
            Text("BeaconState", (reason == "off" ? "Off" : reason == "not-installed" ? "Needs Beacon or Lattice on this PC" : reason == "not-running" ? "Open Beacon or Lattice to see sessions" : reason == "needs-update" ? "This version of Beacon needs a newer Duet" : "Beacon is running")
                + (beacon.Enabled && beacon.Watching ? " · your phone is watching" : ""));
        }
    }
}
