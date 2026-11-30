using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Duet
{
    sealed class PhotosView : Page
    {
        static readonly string Layout = ViewFrame.Xaml("Photos", @"
<DockPanel x:Name='Gallery' Height='520'>
  <TextBlock x:Name='CountText' DockPanel.Dock='Top' Style='{DynamicResource Muted}' Margin='0,0,0,8'/>
  <StackPanel x:Name='Actions' DockPanel.Dock='Top' Margin='0,0,0,12' MinHeight='44'>
    <TextBlock x:Name='PickHint' Style='{DynamicResource Muted}' VerticalAlignment='Center' Margin='0,10,0,0' Text='Pick a photo or video to preview it.'/>
    <WrapPanel x:Name='ActionChips'>
      <Button x:Name='PreviewButton' Style='{DynamicResource Button}' Margin='0,0,8,8' duet:Design.Glyph='{DynamicResource Icon.Eye}' Content='Preview'/>
      <Button x:Name='OpenButton' Style='{DynamicResource AccentButton}' Margin='0,0,8,8' duet:Design.Glyph='{DynamicResource Icon.Image}' Content='Open'/>
      <Button x:Name='SaveButton' Style='{DynamicResource Button}' Margin='0,0,8,8' duet:Design.Glyph='{DynamicResource Icon.Download}' Content='Save as…'/>
      <Button x:Name='CopyButton' Style='{DynamicResource Button}' Margin='0,0,8,8' duet:Design.Glyph='{DynamicResource Icon.Copy}' Content='Copy'/>
      <Button x:Name='EditButton' Style='{DynamicResource Button}' Margin='0,0,8,8' duet:Design.Glyph='{DynamicResource Icon.Scissors}' Content='Edit in Snipping Tool'/>
      <Button x:Name='DeleteButton' Style='{DynamicResource DangerButton}' Margin='0,0,8,8' duet:Design.Glyph='{DynamicResource Icon.Trash}' Content='Delete'/>
    </WrapPanel>
    <TextBlock x:Name='PhoneConfirmText' Style='{DynamicResource BodyStrong}' Text='Confirm on your phone' Margin='0,10,0,0'/>
    <WrapPanel x:Name='ConfirmRow'>
      <TextBlock x:Name='ConfirmText' Style='{DynamicResource BodyStrong}' VerticalAlignment='Center' Margin='0,0,12,8'/>
      <Button x:Name='ConfirmButton' Style='{DynamicResource DangerButton}' Margin='0,0,8,8' Content='Delete'/>
      <Button x:Name='CancelButton' Style='{DynamicResource Button}' Margin='0,0,8,8' Content='Cancel'/>
    </WrapPanel>
  </StackPanel>
  <Grid x:Name='PreviewSplit'>
  <Grid x:Name='TilesPane' ClipToBounds='True'>
    <ListBox x:Name='Grid' AutomationProperties.Name='Photos and videos' Background='Transparent' BorderThickness='0' VirtualizingPanel.IsVirtualizing='True' VirtualizingPanel.VirtualizationMode='Recycling' ScrollViewer.HorizontalScrollBarVisibility='Disabled'>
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
    <WrapPanel x:Name='GridSkeleton' Visibility='Collapsed' VerticalAlignment='Top'>"
            + string.Concat(Enumerable.Repeat("<Border Style='{DynamicResource Skeleton}' Width='140' Height='140' CornerRadius='9' Margin='0,0,6,6'/>", 12)) + @"
    </WrapPanel>
  </Grid>
  </Grid>
</DockPanel>");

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
            preview = new PreviewPane(link, Find<Grid>("PreviewSplit"), Find<Grid>("TilesPane"), () => grid.Focus(), false);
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
            On("PreviewButton", () => preview.Toggle());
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
            reveal = photos.Selected != null;
            photos.Viewing(true);
        }

        protected override void Hidden()
        {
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
            if (!RequireLocal())
            {
                preview.Select(null);
                return;
            }
            var width = Find<ListBox>("Grid").ActualWidth - 10;
            var columns = width < MinimumTile ? 3 : Math.Max(2, (int)((width + Gap) / (MinimumTile + Gap)));
            var size = width < MinimumTile ? MinimumTile : Math.Floor((width - Gap * (columns - 1)) / columns - Gap / columns);
            if (built != photos.Revision || builtColumns != columns || builtSize != size) Rebuild(columns, size);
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
            Show("PickHint", chosen == null);
            var waiting = chosen != null && chosen.Id == photos.Confirming;
            Show("ActionChips", chosen != null && !asking && !waiting);
            Show("EditButton", chosen?.Screenshot == true);
            Find<Button>("CopyButton").Content = chosen?.IsVideo == true ? "Copy as a file" : "Copy";
            Show("PhoneConfirmText", waiting);
            Show("ConfirmRow", asking);
            Text("ConfirmText", chosen?.IsVideo == true ? "Delete this video from your phone?" : "Delete this photo from your phone?");
            Find<Button>("ConfirmButton").IsEnabled = !photos.Deleting;
            Find<Button>("DeleteButton").IsEnabled = !photos.Deleting;
            Text("CountText", photos.Items.Count == 0 ? "" : photos.Status + (photos.Loading ? " · Loading…" : ""));
            var empty = photos.Items.Count == 0;
            var loading = empty && Link.IsConnected && photos.Loading;
            if (empty && !loading) ShowEmpty(Link.IsConnected ? "No photos or videos" : LinkText.State(Link), Link.IsConnected ? "Photos and videos on your phone appear here." : null, "Image");
            else ShowEmpty(null);
            Show("GridSkeleton", loading);
        }
    }
}
