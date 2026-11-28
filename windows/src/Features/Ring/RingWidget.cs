namespace Duet
{
    sealed class RingWidget : Page
    {
        const string Layout = @"
<StackPanel>
  <TextBlock x:Name='RingText' Style='{DynamicResource BodyStrong}'/>
  <Button x:Name='StopChip' Style='{DynamicResource Chip}' HorizontalAlignment='Left' Margin='0,12,0,0' duet:Design.Glyph='{DynamicResource Icon.Locate}' Content='Stop ringing'/>
</StackPanel>";

        public RingWidget(PhoneLink link, RingFeature ring) : base(link, new Feature[] { ring }, Layout)
        {
            On("StopChip", ring.StopRingPc);
        }

        public override void Render() => Text("RingText", Link.Phone?.Name + " is ringing this PC");
    }
}
