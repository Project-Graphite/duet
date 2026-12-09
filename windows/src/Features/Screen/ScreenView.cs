using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Duet
{
    sealed class ScreenView : Page
    {
        static readonly string Layout = ViewFrame.Xaml("Phone screen", @"
  <Border Style='{DynamicResource Panel}'>
    <StackPanel Grid.IsSharedSizeScope='True'>
      <Border Style='{DynamicResource SegmentGroup}' HorizontalAlignment='Stretch'><UniformGrid x:Name='MethodOptions' Rows='1'/></Border>
      <TextBlock x:Name='MethodNote' Style='{DynamicResource Muted}' Margin='0,10,0,0'/>
      <TextBlock x:Name='RateText' Style='{DynamicResource Muted}' Margin='0,10,0,0'/>
      <StackPanel x:Name='DisplayPowerSettings' Margin='0,8,0,0'>"
            + ViewFrame.SwitchRow("ScreenOffSwitch", "Keep the phone display dark", "The phone stays awake while you use it from this PC.", true)
            + @"</StackPanel>
      <Expander x:Name='WifiSettings' Style='{DynamicResource Disclosure}' Header='Stream settings' Margin='0,14,0,0'>
        <StackPanel>"
            + ViewFrame.SettingRow("Smoothness", ViewFrame.Segments("FpsOptions"))
            + ViewFrame.SettingRow("Sharpness", ViewFrame.Segments("SizeOptions"))
            + ViewFrame.SettingRow("Quality", ViewFrame.Segments("QualityOptions"), true)
            + @"</StackPanel>
      </Expander>
      <StackPanel x:Name='Within'/>
    </StackPanel>
  </Border>
  <Border x:Name='CapturePanel' Style='{DynamicResource Panel}'>
    <StackPanel>
      <TextBlock Style='{DynamicResource BodyStrong}' Text='Capture'/>
      <TextBlock x:Name='CaptureText' Style='{DynamicResource Muted}' Margin='0,4,0,0'/>
      <WrapPanel Margin='0,12,0,0'>
        <Button x:Name='ScreenshotButton' Style='{DynamicResource Button}' Margin='0,0,8,0' Content='Take screenshot'/>
        <Button x:Name='RecordButton' Style='{DynamicResource Button}'/>
      </WrapPanel>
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

        public ScreenView(PhoneLink link, ScreenFeature screen) : base(link, new Feature[] { screen }, Layout)
        {
            this.screen = screen;
            var methods = Find<Panel>("MethodOptions");
            AutomationProperties.SetName(methods, "Method");
            foreach (var method in new[] { Tuple.Create("Duet", "duet"), Tuple.Create("scrcpy (Wi-Fi)", "scrcpy"), Tuple.Create("scrcpy (USB)", "usb") })
            {
                var radio = new RadioButton { Content = method.Item1, Style = Look("SegmentItem"), Tag = method.Item2 };
                AutomationProperties.SetName(radio, "Method: " + method.Item1);
                ToolTipService.SetShowOnDisabled(radio, true);
                radio.Click += (s, e) => screen.ChooseMethod((string)((RadioButton)s).Tag);
                methods.Children.Add(radio);
            }
            Options("FpsOptions", "Smoothness", StreamQuality.FpsChoices, screen.Fps);
            Options("SizeOptions", "Sharpness", StreamQuality.SizeChoices, screen.Size);
            Options("QualityOptions", "Quality", StreamQuality.Choices, screen.Quality);
            Toggle("ScreenOffSwitch", link.Settings.TurnScreenOff, screen.SetPhoneDisplayOff);
            On("ScreenshotButton", screen.Screenshot);
            On("RecordButton", screen.ToggleRecording);
            ToolTipService.SetShowOnDisabled(Find<Button>("ScreenshotButton"), true);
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
            var mirroring = viaUsb && screen.Usb.Running;
            var methods = Find<Panel>("MethodOptions").Children;
            foreach (RadioButton method in methods) method.IsChecked = (string)method.Tag == screen.Choice;
            Allow("MethodOptions", 1, screen.CanUseScrcpy);
            Allow("MethodOptions", 2, screen.CanUseUsb);
            ((FrameworkElement)methods[1]).ToolTip = screen.CanUseScrcpy ? null : screen.ScrcpyUnavailableReason;
            ((FrameworkElement)methods[2]).ToolTip = screen.CanUseUsb ? null : LinkText.NeedsLocal + ".";
            Status(screen.Status, on || mirroring ? "Positive" : screen.State == StreamState.Connecting || (viaUsb && screen.Usb.Starting) ? "Warning" : "TextMuted");
            Text("MethodNote", screen.ChoiceProblem ?? "");
            Show("MethodNote", screen.ChoiceProblem != null);
            Show("WifiSettings", !viaUsb);
            Show("DisplayPowerSettings", viaScrcpy);
            var blocked = !viaScrcpy && Link.BankingControlBlocked;
            var controllable = viaScrcpy || (!blocked && (Link.Grants?.Accessibility == true || Link.Grants?.SecureSettings == true));
            var controlling = mirroring || (on && (screen.Via == "scrcpy" || (!viaScrcpy && screen.Control && !blocked)));
            Badge("ControlBadge", controlling ? "On" : on || !controllable ? "Off" : "Ready", controlling ? "Positive" : "TextMuted");
            Text("ControlText", viaScrcpy ? "scrcpy controls the phone without Duet control."
                : blocked ? "Needs Hands-free extras while Safe for banking apps is on."
                : "Turn on Duet control in Accessibility settings on the phone, or set up Hands-free extras.");
            Show("ControlText", viaScrcpy || !(controlling || controllable));
            Show("ShortcutExpander", !viaScrcpy);
            Show("CapturePanel", screen.CanRecord);
            Find<Button>("ScreenshotButton").IsEnabled = screen.CanScreenshot;
            Find<Button>("ScreenshotButton").ToolTip = screen.CanScreenshot ? null : "Screenshots need the Duet method.";
            Find<Button>("RecordButton").Content = screen.Recording ? "Stop recording" : "Record";
            Find<Button>("RecordButton").ToolTip = screen.CanScreenshot ? null : "Restarts scrcpy to start or stop the recording.";
            Text("CaptureText", screen.Recording ? "Recording to " + ScreenCapture.VideosFolder + "."
                : "Screenshots go to " + ScreenCapture.PicturesFolder + " and the clipboard, recordings to " + ScreenCapture.VideosFolder + (viaScrcpy ? "." : ". In the phone window, F12 takes a screenshot and Shift+F12 starts or stops recording."));
            Text("RateText", screen.ActualFps + " fps" + (screen.DisplayRefresh != null ? " · phone display " + screen.DisplayRefresh + " Hz" : ""));
            Show("RateText", on && screen.Via != "scrcpy" && screen.ActualFps != null);
        }
    }
}
