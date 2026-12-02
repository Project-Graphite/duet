using System;

namespace Duet
{
    sealed class AudioView : Page
    {
        static readonly string Layout = ViewFrame.Xaml("Phone audio on this PC", ViewFrame.Sheet(
            ViewFrame.SettingRow("Play audio over", ViewFrame.Segments("AudioOverOptions"), true)
            + "<TextBlock x:Name='AudioNote' Style='{DynamicResource Muted}' Margin='0,0,0,12'/>"
            + "<Border x:Name='WifiAudioSettings' BorderThickness='0,1,0,0' BorderBrush='{DynamicResource Outline}'>"
            + ViewFrame.SwitchRow("SilenceSwitch", "Silence the phone during Wi-Fi playback", "Duet restores the phone&apos;s media volume when playback stops.", true)
            + "</Border>"));

        readonly AudioFeature audio;

        public AudioView(PhoneLink link, AudioFeature audio) : base(link, new Feature[] { audio }, Layout)
        {
            this.audio = audio;
            Options("AudioOverOptions", "Play audio over", new[] { Tuple.Create("Automatic", "auto"), Tuple.Create("Bluetooth", "bluetooth"), Tuple.Create("Wi-Fi", "wifi") }, audio.Over);
            Toggle("SilenceSwitch", audio.SilencePhone);
        }

        public override void Render()
        {
            var on = audio.State == StreamState.On;
            Status(audio.Status, on ? "Positive" : audio.State == StreamState.Connecting ? "Warning" : "TextMuted");
            var bluetoothAvailable = BluetoothAudio.Supported && Link.BluetoothRadio != BluetoothRadio.Missing;
            Allow("AudioOverOptions", 1, bluetoothAvailable);
            Show("WifiAudioSettings", audio.Via != "bluetooth" && !Link.OverBluetooth && Link.Settings.AudioOver != AudioOver.Bluetooth);
            Text("AudioNote", Link.OverBluetooth || Link.Settings.AudioOver == AudioOver.Bluetooth
                ? "Routes media audio to this PC through your Bluetooth pairing."
                : Link.Settings.AudioOver == AudioOver.Auto && bluetoothAvailable
                    ? "Uses paired Bluetooth when available. Wi-Fi playback needs Android approval."
                    : "Plays uncompressed audio and needs Android approval.");
        }
    }
}
