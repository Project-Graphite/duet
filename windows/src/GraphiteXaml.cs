namespace Duet
{
    static class GraphiteXaml
    {
        public const string Resources = @"
  <Border.Resources>
    <Style x:Key='Focus'>
      <Setter Property='Control.Template'><Setter.Value><ControlTemplate>
        <Rectangle Margin='-3' RadiusX='10' RadiusY='10' Stroke='#E8E8EA' StrokeThickness='2'/>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Panel' TargetType='Border'>
      <Setter Property='Background' Value='#131316'/><Setter Property='BorderBrush' Value='#26262C'/><Setter Property='BorderThickness' Value='1'/>
      <Setter Property='CornerRadius' Value='12'/><Setter Property='Padding' Value='20,18,20,4'/><Setter Property='Margin' Value='0,0,0,14'/>
    </Style>
    <Style x:Key='Heading' TargetType='TextBlock'><Setter Property='FontSize' Value='15'/><Setter Property='FontWeight' Value='SemiBold'/><Setter Property='Margin' Value='0,0,0,4'/></Style>
    <Style x:Key='Hint' TargetType='TextBlock'><Setter Property='FontSize' Value='13'/><Setter Property='Foreground' Value='#8B8B95'/><Setter Property='TextWrapping' Value='Wrap'/></Style>
    <Style x:Key='Note' TargetType='TextBlock' BasedOn='{StaticResource Hint}'><Setter Property='Margin' Value='0,0,0,14'/></Style>
    <Style x:Key='Indent' TargetType='TextBlock' BasedOn='{StaticResource Hint}'><Setter Property='Margin' Value='150,0,0,14'/></Style>
    <Style x:Key='Label' TargetType='TextBlock'><Setter Property='FontSize' Value='14'/><Setter Property='VerticalAlignment' Value='Center'/></Style>
    <Style x:Key='Field' TargetType='TextBlock' BasedOn='{StaticResource Label}'><Setter Property='Width' Value='150'/></Style>
    <Style x:Key='Row' TargetType='DockPanel'><Setter Property='Margin' Value='0,0,0,14'/></Style>
    <Style x:Key='Lead' TargetType='DockPanel'><Setter Property='Margin' Value='0,0,0,4'/></Style>
    <Style x:Key='Value' TargetType='TextBlock'>
      <Setter Property='DockPanel.Dock' Value='Right'/><Setter Property='MinWidth' Value='64'/><Setter Property='TextAlignment' Value='Right'/>
      <Setter Property='FontFamily' Value='Cascadia Mono, Consolas'/><Setter Property='FontSize' Value='13'/><Setter Property='VerticalAlignment' Value='Center'/>
    </Style>
    <Style x:Key='Secondary' TargetType='Button'>
      <Style.Triggers><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.4'/></Trigger></Style.Triggers>
      <Setter Property='Foreground' Value='#E8E8EA'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
        <Border x:Name='b' Background='Transparent' BorderBrush='#26262C' BorderThickness='1' CornerRadius='8' Padding='14,7'>
          <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' TextElement.FontSize='14'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='#1C1C21'/><Setter TargetName='b' Property='BorderBrush' Value='#8B8B95'/></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Background' Value='#26262C'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Primary' TargetType='Button'>
      <Setter Property='Foreground' Value='#0C0C0E'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
        <Border x:Name='b' Background='#E8E8EA' CornerRadius='8' Padding='18,8'>
          <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' TextElement.FontSize='14' TextElement.FontWeight='SemiBold'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='#FFFFFF'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter TargetName='b' Property='Background' Value='#26262C'/><Setter Property='Foreground' Value='#8B8B95'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Quiet' TargetType='Button'>
      <Setter Property='Foreground' Value='#8B8B95'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
        <Border x:Name='b' Background='Transparent' CornerRadius='8' Padding='12,7'>
          <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' TextElement.FontSize='14'/>
        </Border>
        <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter Property='Foreground' Value='#E8E8EA'/></Trigger></ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Danger' TargetType='Button' BasedOn='{StaticResource Secondary}'><Setter Property='Foreground' Value='#F2A09A'/></Style>
    <Style x:Key='Switch' TargetType='ToggleButton'>
      <Style.Triggers><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.4'/></Trigger></Style.Triggers>
      <Setter Property='Cursor' Value='Hand'/><Setter Property='HorizontalAlignment' Value='Right'/><Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ToggleButton'>
        <Grid Width='40' Height='22' Background='Transparent'>
          <Border x:Name='track' CornerRadius='11' Background='#26262C'/>
          <Ellipse x:Name='thumb' Width='16' Height='16' Margin='3,0,3,0' Fill='#8B8B95' HorizontalAlignment='Left'/>
        </Grid>
        <ControlTemplate.Triggers><Trigger Property='IsChecked' Value='True'>
          <Setter TargetName='track' Property='Background' Value='#E8E8EA'/><Setter TargetName='thumb' Property='Fill' Value='#0C0C0E'/><Setter TargetName='thumb' Property='HorizontalAlignment' Value='Right'/>
        </Trigger></ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Segment' TargetType='RadioButton'>
      <Style.Triggers><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.4'/></Trigger></Style.Triggers>
      <Setter Property='Foreground' Value='#8B8B95'/><Setter Property='Cursor' Value='Hand'/><Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RadioButton'>
        <Border x:Name='b' Background='Transparent' CornerRadius='6' Padding='12,5'>
          <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' TextElement.FontSize='13'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter Property='Foreground' Value='#E8E8EA'/></Trigger>
          <Trigger Property='IsChecked' Value='True'><Setter TargetName='b' Property='Background' Value='#26262C'/><Setter Property='Foreground' Value='#E8E8EA'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Segments' TargetType='Border'>
      <Setter Property='BorderBrush' Value='#26262C'/><Setter Property='BorderThickness' Value='1'/><Setter Property='CornerRadius' Value='8'/><Setter Property='Padding' Value='3'/><Setter Property='HorizontalAlignment' Value='Right'/>
      <Style.Triggers><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.4'/></Trigger></Style.Triggers>
    </Style>
    <Style x:Key='Invisible' TargetType='RepeatButton'><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></Setter.Value></Setter></Style>
    <Style TargetType='ScrollBar'>
      <Setter Property='Width' Value='6'/><Setter Property='MinWidth' Value='6'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
        <Track x:Name='PART_Track' IsDirectionReversed='True'>
          <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Style='{StaticResource Invisible}'/></Track.DecreaseRepeatButton>
          <Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Style='{StaticResource Invisible}'/></Track.IncreaseRepeatButton>
          <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'>
            <Border x:Name='t' CornerRadius='3' Background='#26262C'/>
            <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='t' Property='Background' Value='#8B8B95'/></Trigger></ControlTemplate.Triggers>
          </ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
        </Track>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Title' TargetType='TextBlock'><Setter Property='FontSize' Value='20'/><Setter Property='FontWeight' Value='SemiBold'/><Setter Property='Margin' Value='0,0,0,16'/></Style>
    <Style x:Key='Group' TargetType='TextBlock'>
      <Setter Property='FontSize' Value='11'/><Setter Property='FontWeight' Value='SemiBold'/><Setter Property='Foreground' Value='#6E6E78'/><Setter Property='Margin' Value='12,12,0,3'/>
    </Style>
    <Style x:Key='Nav' TargetType='RadioButton'>
      <Setter Property='Foreground' Value='#8B8B95'/><Setter Property='Cursor' Value='Hand'/><Setter Property='Margin' Value='0,0,0,1'/><Setter Property='GroupName' Value='Nav'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RadioButton'>
        <Border x:Name='b' Background='Transparent' CornerRadius='6' Padding='12,5'>
          <ContentPresenter TextElement.FontSize='14'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter Property='Foreground' Value='#E8E8EA'/><Setter TargetName='b' Property='Background' Value='#16161A'/></Trigger>
          <Trigger Property='IsChecked' Value='True'><Setter Property='Foreground' Value='#E8E8EA'/><Setter TargetName='b' Property='Background' Value='#1C1C21'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Pick' TargetType='ComboBox'>
      <Style.Triggers><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.4'/></Trigger></Style.Triggers>
      <Setter Property='Foreground' Value='#E8E8EA'/><Setter Property='FontSize' Value='13'/><Setter Property='Cursor' Value='Hand'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBox'>
        <Grid>
          <ToggleButton Focusable='False' IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'>
            <ToggleButton.Template><ControlTemplate TargetType='ToggleButton'>
              <Border x:Name='b' Background='Transparent' BorderBrush='#26262C' BorderThickness='1' CornerRadius='8'/>
              <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#8B8B95'/></Trigger></ControlTemplate.Triggers>
            </ControlTemplate></ToggleButton.Template>
          </ToggleButton>
          <DockPanel IsHitTestVisible='False' Margin='12,7,12,7'>
            <Path DockPanel.Dock='Right' Data='M0,0 L4,4 L8,0' Stroke='#8B8B95' StrokeThickness='1.5' VerticalAlignment='Center' Margin='10,0,0,0'/>
            <ContentPresenter Content='{TemplateBinding SelectionBoxItem}' VerticalAlignment='Center'/>
          </DockPanel>
          <Popup IsOpen='{TemplateBinding IsDropDownOpen}' Placement='Bottom' AllowsTransparency='True' Focusable='False' PopupAnimation='Fade'>
            <Border Background='#131316' BorderBrush='#26262C' BorderThickness='1' CornerRadius='8' Margin='0,4,0,0' MinWidth='{TemplateBinding ActualWidth}' MaxHeight='320'>
              <ScrollViewer Margin='4' VerticalScrollBarVisibility='Auto'><ItemsPresenter/></ScrollViewer>
            </Border>
          </Popup>
        </Grid>
      </ControlTemplate></Setter.Value></Setter>
      <Setter Property='ItemContainerStyle'><Setter.Value>
        <Style TargetType='ComboBoxItem'>
          <Setter Property='Foreground' Value='#E8E8EA'/>
          <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBoxItem'>
            <Border x:Name='b' Background='Transparent' CornerRadius='6' Padding='10,6'><ContentPresenter/></Border>
            <ControlTemplate.Triggers><Trigger Property='IsHighlighted' Value='True'><Setter TargetName='b' Property='Background' Value='#26262C'/></Trigger></ControlTemplate.Triggers>
          </ControlTemplate></Setter.Value></Setter>
        </Style>
      </Setter.Value></Setter>
    </Style>
    <Style x:Key='Range' TargetType='Slider'>
      <Style.Triggers><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.4'/></Trigger></Style.Triggers>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Slider'>
        <Grid Height='22'>
          <Border Height='4' CornerRadius='2' Background='#26262C' VerticalAlignment='Center'/>
          <Track x:Name='PART_Track'>
            <Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge' Style='{StaticResource Invisible}'/></Track.DecreaseRepeatButton>
            <Track.IncreaseRepeatButton><RepeatButton Command='Slider.IncreaseLarge' Style='{StaticResource Invisible}'/></Track.IncreaseRepeatButton>
            <Track.Thumb><Thumb Cursor='Hand'><Thumb.Template><ControlTemplate TargetType='Thumb'><Ellipse Width='16' Height='16' Fill='#E8E8EA'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
          </Track>
        </Grid>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
    <Style x:Key='Input' TargetType='TextBox'>
      <Style.Triggers><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='0.4'/></Trigger></Style.Triggers>
      <Setter Property='FocusVisualStyle' Value='{StaticResource Focus}'/>
      <Setter Property='Foreground' Value='#E8E8EA'/><Setter Property='CaretBrush' Value='#E8E8EA'/><Setter Property='SelectionBrush' Value='#8B8B95'/>
      <Setter Property='FontFamily' Value='Cascadia Mono, Consolas'/><Setter Property='FontSize' Value='18'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TextBox'>
        <Border x:Name='b' Background='Transparent' BorderBrush='#26262C' BorderThickness='1' CornerRadius='8' Padding='10,6'>
          <ScrollViewer x:Name='PART_ContentHost' VerticalAlignment='Center'/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#8B8B95'/></Trigger>
          <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#E8E8EA'/></Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate></Setter.Value></Setter>
    </Style>
  </Border.Resources>";
    }
}
