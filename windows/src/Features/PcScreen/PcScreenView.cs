using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;

namespace Duet
{
    sealed class PcScreenView : Page
    {
        const string Permission = "Allow this phone to view and control this PC";
        static readonly string Layout = ViewFrame.Xaml("PC screen", @"
  <Border x:Name='SessionRow' Style='{DynamicResource Panel}' Visibility='Collapsed'>
    <DockPanel>
      <Button x:Name='StopSharing' DockPanel.Dock='Right' Style='{DynamicResource DangerOutline}' VerticalAlignment='Center' Margin='12,0,0,0' Content='Stop sharing'/>
      <Ellipse DockPanel.Dock='Left' Width='6' Height='6' Margin='0,1,8,0' VerticalAlignment='Center' Fill='{DynamicResource Positive}'/>
      <TextBlock x:Name='SessionText' Style='{DynamicResource BodyStrong}' VerticalAlignment='Center' TextTrimming='CharacterEllipsis'/>
    </DockPanel>
  </Border>"
            + ViewFrame.Sheet(
            ViewFrame.SwitchRow("Allow", Permission, "A window appears on this PC during screen sharing. For a fingerprint or screen lock check when you open Duet, enable Lock Duet on your phone.", true)
            + "<StackPanel x:Name='PicturesRow' Visibility='Collapsed'>"
            + ViewFrame.SwitchRow("Pictures", "Show display previews on your phone", "Previews refresh while Home is open on your phone. This PC shows no notification for previews.", true)
            + "</StackPanel>"
            + "<Border x:Name='QualityRows' BorderThickness='0,1,0,0' BorderBrush='{DynamicResource Outline}'><StackPanel>"
            + ViewFrame.SettingRow("Quality", ViewFrame.Segments("QualityOptions"), true)
            + "<TextBlock x:Name='AwayNote' Style='{DynamicResource Muted}' Margin='0,0,0,12' Visibility='Collapsed'/></StackPanel></Border>"
            + "<Border x:Name='MoreRows' BorderThickness='0,1,0,0' BorderBrush='{DynamicResource Outline}'>"
            + ViewFrame.More("<StackPanel x:Name='StreamRows'>"
            + ViewFrame.SettingRow("Smoothness", ViewFrame.Segments("FpsOptions"))
            + ViewFrame.SettingRow("Sharpness", ViewFrame.Segments("SizeOptions"))
            + "</StackPanel><StackPanel x:Name='ElevatedRows' Visibility='Collapsed'>"
            + ViewFrame.SwitchRow("Elevated", "Include lock screen and administrator prompts", null, true,
                "<Border x:Name='ElevatedCallout' Style='{DynamicResource Callout}' CornerRadius='10' Padding='14,12' Margin='0,10,0,4' Visibility='Collapsed'><TextBlock x:Name='ElevatedWarning' Style='{DynamicResource Muted}' Foreground='{DynamicResource Text}' TextWrapping='Wrap' Visibility='Collapsed' "
                + "Text='Turn this on only on a PC you trust. While it is on, another program running under your Windows account, or anyone who controls your paired phone, could use Duet to get administrator rights on this PC.'/></Border>")
            + "</StackPanel>") + "</Border>"));

        readonly PcScreenFeature screen;

        public PcScreenView(PhoneLink link, PcScreenFeature screen) : base(link, new Feature[] { screen }, Layout)
        {
            this.screen = screen;
            On("StopSharing", () => screen.StopAction?.Run());
            Toggle("Allow", screen.Enabled, screen.SetEnabled);
            Toggle("Pictures", screen.Pictures, screen.SetPictures);
            Toggle("Elevated", screen.Elevated, screen.SetElevated);
            Options("FpsOptions", "Smoothness", StreamQuality.FpsChoices, screen.Fps);
            Options("SizeOptions", "Sharpness", StreamQuality.SizeChoices, screen.Size);
            Options("QualityOptions", "Quality", StreamQuality.Choices, screen.Quality);
        }

        public override void Render()
        {
            var toggle = Find<ToggleButton>("Allow");
            toggle.IsEnabled = Link.Phone != null;
            toggle.IsChecked = screen.Enabled;
            Show("PicturesRow", screen.Enabled);
            Find<ToggleButton>("Pictures").IsChecked = screen.Pictures;
            Show("ElevatedRows", (screen.Enabled || screen.Elevated) && screen.CanSetElevated);
            Show("ElevatedWarning", screen.Elevated);
            Show("ElevatedCallout", screen.Elevated);
            var elevated = Find<ToggleButton>("Elevated");
            elevated.IsChecked = screen.Elevated;
            elevated.IsEnabled = screen.CanSetElevated && !screen.ChangingElevated;
            var viewed = screen.StopAction != null;
            Show("SessionRow", viewed);
            Text("SessionText", screen.Status);
            Status(screen.Enabled && !viewed ? screen.Status : null, screen.State == StreamState.Connecting ? "Warning" : "TextMuted");
            Show("QualityRows", screen.Enabled);
            Show("StreamRows", screen.Enabled);
            Show("MoreRows", screen.Enabled || screen.Elevated && screen.CanSetElevated);
            Text("AwayNote", screen.AwayNote);
            Show("AwayNote", Link.OverAway);
        }

        public static IDisposable ShowIndicator(string phone, Action stop)
        {
            var button = new Button { Content = "Stop sharing", Margin = new Thickness(12, 0, 0, 0), Padding = new Thickness(8, 4, 8, 4) };
            button.Click += (s, e) => stop();
            var panel = new DockPanel { Margin = new Thickness(12), LayoutTransform = Design.Zoom };
            DockPanel.SetDock(button, Dock.Right);
            panel.Children.Add(button);
            panel.Children.Add(new TextBlock { Text = phone + " is viewing this PC", VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 300 });

            var window = new Window
            {
                Content = panel, Title = "PC screen", Topmost = true, ShowActivated = false, ShowInTaskbar = false,
                WindowStyle = WindowStyle.ToolWindow, ResizeMode = ResizeMode.NoResize, SizeToContent = SizeToContent.WidthAndHeight,
                Top = SystemParameters.WorkArea.Top + 12, Left = SystemParameters.WorkArea.Left + 12
            };
            window.SourceInitialized += (s, e) => WindowsPcScreenHost.ExcludeIndicator(new WindowInteropHelper(window).Handle);
            var indicator = new Indicator(window);
            window.Closed += (s, e) => { if (indicator.Finish()) stop(); };
            window.Show();
            return indicator;
        }

        sealed class Indicator : IDisposable
        {
            readonly Window window;
            bool finished;
            public Indicator(Window window) { this.window = window; }
            public bool Finish()
            {
                if (finished) return false;
                finished = true;
                return true;
            }
            public void Dispose()
            {
                if (Finish()) window.Close();
            }
        }
    }
}
