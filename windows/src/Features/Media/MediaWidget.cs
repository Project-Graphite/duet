using System.Linq;
using System.Windows.Controls;

namespace Duet
{
    sealed class MediaWidget : MediaPage
    {
        const string Layout = @"
<Grid>
  <Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition/></Grid.ColumnDefinitions>
  <Border x:Name='ArtTile' Width='84' Height='84' CornerRadius='12' Background='{DynamicResource SurfaceRaised}' VerticalAlignment='Top' Cursor='Hand' ToolTip='Open now playing' AutomationProperties.Name='Open now playing'>
    <Path x:Name='ArtFallback' Style='{DynamicResource Icon}' Data='{DynamicResource Icon.Music}' Stroke='{DynamicResource TextMuted}' HorizontalAlignment='Center' VerticalAlignment='Center'/>
  </Border>
  <StackPanel Grid.Column='1' Margin='16,0,0,0'>
    <TextBlock x:Name='TrackTitle' Style='{DynamicResource BodyStrong}' TextTrimming='CharacterEllipsis' TextWrapping='NoWrap'/>
    <TextBlock x:Name='TrackSubtitle' Style='{DynamicResource Muted}' TextTrimming='CharacterEllipsis' TextWrapping='NoWrap'/>
    <Slider x:Name='SeekBar' Style='{DynamicResource Seek}' Margin='0,2,0,0' AutomationProperties.Name='Seek'/>
    <DockPanel>
      <TextBlock x:Name='PositionText' DockPanel.Dock='Right' Style='{DynamicResource Caption}' VerticalAlignment='Center'/>
      <StackPanel Orientation='Horizontal'>
        <Button x:Name='PreviousButton' Style='{DynamicResource IconButton}' Height='32' duet:Design.Glyph='{DynamicResource Icon.Previous}' ToolTip='Previous' AutomationProperties.Name='Previous'/>
        <Button x:Name='PlayButton' Style='{DynamicResource IconButton}' Height='32' Margin='4,0' duet:Design.Glyph='{DynamicResource Icon.Play}' ToolTip='Play' AutomationProperties.Name='Play'/>
        <Button x:Name='NextButton' Style='{DynamicResource IconButton}' Height='32' duet:Design.Glyph='{DynamicResource Icon.Next}' ToolTip='Next' AutomationProperties.Name='Next'/>
      </StackPanel>
    </DockPanel>
  </StackPanel>
</Grid>";

        public MediaWidget(PhoneLink link, MediaFeature media) : base(link, media, Layout)
        {
            Find<Border>("ArtTile").MouseLeftButtonUp += (s, e) => media.RequestOpen();
        }

        protected override string Subtitle => string.Join(" · ", new[] { Media.Artist, Media.App }.Where(part => part.Length > 0));
    }
}
