using System;
using System.Linq;

namespace Duet
{
    sealed class CameraView : Page
    {
        static readonly string Layout = ViewFrame.Xaml("Camera", @"
  <Border Style='{DynamicResource Panel}'>
    <StackPanel>
      <Border x:Name='StatusRow' Margin='0,0,0,16'>" + ViewFrame.StatusLine + @"</Border>
      <ToggleButton x:Name='CameraSwitch' Style='{DynamicResource Switch}' Margin='0' Content='Offer the phone as a camera' Tag='Pick “Duet” as the camera in any app.'/>
    </StackPanel>
  </Border>", null, ViewFrame.SettingRow("Which camera", ViewFrame.Segments("FacingOptions"))
            + ViewFrame.SettingRow("Orientation", ViewFrame.Segments("OrientationOptions"))
            + ViewFrame.SettingRow("Quality", ViewFrame.Segments("QualityOptions"))
            + ViewFrame.SettingRow("Frame rate", ViewFrame.Segments("FpsOptions"), true)
            + "<TextBlock x:Name='CameraNote' Style='{DynamicResource Muted}' Margin='0,0,0,12'/>", "Camera settings");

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
            if (!RequireLocal()) return;
            var streaming = camera.State == CameraState.Streaming;
            Show("StatusRow", camera.State != CameraState.Off);
            Status(camera.Status, streaming ? "Positive" : "TextMuted");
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
