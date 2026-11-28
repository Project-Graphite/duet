using System;

namespace Duet
{
    sealed class AudioView : Page
    {
        const string Layout = @"
<StackPanel>
  <DockPanel Margin='0,0,0,16'>
    <ToggleButton x:Name='SettingsButton' DockPanel.Dock='Right' Style='{DynamicResource IconButton}' duet:Design.Glyph='{DynamicResource Icon.Settings}' ToolTip='Audio settings' AutomationProperties.Name='Audio settings'/>
    <TextBlock Style='{DynamicResource Title}' Text='Audio' VerticalAlignment='Center'/>
  </DockPanel>
  <Border Style='{DynamicResource Panel}'>
    <StackPanel>
      <DockPanel>
        <ContentControl x:Name='StateBadge' DockPanel.Dock='Right' Style='{DynamicResource Pill}'/>
        <TextBlock Style='{DynamicResource Headline}' Text='Phone audio'/>
      </DockPanel>
      <TextBlock x:Name='StatusText' Style='{DynamicResource Body}' Margin='0,8,0,0'/>
      <Button x:Name='MainButton' Style='{DynamicResource AccentButton}' Margin='0,16,0,0'/>
    </StackPanel>
  </Border>
  <Border x:Name='SettingsPanel' Style='{DynamicResource Panel}' Visibility='Collapsed'>
    <StackPanel>
      <TextBlock Style='{DynamicResource Headline}' Text='Play audio over'/>
      <Border Style='{DynamicResource SegmentGroup}'><StackPanel x:Name='AudioOverOptions' Orientation='Horizontal'/></Border>
      <TextBlock x:Name='AudioNote' Style='{DynamicResource Muted}' Margin='0,12,0,24'/>
      <ToggleButton x:Name='SilenceSwitch' Style='{DynamicResource Switch}' Margin='0' Content='Silence the phone while the PC plays'
                    Tag='The phone&apos;s media volume goes to zero while audio plays here, and comes back when it stops.'/>
    </StackPanel>
  </Border>
</StackPanel>";

        readonly AudioFeature audio;

        public AudioView(PhoneLink link, AudioFeature audio) : base(link, new Feature[] { audio }, Layout)
        {
            this.audio = audio;
            WireAction("MainButton");
            Options("AudioOverOptions", "Play audio over", new[] { Tuple.Create("Wi-Fi", "wifi"), Tuple.Create("Bluetooth", "bluetooth") }, audio.Over);
            Toggle("SilenceSwitch", audio.SilencePhone);
        }

        public override void Render()
        {
            var on = audio.State == StreamState.On;
            Badge("StateBadge", on ? "On" : audio.State == StreamState.Connecting ? "Starting" : "Off", on ? "Positive" : audio.State == StreamState.Connecting ? "Warning" : "TextMuted");
            Text("StatusText", audio.Status ?? "Connect your phone to play its audio here.");
            ShowAction("MainButton", audio.MainAction);
            Allow("AudioOverOptions", 1, BluetoothAudio.Supported && Link.BluetoothRadio != BluetoothRadio.Missing);
            Text("AudioNote", !BluetoothAudio.Supported ? "Wi-Fi gives uncompressed sound with the lowest delay. Bluetooth audio needs Windows 10 version 2004 or later."
                : Link.BluetoothRadio == BluetoothRadio.Missing ? "Wi-Fi gives uncompressed sound with the lowest delay. Bluetooth isn't available because this PC has no Bluetooth."
                : Link.Settings.AudioOver == AudioOver.Bluetooth ? "Works without Wi-Fi, but the sound is compressed and your earbuds lose the phone's audio while it plays here."
                : "Uncompressed sound with the lowest delay. While your phone is connected over Bluetooth, audio plays over Bluetooth anyway.");
        }
    }
}
