using System;
using System.Diagnostics;

namespace Duet
{
    sealed class RingView : Page
    {
        const string Layout = @"
<StackPanel>
  <TextBlock Style='{DynamicResource PageTitle}' Text='Find my device'/>
  <Border Style='{DynamicResource Panel}'>
    <StackPanel>
      <TextBlock x:Name='RingState' Style='{DynamicResource Headline}'/>
      <WrapPanel Margin='0,16,0,0'>
        <Button x:Name='RingButton' Style='{DynamicResource AccentButton}' Margin='0,0,8,0'/>
        <Button x:Name='StopPcButton' Style='{DynamicResource Button}' Content='Stop ringing this PC'/>
      </WrapPanel>
    </StackPanel>
  </Border>
  <WrapPanel Margin='4,0,0,0'>
    <Button x:Name='DynamicLockChip' Style='{DynamicResource Chip}' duet:Design.Glyph='{DynamicResource Icon.Lock}' Content='Lock this PC when I walk away'/>
  </WrapPanel>
  <TextBlock Style='{DynamicResource Muted}' Margin='4,0,0,0' Text='Windows does it with a Bluetooth-paired phone.'/>
</StackPanel>";

        public static Action<string> OpenUri { get; set; } = uri => Process.Start(uri);

        readonly RingFeature ring;

        public RingView(PhoneLink link, RingFeature ring) : base(link, new Feature[] { ring }, Layout)
        {
            this.ring = ring;
            On("DynamicLockChip", () => OpenUri("ms-settings:signinoptions-dynamiclock"));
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
