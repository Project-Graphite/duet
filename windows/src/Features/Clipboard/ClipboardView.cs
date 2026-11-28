using System;

namespace Duet
{
    sealed class ClipboardView : Page
    {
        const string Layout = @"
<StackPanel>
  <TextBlock Style='{DynamicResource PageTitle}' Text='Clipboard'/>
  <Border Style='{DynamicResource Panel}'>
    <StackPanel>
      <TextBlock Style='{DynamicResource Headline}' Text='Clipboard sync'/>
      <Border Style='{DynamicResource SegmentGroup}'><StackPanel x:Name='ModeOptions' Orientation='Horizontal'/></Border>
      <TextBlock x:Name='ModeNote' Style='{DynamicResource Muted}' Margin='0,8,0,0'/>
      <Button x:Name='SendButton' Style='{DynamicResource Button}' Margin='0,16,0,0' Content='Send clipboard now'/>
    </StackPanel>
  </Border>
</StackPanel>";

        const string FromPhone = "The phone sends its copies by itself when Duet control is on in Accessibility or Hands-free extras are set up; otherwise when you open Duet or tap Send clipboard.";

        public ClipboardView(PhoneLink link, ClipboardFeature clipboard) : base(link, new Feature[] { clipboard }, Layout)
        {
            Options("ModeOptions", "Clipboard sync", new[] { Tuple.Create("Off", "off"), Tuple.Create("PC to phone", "pcToPhone"), Tuple.Create("Phone to PC", "phoneToPc"), Tuple.Create("Both ways", "both") }, clipboard.Mode);
            On("SendButton", clipboard.SendClipboard);
        }

        public override void Render()
        {
            var mode = Link.Settings.ClipboardMode;
            Text("ModeNote", mode == "both" ? "Copies on this PC go to the phone. " + FromPhone
                : mode == "pcToPhone" ? "Copies on this PC go to the phone."
                : mode == "phoneToPc" ? FromPhone
                : "Nothing syncs by itself. Send clipboard now works either way.");
            Find<System.Windows.Controls.Button>("SendButton").IsEnabled = Link.IsConnected;
        }
    }
}
