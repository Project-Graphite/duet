using System.Linq;

namespace Duet
{
    sealed class MediaView : MediaPage
    {
        const string Layout = @"
<StackPanel>
  <TextBlock Style='{DynamicResource PageTitle}' Text='Now playing'/>
  <ContentControl x:Name='NothingPlaying' Style='{DynamicResource Empty}' Content='Nothing is playing' Tag='Play something on your phone and it shows up here.'/>
  <StackPanel x:Name='Player' Width='340' HorizontalAlignment='Center'>
    <Border x:Name='ArtTile' Width='340' Height='340' CornerRadius='20' Background='{DynamicResource Accent2Soft}'>
      <Path x:Name='ArtFallback' Style='{DynamicResource Icon}' Data='{DynamicResource Icon.Music}' Stroke='{DynamicResource Accent2}' HorizontalAlignment='Center' VerticalAlignment='Center'>
        <Path.LayoutTransform><ScaleTransform ScaleX='3' ScaleY='3'/></Path.LayoutTransform>
      </Path>
    </Border>
    <TextBlock x:Name='TrackTitle' Style='{DynamicResource Title}' Margin='0,20,0,0' TextAlignment='Center' TextTrimming='CharacterEllipsis' MaxHeight='64'/>
    <TextBlock x:Name='TrackSubtitle' Style='{DynamicResource Body}' Foreground='{DynamicResource TextMuted}' TextAlignment='Center' TextTrimming='CharacterEllipsis' MaxHeight='44'/>
    <TextBlock x:Name='AppName' Style='{DynamicResource Caption}' Foreground='{DynamicResource TextFaint}' TextAlignment='Center' Margin='0,2,0,0'/>
    <Slider x:Name='SeekBar' Style='{DynamicResource Seek}' Margin='0,18,0,0' AutomationProperties.Name='Seek'/>
    <TextBlock x:Name='PositionText' Style='{DynamicResource Caption}' HorizontalAlignment='Right'/>
    <StackPanel Orientation='Horizontal' HorizontalAlignment='Center' Margin='0,6,0,0'>
      <Button x:Name='PreviousButton' Style='{DynamicResource IconButton}' Width='52' Height='52' duet:Design.Glyph='{DynamicResource Icon.Previous}' ToolTip='Previous' AutomationProperties.Name='Previous'/>
      <Button x:Name='PlayButton' Style='{DynamicResource IconButton}' Width='52' Height='52' Margin='12,0' duet:Design.Glyph='{DynamicResource Icon.Play}' ToolTip='Play' AutomationProperties.Name='Play'/>
      <Button x:Name='NextButton' Style='{DynamicResource IconButton}' Width='52' Height='52' duet:Design.Glyph='{DynamicResource Icon.Next}' ToolTip='Next' AutomationProperties.Name='Next'/>
    </StackPanel>
  </StackPanel>
</StackPanel>";

        public MediaView(PhoneLink link, MediaFeature media) : base(link, media, Layout)
        {
        }

        protected override string Subtitle => string.Join(" · ", new[] { Media.Artist, Media.Album }.Where(part => part.Length > 0));

        public override void Render()
        {
            base.Render();
            Show("Player", Media.Present);
            Show("NothingPlaying", !Media.Present);
            Text("AppName", Media.App);
        }
    }
}
