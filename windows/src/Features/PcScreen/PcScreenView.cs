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
  <Border Style='{DynamicResource Panel}'>" + ViewFrame.StatusLine + @"</Border>
  <Border Style='{DynamicResource Panel}'>
    <StackPanel>
      <Border Style='{DynamicResource SettingRow}'><ToggleButton x:Name='Allow' Style='{DynamicResource Switch}' Margin='0' Content='" + Permission + @"'/></Border>"
            + ViewFrame.SettingRow("Smoothness", ViewFrame.Segments("FpsOptions"))
            + ViewFrame.SettingRow("Sharpness", ViewFrame.Segments("SizeOptions"))
            + ViewFrame.SettingRow("Quality", ViewFrame.Segments("QualityOptions"), true)
            + "</StackPanel></Border>", "Stop");

        readonly PcScreenFeature screen;

        public PcScreenView(PhoneLink link, PcScreenFeature screen) : base(link, new Feature[] { screen }, Layout)
        {
            this.screen = screen;
            WireAction("Stop");
            Toggle("Allow", screen.Enabled, screen.SetEnabled);
            Options("FpsOptions", "Smoothness", StreamQuality.FpsChoices, screen.Fps);
            Options("SizeOptions", "Sharpness", StreamQuality.SizeChoices, screen.Size);
            Options("QualityOptions", "Quality", StreamQuality.Choices, screen.Quality);
        }

        public override void Render()
        {
            var toggle = Find<ToggleButton>("Allow");
            toggle.IsEnabled = Link.Phone != null;
            toggle.IsChecked = screen.Enabled;
            Status(screen.Status, screen.Active ? "Positive" : screen.State == StreamState.Connecting ? "Warning" : "TextMuted");
            ShowAction("Stop", screen.StopAction);
        }

        public static IDisposable ShowIndicator(string phone, Action stop)
        {
            var button = new Button { Content = "Stop sharing", Margin = new Thickness(12, 0, 0, 0), Padding = new Thickness(8, 4, 8, 4) };
            button.Click += (s, e) => stop();
            var panel = new DockPanel { Margin = new Thickness(12) };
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
