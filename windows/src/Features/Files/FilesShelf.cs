using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Duet
{
    sealed class FilesShelf : Page
    {
        const int Most = 4;

        const string Layout = @"
<StackPanel>
  <StackPanel x:Name='TransferRows' Margin='0,0,0,8'/>
  <Button x:Name='DropButton' Style='{DynamicResource Bare}' AllowDrop='True' AutomationProperties.Name='Choose files to send'>
    <Grid MinHeight='104'>
      <Rectangle x:Name='DropEdge' RadiusX='12' RadiusY='12' Stroke='{DynamicResource OutlineStrong}' StrokeThickness='1.5' StrokeDashArray='4 3'/>
      <StackPanel VerticalAlignment='Center' Margin='12'>
        <Path Style='{DynamicResource Icon}' Data='{DynamicResource Icon.Upload}' HorizontalAlignment='Center'/>
        <TextBlock x:Name='DropText' Style='{DynamicResource Muted}' TextAlignment='Center' Margin='0,8,0,0'/>
      </StackPanel>
    </Grid>
  </Button>
</StackPanel>";

        readonly FilesFeature files;
        readonly Dictionary<Transfer, Button> rows = new Dictionary<Transfer, Button>();

        public FilesShelf(PhoneLink link, FilesFeature files) : base(link, new Feature[] { files }, Layout)
        {
            this.files = files;
            var drop = Find<Button>("DropButton");
            On("DropButton", files.ChooseFiles);
            drop.DragEnter += (s, e) => Mark(true);
            drop.DragLeave += (s, e) => Mark(false);
            drop.Drop += (s, e) => Mark(false);
        }

        void Mark(bool over) => Find<Rectangle>("DropEdge").SetResourceReference(Shape.StrokeProperty, over ? "Accent" : "OutlineStrong");

        Button Row(Transfer transfer)
        {
            var state = new TextBlock { Style = Look("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), Tag = "state" };
            DockPanel.SetDock(state, Dock.Right);
            var icon = new Path { Style = Look("Icon"), Data = (Geometry)Design.Shared["Icon.File"], Margin = new Thickness(0, 0, 8, 0) };
            DockPanel.SetDock(icon, Dock.Left);
            var line = new DockPanel { Children = { state, icon, new TextBlock { Text = transfer.Name, Style = Look("Body"), FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap, VerticalAlignment = VerticalAlignment.Center } } };
            var row = new Button { Style = Look("RowButton"), Margin = new Thickness(0, 0, 0, 8), Tag = state, Content = new StackPanel { Children = { line, new ProgressBar { Style = Look("Progress"), Height = 3, Margin = new Thickness(32, 4, 0, 0) } } } };
            row.Click += (s, e) =>
            {
                if (transfer.Path != null) files.Storage.RevealFile(transfer.Path);
            };
            return row;
        }

        public override void Render()
        {
            var panel = Find<Panel>("TransferRows");
            var shown = files.Transfers.Take(Most).ToList();
            foreach (var gone in rows.Keys.Except(shown).ToList())
            {
                panel.Children.Remove(rows[gone]);
                rows.Remove(gone);
            }
            for (var index = 0; index < shown.Count; index++)
            {
                var transfer = shown[index];
                if (!rows.TryGetValue(transfer, out var row))
                {
                    rows[transfer] = row = Row(transfer);
                    panel.Children.Insert(index, row);
                    if (IsLoaded) Design.Rise(row);
                }
                var state = (TextBlock)row.Tag;
                state.Text = transfer.StateText;
                state.SetResourceReference(TextBlock.ForegroundProperty, transfer.Failed ? "Danger" : "TextMuted");
                var bar = (ProgressBar)((Panel)row.Content).Children[1];
                bar.Value = transfer.Progress;
                bar.Visibility = transfer.Moving ? Visibility.Visible : Visibility.Collapsed;
                row.ToolTip = transfer.Path == null ? transfer.Name : "Show in folder";
                AutomationProperties.SetName(row, transfer.Name + ", " + transfer.StateText);
            }
            Show("TransferRows", shown.Count > 0);
            Show("DropButton", Link.IsConnected);
            Text("DropText", "Drop files anywhere to send them, or click to choose");
        }
    }
}
