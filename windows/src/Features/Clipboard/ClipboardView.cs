using System;

namespace Duet
{
    sealed class ClipboardView : Page
    {
        static readonly string Layout = ViewFrame.Xaml("Clipboard", ViewFrame.Sheet(
            ViewFrame.SettingRow("Keep clipboards in sync", ViewFrame.Segments("ModeOptions"), true)
            + "<TextBlock x:Name='ModeNote' Style='{DynamicResource Muted}' Margin='0,0,0,12'/>"
            + "<Border x:Name='PictureRow' Style='{DynamicResource SettingRow}' BorderThickness='0,1,0,0'><StackPanel><TextBlock Style='{DynamicResource SettingLabel}' Text='Pictures'/><TextBlock Style='{DynamicResource Muted}' Text='" + LinkText.NeedsLocal + "'/></StackPanel></Border>"), "SendButton");

        const string FromPhone = "The phone sends its copies by itself when Duet control is on in Accessibility or Hands-free extras are set up; otherwise when you open Duet or tap Send clipboard.";

        public ClipboardView(PhoneLink link, ClipboardFeature clipboard) : base(link, new Feature[] { clipboard }, Layout)
        {
            Options("ModeOptions", "Clipboard sync", new[] { Tuple.Create("Off", "off"), Tuple.Create("PC to phone", "pcToPhone"), Tuple.Create("Phone to PC", "phoneToPc"), Tuple.Create("Both ways", "both") }, clipboard.Mode);
            Find<System.Windows.Controls.Button>("SendButton").Content = "Send clipboard";
            On("SendButton", clipboard.SendClipboard);
        }

        public override void Render()
        {
            var mode = Link.Settings.ClipboardMode;
            var fromPhone = Link.BankingSafe.Value as bool? == true
                ? "Phone to PC is manual while Safe for banking apps is on: on the phone, select text and choose Copy to PC, or use Send clipboard." : FromPhone;
            Text("ModeNote", mode == "both" ? "Copies on this PC go to the phone. " + fromPhone
                : mode == "pcToPhone" ? "Copies on this PC go to the phone."
                : mode == "phoneToPc" ? fromPhone
                : "Nothing syncs by itself. Send your clipboard to the phone once with the button above.");
            Find<System.Windows.Controls.Button>("SendButton").IsEnabled = Link.IsConnected;
            Show("PictureRow", Link.OverRelay);
        }
    }
}
