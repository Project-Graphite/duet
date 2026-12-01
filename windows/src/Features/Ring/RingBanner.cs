using System.Windows;

namespace Duet
{
    sealed class RingBanner : Page
    {
        static readonly string Layout = @"
<Border Style='{DynamicResource Callout}'>
  <DockPanel>
    <Button x:Name='StopPcButton' DockPanel.Dock='Right' Style='{DynamicResource Button}' VerticalAlignment='Center' Margin='16,0,0,0' Content='Stop ringing this PC'/>
    <TextBlock Style='{DynamicResource BodyStrong}' Text='Your phone is ringing this PC' VerticalAlignment='Center' TextWrapping='Wrap'/>
  </DockPanel>
</Border>";

        readonly RingFeature ring;

        public RingBanner(PhoneLink link, RingFeature ring) : base(link, new Feature[] { ring }, Layout)
        {
            this.ring = ring;
            On("StopPcButton", ring.StopRingPc);
        }

        public override void Render() => Visibility = ring.PcRinging ? Visibility.Visible : Visibility.Collapsed;
    }
}
