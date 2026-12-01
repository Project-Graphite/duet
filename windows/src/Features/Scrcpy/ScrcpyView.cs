using System;
using System.Windows;

namespace Duet
{
    sealed class ScrcpyView : Page
    {
        static readonly string Layout = @"
<StackPanel Grid.IsSharedSizeScope='True' Margin='0,8,0,0'>"
            + ViewFrame.SettingRow("Bitrate", ViewFrame.Segments("BitrateOptions"))
            + ViewFrame.SettingRow("Frame rate", ViewFrame.Segments("UsbFpsOptions"))
            + ViewFrame.SettingRow("Resolution", ViewFrame.Segments("UsbSizeOptions"))
            + ViewFrame.SettingRow("Audio delay", ViewFrame.Segments("BufferOptions"))
            + ViewFrame.SwitchRow("ScreenOffSwitch", "Turn the phone screen off while showing it", null, true)
            + @"<TextBlock x:Name='EngineText' Style='{DynamicResource Muted}' Margin='0,8,0,0' TextWrapping='Wrap'/>
</StackPanel>";

        readonly ScrcpyFeature usb;

        public ScrcpyView(PhoneLink link, ScrcpyFeature usb) : base(link, new Feature[] { usb }, Layout)
        {
            this.usb = usb;
            var settings = link.Settings;
            Action<Action> apply = change =>
            {
                change();
                settings.Save();
                usb.ApplySettings();
            };
            Toggle("ScreenOffSwitch", settings.TurnScreenOff, on => apply(() => settings.TurnScreenOff = on));
            Options("BitrateOptions", "Bitrate", new[] { Tuple.Create("8 Mbps", 8), Tuple.Create("16 Mbps", 16), Tuple.Create("24 Mbps", 24) }, settings.VideoBitrateMbps, value => apply(() => settings.VideoBitrateMbps = value));
            Options("UsbFpsOptions", "Frame rate", new[] { Tuple.Create("60", 60), Tuple.Create("120", 120), Tuple.Create("Phone max", 0) }, settings.FrameRateLimit, value => apply(() => settings.FrameRateLimit = value));
            Options("UsbSizeOptions", "Resolution", new[] { Tuple.Create("Full", 0), Tuple.Create("1920", 1920), Tuple.Create("1280", 1280) }, settings.MaxSize, value => apply(() => settings.MaxSize = value));
            Options("BufferOptions", "Audio delay", new[] { Tuple.Create("50 ms", 50), Tuple.Create("100 ms", 100), Tuple.Create("200 ms", 200) }, settings.AudioDelayMs, value => apply(() => settings.AudioDelayMs = value));
            Text("EngineText", "Needs USB debugging on the phone. Powered by scrcpy " + ScrcpyProcess.Version + ".");
        }

        public override void Render() => Visibility = usb.Chosen ? Visibility.Visible : Visibility.Collapsed;
    }
}
