namespace Duet
{
    sealed class RingView : Page
    {
        const string Layout = @"
<StackPanel>
  <TextBlock Style='{StaticResource PageTitle}' Text='Find my device'/>
  <Border Style='{StaticResource Card}'>
    <StackPanel>
      <TextBlock x:Name='RingState' Style='{StaticResource CardTitle}'/>
      <WrapPanel Margin='0,16,0,0'>
        <Button x:Name='RingButton' Style='{StaticResource Primary}' Margin='0,0,8,0'/>
        <Button x:Name='StopPcButton' Style='{StaticResource Secondary}' Content='Stop ringing this PC'/>
      </WrapPanel>
    </StackPanel>
  </Border>
</StackPanel>";

        readonly RingFeature ring;

        public RingView(PhoneLink link, RingFeature ring) : base(link, new Feature[] { ring }, Layout)
        {
            this.ring = ring;
            On("RingButton", ring.Ring);
            On("StopPcButton", ring.StopRingPc);
        }

        public override void Render()
        {
            Text("RingState", ring.Status ?? LinkText.State(Link));
            var button = Find<System.Windows.Controls.Button>("RingButton");
            button.Content = ring.Ringing ? "Stop ringing" : "Ring phone";
            button.IsEnabled = Link.IsConnected;
            Show("StopPcButton", ring.PcRinging);
        }
    }
}
