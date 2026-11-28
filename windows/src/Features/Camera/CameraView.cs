using System;
using System.Linq;

namespace Duet
{
    sealed class CameraView : Page
    {
        const string Layout = @"
<StackPanel>
  <DockPanel Margin='0,0,0,16'>
    <ToggleButton x:Name='SettingsButton' DockPanel.Dock='Right' Style='{DynamicResource IconButton}' duet:Design.Glyph='{DynamicResource Icon.Settings}' ToolTip='Camera settings' AutomationProperties.Name='Camera settings'/>
    <TextBlock Style='{DynamicResource Title}' Text='Camera' VerticalAlignment='Center'/>
  </DockPanel>
  <Border Style='{DynamicResource Panel}'>
    <StackPanel>
      <DockPanel>
        <ContentControl x:Name='StateBadge' DockPanel.Dock='Right' Style='{DynamicResource Pill}'/>
        <TextBlock Style='{DynamicResource Headline}' Text='Duet camera'/>
      </DockPanel>
      <TextBlock x:Name='StatusText' Style='{DynamicResource Body}' Margin='0,8,0,0'/>
      <TextBlock Style='{DynamicResource Muted}' Margin='0,4,0,16' Text='Pick “Duet” as the camera in any app.'/>
      <ToggleButton x:Name='CameraSwitch' Style='{DynamicResource Switch}' Margin='0' Content='Offer the phone as a camera'/>
    </StackPanel>
  </Border>
  <Border x:Name='SettingsPanel' Style='{DynamicResource Panel}' Visibility='Collapsed'>
    <StackPanel>
      <TextBlock Style='{DynamicResource Headline}' Text='Which camera'/>
      <Border Style='{DynamicResource SegmentGroup}' Margin='0,8,0,16'><StackPanel x:Name='FacingOptions' Orientation='Horizontal'/></Border>
      <TextBlock Style='{DynamicResource Headline}' Text='Orientation'/>
      <Border Style='{DynamicResource SegmentGroup}' Margin='0,8,0,16'><StackPanel x:Name='OrientationOptions' Orientation='Horizontal'/></Border>
      <TextBlock Style='{DynamicResource Headline}' Text='Quality'/>
      <Border Style='{DynamicResource SegmentGroup}' Margin='0,8,0,16'><StackPanel x:Name='QualityOptions' Orientation='Horizontal'/></Border>
      <TextBlock Style='{DynamicResource Headline}' Text='Frame rate'/>
      <Border Style='{DynamicResource SegmentGroup}'><StackPanel x:Name='FpsOptions' Orientation='Horizontal'/></Border>
      <TextBlock x:Name='CameraNote' Style='{DynamicResource Muted}' Margin='0,12,0,0'/>
    </StackPanel>
  </Border>
</StackPanel>";

        readonly CameraFeature camera;

        public CameraView(PhoneLink link, CameraFeature camera) : base(link, new Feature[] { camera }, Layout)
        {
            this.camera = camera;
            Toggle("CameraSwitch", camera.Enabled);
            Options("FacingOptions", "Which camera", new[] { Tuple.Create("Back", "back"), Tuple.Create("Front", "front") }, camera.Facing);
            Options("OrientationOptions", "Orientation", new[] { Tuple.Create("Auto", "auto"), Tuple.Create("Landscape", "landscape"), Tuple.Create("Portrait", "portrait") }, camera.Orientation);
            Options("QualityOptions", "Quality", StreamQuality.Choices, camera.Quality);
            Options("FpsOptions", "Frame rate", new[] { Tuple.Create("30", 30), Tuple.Create("60", 60) }, camera.Fps);
        }

        public override void Render()
        {
            var streaming = camera.State == CameraState.Streaming;
            Badge("StateBadge", streaming ? "In use" : camera.State == CameraState.Off ? "Off" : camera.State == CameraState.Unavailable ? "Unavailable" : "Ready", streaming ? "Positive" : "TextMuted");
            Text("StatusText", camera.Status);
            var missing = new[] { "back", "front" }.Where(facing => camera.Facings != null && !camera.Facings.Contains(facing)).ToList();
            Allow("FacingOptions", 0, !missing.Contains("back"));
            Allow("FacingOptions", 1, !missing.Contains("front"));
            var sixty = camera.Rates?.Contains(60) == true;
            Allow("FpsOptions", 1, sixty);
            Text("CameraNote", missing.Count > 0 ? "This phone has no " + missing[0] + " camera." : sixty ? "" : "60 needs a phone camera that offers it.");
            Show("CameraNote", missing.Count > 0 || !sixty);
        }
    }
}
