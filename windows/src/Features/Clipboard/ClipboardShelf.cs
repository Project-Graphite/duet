namespace Duet
{
    sealed class ClipboardShelf : Page
    {
        const string Layout = @"
<Border Background='{DynamicResource Surface}' CornerRadius='12' Padding='14,12,8,8'>
  <StackPanel>
    <TextBlock x:Name='ClipText' Style='{DynamicResource Body}' MaxHeight='66' Margin='0,0,6,0' TextTrimming='CharacterEllipsis'/>
    <DockPanel Margin='0,4,0,0'>
      <Button x:Name='SendClipButton' DockPanel.Dock='Right' Style='{DynamicResource IconButton}' duet:Design.Glyph='{DynamicResource Icon.Send}' ToolTip='Send this PC&apos;s clipboard to the phone' AutomationProperties.Name='Send clipboard to the phone'/>
      <Button x:Name='CopyClipButton' DockPanel.Dock='Right' Style='{DynamicResource IconButton}' duet:Design.Glyph='{DynamicResource Icon.Copy}' ToolTip='Copy again' AutomationProperties.Name='Copy again'/>
      <TextBlock x:Name='ClipSource' Style='{DynamicResource Muted}' VerticalAlignment='Center' TextTrimming='CharacterEllipsis' TextWrapping='NoWrap'/>
    </DockPanel>
  </StackPanel>
</Border>";

        readonly ClipboardFeature clipboard;

        public ClipboardShelf(PhoneLink link, ClipboardFeature clipboard) : base(link, new Feature[] { clipboard }, Layout)
        {
            this.clipboard = clipboard;
            On("SendClipButton", clipboard.SendClipboard);
            On("CopyClipButton", clipboard.CopyLatest);
        }

        public override void Render()
        {
            var latest = clipboard.Latest;
            Show("ClipText", latest != null);
            Text("ClipText", latest == null ? "" : latest.IsPrivate ? "Hidden, because it was copied as private" : latest.Text ?? "A picture");
            Text("ClipSource", latest == null ? "Nothing copied yet" : (latest.FromPhone ? "From the phone, " : "From this PC, ") + PhoneTimes.Short(latest.Time));
            Show("CopyClipButton", latest?.Text != null && !latest.IsPrivate);
            Show("SendClipButton", Link.IsConnected);
        }
    }
}
