namespace Duet
{
    sealed class CameraWidget : Page
    {
        const string Layout = @"
<StackPanel>
  <TextBlock x:Name='CameraState' Style='{DynamicResource BodyStrong}'/>
  <Button x:Name='FlipButton' Style='{DynamicResource Chip}' HorizontalAlignment='Left' Margin='0,12,0,0' duet:Design.Glyph='{DynamicResource Icon.Refresh}' Content='Switch camera'/>
</StackPanel>";

        readonly CameraFeature camera;

        public CameraWidget(PhoneLink link, CameraFeature camera) : base(link, new Feature[] { camera }, Layout)
        {
            this.camera = camera;
            On("FlipButton", () => camera.Facing.Set(camera.FacingInUse == "front" ? "back" : "front"));
        }

        public override void Render() => Text("CameraState", camera.Status);
    }
}