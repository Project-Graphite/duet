using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Duet
{
    sealed class PhotosView : Page
    {
        static readonly string Layout = ViewFrame.Xaml("Photos", @"
<DockPanel x:Name='Gallery' Height='520'>
  <StackPanel x:Name='ActionBar' DockPanel.Dock='Top'>
  <StackPanel x:Name='Actions' Margin='0,8,0,0' Visibility='Collapsed'>
    <WrapPanel x:Name='ActionChips'>
      <Button x:Name='OpenButton' Style='{DynamicResource AccentButton}' Margin='0,0,8,0' Content='Open'/>
      <Button x:Name='SaveButton' Style='{DynamicResource Button}' Margin='0,0,8,0' Content='Save as…'/>
      <Button x:Name='CopyButton' Style='{DynamicResource IconButton}' duet:Design.Glyph='{DynamicResource Icon.Copy}' ToolTip='Copy' AutomationProperties.Name='Copy'/>
      <Button x:Name='EditButton' Style='{DynamicResource IconButton}' duet:Design.Glyph='{DynamicResource Icon.Scissors}' ToolTip='Edit in Snipping Tool' AutomationProperties.Name='Edit in Snipping Tool'/>
      <Button x:Name='DeleteButton' Style='{DynamicResource IconButton}' duet:Design.Glyph='{DynamicResource Icon.Trash}' ToolTip='Delete' AutomationProperties.Name='Delete'/>
    </WrapPanel>
    <TextBlock x:Name='PhoneConfirmText' Style='{DynamicResource BodyStrong}' Text='Confirm on your phone'/>
    <DockPanel x:Name='ConfirmRow' Margin='0,0,0,8'>
      <Button x:Name='CancelButton' DockPanel.Dock='Right' Style='{DynamicResource SubtleButton}' Content='Cancel'/>
      <Button x:Name='ConfirmButton' DockPanel.Dock='Right' Style='{DynamicResource DangerButton}' Margin='0,0,8,0' Content='Delete'/>
      <TextBlock x:Name='ConfirmText' Style='{DynamicResource BodyStrong}' VerticalAlignment='Center' TextWrapping='Wrap' Margin='0,0,12,0'/>
    </DockPanel>
  </StackPanel>
  </StackPanel>
  <Grid x:Name='PreviewSplit'>
  <Grid x:Name='TilesPane' ClipToBounds='True'>
    <Grid.RowDefinitions><RowDefinition Height='Auto'/><RowDefinition/></Grid.RowDefinitions>
    <TextBlock x:Name='CountText' Style='{DynamicResource Muted}' Margin='0,0,0,8'/>
    <ListBox x:Name='Grid' Grid.Row='1' AutomationProperties.Name='Photos and videos' Background='Transparent' BorderThickness='0' VirtualizingPanel.IsVirtualizing='True' VirtualizingPanel.VirtualizationMode='Recycling' ScrollViewer.HorizontalScrollBarVisibility='Disabled'>
      <ListBox.Template>
        <ControlTemplate TargetType='ListBox'><ScrollViewer Style='{DynamicResource Scroller}' Focusable='False'><ItemsPresenter/></ScrollViewer></ControlTemplate>
      </ListBox.Template>
      <ListBox.ItemContainerStyle>
        <Style TargetType='ListBoxItem'>
          <Setter Property='Focusable' Value='False'/>
          <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBoxItem'><ContentPresenter/></ControlTemplate></Setter.Value></Setter>
        </Style>
      </ListBox.ItemContainerStyle>
      <ListBox.ItemTemplate>
        <DataTemplate>
          <ItemsControl ItemsSource='{Binding Tiles}'>
            <ItemsControl.ItemsPanel><ItemsPanelTemplate><StackPanel Orientation='Horizontal'/></ItemsPanelTemplate></ItemsControl.ItemsPanel>
            <ItemsControl.ItemTemplate>" + PhotoTile.Template + @"</ItemsControl.ItemTemplate>
          </ItemsControl>
        </DataTemplate>
      </ListBox.ItemTemplate>
    </ListBox>
    <WrapPanel x:Name='GridSkeleton' Grid.Row='1' Visibility='Collapsed' VerticalAlignment='Top'/>
  </Grid>
  </Grid>
</DockPanel>", wide: true);

        const double Gap = 6;
        const double MinimumTile = 150;

        readonly PhotosFeature photos;
        readonly PreviewPane preview;
        readonly Dictionary<string, PhotoTile> tiles = new Dictionary<string, PhotoTile>();
        readonly ObservableCollection<PhotoRow> rows = new ObservableCollection<PhotoRow>();
        int built = -1;
        int builtColumns;
        double builtSize;
        string confirming;
        bool reveal;

        public PhotosView(PhoneLink link, PhotosFeature photos) : base(link, new Feature[] { photos }, Layout)
        {
            this.photos = photos;
            var grid = Find<ListBox>("Grid");
            preview = new PreviewPane(link, Find<Grid>("PreviewSplit"), Find<Grid>("TilesPane"), () => grid.Focus(), Find<FrameworkElement>("Actions"), Find<Panel>("ActionBar"));
            grid.ItemsSource = rows;
            new PhotoDrag(grid, photos, tile =>
            {
                grid.Focus();
                photos.Select(tile.Photo.Id);
            });
            PreviewKeyDown += (s, e) => e.Handled = preview.HandleKey(e, MoveSelection);
            grid.SizeChanged += (s, e) => Refresh();
            grid.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((s, e) =>
            {
                if (e.VerticalOffset + e.ViewportHeight >= e.ExtentHeight - 2) photos.LoadMore();
            }));
            Fill(Find<DockPanel>("Gallery"));
            On("OpenButton", () => photos.Open(photos.SelectedPhoto));
            On("SaveButton", () => photos.SaveAs(photos.SelectedPhoto));
            On("CopyButton", () => photos.Copy(photos.SelectedPhoto));
            On("EditButton", () => photos.EditInSnippingTool(photos.SelectedPhoto));
            On("DeleteButton", () =>
            {
                confirming = photos.Selected;
                Refresh();
            });
            On("CancelButton", () =>
            {
                confirming = null;
                Refresh();
            });
            On("ConfirmButton", () =>
            {
                var photo = photos.SelectedPhoto;
                confirming = null;
                photos.Delete(photo);
            });
        }

        protected override void Shown()
        {
            preview.Watch();
            reveal = photos.Selected != null;
            photos.Viewing(true);
        }

        protected override void Hidden()
        {
            preview.Unwatch();
            preview.Select(null);
            photos.Viewing(false);
        }

        void MoveSelection(int step)
        {
            if (photos.Items.Count == 0) return;
            var current = photos.Items.FindIndex(photo => photo.Id == photos.Selected);
            var next = Math.Max(0, Math.Min(photos.Items.Count - 1, current + step));
            if (next == current) return;
            reveal = true;
            photos.Select(photos.Items[next].Id);
            if (step > 0 && next == photos.Items.Count - 1) photos.LoadMore();
        }

        void Rebuild(int columns, double size)
        {
            var known = new HashSet<string>(photos.Items.Select(photo => photo.Id));
            foreach (var gone in tiles.Keys.Where(id => !known.Contains(id)).ToList()) tiles.Remove(gone);
            foreach (var tile in tiles.Values) tile.Size = size;
            var wanted = new List<PhotoRow>();
            for (var start = 0; start < photos.Items.Count; start += columns)
                wanted.Add(new PhotoRow(photos.Items.Skip(start).Take(columns).Select(photo =>
                {
                    if (!tiles.TryGetValue(photo.Id, out var tile)) tiles[photo.Id] = tile = new PhotoTile(photos, photo, size);
                    return tile;
                }).ToArray()));
            for (var index = 0; index < wanted.Count; index++)
            {
                if (index >= rows.Count) rows.Add(wanted[index]);
                else if (!rows[index].Same(wanted[index])) rows[index] = wanted[index];
            }
            while (rows.Count > wanted.Count) rows.RemoveAt(rows.Count - 1);
            built = photos.Revision;
            builtColumns = columns;
            builtSize = size;
        }

        public override void Render()
        {
            var width = Find<ListBox>("Grid").ActualWidth - 10;
            var columns = width < MinimumTile ? 3 : Math.Max(2, (int)((width + Gap) / (MinimumTile + Gap)));
            var size = width < MinimumTile ? MinimumTile : Math.Floor((width - Gap * (columns - 1)) / columns - Gap / columns);
            var skeleton = Find<WrapPanel>("GridSkeleton");
            if (skeleton.Children.Count != columns * 2 || ((Border)skeleton.Children[0]).Width != size)
            {
                skeleton.Children.Clear();
                for (var index = 0; index < columns * 2; index++) skeleton.Children.Add(new Border { Style = Look("Skeleton"), Width = size, Height = size, CornerRadius = new CornerRadius(9), Margin = new Thickness(0, 0, Gap, Gap) });
            }
            if (Find<ListBox>("Grid").ActualWidth > 0 && (built != photos.Revision || builtColumns != columns || builtSize != size)) Rebuild(columns, size);
            foreach (var tile in tiles.Values) tile.Selected = tile.Photo.Id == photos.Selected;
            var at = photos.Items.FindIndex(photo => photo.Id == photos.Selected);
            if (reveal && at >= 0 && Find<ListBox>("Grid").ActualWidth > 0)
            {
                reveal = false;
                Find<ListBox>("Grid").ScrollIntoView(rows[at / columns]);
            }
            var chosen = photos.SelectedPhoto;
            preview.Select(Link.IsConnected && chosen != null ? photos.Preview(chosen) : null);
            var asking = chosen != null && chosen.Id == confirming;
            Show("Actions", chosen != null);
            var waiting = chosen != null && chosen.Id == photos.Confirming;
            Show("ActionChips", chosen != null && !asking && !waiting);
            Show("EditButton", chosen?.Screenshot == true);
            Find<Button>("CopyButton").ToolTip = chosen?.IsVideo == true ? "Copy as a file" : "Copy";
            AutomationProperties.SetName(Find<Button>("CopyButton"), (string)Find<Button>("CopyButton").ToolTip);
            Show("PhoneConfirmText", waiting);
            Show("ConfirmRow", asking);
            Text("ConfirmText", chosen?.IsVideo == true ? "Delete this video from your phone?" : "Delete this photo from your phone?");
            Find<Button>("ConfirmButton").IsEnabled = !photos.Deleting;
            Find<Button>("DeleteButton").IsEnabled = !photos.Deleting;
            Text("CountText", photos.Status + (photos.Loading ? " · Loading…" : ""));
            Show("CountText", photos.Items.Count > 0);
            var empty = photos.Items.Count == 0;
            var loading = empty && Link.IsConnected && photos.Loading;
            if (empty && !loading) ShowEmpty(Link.IsConnected ? "No photos or videos" : LinkText.State(Link), Link.IsConnected ? "Photos and videos on your phone appear here." : null, "Image");
            else ShowEmpty(null);
            Show("GridSkeleton", loading);
        }
    }
}
