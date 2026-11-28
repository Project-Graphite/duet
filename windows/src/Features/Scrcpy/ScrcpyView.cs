using System;

namespace Duet
{
    sealed class ScrcpyView : Page
    {
        const string Layout = @"
<StackPanel>
  <TextBlock Style='{DynamicResource PageTitle}' Text='USB mirroring'/>
  <TextBlock Style='{DynamicResource Lead}' Text='Needs USB debugging on the phone.'/>
  <Border Style='{DynamicResource Panel}'>
    <StackPanel>
      <DockPanel>
        <ContentControl x:Name='StateBadge' DockPanel.Dock='Right' Style='{DynamicResource Pill}'/>
        <TextBlock Style='{DynamicResource Headline}' Text='Mirror over USB'/>
      </DockPanel>
      <TextBlock x:Name='StatusText' Style='{DynamicResource Body}' Margin='0,8,0,0'/>
      <Button x:Name='MainButton' Style='{DynamicResource AccentButton}' Margin='0,16,0,0'/>
    </StackPanel>
  </Border>
  <Border Style='{DynamicResource Panel}'>
    <Expander Style='{DynamicResource Disclosure}' Header='Quality'>
      <StackPanel>
        <TextBlock Style='{DynamicResource Body}' Text='Picture quality'/>
        <Border Style='{DynamicResource SegmentGroup}' Margin='0,8,0,16'><StackPanel x:Name='BitrateOptions' Orientation='Horizontal'/></Border>
        <TextBlock Style='{DynamicResource Body}' Text='Frame rate'/>
        <Border Style='{DynamicResource SegmentGroup}' Margin='0,8,0,16'><StackPanel x:Name='FpsOptions' Orientation='Horizontal'/></Border>
        <TextBlock Style='{DynamicResource Body}' Text='Resolution'/>
        <Border Style='{DynamicResource SegmentGroup}' Margin='0,8,0,16'><StackPanel x:Name='SizeOptions' Orientation='Horizontal'/></Border>
        <TextBlock Style='{DynamicResource Body}' Text='Audio delay'/>
        <Border Style='{DynamicResource SegmentGroup}' Margin='0,8,0,20'><StackPanel x:Name='BufferOptions' Orientation='Horizontal'/></Border>
        <ToggleButton x:Name='ScreenOffSwitch' Style='{DynamicResource Switch}' Margin='0' Content='Turn the phone screen off while mirroring'/>
      </StackPanel>
    </Expander>
  </Border>
  <TextBlock x:Name='EngineText' Style='{DynamicResource Muted}'/>
</StackPanel>";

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
