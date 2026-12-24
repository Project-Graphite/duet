namespace Duet
{
    sealed class BeaconExtension : Page
    {
        const string Layout = @"
<Border Style='{DynamicResource SettingRow}'>
  <StackPanel>
    <ToggleButton x:Name='BeaconSwitch' Style='{DynamicResource Switch}' Margin='0' Content='Agents on your phone' Tag='Read, answer, continue and start your coding agents from the phone.'/>
    <TextBlock x:Name='BeaconState' Style='{DynamicResource Muted}' Margin='0,4,0,0'/>
  </StackPanel>
</Border>";

        readonly BeaconFeature beacon;

        public BeaconExtension(PhoneLink link, BeaconFeature beacon) : base(link, new Feature[] { beacon }, Layout)
        {
            this.beacon = beacon;
            Toggle("BeaconSwitch", beacon.Enabled, beacon.SetEnabled);
        }

        public override void Render()
        {
            var reason = beacon.Reason;
            Show("BeaconState", reason != "off");
            Text("BeaconState", (reason == "not-installed" ? "Needs Beacon or Lattice on this PC" : reason == "not-running" ? "Open Beacon or Lattice to see sessions" : reason == "needs-update" ? "This version of Beacon needs a newer Duet" : "Beacon is running")
                + (!beacon.Enabled ? "" : beacon.WithLattice ? " with Lattice" : beacon.LatticeNeedsNewerDuet ? ". This version of Lattice needs a newer Duet" : "")
                + (beacon.Enabled && beacon.Watching ? " · your phone is watching" : ""));
        }
    }
}
