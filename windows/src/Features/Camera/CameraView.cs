using System;
using System.Linq;

namespace Duet
{
    sealed class CameraStatusView : Page
    {
        static readonly string Layout = ViewFrame.Xaml("Camera status", @"
  <Border Style='{DynamicResource Panel}'>
    <StackPanel>
      <ContentControl x:Name='CameraBadge' Style='{DynamicResource Pill}'/>
      <TextBlock Style='{DynamicResource Muted}' Margin='0,8,0,0' Text='Pick “Duet” as the camera in any app.'/>
      <StackPanel x:Name='LiveRows' Grid.IsSharedSizeScope='True' Margin='0,12,0,0'>"
            + ViewFrame.SettingRow("Lens", "<TextBlock x:Name='LensText' Grid.Column='1' Style='{DynamicResource Body}' VerticalAlignment='Center'/>")
            + ViewFrame.SettingRow("Output", "<TextBlock x:Name='OutputText' Grid.Column='1' Style='{DynamicResource Body}' VerticalAlignment='Center'/>", true)
            + @"</StackPanel>
    </StackPanel>
  </Border>");

        readonly CameraFeature camera;

        public CameraStatusView(PhoneLink link, CameraFeature camera) : base(link, new Feature[] { camera }, Layout)
        {
            this.camera = camera;
        }

        public override void Render()
        {
            var streaming = camera.State == CameraState.Streaming;
            Badge("CameraBadge", camera.Status, streaming ? "Positive" : camera.State == CameraState.Starting || camera.State == CameraState.WaitingOnPhone || camera.State == CameraState.Interrupted ? "Warning" : "TextMuted");
            Show("LiveRows", streaming);
            Text("LensText", camera.FacingInUse == null ? "" : char.ToUpperInvariant(camera.FacingInUse[0]) + camera.FacingInUse.Substring(1));
            Text("OutputText", camera.Output ?? "");
        }
    }

    sealed class CameraView : Page
    {
        static readonly string Layout = ViewFrame.Xaml("Camera settings", ViewFrame.Sheet(ViewFrame.SettingRow("Which camera", ViewFrame.Segments("FacingOptions"))
            + ViewFrame.More(ViewFrame.SettingRow("Orientation", ViewFrame.Segments("OrientationOptions"))
            + ViewFrame.SettingRow("Quality", ViewFrame.Segments("QualityOptions"))
            + ViewFrame.SettingRow("Frame rate", ViewFrame.Segments("FpsOptions"), true)
            + "<TextBlock x:Name='CameraNote' Style='{DynamicResource Muted}' Margin='0,0,0,12'/>")));

        readonly CameraFeature camera;

        public CameraView(PhoneLink link, CameraFeature camera) : base(link, new Feature[] { camera }, Layout)
        {
            this.camera = camera;
            Options("FacingOptions", "Which camera", new[] { Tuple.Create("Back", "back"), Tuple.Create("Front", "front") }, camera.Facing);
            Options("OrientationOptions", "Orientation", new[] { Tuple.Create("Auto", "auto"), Tuple.Create("Landscape", "landscape"), Tuple.Create("Portrait", "portrait") }, camera.Orientation);
            Options("QualityOptions", "Quality", StreamQuality.Choices, camera.Quality);
            Options("FpsOptions", "Frame rate", new[] { Tuple.Create("30", 30), Tuple.Create("60", 60) }, camera.Fps);
        }

        public override void Render()
        {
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
