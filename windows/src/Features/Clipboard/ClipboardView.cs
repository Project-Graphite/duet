namespace Duet
{
    sealed class ClipboardView : Page
    {
        const string Layout = @"
<StackPanel>
  <TextBlock Style='{StaticResource PageTitle}' Text='Clipboard'/>
  <Border Style='{StaticResource Card}'>
    <StackPanel>
      <ToggleButton x:Name='SyncSwitch' Style='{StaticResource ToggleRow}' Content='Keep both clipboards in sync'/>
      <TextBlock x:Name='SyncNote' Style='{StaticResource Small}'/>
      <Button x:Name='SendButton' Style='{StaticResource Secondary}' Margin='0,16,0,0' Content='Send clipboard now'/>
    </StackPanel>
  </Border>
</StackPanel>";

        readonly ClipboardFeature clipboard;

        public ClipboardView(PhoneLink link, ClipboardFeature clipboard) : base(link, new Feature[] { clipboard }, Layout)
        {
            this.clipboard = clipboard;
            Toggle("SyncSwitch", clipboard.Sync);
            On("SendButton", clipboard.SendClipboard);
        }

        public override void Render()
        {
            Text("SyncNote", Link.Settings.ClipboardSync
                ? "Copies on this PC go to the phone by themselves. Copies on the phone arrive when you copy in the mirror window, open Duet on the phone, or tap Send clipboard in its notification."
                : "Off. Use Send clipboard now on either device.");
            Find<System.Windows.Controls.Button>("SendButton").IsEnabled = Link.IsConnected;
        }
    }
}