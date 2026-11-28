using System;

namespace Duet
{
    sealed class AudioView : Page
    {
        static readonly string Layout = ViewFrame.Xaml("Audio", @"
  <Border Style='{DynamicResource Panel}'>
    <DockPanel>
      <ContentControl x:Name='StateBadge' DockPanel.Dock='Right' Style='{DynamicResource Pill}' Margin='12,0,0,0'/>
      <TextBlock x:Name='StatusText' Style='{DynamicResource Body}' VerticalAlignment='Center'/>
    </DockPanel>
  </Border>", "MainButton", ViewFrame.SettingRow("Play audio over", ViewFrame.Segments("AudioOverOptions"), true)
            + "<TextBlock x:Name='AudioNote' Style='{DynamicResource Muted}' Margin='0,0,0,12'/>"
            + "<Border Style='{DynamicResource SettingRow}' BorderThickness='0,1,0,0'><ToggleButton x:Name='SilenceSwitch' Style='{DynamicResource Switch}' Margin='0' Content='Silence the phone while the PC plays' Tag='The phone&apos;s media volume goes to zero while audio plays here, and comes back when it stops.'/></Border>", "Audio settings");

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
