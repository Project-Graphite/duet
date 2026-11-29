using System;
using System.Diagnostics;

namespace Duet
{
    sealed class RingView : Page
    {
        static readonly string Layout = ViewFrame.Xaml("Find my device", @"
  <Border x:Name='PcRingingCard' Style='{DynamicResource Panel}'>
    <DockPanel>
      <Button x:Name='StopPcButton' DockPanel.Dock='Right' Style='{DynamicResource AccentButton}' VerticalAlignment='Center' Margin='16,0,0,0' Content='Stop ringing this PC'/>
      <TextBlock Style='{DynamicResource BodyStrong}' Text='Your phone is ringing this PC' VerticalAlignment='Center'/>
    </DockPanel>
  </Border>
  <Border Style='{DynamicResource Panel}'>
    <DockPanel>
      <Button x:Name='DynamicLockChip' DockPanel.Dock='Right' Style='{DynamicResource Button}' VerticalAlignment='Center' Margin='16,0,0,0' duet:Design.Glyph='{DynamicResource Icon.Lock}' Content='Open Windows settings'/>
      <StackPanel VerticalAlignment='Center'>
        <TextBlock Style='{DynamicResource BodyStrong}' Text='Lock this PC when I walk away'/>
        <TextBlock Style='{DynamicResource Muted}' Margin='0,2,0,0' Text='Windows does it with a Bluetooth-paired phone.'/>
      </StackPanel>
    </DockPanel>
  </Border>", "RingButton");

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
            Status(ring.Ringing ? ring.Status : null, "Warning");
            var button = Find<System.Windows.Controls.Button>("RingButton");
            button.Content = ring.Ringing ? "Stop ringing" : "Ring phone";
            button.IsEnabled = Link.IsConnected;
            Show("PcRingingCard", ring.PcRinging);
        }
    }
}
