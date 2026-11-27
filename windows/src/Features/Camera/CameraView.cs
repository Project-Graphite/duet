using System;
using System.Linq;

namespace Duet
{
    sealed class CameraView : Page
    {
        const string Layout = @"
<StackPanel>
  <TextBlock Style='{StaticResource PageTitle}' Text='Camera'/>
  <Border Style='{StaticResource Card}'>
    <StackPanel>
      <DockPanel>
        <ContentControl x:Name='StateBadge' DockPanel.Dock='Right' Style='{StaticResource Badge}'/>
        <TextBlock Style='{StaticResource CardTitle}' Text='Duet camera'/>
      </DockPanel>
      <TextBlock x:Name='StatusText' Style='{StaticResource Body}' Margin='0,8,0,0'/>
      <TextBlock Style='{StaticResource Small}' Margin='0,4,0,0' Text='Pick “Duet” as the camera in any app.'/>
    </StackPanel>
  </Border>
  <Border Style='{StaticResource Card}'>
    <StackPanel>
      <ToggleButton x:Name='CameraSwitch' Style='{StaticResource ToggleRow}' Content='Offer the phone as a camera'/>
      <TextBlock Style='{StaticResource CardTitle}' Text='Which camera'/>
      <Border Style='{StaticResource Segments}' Margin='0,8,0,16'><StackPanel x:Name='FacingOptions' Orientation='Horizontal'/></Border>
      <TextBlock Style='{StaticResource CardTitle}' Text='Orientation'/>
      <Border Style='{StaticResource Segments}' Margin='0,8,0,16'><StackPanel x:Name='OrientationOptions' Orientation='Horizontal'/></Border>
      <TextBlock Style='{StaticResource CardTitle}' Text='Quality'/>
      <Border Style='{StaticResource Segments}' Margin='0,8,0,16'><StackPanel x:Name='QualityOptions' Orientation='Horizontal'/></Border>
      <TextBlock Style='{StaticResource CardTitle}' Text='Frame rate'/>
      <Border Style='{StaticResource Segments}'><StackPanel x:Name='FpsOptions' Orientation='Horizontal'/></Border>
      <TextBlock x:Name='CameraNote' Style='{StaticResource Small}' Margin='0,12,0,0'/>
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
            Badge("StateBadge", streaming ? "In use" : camera.State == CameraState.Off ? "Off" : camera.State == CameraState.Unavailable ? "Unavailable" : "Ready", streaming ? "Live" : "Muted");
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