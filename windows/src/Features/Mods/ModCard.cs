using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Shapes;

namespace Duet
{
    sealed class ModCard : ContentControl
    {
        const string Layout = @"
<Grid>
  <Button x:Name='Whole' Style='{DynamicResource Card}'/>
  <DockPanel Margin='20'>
    <DockPanel DockPanel.Dock='Bottom' Height='36' Margin='0,16,0,0'>
      <Button x:Name='Act' DockPanel.Dock='Right' VerticalAlignment='Center' Margin='12,0,0,0'/>
      <Grid IsHitTestVisible='False'>
        <ContentControl x:Name='State' Style='{DynamicResource Pill}'/>
        <ProgressBar x:Name='Progress' Style='{DynamicResource Progress}' VerticalAlignment='Center'/>
      </Grid>
    </DockPanel>
    <DockPanel IsHitTestVisible='False'>
      <Border DockPanel.Dock='Left' Width='40' Height='40' CornerRadius='10' Background='{DynamicResource SurfaceOverlay}' VerticalAlignment='Top' Margin='0,2,14,0'><Path x:Name='Icon' Style='{DynamicResource Icon}' Stroke='{DynamicResource Text}' HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
      <StackPanel>
        <TextBlock x:Name='Title' Style='{DynamicResource BodyStrong}' TextTrimming='CharacterEllipsis' TextWrapping='NoWrap'/>
        <TextBlock x:Name='About' Style='{DynamicResource Muted}' Margin='0,2,0,0' MaxHeight='57' TextTrimming='CharacterEllipsis'/>
      </StackPanel>
    </DockPanel>
  </DockPanel>
</Grid>";

        readonly FrameworkElement root;
        Action act;

        public ModCard(Action open)
        {
            root = Design.Parse(Layout);
            Content = root;
            Focusable = false;
            Find<Button>("Whole").Click += (s, e) => open();
            Find<Button>("Act").Click += (s, e) => act();
        }

        T Find<T>(string name) where T : class => root.FindName(name) as T;

        public void Focus(bool onAct) => Find<Button>(onAct && Find<Button>("Act").IsVisible ? "Act" : "Whole").Focus();

        public void Show(string name, string about, string icon, string state, string tone, double? progress, string label, bool strong, Action run)
        {
            act = run;
            AutomationProperties.SetName(Find<Button>("Whole"), name);
            AutomationProperties.SetHelpText(Find<Button>("Whole"), state ?? "");
            Find<TextBlock>("Title").Text = name;
            Find<TextBlock>("About").Text = about;
            Find<TextBlock>("About").ToolTip = about;
            Find<Path>("Icon").Data = ModIcon.Of(icon);
            var words = Find<ContentControl>("State");
            words.Content = words.ToolTip = state;
            words.SetResourceReference(ForegroundProperty, tone);
            words.Visibility = progress == null && !string.IsNullOrEmpty(state) ? Visibility.Visible : Visibility.Collapsed;
            var bar = Find<ProgressBar>("Progress");
            bar.Visibility = progress == null ? Visibility.Collapsed : Visibility.Visible;
            bar.Value = progress ?? 0;
            AutomationProperties.SetName(bar, name);
            var button = Find<Button>("Act");
            button.Visibility = label == null ? Visibility.Collapsed : Visibility.Visible;
            button.Content = label;
            button.Style = (Style)root.FindResource(strong ? "AccentButton" : "Button");
            AutomationProperties.SetName(button, label + " " + name);
        }
    }
}
