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
        static readonly string Layout = ViewFrame.Xaml("PC screen", ViewFrame.Sheet(
            ViewFrame.SwitchRow("Allow", Permission, "The phone asks for its screen lock before each session. A small window on this PC shows while it is viewing.", true)
            + "<StackPanel x:Name='ElevatedRows' Visibility='Collapsed'>"
            + ViewFrame.SwitchRow("Elevated", "Also at the lock screen and administrator prompts", null, true,
                "<TextBlock x:Name='ElevatedWarning' Style='{DynamicResource Muted}' Foreground='{DynamicResource Text}' TextWrapping='Wrap' Margin='0,2,56,0' Visibility='Collapsed' "
                + "Text='While this is on, another program running under your Windows account, or anyone who controls your paired phone, could use Duet to get administrator rights on this PC. Turn it on only on a PC you trust.'/>")
            + "</StackPanel>"
            + "<Border x:Name='QualityRows' BorderThickness='0,1,0,0' BorderBrush='{DynamicResource Outline}'><StackPanel>"
            + ViewFrame.SettingRow("Smoothness", ViewFrame.Segments("FpsOptions"))
            + ViewFrame.SettingRow("Sharpness", ViewFrame.Segments("SizeOptions"))
            + ViewFrame.SettingRow("Quality", ViewFrame.Segments("QualityOptions"), true)
            + "<TextBlock x:Name='AwayNote' Style='{DynamicResource Muted}' Margin='0,0,0,12' Visibility='Collapsed'/></StackPanel></Border>"), "Stop");

        readonly PcScreenFeature screen;

        public PcScreenView(PhoneLink link, PcScreenFeature screen) : base(link, new Feature[] { screen }, Layout)
        {
            this.screen = screen;
            WireAction("Stop");
            Toggle("Allow", screen.Enabled, screen.SetEnabled);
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
            Show("ElevatedRows", (screen.Enabled || screen.Elevated) && screen.CanSetElevated);
            Show("ElevatedWarning", screen.Elevated);
            var elevated = Find<ToggleButton>("Elevated");
            elevated.IsChecked = screen.Elevated;
            elevated.IsEnabled = screen.CanSetElevated && !screen.ChangingElevated;
            Status(screen.Enabled ? screen.Status : null, screen.Active ? "Positive" : screen.State == StreamState.Connecting ? "Warning" : "TextMuted");
            ShowAction("Stop", screen.StopAction);
            Show("QualityRows", screen.Enabled);
            Text("AwayNote", PcScreenFeature.AwayNote);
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
