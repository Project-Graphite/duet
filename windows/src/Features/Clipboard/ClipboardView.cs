using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Duet
{
    sealed class ClipboardView : Page
    {
        static readonly string Layout = ViewFrame.Xaml("Clipboard", @"
  <Border Style='{DynamicResource SettingsSheet}'>
    <StackPanel Margin='0,12'>
      <TextBlock Style='{DynamicResource SettingLabel}' Text='Clipboard sync'/>
      <Border Style='{DynamicResource SegmentGroup}' HorizontalAlignment='Stretch' Margin='0,10,0,0'><duet:SegmentGrid x:Name='ModeOptions'/></Border>
      <TextBlock x:Name='ModeNote' Style='{DynamicResource Muted}' Margin='0,10,0,0'/>
    </StackPanel>
  </Border>
  <Border x:Name='RecentSheet' Style='{DynamicResource SettingsSheet}'>
    <StackPanel Margin='0,12'>
      <DockPanel>
        <Button x:Name='ClearRecentButton' DockPanel.Dock='Right' Style='{DynamicResource SubtleButton}' Content='Clear' AutomationProperties.Name='Clear recent text'/>
        <TextBlock Style='{DynamicResource SettingLabel}' Text='Recent text' VerticalAlignment='Center'/>
      </DockPanel>
      <StackPanel x:Name='RecentRows' Margin='0,8,0,0'/>
      <TextBlock Style='{DynamicResource Muted}' Margin='0,8,0,0' Text='Click a row to copy it again. The list is not saved, and private text never appears in it.'/>
    </StackPanel>
  </Border>", "SendButton");

        const string FromPhone = "The phone sends its copies by itself when Duet control is on in Accessibility or Hands-free extras are set up; otherwise when you open Duet or tap Send clipboard.";

        readonly ClipboardFeature clipboard;

        public ClipboardView(PhoneLink link, ClipboardFeature clipboard) : base(link, new Feature[] { clipboard }, Layout)
        {
            this.clipboard = clipboard;
            Options("ModeOptions", "Clipboard sync", new[] { Tuple.Create("Off", "off"), Tuple.Create("PC to phone", "pcToPhone"), Tuple.Create("Phone to PC", "phoneToPc"), Tuple.Create("Both ways", "both") }, clipboard.Mode);
            Find<Button>("SendButton").Content = "Send clipboard";
            On("SendButton", clipboard.SendClipboard);
            On("ClearRecentButton", clipboard.ClearRecent);
        }

        Button Row(Clip clip)
        {
            var source = new TextBlock { Text = (clip.FromPhone ? "Phone, " : "This PC, ") + PhoneTimes.Short(clip.Time), Style = Look("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            DockPanel.SetDock(source, Dock.Right);
            var line = string.Join(" ", clip.Text.Substring(0, Math.Min(clip.Text.Length, 200)).Split(new[] { '\r', '\n', '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries));
            var row = new Button
            {
                Style = Look("RowButton"),
                Tag = clip,
                ToolTip = "Copy again",
                Content = new DockPanel { Children = { source, new TextBlock { Text = line, Style = Look("Body"), TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap, VerticalAlignment = VerticalAlignment.Center } } },
            };
            AutomationProperties.SetName(row, "Copy again: " + line);
            row.Click += (s, e) => clipboard.Copy(clip);
            return row;
        }

        void RenderRecent()
        {
            Show("RecentSheet", clipboard.Recent.Count > 0);
            var rows = Find<Panel>("RecentRows").Children;
            if (rows.Cast<Button>().Select(row => row.Tag).SequenceEqual(clipboard.Recent)) return;
            rows.Clear();
            foreach (var clip in clipboard.Recent) rows.Add(Row(clip));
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
            Find<Button>("SendButton").IsEnabled = Link.IsConnected;
            RenderRecent();
        }
    }
}
