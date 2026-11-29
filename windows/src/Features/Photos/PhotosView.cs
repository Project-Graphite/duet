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
  <DockPanel DockPanel.Dock='Top' Margin='0,0,0,8'>
    <TextBlock x:Name='LoadingText' DockPanel.Dock='Right' Style='{DynamicResource Muted}' Text='Loading…'/>
    <TextBlock x:Name='CountText' Style='{DynamicResource Muted}'/>
  </DockPanel>
  <StackPanel x:Name='Actions' DockPanel.Dock='Top' Margin='0,0,0,4'>
    <WrapPanel x:Name='ActionChips'>
      <Button x:Name='OpenButton' Style='{DynamicResource Chip}' duet:Design.Glyph='{DynamicResource Icon.Image}' Content='Open'/>
      <Button x:Name='SaveButton' Style='{DynamicResource Chip}' duet:Design.Glyph='{DynamicResource Icon.Download}' Content='Save as…'/>
      <Button x:Name='CopyButton' Style='{DynamicResource Chip}' duet:Design.Glyph='{DynamicResource Icon.Copy}' Content='Copy'/>
      <Button x:Name='EditButton' Style='{DynamicResource Chip}' duet:Design.Glyph='{DynamicResource Icon.Scissors}' Content='Edit in Snipping Tool'/>
      <Button x:Name='DeleteButton' Style='{DynamicResource Chip}' duet:Design.Glyph='{DynamicResource Icon.Trash}' Content='Delete'/>
    </WrapPanel>
    <TextBlock x:Name='PhoneConfirmText' Style='{DynamicResource BodyStrong}' Text='Confirm on your phone' Margin='0,0,0,8'/>
    <WrapPanel x:Name='ConfirmRow'>
      <TextBlock Style='{DynamicResource BodyStrong}' Text='Delete this photo from your phone?' VerticalAlignment='Center' Margin='0,0,12,8'/>
      <Button x:Name='ConfirmButton' Style='{DynamicResource DangerButton}' Margin='0,0,8,8' Content='Delete'/>
      <Button x:Name='CancelButton' Style='{DynamicResource SubtleButton}' Margin='0,0,8,8' Content='Cancel'/>
    </WrapPanel>
  </StackPanel>
  <Grid ClipToBounds='True'>
    <ListBox x:Name='Grid' Background='Transparent' BorderThickness='0' VirtualizingPanel.IsVirtualizing='True' VirtualizingPanel.VirtualizationMode='Recycling' ScrollViewer.HorizontalScrollBarVisibility='Disabled'>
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
</DockPanel>");

        const double Gap = 6;
        const double MinimumTile = 150;

        readonly PhotosFeature photos;
        readonly Dictionary<string, PhotoTile> tiles = new Dictionary<string, PhotoTile>();
        readonly ObservableCollection<PhotoRow> rows = new ObservableCollection<PhotoRow>();
        ScrollViewer scroller;
        int built = -1;
        int builtColumns;
        double builtSize;
        string confirming;
        bool reveal;

        public PhotosView(PhoneLink link, PhotosFeature photos) : base(link, new Feature[] { photos }, Layout)
        {
            this.photos = photos;
            var grid = Find<ListBox>("Grid");
            grid.ItemsSource = rows;
            new PhotoDrag(grid, photos, tile => photos.Select(tile.Photo.Id));
            grid.SizeChanged += (s, e) => Refresh();
            grid.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((s, e) =>
            {
                if (e.VerticalOffset + e.ViewportHeight >= e.ExtentHeight - 2) photos.LoadMore();
            }));
            SizeChanged += (s, e) => Fit();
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

        void Fit()
        {
            if (scroller == null)
            {
                for (DependencyObject up = VisualTreeHelper.GetParent(this); up != null && scroller == null; up = VisualTreeHelper.GetParent(up)) scroller = up as ScrollViewer;
                if (scroller != null) scroller.SizeChanged += ScrollerResized;
            }
            if (scroller != null) Find<DockPanel>("Gallery").Height = Math.Max(360, scroller.ViewportHeight - 64);
        }

        void ScrollerResized(object sender, SizeChangedEventArgs e) => Fit();

        protected override void Shown()
        {
            reveal = photos.Selected != null;
            photos.Viewing(true);
        }

        protected override void Hidden()
        {
            photos.Viewing(false);
            if (scroller != null) scroller.SizeChanged -= ScrollerResized;
            scroller = null;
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
            if (!RequireLocal()) return;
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
            var asking = chosen != null && chosen.Id == confirming;
            Show("Actions", chosen != null);
            var waiting = chosen != null && chosen.Id == photos.Confirming;
            Show("ActionChips", !asking && !waiting);
            Show("PhoneConfirmText", waiting);
            Show("ConfirmRow", asking);
            Find<Button>("ConfirmButton").IsEnabled = !photos.Deleting;
            Find<Button>("DeleteButton").IsEnabled = !photos.Deleting;
            Show("LoadingText", photos.Loading && photos.Items.Count > 0);
            Text("CountText", photos.Items.Count == 0 ? "" : photos.Items.Count + (photos.HasMore ? "+" : "") + " photos");
            var empty = photos.Items.Count == 0;
            var loading = empty && Link.IsConnected && photos.Loading;
            if (empty && !loading) ShowEmpty(Link.IsConnected ? "No photos" : LinkText.State(Link), Link.IsConnected ? "Photos and screenshots on your phone appear here." : null, "Image");
            else ShowEmpty(null);
            Show("GridSkeleton", loading);
        }
    }
}
