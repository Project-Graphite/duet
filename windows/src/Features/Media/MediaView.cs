using System.Linq;

namespace Duet
{
    sealed class MediaView : MediaPage
    {
        static readonly string Layout = ViewFrame.Xaml("Phone media", @"
  <Border x:Name='NothingCard' Style='{DynamicResource Panel}'>
    <ContentControl x:Name='NothingPlaying' Style='{DynamicResource Empty}' duet:Design.Glyph='{DynamicResource Icon.Music}' Content='Nothing is playing' Tag='Play something on your phone and it shows up here.'/>
  </Border>
  <Border x:Name='Player' Style='{DynamicResource Panel}'>
    <StackPanel>
      <Grid>
        <Grid.ColumnDefinitions><ColumnDefinition Width='Auto'/><ColumnDefinition/></Grid.ColumnDefinitions>
        <Border x:Name='ArtTile' Width='180' Height='180' CornerRadius='12' Background='{DynamicResource SurfaceRaised}'>
          <Border x:Name='ArtFallback' Width='44' Height='44' CornerRadius='22' Background='{DynamicResource SurfaceOverlay}' HorizontalAlignment='Center' VerticalAlignment='Center'>
            <Viewbox Width='20' Height='20'><Path Style='{DynamicResource Icon}' Data='{DynamicResource Icon.Music}'/></Viewbox>
          </Border>
        </Border>
        <StackPanel Grid.Column='1' Margin='20,0,0,0' VerticalAlignment='Center'>
          <TextBlock x:Name='TrackTitle' Style='{DynamicResource Headline}' TextTrimming='CharacterEllipsis' MaxHeight='72'/>
          <TextBlock x:Name='TrackSubtitle' Style='{DynamicResource Muted}' TextTrimming='CharacterEllipsis' MaxHeight='44' Margin='0,2,0,0'/>
          <TextBlock x:Name='AppName' Style='{DynamicResource Caption}' Foreground='{DynamicResource TextFaint}' Margin='0,6,0,0'/>
        </StackPanel>
      </Grid>
      <Slider x:Name='SeekBar' Style='{DynamicResource Seek}' Margin='0,20,0,0' AutomationProperties.Name='Seek'/>
      <TextBlock x:Name='PositionText' Style='{DynamicResource Caption}' HorizontalAlignment='Right'/>
      <StackPanel Orientation='Horizontal' HorizontalAlignment='Center' Margin='0,4,0,0'>
        <Button x:Name='PreviousButton' Style='{DynamicResource IconButton}' Width='44' Height='44' duet:Design.Glyph='{DynamicResource Icon.Previous}' ToolTip='Previous' AutomationProperties.Name='Previous'/>
        <Button x:Name='PlayButton' Style='{DynamicResource IconButton}' Width='44' Height='44' Margin='12,0' duet:Design.Glyph='{DynamicResource Icon.Play}' ToolTip='Play' AutomationProperties.Name='Play'/>
        <Button x:Name='NextButton' Style='{DynamicResource IconButton}' Width='44' Height='44' duet:Design.Glyph='{DynamicResource Icon.Next}' ToolTip='Next' AutomationProperties.Name='Next'/>
      </StackPanel>
    </StackPanel>
  </Border>");

        public MediaView(PhoneLink link, MediaFeature media) : base(link, media, Layout)
        {
        }

        protected override string Subtitle => string.Join(" · ", new[] { Media.Artist, Media.Album }.Where(part => part.Length > 0));

        public override void Render()
        {
            base.Render();
            Show("Player", Media.Present);
            Show("NothingPlaying", !Media.Present);
            Show("NothingCard", !Media.Present);
            Text("AppName", Media.App);
        }
    }
}
