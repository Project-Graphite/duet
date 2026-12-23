using System.Linq;
using System.Windows.Controls;

namespace Duet
{
    sealed class MediaWidget : MediaPage
    {
        const string Layout = @"
<StackPanel>
  <DockPanel>
    <Border x:Name='ArtTile' DockPanel.Dock='Left' Width='40' Height='40' CornerRadius='8' Margin='0,0,10,0' Background='{DynamicResource SurfaceRaised}' Cursor='Hand' ToolTip='Open now playing' AutomationProperties.Name='Open now playing'>
      <Path x:Name='ArtFallback' Style='{DynamicResource Icon}' Data='{DynamicResource Icon.Music}' Stroke='{DynamicResource TextMuted}' HorizontalAlignment='Center' VerticalAlignment='Center'/>
    </Border>
    <StackPanel VerticalAlignment='Center'>
      <TextBlock x:Name='TrackTitle' Style='{DynamicResource BodyStrong}' FontSize='14' LineHeight='19' TextTrimming='CharacterEllipsis' TextWrapping='NoWrap'/>
      <TextBlock x:Name='TrackSubtitle' Style='{DynamicResource Caption}' Foreground='{DynamicResource TextMuted}' TextTrimming='CharacterEllipsis' TextWrapping='NoWrap'/>
    </StackPanel>
  </DockPanel>
  <Slider x:Name='SeekBar' Style='{DynamicResource Seek}' Margin='0,6,0,0' AutomationProperties.Name='Seek'/>
  <DockPanel>
    <TextBlock x:Name='PositionText' DockPanel.Dock='Right' Style='{DynamicResource Caption}' Foreground='{DynamicResource TextMuted}' VerticalAlignment='Center'/>
    <StackPanel Orientation='Horizontal'>
      <Button x:Name='PreviousButton' Style='{DynamicResource IconButton}' Width='32' Height='32' duet:Design.Glyph='{DynamicResource Icon.Previous}' ToolTip='Previous' AutomationProperties.Name='Previous'/>
      <Button x:Name='PlayButton' Style='{DynamicResource IconButton}' Width='32' Height='32' duet:Design.Glyph='{DynamicResource Icon.Play}' ToolTip='Play' AutomationProperties.Name='Play'/>
      <Button x:Name='NextButton' Style='{DynamicResource IconButton}' Width='32' Height='32' duet:Design.Glyph='{DynamicResource Icon.Next}' ToolTip='Next' AutomationProperties.Name='Next'/>
    </StackPanel>
  </DockPanel>
</StackPanel>";

        public MediaWidget(PhoneLink link, MediaFeature media) : base(link, media, Layout)
        {
            Find<Border>("ArtTile").MouseLeftButtonUp += (s, e) => media.RequestOpen();
        }

        protected override string Subtitle => string.Join(" · ", new[] { Media.Artist, Media.App }.Where(part => part.Length > 0));
    }
}
