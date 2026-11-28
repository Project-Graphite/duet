namespace Duet
{
    sealed class RingWidget : Page
    {
        const string Layout = @"
<StackPanel>
  <TextBlock x:Name='RingText' Style='{DynamicResource Headline}'/>
  <TextBlock Style='{DynamicResource Muted}' Text='Stop it here, in the tray, or on the phone.'/>
  <Button x:Name='StopChip' Style='{DynamicResource Chip}' Margin='0,12,0,0' duet:Design.Glyph='{DynamicResource Icon.Locate}' Content='Stop ringing this PC'/>
</StackPanel>";

        public RingWidget(PhoneLink link, RingFeature ring) : base(link, new Feature[] { ring }, Layout)
        {
            On("StopChip", ring.StopRingPc);
        }

        public override void Render() => Text("RingText", Link.Phone?.Name + " is ringing this PC");
    }
}
