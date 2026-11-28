using System;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Win32;

namespace Duet
{
    public static class Design
    {
        public static readonly DependencyProperty GlyphProperty = DependencyProperty.RegisterAttached("Glyph", typeof(Geometry), typeof(Design), new FrameworkPropertyMetadata(null));

        public static Geometry GetGlyph(DependencyObject element) => (Geometry)element.GetValue(GlyphProperty);

        public static void SetGlyph(DependencyObject element, Geometry value) => element.SetValue(GlyphProperty, value);

        public static readonly DependencyProperty BadgeProperty = DependencyProperty.RegisterAttached("Badge", typeof(string), typeof(Design), new FrameworkPropertyMetadata(null));

        public static string GetBadge(DependencyObject element) => (string)element.GetValue(BadgeProperty);

        public static void SetBadge(DependencyObject element, string value) => element.SetValue(BadgeProperty, value);

        public static object Tip(string label, string shortcut)
        {
            if (shortcut == null) return label;
            var keys = new TextBlock { Text = shortcut, Margin = new Thickness(12, 0, 0, 0) };
            keys.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
            return new StackPanel { Orientation = Orientation.Horizontal, Children = { new TextBlock { Text = label }, keys } };
        }

        static readonly string Namespaces = "xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' xmlns:duet='clr-namespace:Duet;assembly=" + typeof(Design).Assembly.GetName().Name + "'";

        public static readonly ResourceDictionary Shared = Build();

        public static bool Dark { get; private set; }

        public static event Action ThemeChanged;

        static string Weight(int weight) => weight >= 700 ? "Bold" : weight >= 600 ? "SemiBold" : weight >= 500 ? "Medium" : "Normal";

        static string Number(double value) => value.ToString(CultureInfo.InvariantCulture);

        static string Type(string key, double size, double line, int weight, string font = "{x:Null}") => @"
    <Style x:Key='" + key + @"' TargetType='TextBlock'>
      <Setter Property='FontSize' Value='" + Number(size) + @"'/><Setter Property='LineHeight' Value='" + Number(line) + @"'/><Setter Property='FontWeight' Value='" + Weight(weight) + @"'/>
      <Setter Property='TextWrapping' Value='Wrap'/><Setter Property='Foreground' Value='{DynamicResource Text}'/>" + (font == "{x:Null}" ? "" : "<Setter Property='FontFamily' Value='" + font + "'/>") + @"
    </Style>";

        static string Styles => @"
<ResourceDictionary " + Namespaces + @">
    <Style x:Key='FocusRing'>
      <Setter Property='Control.Template'><Setter.Value><ControlTemplate>
        <Rectangle Margin='-3' RadiusX='10' RadiusY='10' Stroke='{DynamicResource Accent}' StrokeThickness='2'/>
      </ControlTemplate></Setter.Value></Setter>
    </Style>"
            + Type("Display", DesignTokens.TypeScale.Display.Size, DesignTokens.TypeScale.Display.Line, DesignTokens.TypeScale.Display.Weight)
            + Type("Title", DesignTokens.TypeScale.Title.Size, DesignTokens.TypeScale.Title.Line, DesignTokens.TypeScale.Title.Weight)
            + Type("Headline", DesignTokens.TypeScale.Headline.Size, DesignTokens.TypeScale.Headline.Line, DesignTokens.TypeScale.Headline.Weight)
            + Type("Body", DesignTokens.TypeScale.Body.Size, DesignTokens.TypeScale.Body.Line, DesignTokens.TypeScale.Body.Weight)
            + Type("BodyStrong", DesignTokens.TypeScale.BodyStrong.Size, DesignTokens.TypeScale.BodyStrong.Line, DesignTokens.TypeScale.BodyStrong.Weight)
            + Type("Label", DesignTokens.TypeScale.Label.Size, DesignTokens.TypeScale.Label.Line, DesignTokens.TypeScale.Label.Weight)
            + Type("Caption", DesignTokens.TypeScale.Caption.Size, DesignTokens.TypeScale.Caption.Line, DesignTokens.TypeScale.Caption.Weight)
            + Type("Mono", DesignTokens.TypeScale.Mono.Size, DesignTokens.TypeScale.Mono.Line, DesignTokens.TypeScale.Mono.Weight, "Cascadia Mono, Consolas") + @"
    <Style x:Key='Muted' TargetType='TextBlock' BasedOn='{StaticResource Caption}'><Setter Property='Foreground' Value='{DynamicResource TextMuted}'/><Setter Property='FontSize' Value='13'/><Setter Property='LineHeight' Value='19'/></Style>
    <Style x:Key='Lead' TargetType='TextBlock' BasedOn='{StaticResource Body}'><Setter Property='Foreground' Value='{DynamicResource TextMuted}'/><Setter Property='Margin' Value='0,0,0," + Number(DesignTokens.Space.Xl) + @"'/></Style>
    <Style x:Key='PageTitle' TargetType='TextBlock' BasedOn='{StaticResource Title}'><Setter Property='Margin' Value='0,0,0," + Number(DesignTokens.Space.L) + @"'/></Style>
    <Style x:Key='Panel' TargetType='Border'>
      <Setter Property='Background' Value='{DynamicResource Surface}'/><Setter Property='CornerRadius' Value='" + Number(DesignTokens.Radius.L) + @"'/>
      <Setter Property='Padding' Value='" + Number(DesignTokens.Space.L + 4) + @"'/><Setter Property='Margin' Value='0,0,0," + Number(DesignTokens.Space.M) + @"'/>
    </Style>
    <Style x:Key='Inset' TargetType='Border'>
      <Setter Property='Background' Value='{DynamicResource SurfaceRaised}'/><Setter Property='CornerRadius' Value='" + Number(DesignTokens.Radius.M) + @"'/><Setter Property='Padding' Value='" + Number(DesignTokens.Space.M) + @"'/>
    </Style>
    <Style x:Key='Pill' TargetType='ContentControl'>
      <Setter Property='Foreground' Value='{DynamicResource TextMuted}'/><Setter Property='Focusable' Value='False'/><Setter Property='HorizontalAlignment' Value='Left'/><Setter Property='VerticalAlignment' Value='Center'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ContentControl'>
        <Border Background='{DynamicResource SurfaceRaised}' CornerRadius='" + Number(DesignTokens.Radius.Full) + @"' Padding='8,2,10,3'>
          <StackPanel Orientation='Horizontal'>
            <Ellipse Width='6' Height='6' Margin='0,1,6,0' VerticalAlignment='Center' Fill='{TemplateBinding Foreground}'/>
            <ContentPresenter VerticalAlignment='Center' TextElement.FontSize='12' TextElement.FontWeight='Medium' TextElement.Foreground='{TemplateBinding Foreground}'/>
          </StackPanel>
        </Border>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Icon' TargetType='Path'>
      <Setter Property='Width' Value='24'/><Setter Property='Height' Value='24'/><Setter Property='Stretch' Value='None'/>
      <Setter Property='StrokeThickness' Value='" + Number(DesignIcons.Stroke) + @"'/><Setter Property='StrokeStartLineCap' Value='Round'/><Setter Property='StrokeEndLineCap' Value='Round'/><Setter Property='StrokeLineJoin' Value='Round'/>
      <Setter Property='Stroke' Value='{DynamicResource TextMuted}'/><Setter Property='SnapsToDevicePixels' Value='True'/>
    </Style>
    <Style x:Key='ButtonBase' TargetType='ButtonBase'>
      <Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='Background' Value='{DynamicResource SurfaceRaised}'/><Setter Property='Cursor' Value='Hand'/>
      <Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/><Setter Property='MinHeight' Value='36'/><Setter Property='HorizontalAlignment' Value='Left'/><Setter Property='Padding' Value='16,7'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ButtonBase'>
        <Border x:Name='b' Background='{TemplateBinding Background}' CornerRadius='" + Number(DesignTokens.Radius.S) + @"' Padding='{TemplateBinding Padding}'>
          <StackPanel Orientation='Horizontal' HorizontalAlignment='Center' VerticalAlignment='Center'>
            <Path x:Name='glyph' Data='{Binding (duet:Design.Glyph), RelativeSource={RelativeSource TemplatedParent}}' Style='{StaticResource Icon}' Stroke='{TemplateBinding Foreground}' Margin='0,0,8,0'/>
            <ContentPresenter VerticalAlignment='Center' TextElement.FontSize='14' TextElement.FontWeight='Medium'/>
          </StackPanel>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Opacity' Value='0.86'/></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Opacity' Value='0.75'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger>
          <Trigger Property='duet:Design.Glyph' Value='{x:Null}'><Setter TargetName='glyph' Property='Visibility' Value='Collapsed'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Button' TargetType='Button' BasedOn='{StaticResource ButtonBase}'/>
    <Style x:Key='AccentButton' TargetType='Button' BasedOn='{StaticResource ButtonBase}'>
      <Setter Property='Background' Value='{DynamicResource Accent}'/><Setter Property='Foreground' Value='{DynamicResource OnAccent}'/>
    </Style>
    <Style x:Key='SubtleButton' TargetType='Button' BasedOn='{StaticResource ButtonBase}'>
      <Setter Property='Background' Value='Transparent'/><Setter Property='Foreground' Value='{DynamicResource TextMuted}'/><Setter Property='Padding' Value='12,7'/>
    </Style>
    <Style x:Key='DangerButton' TargetType='Button' BasedOn='{StaticResource ButtonBase}'><Setter Property='Foreground' Value='{DynamicResource Danger}'/></Style>
    <Style x:Key='IconButton' TargetType='ButtonBase'>
      <Setter Property='Foreground' Value='{DynamicResource TextMuted}'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/>
      <Setter Property='Width' Value='36'/><Setter Property='Height' Value='36'/><Setter Property='VerticalAlignment' Value='Center'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ButtonBase'>
        <Border x:Name='b' Background='Transparent' CornerRadius='" + Number(DesignTokens.Radius.S) + @"'>
          <Path Data='{Binding (duet:Design.Glyph), RelativeSource={RelativeSource TemplatedParent}}' Style='{StaticResource Icon}' Stroke='{TemplateBinding Foreground}' HorizontalAlignment='Center' VerticalAlignment='Center'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource SurfaceOverlay}'/><Setter Property='Foreground' Value='{DynamicResource Text}'/></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Opacity' Value='0.75'/></Trigger>
          <Trigger Property='ToggleButton.IsChecked' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource SurfaceOverlay}'/><Setter Property='Foreground' Value='{DynamicResource Text}'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Chip' TargetType='ButtonBase'>
      <Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/><Setter Property='Margin' Value='0,0,8,8'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ButtonBase'>
        <Border x:Name='b' Background='{DynamicResource SurfaceRaised}' CornerRadius='" + Number(DesignTokens.Radius.Full) + @"' Padding='10,6,14,6'>
          <StackPanel Orientation='Horizontal'>
            <Path x:Name='glyph' Data='{Binding (duet:Design.Glyph), RelativeSource={RelativeSource TemplatedParent}}' Style='{StaticResource Icon}' Margin='0,0,6,0'/>
            <ContentPresenter VerticalAlignment='Center' TextElement.FontSize='13' TextElement.FontWeight='Medium'/>
          </StackPanel>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource SurfaceOverlay}'/></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Opacity' Value='0.75'/></Trigger>
          <Trigger Property='ToggleButton.IsChecked' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource SurfaceOverlay}'/></Trigger>
          <Trigger Property='duet:Design.Glyph' Value='{x:Null}'><Setter TargetName='glyph' Property='Visibility' Value='Collapsed'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='LinkHeading' TargetType='Button'>
      <Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/><Setter Property='HorizontalAlignment' Value='Left'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
        <StackPanel Orientation='Horizontal' Background='Transparent'>
          <ContentPresenter VerticalAlignment='Center' TextElement.FontSize='" + Number(DesignTokens.TypeScale.Body.Size) + @"' TextElement.FontWeight='SemiBold'/>
          <Path x:Name='chevron' Data='{DynamicResource Icon.Chevron}' Style='{StaticResource Icon}' Margin='0,1,0,0' RenderTransformOrigin='0.5,0.5'><Path.RenderTransform><RotateTransform Angle='-90'/></Path.RenderTransform></Path>
        </StackPanel>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='chevron' Property='Stroke' Value='{DynamicResource Text}'/></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter Property='Opacity' Value='0.75'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Switch' TargetType='ToggleButton'>
      <Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/><Setter Property='Margin' Value='0,0,0," + Number(DesignTokens.Space.M) + @"'/><Setter Property='Foreground' Value='{DynamicResource Text}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ToggleButton'>
        <DockPanel Background='Transparent'>
          <Grid DockPanel.Dock='Right' Width='40' Height='22' Margin='16,1,0,0' VerticalAlignment='Top'>
            <Border x:Name='track' CornerRadius='11' Background='{DynamicResource SurfaceOverlay}' BorderBrush='{DynamicResource OutlineStrong}' BorderThickness='1'/>
            <Ellipse x:Name='thumb' Width='14' Height='14' Margin='4,0' Fill='{DynamicResource TextMuted}' HorizontalAlignment='Left'/>
          </Grid>
          <StackPanel>
            <ContentPresenter TextElement.FontSize='" + Number(DesignTokens.TypeScale.Body.Size) + @"' TextElement.Foreground='{TemplateBinding Foreground}'>
              <ContentPresenter.Resources><Style TargetType='TextBlock'><Setter Property='TextWrapping' Value='Wrap'/></Style></ContentPresenter.Resources>
            </ContentPresenter>
            <TextBlock x:Name='detail' Text='{TemplateBinding Tag}' FontSize='13' LineHeight='19' Foreground='{DynamicResource TextMuted}' TextWrapping='Wrap' Margin='0,2,0,0'/>
          </StackPanel>
        </DockPanel>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='thumb' Property='Fill' Value='{DynamicResource Text}'/></Trigger>
          <Trigger Property='IsChecked' Value='True'>
            <Setter TargetName='track' Property='Background' Value='{DynamicResource Accent}'/><Setter TargetName='track' Property='BorderBrush' Value='{DynamicResource Accent}'/>
            <Setter TargetName='thumb' Property='Fill' Value='{DynamicResource OnAccent}'/><Setter TargetName='thumb' Property='HorizontalAlignment' Value='Right'/>
          </Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter TargetName='track' Property='Opacity' Value='0.75'/></Trigger>
          <Trigger Property='Tag' Value='{x:Null}'><Setter TargetName='detail' Property='Visibility' Value='Collapsed'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='SegmentItem' TargetType='RadioButton'>
      <Setter Property='Foreground' Value='{DynamicResource TextMuted}'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RadioButton'>
        <Border x:Name='b' Background='Transparent' CornerRadius='6' Padding='12,5' MinHeight='30'>
          <Grid HorizontalAlignment='Center' VerticalAlignment='Center'><ContentPresenter TextElement.FontSize='13' TextElement.FontWeight='SemiBold' Visibility='Hidden'/><ContentPresenter x:Name='label' TextElement.FontSize='13' TextElement.FontWeight='Medium'/></Grid>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource SurfaceOverlay}'/><Setter Property='Foreground' Value='{DynamicResource Text}'/></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Opacity' Value='0.75'/></Trigger>
          <Trigger Property='IsChecked' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource Background}'/><Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter TargetName='label' Property='TextElement.FontWeight' Value='SemiBold'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.4'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='SegmentGroup' TargetType='Border'>
      <Setter Property='Background' Value='{DynamicResource SurfaceRaised}'/><Setter Property='CornerRadius' Value='" + Number(DesignTokens.Radius.S) + @"'/><Setter Property='Padding' Value='3'/>
      <Setter Property='HorizontalAlignment' Value='Left'/><Setter Property='Margin' Value='0,8,0,0'/>
    </Style>
    <Style x:Key='RailItem' TargetType='RadioButton'>
      <Setter Property='Foreground' Value='{DynamicResource TextMuted}'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/><Setter Property='Margin' Value='0,0,0,2'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RadioButton'>
        <Grid>
          <Border x:Name='b' Background='Transparent' CornerRadius='" + Number(DesignTokens.Radius.S) + @"' Padding='10,5'>
            <StackPanel Orientation='Horizontal'>
              <Path Data='{Binding (duet:Design.Glyph), RelativeSource={RelativeSource TemplatedParent}}' Style='{StaticResource Icon}' Stroke='{TemplateBinding Foreground}'/>
              <Grid Margin='12,0,0,0' VerticalAlignment='Center' Visibility='{DynamicResource RailLabels}'><ContentPresenter TextElement.FontSize='14' TextElement.FontWeight='SemiBold' Visibility='Hidden'/><ContentPresenter x:Name='label' TextElement.FontSize='14'/></Grid>
            </StackPanel>
          </Border>
          <Border x:Name='count' Background='{DynamicResource Accent}' CornerRadius='8' MinWidth='16' Height='16' Padding='4,0' HorizontalAlignment='Right' VerticalAlignment='Top' Margin='0,3,3,0' IsHitTestVisible='False'>
            <TextBlock Text='{Binding (duet:Design.Badge), RelativeSource={RelativeSource TemplatedParent}}' FontSize='10' FontWeight='SemiBold' Foreground='{DynamicResource OnAccent}' VerticalAlignment='Center' HorizontalAlignment='Center'/>
          </Border>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property='duet:Design.Badge' Value='{x:Null}'><Setter TargetName='count' Property='Visibility' Value='Collapsed'/></Trigger>
          <Trigger Property='IsMouseOver' Value='True'><Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter TargetName='b' Property='Background' Value='{DynamicResource SurfaceRaised}'/></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Opacity' Value='0.75'/></Trigger>
          <Trigger Property='IsChecked' Value='True'><Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter TargetName='b' Property='Background' Value='{DynamicResource SurfaceOverlay}'/><Setter TargetName='label' Property='TextElement.FontWeight' Value='SemiBold'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Disclosure' TargetType='Expander'>
      <Setter Property='Foreground' Value='{DynamicResource Text}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Expander'>
        <StackPanel>
          <ToggleButton x:Name='head' IsChecked='{Binding IsExpanded, RelativeSource={RelativeSource TemplatedParent}, Mode=TwoWay}' Cursor='Hand' FocusVisualStyle='{StaticResource FocusRing}'
                        AutomationProperties.Name='{Binding Header, RelativeSource={RelativeSource TemplatedParent}}' HorizontalAlignment='Left'>
            <ToggleButton.Template><ControlTemplate TargetType='ToggleButton'>
              <StackPanel Orientation='Horizontal' Background='Transparent'>
                <Path x:Name='chevron' Data='{DynamicResource Icon.Chevron}' Style='{StaticResource Icon}' Margin='0,0,6,0' RenderTransformOrigin='0.5,0.5'><Path.RenderTransform><RotateTransform x:Name='turn' Angle='-90'/></Path.RenderTransform></Path>
                <ContentPresenter VerticalAlignment='Center' TextElement.FontSize='15' TextElement.FontWeight='SemiBold' TextElement.Foreground='{DynamicResource Text}'/>
              </StackPanel>
              <ControlTemplate.Triggers>
                <Trigger Property='IsChecked' Value='True'><Setter TargetName='chevron' Property='RenderTransform'><Setter.Value><RotateTransform Angle='0'/></Setter.Value></Setter></Trigger>
                <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='chevron' Property='Stroke' Value='{DynamicResource Text}'/></Trigger>
                <Trigger Property='IsPressed' Value='True'><Setter Property='Opacity' Value='0.75'/></Trigger>
              </ControlTemplate.Triggers>
            </ControlTemplate></ToggleButton.Template>
            <ContentPresenter ContentSource='Header' TextElement.FontSize='15' TextElement.FontWeight='SemiBold' TextElement.Foreground='{DynamicResource Text}'/>
          </ToggleButton>
          <ContentPresenter x:Name='body' Margin='0,14,0,0' Visibility='Collapsed'/>
        </StackPanel>
        <ControlTemplate.Triggers><Trigger Property='IsExpanded' Value='True'><Setter TargetName='body' Property='Visibility' Value='Visible'/></Trigger></ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Empty' TargetType='ContentControl'>
      <Setter Property='Focusable' Value='False'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ContentControl'>
        <StackPanel Margin='0,32' HorizontalAlignment='Center' MaxWidth='360'>
          <Path x:Name='glyph' Data='{Binding (duet:Design.Glyph), RelativeSource={RelativeSource TemplatedParent}}' Style='{StaticResource Icon}' HorizontalAlignment='Center' Margin='0,0,0,8'/>
          <ContentPresenter HorizontalAlignment='Center' TextElement.FontSize='15' TextElement.FontWeight='SemiBold' TextElement.Foreground='{DynamicResource Text}'/>
          <TextBlock x:Name='hint' Text='{TemplateBinding Tag}' FontSize='13' LineHeight='19' Foreground='{DynamicResource TextMuted}' TextWrapping='Wrap' TextAlignment='Center' Margin='0,6,0,0'/>
        </StackPanel>
        <ControlTemplate.Triggers>
          <Trigger Property='duet:Design.Glyph' Value='{x:Null}'><Setter TargetName='glyph' Property='Visibility' Value='Collapsed'/></Trigger>
          <Trigger Property='Tag' Value='{x:Null}'><Setter TargetName='hint' Property='Visibility' Value='Collapsed'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Skeleton' TargetType='Border'>
      <Setter Property='Background' Value='{DynamicResource SurfaceRaised}'/><Setter Property='CornerRadius' Value='6'/><Setter Property='Height' Value='14'/><Setter Property='Margin' Value='0,0,0,10'/><Setter Property='HorizontalAlignment' Value='Stretch'/>
    </Style>
    <Style x:Key='SettingsSheet' TargetType='Border'>
      <Setter Property='Background' Value='{DynamicResource Surface}'/><Setter Property='CornerRadius' Value='" + Number(DesignTokens.Radius.L) + @"'/>
      <Setter Property='Padding' Value='20,4'/><Setter Property='Margin' Value='0,0,0," + Number(DesignTokens.Space.L) + @"'/>
    </Style>
    <Style x:Key='SettingRow' TargetType='Border'>
      <Setter Property='BorderBrush' Value='{DynamicResource Outline}'/><Setter Property='BorderThickness' Value='0,0,0,1'/><Setter Property='Padding' Value='0,12'/>
    </Style>
    <Style x:Key='SettingLabel' TargetType='TextBlock' BasedOn='{StaticResource Body}'><Setter Property='VerticalAlignment' Value='Center'/></Style>
    <Style x:Key='Field' TargetType='TextBox'>
      <Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='CaretBrush' Value='{DynamicResource Text}'/><Setter Property='SelectionBrush' Value='{DynamicResource Accent}'/>
      <Setter Property='FontSize' Value='14'/><Setter Property='MinHeight' Value='38'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TextBox'>
        <Border x:Name='b' Background='{DynamicResource SurfaceRaised}' BorderBrush='Transparent' BorderThickness='1.5' CornerRadius='" + Number(DesignTokens.Radius.S) + @"' Padding='10,7'>
          <Grid>
            <TextBlock x:Name='hint' Text='{TemplateBinding Tag}' Foreground='{DynamicResource TextFaint}' FontSize='14' Margin='2,0' Visibility='Collapsed' IsHitTestVisible='False'/>
            <ScrollViewer x:Name='PART_ContentHost' Focusable='False' VerticalScrollBarVisibility='Hidden' HorizontalScrollBarVisibility='Hidden'/>
          </Grid>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='Text' Value=''><Setter TargetName='hint' Property='Visibility' Value='Visible'/></Trigger>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource Outline}'/></Trigger>
          <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='{DynamicResource Accent}'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.45'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='SeekRepeat' TargetType='RepeatButton'>
      <Setter Property='Focusable' Value='False'/><Setter Property='OverridesDefaultStyle' Value='True'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RepeatButton'>
        <Border Background='Transparent'><Border Height='4' CornerRadius='2' Background='{TemplateBinding Background}' VerticalAlignment='Center'/></Border>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Seek' TargetType='Slider'>
      <Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/><Setter Property='IsMoveToPointEnabled' Value='True'/><Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Slider'>
        <Track x:Name='PART_Track' Height='20'>
          <Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge' Style='{StaticResource SeekRepeat}' Background='{DynamicResource Accent}'/></Track.DecreaseRepeatButton>
          <Track.IncreaseRepeatButton><RepeatButton Command='Slider.IncreaseLarge' Style='{StaticResource SeekRepeat}' Background='{DynamicResource SurfaceOverlay}'/></Track.IncreaseRepeatButton>
          <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'>
            <Ellipse x:Name='t' Width='14' Height='14' Fill='{DynamicResource Text}'/>
            <ControlTemplate.Triggers><Trigger Property='IsDragging' Value='True'><Setter TargetName='t' Property='Fill' Value='{DynamicResource Accent}'/></Trigger></ControlTemplate.Triggers>
          </ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
        </Track>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Scroller' TargetType='ScrollViewer'>
      <Setter Property='Focusable' Value='False'/><Setter Property='VerticalScrollBarVisibility' Value='Auto'/><Setter Property='HorizontalScrollBarVisibility' Value='Disabled'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollViewer'>
        <Grid Background='Transparent'>
          <ScrollContentPresenter Margin='{TemplateBinding Padding}' CanContentScroll='{TemplateBinding CanContentScroll}'/>
          <ScrollBar x:Name='PART_VerticalScrollBar' HorizontalAlignment='Right' Margin='0,4,4,4' Value='{TemplateBinding VerticalOffset}' Maximum='{TemplateBinding ScrollableHeight}'
                     ViewportSize='{TemplateBinding ViewportHeight}' Visibility='{TemplateBinding ComputedVerticalScrollBarVisibility}'/>
        </Grid>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Row' TargetType='ListBoxItem'>
      <Setter Property='FocusVisualStyle' Value='{StaticResource FocusRing}'/><Setter Property='Padding' Value='10,8'/><Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='HorizontalContentAlignment' Value='Stretch'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBoxItem'>
        <Border x:Name='b' Background='Transparent' CornerRadius='" + Number(DesignTokens.Radius.S) + @"' Padding='{TemplateBinding Padding}'><ContentPresenter/></Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource SurfaceRaised}'/></Trigger>
          <Trigger Property='IsSelected' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource SurfaceOverlay}'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='List' TargetType='ListBox'>
      <Setter Property='Background' Value='Transparent'/><Setter Property='BorderThickness' Value='0'/><Setter Property='ItemContainerStyle' Value='{StaticResource Row}'/>
      <Setter Property='VirtualizingPanel.IsVirtualizing' Value='True'/><Setter Property='VirtualizingPanel.VirtualizationMode' Value='Recycling'/><Setter Property='ScrollViewer.HorizontalScrollBarVisibility' Value='Disabled'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBox'>
        <ScrollViewer Style='{StaticResource Scroller}' Focusable='False'><ItemsPresenter/></ScrollViewer>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Invisible' TargetType='RepeatButton'><Setter Property='Focusable' Value='False'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></Setter.Value></Setter></Style>
    <Style TargetType='ScrollBar'>
      <Setter Property='Width' Value='6'/><Setter Property='MinWidth' Value='6'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
        <Track x:Name='PART_Track' IsDirectionReversed='True'>
          <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Style='{StaticResource Invisible}'/></Track.DecreaseRepeatButton>
          <Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Style='{StaticResource Invisible}'/></Track.IncreaseRepeatButton>
          <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'>
            <Border x:Name='t' CornerRadius='3' Background='{DynamicResource OutlineStrong}'/>
            <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='t' Property='Background' Value='{DynamicResource TextMuted}'/></Trigger></ControlTemplate.Triggers>
          </ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
        </Track>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style TargetType='ToolTip'>
      <Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='FontSize' Value='12'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ToolTip'>
        <Border Background='{DynamicResource SurfaceOverlay}' CornerRadius='6' Padding='8,4'><ContentPresenter/></Border>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style TargetType='ContextMenu'>
      <Setter Property='Foreground' Value='{DynamicResource Text}'/><Setter Property='FontSize' Value='14'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ContextMenu'>
        <Border Background='{DynamicResource SurfaceRaised}' BorderBrush='{DynamicResource Outline}' BorderThickness='1' CornerRadius='" + Number(DesignTokens.Radius.M) + @"' Padding='4'><StackPanel IsItemsHost='True'/></Border>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style TargetType='MenuItem'>
      <Setter Property='Foreground' Value='{DynamicResource Text}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='MenuItem'>
        <Border x:Name='b' Background='Transparent' CornerRadius='6' Padding='12,7' MinWidth='160'><ContentPresenter ContentSource='Header'/></Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='b' Property='Background' Value='{DynamicResource SurfaceOverlay}'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Foreground' Value='{DynamicResource TextFaint}'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
</ResourceDictionary>";

        static ResourceDictionary Build()
        {
            var dictionary = (ResourceDictionary)XamlReader.Parse(Styles);
            foreach (var field in typeof(DesignIcons).GetFields(BindingFlags.Public | BindingFlags.Static).Where(field => field.FieldType == typeof(string)))
            {
                var geometry = Geometry.Parse((string)field.GetValue(null));
                geometry.Freeze();
                dictionary["Icon." + field.Name] = geometry;
            }
            dictionary["RailLabels"] = Visibility.Visible;
            Apply(dictionary);
            SystemEvents.UserPreferenceChanged += (s, e) =>
            {
                if (e.Category != UserPreferenceCategory.General && e.Category != UserPreferenceCategory.Color) return;
                Apply(Shared);
                ThemeChanged?.Invoke();
            };
            return dictionary;
        }

        static string theme = "system";

        public static void Use(string choice)
        {
            theme = choice;
            Apply(Shared);
            ThemeChanged?.Invoke();
        }

        static bool SystemUsesDark()
        {
            if (theme != "system") return theme == "dark";
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                return !(key?.GetValue("AppsUseLightTheme") is int light) || light == 0;
        }

        static void Apply(ResourceDictionary dictionary)
        {
            Dark = SystemUsesDark();
            var palette = Dark ? typeof(DesignTokens.Dark) : typeof(DesignTokens.Light);
            foreach (var field in palette.GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                var brush = SystemParameters.HighContrast ? HighContrast(field.Name) : new SolidColorBrush((Color)ColorConverter.ConvertFromString((string)field.GetValue(null)));
                brush.Freeze();
                dictionary[field.Name] = brush;
            }
            dictionary["Backdrop"] = dictionary["Background"];
        }

        static SolidColorBrush HighContrast(string token) =>
            token == "Text" || token == "TextMuted" || token == "TextFaint" || token == "OnAccent2" ? SystemColors.WindowTextBrush
            : token == "Accent" || token == "Accent2" || token == "Positive" || token == "Warning" || token == "Danger" || token == "Outline" || token == "OutlineStrong" ? SystemColors.HighlightBrush
            : token == "OnAccent" ? SystemColors.HighlightTextBrush
            : SystemColors.WindowBrush;

        public static FrameworkElement Parse(string content)
        {
            var root = (FrameworkElement)XamlReader.Parse(
                "<Border " + Namespaces + " TextElement.FontFamily='Segoe UI Variable Text, Segoe UI' TextElement.Foreground='{DynamicResource Text}'>"
                + content + "</Border>");
            root.Resources.MergedDictionaries.Add(Shared);
            return root;
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        [StructLayout(LayoutKind.Sequential)]
        struct Margins
        {
            public int Left, Right, Top, Bottom;
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmExtendFrameIntoClientArea(IntPtr window, ref Margins margins);

        public static void Chrome(Window window)
        {
            window.Resources.MergedDictionaries.Add(Shared);
            window.SetResourceReference(Control.BackgroundProperty, "Background");
            Action apply = () =>
            {
                var handle = new WindowInteropHelper(window).Handle;
                if (handle == IntPtr.Zero) return;
                var dark = Dark && !SystemParameters.HighContrast ? 1 : 0;
                DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
            };
            window.SourceInitialized += (s, e) =>
            {
                apply();
                var handle = new WindowInteropHelper(window).Handle;
                var mica = 2;
                if (Environment.OSVersion.Version.Build < 22621 || SystemParameters.HighContrast || DwmSetWindowAttribute(handle, 38, ref mica, sizeof(int)) != 0) return;
                var frame = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
                DwmExtendFrameIntoClientArea(handle, ref frame);
                HwndSource.FromHwnd(handle).CompositionTarget.BackgroundColor = Colors.Transparent;
                window.Background = Brushes.Transparent;
                window.Resources["Backdrop"] = Brushes.Transparent;
            };
            ThemeChanged += apply;
            window.Closed += (s, e) => ThemeChanged -= apply;
        }
    }
}
