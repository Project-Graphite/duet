using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Duet
{
    sealed class ScreenView : Page
    {
        static readonly string Layout = ViewFrame.Xaml("Phone on this PC", @"
  <Border Style='{DynamicResource Panel}'>
    <StackPanel Grid.IsSharedSizeScope='True'>
      <Border Style='{DynamicResource SegmentGroup}' HorizontalAlignment='Stretch'><UniformGrid x:Name='MethodOptions' Rows='1'/></Border>
      <TextBlock x:Name='MethodNote' Style='{DynamicResource Muted}' Margin='0,10,0,0'/>
      <TextBlock x:Name='UsbNote' Style='{DynamicResource Muted}' Margin='0,4,0,0'/>
      <StackPanel x:Name='WifiSettings' Margin='0,8,0,0'>"
            + ViewFrame.SettingRow("Smoothness", ViewFrame.Segments("FpsOptions"))
            + ViewFrame.SettingRow("Sharpness", ViewFrame.Segments("SizeOptions"))
            + ViewFrame.SettingRow("Quality", ViewFrame.Segments("QualityOptions"), true)
            + @"<TextBlock x:Name='RateText' Style='{DynamicResource Muted}' Margin='0,4,0,0'/>
      </StackPanel>
      <StackPanel x:Name='UsbSettings' Margin='0,8,0,0'>"
            + ViewFrame.SettingRow("Bitrate", ViewFrame.Segments("BitrateOptions"))
            + ViewFrame.SettingRow("Frame rate", ViewFrame.Segments("UsbFpsOptions"))
            + ViewFrame.SettingRow("Resolution", ViewFrame.Segments("UsbSizeOptions"))
            + ViewFrame.SettingRow("Audio delay", ViewFrame.Segments("BufferOptions"))
            + ViewFrame.SwitchRow("ScreenOffSwitch", "Turn the phone screen off while mirroring", null, true)
            + @"<TextBlock x:Name='EngineText' Style='{DynamicResource Muted}' Margin='0,8,0,0' TextWrapping='Wrap'/>
      </StackPanel>
    </StackPanel>
  </Border>
  <Border Style='{DynamicResource Panel}'>
    <StackPanel>
      <DockPanel>
        <ContentControl x:Name='ControlBadge' DockPanel.Dock='Right' Style='{DynamicResource Pill}'/>
        <TextBlock Style='{DynamicResource BodyStrong}' Text='Control from this PC'/>
      </DockPanel>
      <TextBlock x:Name='ControlText' Style='{DynamicResource Muted}' Margin='0,4,0,0' Text='Turn on Duet control in Accessibility settings on the phone, or set up Hands-free extras.'/>
      <Expander x:Name='ShortcutExpander' Style='{DynamicResource Disclosure}' Header='Mouse and keyboard' Margin='0,12,0,0'>
        <Grid x:Name='ShortcutGrid'>
          <Grid.ColumnDefinitions><ColumnDefinition Width='Auto' MinWidth='120'/><ColumnDefinition/></Grid.ColumnDefinitions>
        </Grid>
      </Expander>
    </StackPanel>
  </Border>");

        readonly ScreenFeature screen;
        readonly ScrcpyFeature usb;

        public ScreenView(PhoneLink link, ScreenFeature screen, ScrcpyFeature usb) : base(link, new Feature[] { screen, usb }, Layout)
        {
            this.screen = screen;
            this.usb = usb;
            var methods = Find<Panel>("MethodOptions");
            AutomationProperties.SetName(methods, "Method");
            foreach (var method in new[] { Tuple.Create("Duet", "duet"), Tuple.Create("scrcpy (Wi-Fi)", "scrcpy"), Tuple.Create("scrcpy (USB)", "usb") })
            {
                var radio = new RadioButton { Content = method.Item1, GroupName = "MethodOptions", Style = Look("SegmentItem"), Tag = method.Item2 };
                AutomationProperties.SetName(radio, "Method: " + method.Item1);
                radio.Checked += (s, e) => screen.ChooseMethod((string)((RadioButton)s).Tag);
                methods.Children.Add(radio);
            }
            Options("FpsOptions", "Smoothness", StreamQuality.FpsChoices, screen.Fps);
            Options("SizeOptions", "Sharpness", StreamQuality.SizeChoices, screen.Size);
            Options("QualityOptions", "Quality", StreamQuality.Choices, screen.Quality);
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
            var grid = Find<Grid>("ShortcutGrid");
            foreach (var shortcut in ScreenFeature.ShortcutList)
            {
                grid.RowDefinitions.Add(new RowDefinition());
                var key = new TextBlock { Text = shortcut.Item1, Style = Look("Mono"), Margin = new Thickness(0, 4, 16, 4) };
                var meaning = new TextBlock { Text = shortcut.Item2, Style = Look("Muted"), Margin = new Thickness(0, 4, 0, 4) };
                Grid.SetRow(key, grid.RowDefinitions.Count - 1);
                Grid.SetRow(meaning, grid.RowDefinitions.Count - 1);
                Grid.SetColumn(meaning, 1);
                grid.Children.Add(key);
                grid.Children.Add(meaning);
            }
        }

        public override void Render()
        {
            var viaUsb = screen.UsingUsb;
            var viaScrcpy = viaUsb || screen.UsingScrcpy;
            var on = screen.State == StreamState.On;
            var mirroring = viaUsb && usb.Running;
            foreach (RadioButton method in Find<Panel>("MethodOptions").Children) method.IsChecked = (string)method.Tag == screen.Choice;
            Allow("MethodOptions", 1, screen.CanUseScrcpy);
            Allow("MethodOptions", 2, screen.CanUseUsb);
            if (viaUsb) Status(usb.Status, mirroring ? "Positive" : usb.Starting ? "Warning" : "TextMuted");
            else Status(screen.Status, on ? "Positive" : screen.State == StreamState.Connecting ? "Warning" : "TextMuted");
            var methodNote = screen.ScrcpyUnavailableReason;
            Text("MethodNote", methodNote ?? "");
            Show("MethodNote", methodNote != null);
            Text("UsbNote", LinkText.NeedsLocal + " for scrcpy (USB).");
            Show("UsbNote", !screen.CanUseUsb);
            Show("WifiSettings", !viaUsb);
            Show("UsbSettings", viaUsb);
            var blocked = !viaScrcpy && Link.BankingControlBlocked;
            var controllable = viaScrcpy || (!blocked && (Link.Grants?.Accessibility == true || Link.Grants?.SecureSettings == true));
            var controlling = mirroring || (on && (screen.Via == "scrcpy" || (!viaScrcpy && screen.Control && !blocked)));
            Badge("ControlBadge", controlling ? "On" : on || !controllable ? "Off" : "Ready", controlling ? "Positive" : "TextMuted");
            Text("ControlText", viaScrcpy ? "scrcpy controls the phone without Duet control."
                : blocked ? "Needs Hands-free extras while Safe for banking apps is on."
                : "Turn on Duet control in Accessibility settings on the phone, or set up Hands-free extras.");
            Show("ControlText", viaScrcpy || !(controlling || controllable));
            Show("ShortcutExpander", !viaScrcpy);
            Text("RateText", screen.ActualFps + " fps" + (screen.DisplayRefresh != null ? " · phone display " + screen.DisplayRefresh + " Hz" : ""));
            Show("RateText", on && screen.Via != "scrcpy" && screen.ActualFps != null);
        }
    }
}
