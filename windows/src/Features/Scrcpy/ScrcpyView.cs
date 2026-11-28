using System;

namespace Duet
{
    sealed class ScrcpyView : Page
    {
        static readonly string Layout = ViewFrame.Xaml("USB mirroring", @"
  <Border Style='{DynamicResource Panel}'>
    <StackPanel>
      <DockPanel>
        <ContentControl x:Name='StateBadge' DockPanel.Dock='Right' Style='{DynamicResource Pill}' Margin='12,0,0,0'/>
        <TextBlock x:Name='StatusText' Style='{DynamicResource Body}' VerticalAlignment='Center'/>
      </DockPanel>
      <TextBlock Style='{DynamicResource Muted}' Margin='0,8,0,0' Text='Needs USB debugging on the phone.'/>
    </StackPanel>
  </Border>
  <Border Style='{DynamicResource Panel}'>
    <Expander Style='{DynamicResource Disclosure}' Header='Quality'>
      <StackPanel>"
            + ViewFrame.SettingRow("Picture quality", ViewFrame.Segments("BitrateOptions"))
            + ViewFrame.SettingRow("Frame rate", ViewFrame.Segments("FpsOptions"))
            + ViewFrame.SettingRow("Resolution", ViewFrame.Segments("SizeOptions"))
            + ViewFrame.SettingRow("Audio delay", ViewFrame.Segments("BufferOptions"))
            + "<Border Style='{DynamicResource SettingRow}' BorderThickness='0'><ToggleButton x:Name='ScreenOffSwitch' Style='{DynamicResource Switch}' Margin='0' Content='Turn the phone screen off while mirroring'/></Border>"
            + @"</StackPanel>
    </Expander>
  </Border>
  <TextBlock x:Name='EngineText' Style='{DynamicResource Muted}'/>", "MainButton");

        readonly ScrcpyFeature scrcpy;

        public ScrcpyView(PhoneLink link, ScrcpyFeature scrcpy) : base(link, new Feature[] { scrcpy }, Layout)
        {
            this.scrcpy = scrcpy;
            WireAction("MainButton");
            var settings = link.Settings;
            Action<Action> apply = change =>
            {
                change();
                settings.Save();
                scrcpy.ApplySettings();
            };
            Toggle("ScreenOffSwitch", settings.TurnScreenOff, on => apply(() => settings.TurnScreenOff = on));
            Options("BitrateOptions", "Picture quality", new[] { Tuple.Create("8 Mbps", 8), Tuple.Create("16 Mbps", 16), Tuple.Create("24 Mbps", 24) }, settings.VideoBitrateMbps, value => apply(() => settings.VideoBitrateMbps = value));
            Options("FpsOptions", "Frame rate", new[] { Tuple.Create("60", 60), Tuple.Create("120", 120), Tuple.Create("Phone max", 0) }, settings.FrameRateLimit, value => apply(() => settings.FrameRateLimit = value));
            Options("SizeOptions", "Resolution", new[] { Tuple.Create("Full", 0), Tuple.Create("1920", 1920), Tuple.Create("1280", 1280) }, settings.MaxSize, value => apply(() => settings.MaxSize = value));
            Options("BufferOptions", "Audio delay", new[] { Tuple.Create("50 ms", 50), Tuple.Create("100 ms", 100), Tuple.Create("200 ms", 200) }, settings.AudioDelayMs, value => apply(() => settings.AudioDelayMs = value));
            Text("EngineText", "USB mirroring uses scrcpy " + ScrcpyProcess.Version + ".");
        }

        public override void Render()
        {
            Badge("StateBadge", scrcpy.Running ? "On" : scrcpy.Starting ? "Starting" : "Off", scrcpy.Running ? "Positive" : scrcpy.Starting ? "Warning" : "TextMuted");
            Text("StatusText", scrcpy.Status ?? (Link.Phone == null ? "No phone paired" : "Ready"));
            ShowAction("MainButton", Link.Phone == null ? null : scrcpy.MainAction);
        }
    }
}
