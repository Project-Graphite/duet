using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Duet
{
    sealed class RingWindow : Window
    {
        const string Layout = @"
<StackPanel Margin='24'>
  <TextBlock x:Name='Caller' Style='{DynamicResource Headline}'/>
  <TextBlock Style='{DynamicResource Muted}' Margin='0,4,0,0' Text='is ringing this PC'/>
  <Button x:Name='StopButton' Style='{DynamicResource AccentButton}' Margin='0,16,0,0' Content='Stop'/>
</StackPanel>";

        public RingWindow(string phoneName, Action stop)
        {
            Design.Chrome(this);
            var root = Design.Parse(Layout);
            root.LayoutTransform = Design.Zoom;
            Content = root;
            root.Loaded += (s, e) => Design.Rise(root);
            Title = "Duet";
            SizeToContent = SizeToContent.WidthAndHeight;
            MinWidth = 280;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ((TextBlock)root.FindName("Caller")).Text = phoneName;
            ((Button)root.FindName("StopButton")).Click += (s, e) => stop();
            Closing += (s, e) => stop();
        }
    }
}
