using System;
using System.Diagnostics;

namespace Duet
{
    sealed class RingView : Page
    {
        static readonly string Layout = ViewFrame.Xaml("Find my device", @"
  <Border Style='{DynamicResource Panel}'>
    <StackPanel>
      " + ViewFrame.StatusLine + @"
      <Button x:Name='StopPcButton' Style='{DynamicResource Button}' Margin='0,16,0,0' Content='Stop ringing this PC'/>
    </StackPanel>
  </Border>
  <Button x:Name='DynamicLockChip' Style='{DynamicResource Chip}' HorizontalAlignment='Left' duet:Design.Glyph='{DynamicResource Icon.Lock}' Content='Lock this PC when I walk away'/>
  <TextBlock Style='{DynamicResource Muted}' Text='Windows does it with a Bluetooth-paired phone.'/>", "RingButton");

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
            Status(ring.Status ?? LinkText.State(Link), ring.Ringing || ring.PcRinging ? "Warning" : "TextMuted");
            var button = Find<System.Windows.Controls.Button>("RingButton");
            button.Content = ring.Ringing ? "Stop ringing" : "Ring phone";
            button.IsEnabled = Link.IsConnected;
            Show("StopPcButton", ring.PcRinging);
        }
    }
}
