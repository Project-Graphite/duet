using System;
using System.Diagnostics;

namespace Duet
{
    sealed class RingView : Page
    {
        static readonly string Layout = ViewFrame.Xaml("Find &amp; lock", @"
  <Border Style='{DynamicResource Panel}'>
    <DockPanel>
      <Button x:Name='DynamicLockChip' DockPanel.Dock='Right' Style='{DynamicResource Button}' VerticalAlignment='Center' Margin='16,0,0,0' duet:Design.Glyph='{DynamicResource Icon.Lock}' Content='Open Windows settings'/>
      <StackPanel VerticalAlignment='Center'>
        <TextBlock Style='{DynamicResource BodyStrong}' Text='Lock this PC when I walk away' TextWrapping='Wrap'/>
        <TextBlock Style='{DynamicResource Muted}' Margin='0,2,0,0' Text='Windows does it with a Bluetooth-paired phone.'/>
      </StackPanel>
    </DockPanel>
  </Border>");

        public static Action<string> OpenUri { get; set; } = uri => Process.Start(uri);

        readonly RingFeature ring;

        public RingView(PhoneLink link, RingFeature ring) : base(link, new Feature[] { ring }, Layout)
        {
            this.ring = ring;
            On("DynamicLockChip", () => OpenUri("ms-settings:signinoptions-dynamiclock"));
        }

        public override void Render() => Status(ring.Ringing ? ring.Status : null, "Warning");
    }
}
