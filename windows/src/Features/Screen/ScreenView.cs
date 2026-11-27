using System;
using System.Windows;
using System.Windows.Controls;

namespace Duet
{
    sealed class ScreenView : Page
    {
        const string Layout = @"
<StackPanel>
  <TextBlock Style='{StaticResource PageTitle}' Text='Screen'/>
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
      <TextBlock x:Name='ControlText' Style='{StaticResource Small}' Margin='0,8,0,0' Text='Turn on Duet control in Accessibility settings on the phone, or set up Hands-free extras.'/>
    </StackPanel>
  </Border>
  <Border Style='{StaticResource Card}'>
    <StackPanel>
      <TextBlock Style='{StaticResource CardTitle}' Text='Smoothness'/>
      <Border Style='{StaticResource Segments}' Margin='0,8,0,16'><StackPanel x:Name='FpsOptions' Orientation='Horizontal'/></Border>
      <TextBlock Style='{StaticResource CardTitle}' Text='Sharpness'/>
      <Border Style='{StaticResource Segments}' Margin='0,8,0,16'><StackPanel x:Name='SizeOptions' Orientation='Horizontal'/></Border>
      <TextBlock Style='{StaticResource CardTitle}' Text='Quality'/>
      <Border Style='{StaticResource Segments}'><StackPanel x:Name='QualityOptions' Orientation='Horizontal'/></Border>
      <TextBlock x:Name='RateText' Style='{StaticResource Small}' Margin='0,12,0,0'/>
    </StackPanel>
  </Border>
  <Border Style='{StaticResource Card}'>
    <Expander Style='{StaticResource Disclosure}' Header='Mouse and keyboard'>
      <Grid x:Name='ShortcutGrid'>
        <Grid.ColumnDefinitions><ColumnDefinition Width='Auto' MinWidth='120'/><ColumnDefinition/></Grid.ColumnDefinitions>
      </Grid>
    </Expander>
  </Border>
</StackPanel>";

        readonly ScreenFeature screen;

        public ScreenView(PhoneLink link, ScreenFeature screen) : base(link, new Feature[] { screen }, Layout)
        {
            this.screen = screen;
            WireAction("MainButton");
            Options("FpsOptions", "Smoothness", new[] { Tuple.Create("Auto", (object)"auto"), Tuple.Create("30", (object)30), Tuple.Create("60", (object)60), Tuple.Create("90", (object)90), Tuple.Create("120", (object)120) }, screen.Fps);
            Options("SizeOptions", "Sharpness", new[] { Tuple.Create("1280", (object)1280), Tuple.Create("1920", (object)1920), Tuple.Create("2560", (object)2560), Tuple.Create("Native", (object)"native") }, screen.Size);
            Options("QualityOptions", "Quality", StreamQuality.Choices, screen.Quality);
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
            Text("StatusText", screen.Status ?? LinkText.State(Link));
            ShowAction("MainButton", screen.MainAction);
            var controllable = Link.Grants?.Accessibility == true || Link.Grants?.SecureSettings == true;
            Badge("ControlBadge", on ? (screen.Control ? "On" : "Off") : controllable ? "Ready" : "Off", on && screen.Control ? "Live" : "Muted");
            Show("ControlText", !(on && screen.Control || controllable));
            Text("RateText", screen.ActualFps + " fps" + (screen.DisplayRefresh != null ? " · phone display " + screen.DisplayRefresh + " Hz" : ""));
            Show("RateText", on && screen.ActualFps != null);
        }
    }
}