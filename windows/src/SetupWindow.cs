using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Duet
{
    sealed class SetupWindow : Window
    {
        const string Layout = @"
<Border xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
        Background='#0C0C0E' TextElement.Foreground='#E8E8EA' TextElement.FontFamily='Segoe UI Variable Display, Segoe UI' Padding='24,22,24,10'>
" + GraphiteXaml.Resources + @"
  <StackPanel>
    <TextBlock x:Name='Heading' Style='{StaticResource Title}'/>
    <Border Style='{StaticResource Panel}'>
      <StackPanel>
        <TextBlock Style='{StaticResource Note}' Text='Duet puts your Android phone&apos;s audio, screen, notifications and files on this PC. It installs for your account only.'/>
        <TextBlock x:Name='Where' Style='{StaticResource Note}'/>
        <DockPanel Style='{StaticResource Row}'>
          <ToggleButton x:Name='StartupSwitch' DockPanel.Dock='Right' Style='{StaticResource Switch}' IsChecked='True'/>
          <TextBlock Style='{StaticResource Label}' Text='Start Duet when I sign in'/>
        </DockPanel>
      </StackPanel>
    </Border>
    <DockPanel Margin='0,4,0,10'>
      <Button x:Name='InstallButton' DockPanel.Dock='Right' Style='{StaticResource Primary}'/>
      <Button x:Name='CancelButton' DockPanel.Dock='Right' Style='{StaticResource Quiet}' Margin='0,0,8,0' Content='Cancel'/>
      <TextBlock x:Name='Error' Foreground='#F2A09A' TextWrapping='Wrap' VerticalAlignment='Center'/>
    </DockPanel>
  </StackPanel>
</Border>";

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        public SetupWindow()
        {
            Title = "Duet setup";
            Width = 460;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = new SolidColorBrush(Color.FromRgb(0x0C, 0x0C, 0x0E));
            using (var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
                Icon = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            var root = (FrameworkElement)XamlReader.Parse(Layout);
            Content = root;
            SourceInitialized += (s, e) =>
            {
                var dark = 1;
                DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref dark, sizeof(int));
            };

            var installed = Installer.InstalledVersion;
            ((TextBlock)root.FindName("Heading")).Text = installed == null ? "Install Duet " + Installer.Version : "Update Duet " + installed + " to " + Installer.Version;
            ((TextBlock)root.FindName("Where")).Text = "Location: " + Installer.InstallDir;
            var startup = (ToggleButton)root.FindName("StartupSwitch");
            if (installed != null) startup.IsChecked = StartupShortcut.Exists;
            var install = (Button)root.FindName("InstallButton");
            install.Content = installed == null ? "Install" : "Update";
            ((Button)root.FindName("CancelButton")).Click += (s, e) => Close();
            install.Click += (s, e) =>
            {
                try
                {
                    Installer.Install(startup.IsChecked == true);
                }
                catch (Exception error) when (error is System.IO.IOException || error is UnauthorizedAccessException)
                {
                    ((TextBlock)root.FindName("Error")).Text = error.Message;
                    return;
                }
                Process.Start(new ProcessStartInfo(Installer.InstalledExe) { UseShellExecute = false });
                Close();
            };
        }
    }
}
