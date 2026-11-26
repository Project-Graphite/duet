using System;
using System.Linq;
using System.Windows.Controls.Primitives;

namespace Duet
{
    sealed class CameraView : Page
    {
        const string Layout = @"
<StackPanel>
  <TextBlock Style='{StaticResource PageTitle}' Text='Camera'/>
  <TextBlock Style='{StaticResource Lead}' Text='Use your phone as a webcam. In Teams, Zoom, the Camera app or any other app, pick “Duet” as the camera.'/>
  <Border Style='{StaticResource Card}'>
    <StackPanel>
      <DockPanel>
        <ContentControl x:Name='StateBadge' DockPanel.Dock='Right' Style='{StaticResource Badge}'/>
        <TextBlock Style='{StaticResource CardTitle}' Text='Duet camera'/>
      </DockPanel>
      <TextBlock x:Name='StatusText' Style='{StaticResource Body}' Margin='0,8,0,0'/>
    </StackPanel>
  </Border>
  <Border Style='{StaticResource Card}'>
    <StackPanel>
      <ToggleButton x:Name='CameraSwitch' Style='{StaticResource ToggleRow}' Content='Offer your phone as a camera'
                    Tag='When this is off, apps on this PC don&apos;t see the Duet camera at all.'/>
      <TextBlock Style='{StaticResource CardTitle}' Text='Which camera'/>
      <Border Style='{StaticResource Segments}'><StackPanel x:Name='FacingOptions' Orientation='Horizontal'/></Border>
      <TextBlock x:Name='FacingNote' Style='{StaticResource Small}' Margin='0,12,0,0'/>
    </StackPanel>
  </Border>
</StackPanel>";

        readonly CameraFeature camera;

        public CameraView(PhoneLink link, CameraFeature camera) : base(link, new Feature[] { camera }, Layout)
        {
            this.camera = camera;
            var settings = link.Settings;
            Toggle("CameraSwitch", settings.CameraEnabled, camera.SetEnabled);
            Options("FacingOptions", "Which camera", new[] { Tuple.Create("Back", (int)CameraFacing.Back), Tuple.Create("Front", (int)CameraFacing.Front) }, (int)settings.CameraFacing, value =>
            {
                settings.CameraFacing = (CameraFacing)value;
                settings.Save();
                camera.ApplyFacing();
            });
        }

        public override void Render()
        {
            var streaming = camera.State == CameraState.Streaming;
            Badge("StateBadge", streaming ? "In use" : camera.State == CameraState.Off ? "Off" : camera.State == CameraState.Unavailable ? "Unavailable" : "Ready", streaming ? "Live" : "Muted");
            Text("StatusText", camera.Status);
            Find<ToggleButton>("CameraSwitch").IsChecked = Link.Settings.CameraEnabled;
            var missing = new[] { "back", "front" }.Where(facing => camera.Facings != null && !camera.Facings.Contains(facing)).ToList();
            Allow("FacingOptions", 0, !missing.Contains("back"));
            Allow("FacingOptions", 1, !missing.Contains("front"));
            Text("FacingNote", missing.Count > 0 ? Link.Phone?.Name + " has no " + missing[0] + " camera Duet can use." : "You can switch while an app is using the camera.");
        }
    }
}
