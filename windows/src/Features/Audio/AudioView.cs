using System;

namespace Duet
{
    sealed class AudioView : Page
    {
        const string Layout = @"
<StackPanel>
  <TextBlock Style='{StaticResource PageTitle}' Text='Audio'/>
  <TextBlock Style='{StaticResource Lead}' Text='Hear what your phone plays through this PC&apos;s speakers or headphones.'/>
  <Border Style='{StaticResource Card}'>
    <StackPanel>
      <DockPanel>
        <ContentControl x:Name='StateBadge' DockPanel.Dock='Right' Style='{StaticResource Badge}'/>
        <TextBlock Style='{StaticResource CardTitle}' Text='Phone audio'/>
      </DockPanel>
      <TextBlock x:Name='StatusText' Style='{StaticResource Body}' Margin='0,8,0,0'/>
      <Button x:Name='MainButton' Style='{StaticResource Primary}' Margin='0,16,0,0'/>
    </StackPanel>
  </Border>
  <Border Style='{StaticResource Card}'>
    <StackPanel>
      <TextBlock Style='{StaticResource CardTitle}' Text='Play audio over'/>
      <Border Style='{StaticResource Segments}'><StackPanel x:Name='AudioOverOptions' Orientation='Horizontal'/></Border>
      <TextBlock x:Name='AudioNote' Style='{StaticResource Small}' Margin='0,12,0,0'/>
    </StackPanel>
  </Border>
</StackPanel>";

        readonly AudioFeature audio;

        public AudioView(PhoneLink link, AudioFeature audio) : base(link, new Feature[] { audio }, Layout)
        {
            this.audio = audio;
            WireAction("MainButton");
            var settings = link.Settings;
            Options("AudioOverOptions", "Play audio over", new[] { Tuple.Create("Wi-Fi", (int)AudioOver.WiFi), Tuple.Create("Bluetooth", (int)AudioOver.Bluetooth) }, (int)settings.AudioOver, value =>
            {
                settings.AudioOver = (AudioOver)value;
                settings.Save();
                if (audio.State != StreamState.Idle)
                {
                    audio.Stop();
                    audio.Start();
                }
                Render();
            });
        }

        public override void Render()
        {
            var on = audio.State == StreamState.On;
            Badge("StateBadge", on ? "On" : audio.State == StreamState.Connecting ? "Starting" : "Off", on ? "Live" : audio.State == StreamState.Connecting ? "Wip" : "Muted");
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
