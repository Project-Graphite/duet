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
  <TextBlock x:Name='Caller' Style='{StaticResource CardTitle}'/>
  <TextBlock Style='{StaticResource Small}' Margin='0,4,0,0' Text='is ringing this PC'/>
  <Button x:Name='StopButton' Style='{StaticResource Primary}' Margin='0,16,0,0' Content='Stop'/>
</StackPanel>";

        public RingWindow(string phoneName, Action stop)
        {
            var root = GraphiteXaml.Parse(Layout);
            Content = root;
            Background = (Brush)root.FindResource("Surface");
            Title = "Duet";
            SizeToContent = SizeToContent.WidthAndHeight;
            MinWidth = 280;
            Topmost = true;
            GraphiteXaml.DarkTitleBar(this);
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ((TextBlock)root.FindName("Caller")).Text = phoneName;
            ((Button)root.FindName("StopButton")).Click += (s, e) => stop();
            Closing += (s, e) => stop();
        }
    }
}
