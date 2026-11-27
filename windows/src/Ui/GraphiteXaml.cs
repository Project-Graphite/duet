using System;
using System.Linq;
using System.Windows;
using System.Windows.Markup;

namespace Duet
{
    static class GraphiteXaml
    {
        static readonly Tuple<string, string, string>[] Tokens =
        {
            Tuple.Create("Paper", "#0C0C0E", "WindowColor"),
            Tuple.Create("Surface", "#131316", "WindowColor"),
            Tuple.Create("Raised", "#18181C", "WindowColor"),
            Tuple.Create("Line", "#26262C", "WindowTextColor"),
            Tuple.Create("LineSoft", "#1C1C21", "WindowTextColor"),
            Tuple.Create("CardLine", "#00000000", "WindowTextColor"),
            Tuple.Create("Ink", "#E8E8EA", "WindowTextColor"),
            Tuple.Create("Muted", "#8B8B95", "WindowTextColor"),
            Tuple.Create("Faint", "#7D7D87", "WindowTextColor"),
            Tuple.Create("Danger", "#F2A09A", "WindowTextColor"),
            Tuple.Create("Live", "#46B97A", "HighlightColor"),
            Tuple.Create("Wip", "#D7A54A", "HighlightColor"),
            Tuple.Create("OnInk", "#0C0C0E", "WindowColor")
        };

        static string Brushes => string.Concat(Tokens.Select(token => "<SolidColorBrush x:Key='" + token.Item1 + "' Color='"
            + (SystemParameters.HighContrast ? "{x:Static SystemColors." + token.Item3 + "}" : token.Item2) + "'/>"));

        static string Resources => @"
  <Border.Resources>
    " + Brushes + @"
    <Style x:Key='Focus'>
      <Setter Property='Control.Template'><Setter.Value><ControlTemplate>
        <Rectangle Margin='-3' RadiusX='10' RadiusY='10' Stroke='{StaticResource Ink}' StrokeThickness='2'/>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='PageTitle' TargetType='TextBlock'>
      <Setter Property='FontSize' Value='24'/><Setter Property='FontWeight' Value='SemiBold'/><Setter Property='Foreground' Value='{StaticResource Ink}'/>
      <Setter Property='TextWrapping' Value='Wrap'/><Setter Property='Margin' Value='0,0,0,8'/>
    </Style>
    <Style x:Key='Lead' TargetType='TextBlock'>
      <Setter Property='FontSize' Value='15'/><Setter Property='Foreground' Value='{StaticResource Muted}'/><Setter Property='TextWrapping' Value='Wrap'/>
      <Setter Property='LineHeight' Value='23'/><Setter Property='Margin' Value='0,0,0,24'/>
    </Style>
    <Style x:Key='CardTitle' TargetType='TextBlock'>
      <Setter Property='FontSize' Value='15'/><Setter Property='FontWeight' Value='SemiBold'/><Setter Property='Foreground' Value='{StaticResource Ink}'/><Setter Property='TextWrapping' Value='Wrap'/>
    </Style>
    <Style x:Key='Body' TargetType='TextBlock'>
      <Setter Property='FontSize' Value='15'/><Setter Property='Foreground' Value='{StaticResource Ink}'/><Setter Property='TextWrapping' Value='Wrap'/><Setter Property='LineHeight' Value='23'/>
    </Style>
    <Style x:Key='Small' TargetType='TextBlock'>
      <Setter Property='FontSize' Value='13'/><Setter Property='Foreground' Value='{StaticResource Muted}'/><Setter Property='TextWrapping' Value='Wrap'/><Setter Property='LineHeight' Value='20'/>
    </Style>
    <Style x:Key='Eyebrow' TargetType='TextBlock'>
      <Setter Property='FontSize' Value='12'/><Setter Property='Foreground' Value='{StaticResource Faint}'/><Setter Property='FontFamily' Value='Cascadia Mono, Consolas'/>
    </Style>
    <Style x:Key='Key' TargetType='TextBlock'>
      <Setter Property='FontSize' Value='13'/><Setter Property='Foreground' Value='{StaticResource Ink}'/><Setter Property='FontFamily' Value='Cascadia Mono, Consolas'/>
    </Style>
    <Style x:Key='Card' TargetType='Border'>
      <Setter Property='Background' Value='{StaticResource Surface}'/><Setter Property='BorderBrush' Value='{StaticResource CardLine}'/><Setter Property='BorderThickness' Value='1'/>
      <Setter Property='CornerRadius' Value='12'/><Setter Property='Padding' Value='20'/><Setter Property='Margin' Value='0,0,0,16'/>
    </Style>
    <Style x:Key='Badge' TargetType='ContentControl'>
      <Setter Property='Foreground' Value='{StaticResource Muted}'/><Setter Property='Focusable' Value='False'/><Setter Property='HorizontalAlignment' Value='Left'/><Setter Property='VerticalAlignment' Value='Center'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ContentControl'>
        <Border BorderBrush='{StaticResource Line}' BorderThickness='1' CornerRadius='11' Padding='8,1,10,2'>
          <StackPanel Orientation='Horizontal'>
            <Ellipse Width='6' Height='6' Margin='0,1,6,0' VerticalAlignment='Center' Fill='{TemplateBinding Foreground}'/>
            <ContentPresenter VerticalAlignment='Center' TextElement.FontSize='12' TextElement.Foreground='{TemplateBinding Foreground}'/>
          </StackPanel>
        </Border>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Secondary' TargetType='Button'>
      <Setter Property='Foreground' Value='{StaticResource Ink}'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
      <Setter Property='MinHeight' Value='36'/><Setter Property='HorizontalAlignment' Value='Left'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
        <Border x:Name='b' Background='Transparent' BorderBrush='{StaticResource Line}' BorderThickness='1' CornerRadius='8' Padding='16,6'>
          <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' TextElement.FontSize='14'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='{StaticResource Raised}'/><Setter TargetName='b' Property='BorderBrush' Value='{StaticResource Muted}'/></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Background' Value='{StaticResource Line}'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.5'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Primary' TargetType='Button'>
      <Setter Property='Foreground' Value='{StaticResource OnInk}'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
      <Setter Property='MinHeight' Value='36'/><Setter Property='HorizontalAlignment' Value='Left'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
        <Border x:Name='b' Background='{StaticResource Ink}' CornerRadius='8' Padding='18,6'>
          <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' TextElement.FontSize='14' TextElement.FontWeight='SemiBold'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Opacity' Value='0.9'/></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Opacity' Value='0.75'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter TargetName='b' Property='Background' Value='{StaticResource Line}'/><Setter Property='Foreground' Value='{StaticResource Muted}'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Quiet' TargetType='Button'>
      <Setter Property='Foreground' Value='{StaticResource Muted}'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
      <Setter Property='MinHeight' Value='36'/><Setter Property='HorizontalAlignment' Value='Left'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
        <Border x:Name='b' Background='Transparent' CornerRadius='8' Padding='12,6'>
          <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' TextElement.FontSize='14'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter Property='Foreground' Value='{StaticResource Ink}'/><Setter TargetName='b' Property='Background' Value='{StaticResource LineSoft}'/></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Background' Value='{StaticResource Line}'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.5'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='TitleLink' TargetType='Button'>
      <Setter Property='Foreground' Value='{StaticResource Ink}'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/><Setter Property='HorizontalAlignment' Value='Left'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
        <StackPanel Orientation='Horizontal' Background='Transparent'>
          <ContentPresenter VerticalAlignment='Center' TextElement.FontSize='15' TextElement.FontWeight='SemiBold'/>
          <TextBlock x:Name='chevron' Text='&#xE76C;' FontFamily='Segoe Fluent Icons, Segoe MDL2 Assets' FontSize='11' Foreground='{StaticResource Muted}' VerticalAlignment='Center' Margin='8,1,0,0'/>
        </StackPanel>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='chevron' Property='Foreground' Value='{StaticResource Ink}'/></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter Property='Opacity' Value='0.75'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Destructive' TargetType='Button' BasedOn='{StaticResource Secondary}'><Setter Property='Foreground' Value='{StaticResource Danger}'/></Style>
    <Style x:Key='ToggleRow' TargetType='ToggleButton'>
      <Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/><Setter Property='Margin' Value='0,0,0,16'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ToggleButton'>
        <DockPanel Background='Transparent'>
          <Grid DockPanel.Dock='Right' Width='40' Height='22' Margin='16,0,0,0' VerticalAlignment='Top'>
            <Border x:Name='track' CornerRadius='11' Background='{StaticResource Line}'/>
            <Ellipse x:Name='thumb' Width='16' Height='16' Margin='3,0,3,0' Fill='{StaticResource Muted}' HorizontalAlignment='Left'/>
          </Grid>
          <StackPanel>
            <ContentPresenter TextElement.FontSize='15' TextElement.Foreground='{StaticResource Ink}'>
              <ContentPresenter.Resources><Style TargetType='TextBlock'><Setter Property='TextWrapping' Value='Wrap'/></Style></ContentPresenter.Resources>
            </ContentPresenter>
            <TextBlock x:Name='detail' Text='{TemplateBinding Tag}' FontSize='13' LineHeight='20' Foreground='{StaticResource Muted}' TextWrapping='Wrap' Margin='0,2,0,0'/>
          </StackPanel>
        </DockPanel>
        <ControlTemplate.Triggers>
          <Trigger Property='IsChecked' Value='True'>
            <Setter TargetName='track' Property='Background' Value='{StaticResource Ink}'/><Setter TargetName='thumb' Property='Fill' Value='{StaticResource OnInk}'/><Setter TargetName='thumb' Property='HorizontalAlignment' Value='Right'/>
          </Trigger>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='thumb' Property='Fill' Value='{StaticResource Ink}'/></Trigger>
          <MultiTrigger><MultiTrigger.Conditions><Condition Property='IsMouseOver' Value='True'/><Condition Property='IsChecked' Value='True'/></MultiTrigger.Conditions><Setter TargetName='thumb' Property='Fill' Value='{StaticResource OnInk}'/><Setter TargetName='track' Property='Opacity' Value='0.9'/></MultiTrigger>
          <Trigger Property='IsPressed' Value='True'><Setter TargetName='track' Property='Opacity' Value='0.75'/></Trigger>
          <Trigger Property='Tag' Value='{x:Null}'><Setter TargetName='detail' Property='Visibility' Value='Collapsed'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.5'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Segment' TargetType='RadioButton'>
      <Setter Property='Foreground' Value='{StaticResource Muted}'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RadioButton'>
        <Border x:Name='b' Background='Transparent' CornerRadius='6' Padding='12,6' MinHeight='30'>
          <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' TextElement.FontSize='13'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter Property='Foreground' Value='{StaticResource Ink}'/><Setter TargetName='b' Property='Background' Value='{StaticResource LineSoft}'/></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Background' Value='{StaticResource Line}'/></Trigger>
          <Trigger Property='IsChecked' Value='True'><Setter TargetName='b' Property='Background' Value='{StaticResource Ink}'/><Setter Property='Foreground' Value='{StaticResource OnInk}'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.4'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Segments' TargetType='Border'>
      <Setter Property='BorderBrush' Value='{StaticResource Line}'/><Setter Property='BorderThickness' Value='1'/><Setter Property='CornerRadius' Value='8'/><Setter Property='Padding' Value='2'/>
      <Setter Property='HorizontalAlignment' Value='Left'/><Setter Property='Margin' Value='0,8,0,0'/>
    </Style>
    <Style x:Key='Nav' TargetType='RadioButton'>
      <Setter Property='Foreground' Value='{StaticResource Muted}'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/><Setter Property='Margin' Value='0,0,0,2'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RadioButton'>
        <Grid>
          <Border x:Name='b' Background='Transparent' CornerRadius='8' Padding='12,8'>
            <ContentPresenter VerticalAlignment='Center' TextElement.FontSize='14'/>
          </Border>
          <Border x:Name='mark' Width='3' Height='16' CornerRadius='1.5' HorizontalAlignment='Left' Background='{StaticResource Ink}' Visibility='Hidden'/>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter Property='Foreground' Value='{StaticResource Ink}'/><Setter TargetName='b' Property='Background' Value='{StaticResource LineSoft}'/></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Background' Value='{StaticResource Line}'/></Trigger>
          <Trigger Property='IsChecked' Value='True'><Setter Property='Foreground' Value='{StaticResource Ink}'/><Setter TargetName='b' Property='Background' Value='{StaticResource LineSoft}'/><Setter TargetName='mark' Property='Visibility' Value='Visible'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Disclosure' TargetType='Expander'>
      <Setter Property='Foreground' Value='{StaticResource Ink}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Expander'>
        <StackPanel>
          <ToggleButton x:Name='head' IsChecked='{Binding IsExpanded, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}' Cursor='Hand' FocusVisualStyle='{StaticResource Focus}' Foreground='{StaticResource Ink}'
                        AutomationProperties.Name='{Binding Header, RelativeSource={RelativeSource TemplatedParent}}' HorizontalAlignment='Left'>
            <ToggleButton.Template><ControlTemplate TargetType='ToggleButton'>
              <StackPanel Orientation='Horizontal' Background='Transparent'>
                <TextBlock x:Name='chevron' Text='&#xE76C;' FontFamily='Segoe Fluent Icons, Segoe MDL2 Assets' FontSize='12' Foreground='{StaticResource Muted}' VerticalAlignment='Center' Margin='0,0,10,0'/>
                <ContentPresenter VerticalAlignment='Center' TextElement.FontSize='15' TextElement.FontWeight='SemiBold'/>
              </StackPanel>
              <ControlTemplate.Triggers>
                <Trigger Property='IsChecked' Value='True'><Setter TargetName='chevron' Property='Text' Value='&#xE70D;'/></Trigger>
                <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='chevron' Property='Foreground' Value='{StaticResource Ink}'/></Trigger>
                <Trigger Property='IsPressed' Value='True'><Setter Property='Opacity' Value='0.75'/></Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate></ToggleButton.Template>
            <ContentPresenter ContentSource='Header' TextElement.FontSize='15' TextElement.FontWeight='SemiBold' TextElement.Foreground='{StaticResource Ink}'/>
          </ToggleButton>
          <ContentPresenter x:Name='body' Margin='0,16,0,0' Visibility='Collapsed'/>
        </StackPanel>
        <ControlTemplate.Triggers><Trigger Property='IsExpanded' Value='True'><Setter TargetName='body' Property='Visibility' Value='Visible'/></Trigger></ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Empty' TargetType='ContentControl'>
      <Setter Property='Focusable' Value='False'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ContentControl'>
        <StackPanel Margin='0,24' HorizontalAlignment='Center' MaxWidth='360'>
          <ContentPresenter HorizontalAlignment='Center' TextElement.FontSize='15' TextElement.FontWeight='SemiBold' TextElement.Foreground='{StaticResource Ink}'/>
          <TextBlock Text='{TemplateBinding Tag}' FontSize='13' LineHeight='20' Foreground='{StaticResource Muted}' TextWrapping='Wrap' TextAlignment='Center' Margin='0,6,0,0'/>
        </StackPanel>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Scroller' TargetType='ScrollViewer'>
      <Setter Property='Focusable' Value='False'/><Setter Property='VerticalScrollBarVisibility' Value='Auto'/><Setter Property='HorizontalScrollBarVisibility' Value='Disabled'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollViewer'>
        <Grid Background='Transparent'>
          <ScrollContentPresenter Margin='{TemplateBinding Padding}' CanContentScroll='{TemplateBinding CanContentScroll}'/>
          <ScrollBar x:Name='PART_VerticalScrollBar' HorizontalAlignment='Right' Margin='0,4,6,4' Value='{TemplateBinding VerticalOffset}' Maximum='{TemplateBinding ScrollableHeight}'
                     ViewportSize='{TemplateBinding ViewportHeight}' Visibility='{TemplateBinding ComputedVerticalScrollBarVisibility}'/>
        </Grid>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Invisible' TargetType='RepeatButton'><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></Setter.Value></Setter></Style>
    <Style TargetType='ScrollBar'>
      <Setter Property='Width' Value='6'/><Setter Property='MinWidth' Value='6'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
        <Track x:Name='PART_Track' IsDirectionReversed='True'>
          <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Style='{StaticResource Invisible}'/></Track.DecreaseRepeatButton>
          <Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Style='{StaticResource Invisible}'/></Track.IncreaseRepeatButton>
          <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'>
            <Border x:Name='t' CornerRadius='3' Background='{StaticResource Line}'/>
            <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='t' Property='Background' Value='{StaticResource Muted}'/></Trigger></ControlTemplate.Triggers>
          </ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
        </Track>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
  </Border.Resources>";

        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        public static void DarkTitleBar(Window window) => window.SourceInitialized += (s, e) =>
        {
            var dark = SystemParameters.HighContrast ? 0 : 1;
            DwmSetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(window).Handle, 20, ref dark, sizeof(int));
        };

        public static FrameworkElement Parse(string content) => (FrameworkElement)XamlReader.Parse(
            "<Border xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TextElement.FontFamily='Segoe UI Variable Text, Segoe UI'>"
            + Resources + "<Border TextElement.Foreground='{StaticResource Ink}'>" + content + "</Border></Border>");
    }
}
