using System.Diagnostics;
using System.IO;

namespace Duet
{
    sealed class FilesView : Page
    {
        const string Layout = @"
<StackPanel>
  <TextBlock Style='{StaticResource PageTitle}' Text='Files'/>
  <Grid Margin='0,0,0,16'>
    <Rectangle RadiusX='12' RadiusY='12' Stroke='{StaticResource Line}' StrokeThickness='1.5' StrokeDashArray='4 3' Fill='{StaticResource Surface}'/>
    <StackPanel Margin='24,32' HorizontalAlignment='Center'>
      <TextBlock x:Name='DropTitle' Style='{StaticResource CardTitle}' TextAlignment='Center'/>
      <TextBlock x:Name='DropText' Style='{StaticResource Small}' TextAlignment='Center' Margin='0,6,0,0'/>
      <Button x:Name='ChooseButton' Style='{StaticResource Secondary}' HorizontalAlignment='Center' Margin='0,16,0,0' Content='Choose files…'/>
    </StackPanel>
  </Grid>
  <Border Style='{StaticResource Card}'>
    <StackPanel>
      <TextBlock Style='{StaticResource CardTitle}' Text='From your phone'/>
      <TextBlock x:Name='ReceiveText' Style='{StaticResource Small}' Margin='0,4,0,0'/>
      <Button x:Name='FolderButton' Style='{StaticResource Secondary}' Margin='0,16,0,0' Content='Open the folder'/>
    </StackPanel>
  </Border>
</StackPanel>";

        public FilesView(PhoneLink link, FilesFeature files) : base(link, new Feature[] { files }, Layout)
        {
            On("ChooseButton", files.ChooseFiles);
            On("FolderButton", () =>
            {
                Directory.CreateDirectory(FileTransfer.ReceiveFolder);
                Process.Start("explorer.exe", "\"" + FileTransfer.ReceiveFolder + "\"");
            });
            Text("ReceiveText", FileTransfer.ReceiveFolder);
        }

        public override void Render()
        {
            var connected = Link.IsConnected;
            Text("DropTitle", connected ? "Drop files here" : LinkText.State(Link));
            Text("DropText", connected ? "To Downloads/Duet on " + Link.Phone.Name : "");
            Show("ChooseButton", connected);
        }
    }
}
