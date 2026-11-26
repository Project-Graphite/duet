using System.Windows;
using System.Windows.Controls;

namespace Duet
{
    sealed class ScreenView : Page
    {
        const string Layout = @"
<StackPanel>
  <TextBlock Style='{StaticResource PageTitle}' Text='Screen'/>
  <TextBlock Style='{StaticResource Lead}' Text='See your phone&apos;s screen in a window on this PC, and use it with your mouse and keyboard.'/>
  <Border Style='{StaticResource Card}'>
    <StackPanel>
      <DockPanel>
        <ContentControl x:Name='StateBadge' DockPanel.Dock='Right' Style='{StaticResource Badge}'/>
        <TextBlock Style='{StaticResource CardTitle}' Text='Phone screen'/>
      </DockPanel>
      <TextBlock x:Name='StatusText' Style='{StaticResource Body}' Margin='0,8,0,0'/>
      <Button x:Name='MainButton' Style='{StaticResource Primary}' Margin='0,16,0,0'/>
    </StackPanel>
  </Border>
  <Border Style='{StaticResource Card}'>
    <StackPanel>
      <DockPanel>
        <ContentControl x:Name='ControlBadge' DockPanel.Dock='Right' Style='{StaticResource Badge}'/>
        <TextBlock Style='{StaticResource CardTitle}' Text='Control from this PC'/>
      </DockPanel>
      <TextBlock x:Name='ControlText' Style='{StaticResource Small}' Margin='0,8,0,0'/>
    </StackPanel>
  </Border>
  <Border Style='{StaticResource Card}'>
    <StackPanel>
      <TextBlock Style='{StaticResource CardTitle}' Text='Mouse and keyboard'/>
      <TextBlock Style='{StaticResource Small}' Margin='0,4,0,12' Text='The mirror window&apos;s title shows the same list. Typing goes to the field you tapped on the phone.'/>
      <Grid x:Name='ShortcutGrid'>
        <Grid.ColumnDefinitions><ColumnDefinition Width='Auto' MinWidth='120'/><ColumnDefinition/></Grid.ColumnDefinitions>
      </Grid>
    </StackPanel>
  </Border>
</StackPanel>";

        readonly ScreenFeature screen;

        public ScreenView(PhoneLink link, ScreenFeature screen) : base(link, new Feature[] { screen }, Layout)
        {
            this.screen = screen;
            WireAction("MainButton");
            var grid = Find<Grid>("ShortcutGrid");
            foreach (var shortcut in ScreenFeature.ShortcutList)
            {
                grid.RowDefinitions.Add(new RowDefinition());
                var key = new TextBlock { Text = shortcut.Item1, Style = Look("Key"), Margin = new Thickness(0, 4, 16, 4) };
                var meaning = new TextBlock { Text = shortcut.Item2, Style = Look("Small"), Margin = new Thickness(0, 4, 0, 4) };
                Grid.SetRow(key, grid.RowDefinitions.Count - 1);
                Grid.SetRow(meaning, grid.RowDefinitions.Count - 1);
                Grid.SetColumn(meaning, 1);
                grid.Children.Add(key);
                grid.Children.Add(meaning);
            }
        }

        public override void Render()
        {
            var on = screen.State == StreamState.On;
            Badge("StateBadge", on ? "On" : screen.State == StreamState.Connecting ? "Starting" : "Off", on ? "Live" : screen.State == StreamState.Connecting ? "Wip" : "Muted");
            Text("StatusText", screen.Status ?? "Connect your phone to show its screen here.");
            ShowAction("MainButton", screen.MainAction);
            var accessibility = Link.Grants?.Accessibility == true;
            var handsFree = Link.Grants?.SecureSettings == true;
            Badge("ControlBadge", on ? (screen.Control ? "On" : "Off") : handsFree || accessibility ? "Ready" : "Off", on && screen.Control ? "Live" : "Muted");
            Text("ControlText", on && screen.Control ? "Click, drag, scroll and type in the mirror window to use your phone."
                : handsFree ? "Duet turns control on by itself while the screen is showing, and off again afterwards."
                : accessibility ? "Duet's control service is on, so you can use the phone from the mirror window."
                : "To use the phone from this PC, turn on Duet in Accessibility settings on the phone, or set up Hands-free extras so Duet does it for you.");
        }
    }
}
