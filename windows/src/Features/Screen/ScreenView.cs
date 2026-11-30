using System;
using System.Windows;
using System.Windows.Controls;

namespace Duet
{
    sealed class ScreenView : Page
    {
        static readonly string Layout = ViewFrame.Xaml("Screen", ViewFrame.Sheet(
            ViewFrame.SettingRow("Show screen with", ViewFrame.Segments("MethodOptions"), true)
            + "<TextBlock x:Name='MethodNote' Style='{DynamicResource Muted}' Margin='0,0,0,12'/>") + @"
  <Border Style='{DynamicResource Panel}'>
    <StackPanel>
      <DockPanel>
        <ContentControl x:Name='ControlBadge' DockPanel.Dock='Right' Style='{DynamicResource Pill}'/>
        <TextBlock Style='{DynamicResource BodyStrong}' Text='Control from this PC'/>
      </DockPanel>
      <TextBlock x:Name='ControlText' Style='{DynamicResource Muted}' Margin='0,4,0,0' Text='Turn on Duet control in Accessibility settings on the phone, or set up Hands-free extras.'/>
      <Expander x:Name='ShortcutExpander' Style='{DynamicResource Disclosure}' Header='Mouse and keyboard' Margin='0,16,0,0'>
        <Grid x:Name='ShortcutGrid'>
          <Grid.ColumnDefinitions><ColumnDefinition Width='Auto' MinWidth='120'/><ColumnDefinition/></Grid.ColumnDefinitions>
        </Grid>
      </Expander>
    </StackPanel>
  </Border>", "MainButton", ViewFrame.SettingRow("Smoothness", ViewFrame.Segments("FpsOptions"))
            + ViewFrame.SettingRow("Sharpness", ViewFrame.Segments("SizeOptions"))
            + ViewFrame.SettingRow("Quality", ViewFrame.Segments("QualityOptions"), true)
            + "<TextBlock x:Name='RateText' Style='{DynamicResource Muted}' Margin='0,12,0,12'/>", "Screen settings");

        readonly ScreenFeature screen;

        public ScreenView(PhoneLink link, ScreenFeature screen) : base(link, new Feature[] { screen }, Layout)
        {
            this.screen = screen;
            WireAction("MainButton");
            Options("MethodOptions", "Show screen with", new[] { Tuple.Create("Duet", "duet"), Tuple.Create("scrcpy over Wi-Fi", "scrcpy") }, screen.Method);
            Options("FpsOptions", "Smoothness", StreamQuality.FpsChoices, screen.Fps);
            Options("SizeOptions", "Sharpness", StreamQuality.SizeChoices, screen.Size);
            Options("QualityOptions", "Quality", StreamQuality.Choices, screen.Quality);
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
            if (!RequireLocal())
            {
                ShowAction("MainButton", null);
                ShowError(null);
                return;
            }
            var usingScrcpy = screen.UsingScrcpy;
            var on = screen.State == StreamState.On;
            Status(screen.Status, on ? "Positive" : screen.State == StreamState.Connecting ? "Warning" : "TextMuted");
            ShowAction("MainButton", screen.MainAction);
            Allow("MethodOptions", 1, screen.CanUseScrcpy);
            var methodNote = screen.ScrcpyUnavailableReason;
            Text("MethodNote", methodNote ?? "");
            Show("MethodNote", methodNote != null);
            var blocked = !usingScrcpy && Link.BankingControlBlocked;
            var controllable = usingScrcpy || (!blocked && (Link.Grants?.Accessibility == true || Link.Grants?.SecureSettings == true));
            var controlling = on && (screen.Via == "scrcpy" || (!usingScrcpy && screen.Control && !blocked));
            Badge("ControlBadge", on ? (controlling ? "On" : "Off") : controllable ? "Ready" : "Off", controlling ? "Positive" : "TextMuted");
            Text("ControlText", usingScrcpy ? "scrcpy controls the phone without Duet control."
                : blocked ? "Needs Hands-free extras while Safe for banking apps is on."
                : "Turn on Duet control in Accessibility settings on the phone, or set up Hands-free extras.");
            Show("ControlText", usingScrcpy || !(controlling || controllable));
            Show("ShortcutExpander", !usingScrcpy);
            Text("RateText", screen.ActualFps + " fps" + (screen.DisplayRefresh != null ? " · phone display " + screen.DisplayRefresh + " Hz" : ""));
            Show("RateText", on && screen.Via != "scrcpy" && screen.ActualFps != null);
        }
    }
}
