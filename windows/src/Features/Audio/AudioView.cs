using System;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Duet
{
    sealed class AudioView : Page
    {
        static readonly string Layout = ViewFrame.Xaml("Phone audio on this PC", ViewFrame.Sheet(
            "<StackPanel x:Name='WifiAudioSettings'>"
            + ViewFrame.SettingRow("Wi-Fi playback volume", @"<DockPanel Grid.Column='1' Margin='12,0,0,0' VerticalAlignment='Center'>
                <TextBlock x:Name='PlaybackVolumeValue' DockPanel.Dock='Right' Style='{DynamicResource Caption}' Width='42' TextAlignment='Right'/>
                <Slider x:Name='PlaybackVolume' Style='{DynamicResource Seek}' MinWidth='150' Minimum='0' Maximum='100' IsSnapToTickEnabled='True' TickFrequency='1' SmallChange='1' LargeChange='10' AutomationProperties.Name='Wi-Fi playback volume'/>
              </DockPanel>")
            + "</StackPanel>"
            + ViewFrame.More(ViewFrame.SettingRow("Play audio over", ViewFrame.Segments("AudioOverOptions"), true)
            + "<TextBlock x:Name='AudioNote' Style='{DynamicResource Muted}' Margin='0,0,0,12'/>"
            + "<Border x:Name='CaptureSettings'>" + ViewFrame.SwitchRow("SilenceSwitch", "Silence the phone during Wi-Fi playback", "Duet restores the phone&apos;s media volume when playback stops.", true) + "</Border>")));

        readonly AudioFeature audio;
        readonly DispatcherTimer volumeChange = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        bool syncingVolume;

        public AudioView(PhoneLink link, AudioFeature audio) : base(link, new Feature[] { audio }, Layout)
        {
            this.audio = audio;
            Options("AudioOverOptions", "Play audio over", new[] { Tuple.Create("Automatic", "auto"), Tuple.Create("Bluetooth", "bluetooth"), Tuple.Create("Wi-Fi capture", "wifi"), Tuple.Create("Wi-Fi (scrcpy)", "scrcpy") }, audio.Over);
            Toggle("SilenceSwitch", audio.SilencePhone);
            var volume = Find<Slider>("PlaybackVolume");
            volume.ValueChanged += (_, change) =>
            {
                Text("PlaybackVolumeValue", ((int)change.NewValue) + "%");
                if (syncingVolume) return;
                volumeChange.Stop();
                volumeChange.Start();
            };
            volumeChange.Tick += (_, __) =>
            {
                volumeChange.Stop();
                audio.PlaybackVolume.Set((int)volume.Value);
            };
        }

        public override void Render()
        {
            var on = audio.State == StreamState.On;
            Status(audio.Status, on ? "Positive" : audio.State == StreamState.Connecting ? "Warning" : "TextMuted");
            var bluetoothAvailable = BluetoothAudio.Supported && Link.BluetoothRadio != BluetoothRadio.Missing;
            Allow("AudioOverOptions", 1, bluetoothAvailable);
            var wifi = audio.Via != "bluetooth" && !Link.OverBluetooth && Link.Settings.AudioOver != AudioOver.Bluetooth;
            Show("WifiAudioSettings", wifi);
            Show("CaptureSettings", wifi && Link.Settings.AudioOver != AudioOver.Scrcpy);
            if (!volumeChange.IsEnabled)
            {
                syncingVolume = true;
                Find<Slider>("PlaybackVolume").Value = (int)audio.PlaybackVolume.Value;
                Text("PlaybackVolumeValue", audio.PlaybackVolume.Value + "%");
                syncingVolume = false;
            }
            Text("AudioNote", Link.Settings.AudioOver == AudioOver.Scrcpy
                ? "Plays uncompressed audio without screen sharing. Set up Hands-free extras once over USB."
                : Link.OverBluetooth || Link.Settings.AudioOver == AudioOver.Bluetooth
                ? "Routes media audio to this PC through your Bluetooth pairing."
                : Link.Settings.AudioOver == AudioOver.Auto && bluetoothAvailable
                    ? "Uses paired Bluetooth when available. Wi-Fi playback needs Android approval."
                    : "Plays uncompressed audio and needs Android approval.");
        }
    }
}
